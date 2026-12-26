using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace Imago.Mcp;

/// <summary>
/// A game that is open and waits for code.
/// </summary>
public sealed class LiveGame
{
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(10);

    private readonly Process _process;
    private readonly ConcurrentQueue<string> _output;

    internal LiveGame(string id, string url, string screenshotsDirectory, Process process, ConcurrentQueue<string> output)
    {
        this.Id = id;
        this.Url = url;
        this.ScreenshotsDirectory = screenshotsDirectory;
        this._process = process;
        this._output = output;
    }

    /// <summary>
    /// Gets the id that agents use for the game.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the address that the code is posted to.
    /// </summary>
    public string Url { get; }

    /// <summary>
    /// Gets the folder where the game saves its screenshots.
    /// </summary>
    public string ScreenshotsDirectory { get; }

    /// <summary>
    /// Waits until the process of the game ends.
    /// </summary>
    /// <returns>A task whose result says how the game ended, with what it wrote to the console while it was open.</returns>
    internal async Task<string> WaitForExit()
    {
        using (this._process)
        {
            await Task.WhenAny(this._process.WaitForExitAsync(), Task.Delay(ExitTimeout));

            string end = this._process.HasExited ? $"exit code {this._process.ExitCode}" : "the process is still open";
            string logPath = Path.Combine(this.ScreenshotsDirectory, "log.txt");
            return $"{end}, log in {logPath}\n{string.Join('\n', this._output)}";
        }
    }
}

/// <summary>
/// Opens games, runs code in them, and closes them.
/// </summary>
public sealed partial class LiveGames : IAsyncDisposable
{
    private const int MaxOutputLines = 40;

    private readonly string _scenariosProject;
    private readonly ConcurrentDictionary<string, LiveGame> _games = new();

    // The game closes itself when the code takes too long, so there is no timeout here.
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };

    // Each build uses the whole CPU, so builds that run at the same time all finish late.
    private readonly SemaphoreSlim _startLock = new(1);

    private int _lastId;

    /// <summary>
    /// Initializes a new instance of the <see cref="LiveGames"/> class.
    /// </summary>
    /// <param name="scenariosProject">The project that opens the game for live commands, relative to the root of the repository.</param>
    public LiveGames(string scenariosProject)
    {
        this._scenariosProject = scenariosProject;
    }

    /// <summary>
    /// Builds a game, opens it, and waits until it can run code. Only one game starts at a time.
    /// </summary>
    /// <param name="directory">The root of the repository or worktree of the game.</param>
    /// <param name="show">Whether to open a real window instead of a hidden one.</param>
    /// <param name="cancellationToken">Stops the game before it is open.</param>
    /// <returns>A task whose result is the open game.</returns>
    /// <exception cref="McpException">Thrown if the game does not build or does not open.</exception>
    public async Task<LiveGame> Start(string directory, bool show, CancellationToken cancellationToken)
    {
        if (!Path.Exists(Path.Combine(directory, this._scenariosProject)))
        {
            throw new McpException($"There is no {this._scenariosProject} in {directory}.");
        }

        await this._startLock.WaitAsync(cancellationToken);
        try
        {
            return await this.StartProcess(directory, show, cancellationToken);
        }
        finally
        {
            this._startLock.Release();
        }
    }

    /// <summary>
    /// Runs C# code in an open game.
    /// </summary>
    /// <param name="gameId">The id of the game.</param>
    /// <param name="code">The C# code to run.</param>
    /// <returns>A task whose result has the answer of the game and the screenshots that the code took.</returns>
    /// <exception cref="McpException">Thrown if the game is not open.</exception>
    public async Task<CallToolResult> Run(string gameId, string code)
    {
        var game = this.GetGame(gameId);

        try
        {
            using var response = await this._http.PostAsync(game.Url, new StringContent(code));
            string text = await response.Content.ReadAsStringAsync();

            var content = new List<ContentBlock> { new TextContentBlock { Text = text } };
            foreach (string path in ReadScreenshotPaths(response))
            {
                content.Add(ImageContentBlock.FromBytes(await File.ReadAllBytesAsync(path), "image/png"));
            }

            return new CallToolResult { Content = content, IsError = !response.IsSuccessStatusCode };
        }
        catch (HttpRequestException)
        {
            this._games.TryRemove(gameId, out _);
            throw new McpException($"{gameId} closed: {await game.WaitForExit()}");
        }
    }

    /// <summary>
    /// Closes an open game.
    /// </summary>
    /// <param name="gameId">The id of the game.</param>
    /// <returns>A task that completes when the game closes.</returns>
    /// <exception cref="McpException">Thrown if the game is not open.</exception>
    public async Task Stop(string gameId)
    {
        var game = this.GetGame(gameId);
        await this.Run(gameId, "quit");
        this._games.TryRemove(gameId, out _);
        await game.WaitForExit();
    }

    /// <summary>
    /// Closes all the open games.
    /// </summary>
    /// <returns>A task that completes when the games are closed.</returns>
    public async ValueTask DisposeAsync()
    {
        foreach (string gameId in this._games.Keys)
        {
            try
            {
                await this.Stop(gameId);
            }
            catch (McpException)
            {
                // The game was already closed.
            }
        }

        this._http.Dispose();
        this._startLock.Dispose();
    }

    [GeneratedRegex(@"live on (?<url>\S+), screenshots in (?<directory>.+)")]
    private static partial Regex ReadyLine();

    private static IEnumerable<string> ReadScreenshotPaths(HttpResponseMessage response)
    {
        return response.Headers.TryGetValues("Screenshot", out var values) ? values.Select(Uri.UnescapeDataString) : [];
    }

    private LiveGame GetGame(string gameId)
    {
        return this._games.TryGetValue(gameId, out var game)
            ? game
            : throw new McpException($"{gameId} is not open. Open games: {string.Join(", ", this._games.Keys)}.");
    }

    private async Task<LiveGame> StartProcess(string directory, bool show, CancellationToken cancellationToken)
    {
        var process = this.CreateProcess(directory, show);
        var output = new ConcurrentQueue<string>();
        var ready = new TaskCompletionSource<Match>(TaskCreationOptions.RunContinuationsAsynchronously);

        void ReadLine(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null)
            {
                return;
            }

            if (ReadyLine().Match(e.Data) is { Success: true } match)
            {
                output.Clear();
                ready.TrySetResult(match);
                return;
            }

            output.Enqueue(e.Data);
        }

        process.OutputDataReceived += ReadLine;
        process.ErrorDataReceived += ReadLine;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var registration = cancellationToken.Register(() => process.Kill(entireProcessTree: true));
        await Task.WhenAny(ready.Task, process.WaitForExitAsync(CancellationToken.None));
        cancellationToken.ThrowIfCancellationRequested();

        if (!ready.Task.IsCompleted)
        {
            throw new McpException($"The game did not open:\n{string.Join('\n', output.TakeLast(MaxOutputLines))}");
        }

        var line = await ready.Task;
        string id = $"game-{Interlocked.Increment(ref this._lastId)}";
        var game = new LiveGame(id, line.Groups["url"].Value, line.Groups["directory"].Value, process, output);
        this._games[id] = game;
        return game;
    }

    private Process CreateProcess(string directory, bool show)
    {
        // The input is redirected because the game must not read the messages of the agent.
        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = directory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        info.ArgumentList.Add("run");
        info.ArgumentList.Add("--project");
        info.ArgumentList.Add(this._scenariosProject);

        if (show)
        {
            info.ArgumentList.Add("--");
            info.ArgumentList.Add("--show");
        }

        return new Process { StartInfo = info };
    }
}
