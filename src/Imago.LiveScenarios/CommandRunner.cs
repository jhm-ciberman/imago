using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Imago.Scenarios;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.CSharp.Scripting.Hosting;
using Microsoft.CodeAnalysis.Scripting;

namespace Imago.LiveScenarios;

/// <summary>
/// The values that every live command can use.
/// </summary>
/// <typeparam name="TScenario">The type of the scenario.</typeparam>
/// <param name="Game">The running scenario.</param>
public sealed record CommandGlobals<TScenario>(TScenario Game)
    where TScenario : Scenario;

/// <summary>
/// The result of a live command.
/// </summary>
/// <param name="Output">What the command printed, then its value or its error.</param>
/// <param name="IsError">Whether the command failed.</param>
internal readonly record struct CommandResult(string Output, bool IsError);

/// <summary>
/// Compiles and runs C# commands. Each command sees the variables and usings of the ones before it.
/// </summary>
internal sealed class CommandRunner
{
    private const string ScriptFrameMark = ".csx:line ";
    private const string NotAwaitedWarningId = "CS4014";

    private static readonly string[] CommonUsings =
    [
        "System",
        "System.Collections.Generic",
        "System.Linq",
        "System.Numerics",
        "System.Threading.Tasks",
        "Imago.Scenarios",
        "Imago.Support.Numerics",
        "NeoVeldrid",
    ];

    private ScriptState<object> _state;

    private CommandRunner(ScriptState<object> state)
    {
        this._state = state;
    }

    /// <summary>
    /// Creates a runner whose commands use the given scenario as <c>game</c>.
    /// </summary>
    /// <typeparam name="TScenario">The type of the scenario.</typeparam>
    /// <param name="scenario">The running scenario.</param>
    /// <param name="usings">The namespaces to use besides the common ones.</param>
    /// <returns>A task whose result is the runner.</returns>
    public static async Task<CommandRunner> Create<TScenario>(TScenario scenario, string[] usings)
        where TScenario : Scenario
    {
        // An assembly is loaded on first use, so the loaded ones are not enough.
        string assemblies = (string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!;

        var options = ScriptOptions.Default
            .WithReferences(assemblies.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            .WithImports(CommonUsings.Concat(usings))
            .WithFilePath("command.csx")
            .WithSourceResolver(new SourceFileResolver(searchPaths: [], baseDirectory: Environment.CurrentDirectory))
            .WithFileEncoding(Encoding.UTF8)
            .WithEmitDebugInformation(true);

        var globals = new CommandGlobals<TScenario>(scenario);
        return new CommandRunner(await CSharpScript.RunAsync<object>("var game = Game;", options, globals));
    }

    /// <summary>
    /// Runs the given command.
    /// </summary>
    /// <param name="command">The C# code to run.</param>
    /// <returns>A task whose result is what the command answered. A command that fails does not throw.</returns>
    public async Task<CommandResult> Run(string command)
    {
        var console = Console.Out;
        using var output = new StringWriter();
        Console.SetOut(output);

        try
        {
            this._state = await this._state.ContinueWithAsync<object>(command, catchException: _ => true);

            // Work that is not awaited continues during the next commands, and its errors are lost.
            foreach (var diagnostic in this._state.Script.GetCompilation().GetDiagnostics())
            {
                if (diagnostic.Id == NotAwaitedWarningId)
                {
                    output.WriteLine(diagnostic);
                }
            }

            if (this._state.Exception is Exception exception)
            {
                WriteException(output, exception);
                return new CommandResult(output.ToString(), IsError: true);
            }

            if (this._state.ReturnValue is object value)
            {
                output.WriteLine(value as string ?? CSharpObjectFormatter.Instance.FormatObject(value));
            }

            return new CommandResult(output.ToString(), IsError: false);
        }
        catch (CompilationErrorException e)
        {
            return new CommandResult(string.Join(Environment.NewLine, e.Diagnostics), IsError: true);
        }
        finally
        {
            Console.SetOut(console);
        }
    }

    private static void WriteException(TextWriter output, Exception exception)
    {
        output.WriteLine($"{exception.GetType().Name}: {exception.Message}");
        output.WriteLine(GetStackTraceInsideCommand(exception));

        if (exception.InnerException is Exception innerException)
        {
            output.Write("Caused by ");
            WriteException(output, innerException);
        }
    }

    // The frames below the command are the ones that run it, so they say nothing about the error.
    private static string GetStackTraceInsideCommand(Exception exception)
    {
        string[] frames = (exception.StackTrace ?? string.Empty).Split(Environment.NewLine);
        int commandFrame = Array.FindLastIndex(frames, frame => frame.Contains(ScriptFrameMark));
        return commandFrame < 0
            ? string.Join(Environment.NewLine, frames)
            : string.Join(Environment.NewLine, frames.Take(commandFrame + 1));
    }
}
