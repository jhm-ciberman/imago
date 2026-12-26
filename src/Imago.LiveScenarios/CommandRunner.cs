using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Imago.Scenarios;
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
            .WithImports(CommonUsings.Concat(usings));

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

            if (this._state.Exception is Exception exception)
            {
                output.WriteLine($"{exception.GetType().Name}: {exception.Message}");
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
}
