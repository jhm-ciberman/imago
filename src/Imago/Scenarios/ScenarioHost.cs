using System;
using System.IO;
using System.Linq;
using System.Threading;
using Imago.Input;
using Microsoft.Extensions.Logging;
using NeoVeldrid;

namespace Imago.Scenarios;

/// <summary>
/// Runs a scenario's application on its own loop thread, inside a script process.
/// </summary>
internal sealed class ScenarioHost
{
    private const GraphicsBackend DefaultBackend = GraphicsBackend.OpenGL;
    private static readonly TimeSpan DefaultTimeLimit = TimeSpan.FromMinutes(5.0);
    private static readonly Timer Watchdog = new(_ => ForceExit());

    private readonly LoopSynchronizationContext _loop = new();

    private ScenarioHost(string outputDirectory)
    {
        this.OutputDirectory = outputDirectory;

        Directory.CreateDirectory(outputDirectory);

        // The script itself lives in this folder, so only the shots go.
        foreach (string file in Directory.EnumerateFiles(outputDirectory, "*.png"))
        {
            File.Delete(file);
        }
    }

    /// <summary>
    /// Gets the folder the screenshots and the log are written to.
    /// </summary>
    public string OutputDirectory { get; }

    /// <summary>
    /// Builds the application on a new loop thread and drives the given scenario with it.
    /// </summary>
    /// <typeparam name="TScenario">The type of the scenario.</typeparam>
    /// <param name="scenario">The scenario to drive.</param>
    /// <param name="builder">The builder of the application, already configured by the scenario.</param>
    /// <param name="backend">The graphics backend, or null to read it from the command line.</param>
    /// <param name="show">Whether to open a real window, even if the command line does not ask for it.</param>
    /// <param name="outputDirectory">The folder the screenshots and the log are written to.</param>
    /// <returns>An awaitable that yields the scenario on the game loop thread once the application is running.</returns>
    public static ScenarioStart<TScenario> Start<TScenario>(
        TScenario scenario,
        ApplicationBuilder builder,
        GraphicsBackend? backend,
        bool show,
        string outputDirectory
    )
        where TScenario : Scenario
    {
        string[] args = Environment.GetCommandLineArgs();
        builder
            .WithBackend(backend ?? ReadBackend(args))
            .WithWindowState(WindowState.Normal)
            .WithHeadless(!show && !args.Contains("--show"))
            .WithExceptions(exceptions => exceptions.ShowCrashInConsole())
            .WithLogging(logging =>
            {
                // The log goes to the file only, so the console shows only the script's Log lines.
                logging.Console = false;
                logging.FilePath = Path.Combine(outputDirectory, "log.txt");
                logging.KeepFiles = 1;
            });

        var host = new ScenarioHost(outputDirectory);
        SetTimeLimit(DefaultTimeLimit);

        InputManager.UseVirtualInput = true;

        var start = new ScenarioStart<TScenario>(scenario, host._loop);

        // The graphics context belongs to the thread that creates it, so the app is built on the loop thread too.
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(host._loop);

            var app = builder.Build();

            // Advance the simulation by a fixed step each frame so animated content lands at the same phase every run.
            app.Ticker.FixedDeltaTime = 1.0 / 60.0;

            bool isStarted = false;
            app.Ticker.Ticked += (sender, e) =>
            {
                if (!isStarted)
                {
                    isStarted = true;
                    scenario.Attach(app, host);

                    foreach (var module in builder.Modules)
                    {
                        module.BootScenario(scenario);
                    }

                    start.MarkStarted();
                }

                host._loop.Drain();
                scenario.Tick(e.DeltaTime);
            };

            app.Run();
        })
        {
            // The process must wait until this thread closes the graphics device. If not, the driver can crash.
            IsBackground = false,
            Name = "game-loop",
        };

        thread.Start();
        return start;
    }

    /// <summary>
    /// Writes a line to the console and to the log file.
    /// </summary>
    /// <param name="message">The message to write.</param>
    public void Log(string message)
    {
        Console.WriteLine($"  · {message}");
        Support.Log.Default.LogInformation("Scenario: {Line}", message);
    }

    /// <summary>
    /// Sets how long the process can still run, counted from now. After that, it is forced to exit.
    /// </summary>
    /// <param name="timeLimit">The time the process can still run.</param>
    public static void SetTimeLimit(TimeSpan timeLimit)
    {
        Watchdog.Change(timeLimit, Timeout.InfiniteTimeSpan);
    }

    private static GraphicsBackend ReadBackend(string[] args)
    {
        int index = Array.IndexOf(args, "--backend");
        if (index < 0)
        {
            return DefaultBackend;
        }

        if (index + 1 < args.Length && Enum.TryParse(args[index + 1], ignoreCase: true, out GraphicsBackend backend))
        {
            return backend;
        }

        throw new ArgumentException($"--backend needs one of: {string.Join(", ", Enum.GetNames<GraphicsBackend>())}.");
    }

    private static void ForceExit()
    {
        Console.Error.WriteLine("The scenario reached its time limit. Forcing exit.");
        Environment.Exit(124);
    }
}
