using System.Reflection;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Imago.Mcp;

/// <summary>
/// An MCP server that lets a coding agent open a game, run C# in it, and see its screenshots.
/// </summary>
public static class GameMcpServer
{
    private const string Instructions = """
        Opens a game in a hidden window and controls it with C#. Use it to test the game when the next step depends on
        what you see. Call start_game with the first code, then run_code as many times as you need, then stop_game.
        When one piece of code is enough, call only start_game, with autoClose.

        - In the code, `game` is the running scenario. `await game.Capture("name")` returns a screenshot.
        - Variables and usings stay for the next run_code calls. An error does not close the game.
        - The game is frozen between calls. Time moves only inside the code, for example with `await game.Wait(seconds: 1)`.
        - The game closes after 5 minutes without a call, or when one call takes more than 90 seconds.
        - A change in the game code needs a new start_game.
        """;

    /// <summary>
    /// Runs the server until the agent disconnects. The open games are closed at the end.
    /// </summary>
    /// <remarks>
    /// The classes with <see cref="ModelContextProtocol.Server.McpServerToolTypeAttribute"/> in the entry assembly add
    /// more tools. They can take a <see cref="LiveGames"/> parameter to run code in an open game.
    /// </remarks>
    /// <param name="scenariosProject">The project that opens the game for live commands, relative to the root of the repository.</param>
    /// <param name="instructions">What the agent must know about this game.</param>
    /// <returns>A task that completes when the agent disconnects.</returns>
    public static async Task Run(string scenariosProject, string instructions)
    {
        var builder = Host.CreateApplicationBuilder();

        // The agent reads stdout, so the logs can only go to stderr.
        builder.Logging.ClearProviders();
        builder.Logging.AddConsole(console => console.LogToStandardErrorThreshold = LogLevel.Trace);

        builder.Services.AddSingleton(_ => new LiveGames(scenariosProject));
        builder.Services
            .AddMcpServer(options => options.ServerInstructions = $"{Instructions}\n\n{instructions}")
            .WithStdioServerTransport()
            .WithTools<LiveGameTools>()
            .WithToolsFromAssembly(Assembly.GetEntryAssembly());

        await builder.Build().RunAsync();
    }
}
