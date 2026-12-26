using System;
using System.Linq;
using System.Threading.Tasks;
using Imago.Scenarios;

namespace Imago.LiveScenarios;

/// <summary>
/// Provides live control of a running <see cref="Scenario"/>.
/// </summary>
public static class LiveScenarioExtensions
{
    private const string QuitCommand = "quit";

    private static readonly TimeSpan IdleTimeLimit = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan CommandTimeLimit = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan WindowUpdateInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// Runs the C# commands posted over HTTP, until one of them is <c>quit</c>. The application is frozen between
    /// commands.
    /// </summary>
    /// <remarks>
    /// The address is written to the log. It uses a free port, or the one in the <c>--port</c> command line argument.
    /// Commands use the scenario as <c>game</c>, and keep their variables and usings for the next commands. A
    /// <c>#load</c> line runs a script file, with a path relative to the current directory. The process exits after 5 minutes without a command, or when one command takes more than 90 seconds.
    /// A person can still move or close the window between commands.
    /// </remarks>
    /// <typeparam name="TScenario">The type of the scenario.</typeparam>
    /// <param name="scenario">The running scenario.</param>
    /// <param name="usings">The namespaces that commands can use without a using line, besides the common ones.</param>
    /// <returns>A task that completes when the <c>quit</c> command arrives or a person closes the window.</returns>
    /// <exception cref="ArgumentException">Thrown if the command line has an invalid port.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the port cannot be used.</exception>
    public static async Task RunLive<TScenario>(this TScenario scenario, params string[] usings)
        where TScenario : Scenario
    {
        using var server = new CommandServer(ReadPort(Environment.GetCommandLineArgs()));
        var runner = await CommandRunner.Create(scenario, usings);

        // Imago.Mcp reads this line to know that the application is ready.
        scenario.Log($"live on {server.Url}, screenshots in {scenario.OutputDirectory}");

        while (true)
        {
            // Waiting here blocks the game loop thread, and that is what freezes the application.
            scenario.SetTimeLimit(IdleTimeLimit);
            var nextCommand = Task.Run(server.WaitForCommand);

            while (!nextCommand.Wait(WindowUpdateInterval))
            {
                // Windows marks a window as "Not Responding" when nothing reads its events.
                scenario.App.Window.PumpEvents();

                if (!scenario.App.Window.Exists)
                {
                    return;
                }
            }

            var command = nextCommand.Result;
            scenario.SetTimeLimit(CommandTimeLimit);

            if (command.Text.Trim() == QuitCommand)
            {
                command.Answer("bye", isError: false, screenshots: []);
                return;
            }

            int oldScreenshotCount = scenario.Screenshots.Count;
            var result = await runner.Run(command.Text);
            command.Answer(result.Output, result.IsError, scenario.Screenshots.Skip(oldScreenshotCount));
        }
    }

    private static int? ReadPort(string[] args)
    {
        int index = Array.IndexOf(args, "--port");
        if (index < 0)
        {
            return null;
        }

        if (index + 1 < args.Length && ushort.TryParse(args[index + 1], out ushort port) && port > 0)
        {
            return port;
        }

        throw new ArgumentException("--port needs a number from 1 to 65535.");
    }
}
