using System;
using System.Collections.Generic;
using System.Linq;
using Imago.Support;

namespace Imago.DevConsole;

/// <summary>
/// Specifies the kind of a console output line.
/// </summary>
public enum ConsoleLineKind
{
    /// <summary>
    /// A regular output line.
    /// </summary>
    Output,

    /// <summary>
    /// A line representing a user-entered command.
    /// </summary>
    Command,

    /// <summary>
    /// An error message line.
    /// </summary>
    Error,
}

/// <summary>
/// Represents a line of output in the developer console.
/// </summary>
/// <param name="Text">The text content of the line.</param>
/// <param name="Kind">The kind of console line.</param>
public readonly record struct ConsoleLine(string Text, ConsoleLineKind Kind = ConsoleLineKind.Output);

/// <summary>
/// The model for the developer console, managing output and command execution.
/// </summary>
public class DeveloperConsole
{
    private const int MaxListedValues = 8;

    private readonly List<ConsoleLine> _lines = [];
    private readonly List<string> _history = [];
    private readonly CommandRegistry _registry = new();

    /// <summary>
    /// Occurs when the console output changes.
    /// </summary>
    public event EventHandler? OutputChanged;

    /// <summary>
    /// Occurs when the console requests to be closed.
    /// </summary>
    public event EventHandler? ExitRequested;

    /// <summary>
    /// Gets the output lines of the console.
    /// </summary>
    public IReadOnlyList<ConsoleLine> Lines => this._lines;

    /// <summary>
    /// Gets the command history.
    /// </summary>
    public IReadOnlyList<string> History => this._history;

    /// <summary>
    /// Gets the command registry.
    /// </summary>
    public CommandRegistry Registry => this._registry;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeveloperConsole"/> class.
    /// </summary>
    public DeveloperConsole()
    {
        this.RegisterBuiltInCommands();
        this.WriteLine("Developer Console.");
        this.WriteLine("Type 'help' for available commands.");
        this.WriteLine("Type 'exit', 'q' or press <Esc> to close the console.");
    }

    /// <summary>
    /// Writes a line of text to the console output.
    /// </summary>
    /// <param name="text">The text to write.</param>
    public void WriteLine(string text)
    {
        var lines = text.Split('\n');
        foreach (var line in lines)
        {
            this._lines.Add(new ConsoleLine(line));
        }

        this.OutputChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Writes an error line to the console output.
    /// </summary>
    /// <param name="text">The error text to write.</param>
    public void WriteError(string text)
    {
        var lines = text.Split('\n');
        foreach (var line in lines)
        {
            this._lines.Add(new ConsoleLine(line, ConsoleLineKind.Error));
        }

        this.OutputChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Clears all output from the console.
    /// </summary>
    public void Clear()
    {
        this._lines.Clear();
        this.OutputChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Requests the console to close.
    /// </summary>
    public void RequestExit()
    {
        this.ExitRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Submits a command to the console for execution.
    /// </summary>
    /// <param name="command">The command to execute.</param>
    public void SubmitCommand(string command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return;
        }

        this._history.Add(command);
        this._lines.Add(new ConsoleLine(command, ConsoleLineKind.Command));
        this.ExecuteCommand(command);
        this.OutputChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RegisterBuiltInCommands()
    {
        this._registry.Register(new HelpCommand(this._registry));

        this._registry.Register("clear")
            .WithDescription("Clears the console output")
            .Handle(ctx => ctx.Console.Clear());

        this._registry.Register("echo")
            .WithDescription("Prints a message to the console")
            .WithArgument("message", "The message to print")
            .Handle(ctx => ctx.Console.WriteLine(ctx.GetString("message")));

        this._registry.Register("exit")
            .WithDescription("Closes the console")
            .Handle(ctx => ctx.Console.RequestExit());

        // The console catches errors inside commands, so the crash happens on the next frame instead.
        this._registry.Register("crash")
            .WithDescription("Crashes the application on the next frame, to test crash handling")
            .Handle(ctx => Application.Instance.Ticker.Ticked += (sender, e) =>
                throw new InvalidOperationException("Crash requested from the developer console."));

        this._registry.Register("q").Hidden().Handle(ctx => ctx.Console.RequestExit());
        this._registry.Register("quit").Hidden().Handle(ctx => ctx.Console.RequestExit());
        this._registry.Register(":q").Hidden().Handle(ctx => ctx.Console.WriteLine("This is not Vim! lol"));
        this._registry.Register(":wq").Hidden().Handle(ctx => ctx.Console.WriteLine("This is not Vim! lol"));
    }

    private void ExecuteCommand(string input)
    {
        var tokens = CommandTokenizer.Tokenize(input).Select(token => token.Text).ToArray();

        if (tokens.Length == 0)
        {
            return;
        }

        if (!this._registry.TryFindCommand(tokens, out var command, out var argumentTokens))
        {
            this._lines.Add(new ConsoleLine(
                $"Unknown command: {tokens[0]}. {this.GetCommandHint(tokens[0])}",
                ConsoleLineKind.Error
            ));
            return;
        }

        var arguments = this.ParseArguments(command!, argumentTokens);
        if (arguments == null)
        {
            return;
        }

        var context = new CommandContext(this, arguments);

        try
        {
            command!.Handle(context);
        }
        catch (CommandException ex)
        {
            this._lines.Add(new ConsoleLine(ex.Message, ConsoleLineKind.Error));
        }
        catch (Exception ex)
        {
            this._lines.Add(new ConsoleLine($"Error: {ex.Message}", ConsoleLineKind.Error));
        }
    }

    private Dictionary<string, string>? ParseArguments(ConsoleCommand command, string[] tokens)
    {
        var arguments = new Dictionary<string, string>();
        var argDefs = command.Arguments;

        for (int i = 0; i < argDefs.Count; i++)
        {
            var argDef = argDefs[i];

            if (i < tokens.Length)
            {
                if (!argDef.TryResolve(tokens[i], out var value))
                {
                    this._lines.Add(new ConsoleLine(
                        $"Unknown {argDef.Name}: '{tokens[i]}'. {GetValueHint(argDef, tokens[i])}",
                        ConsoleLineKind.Error
                    ));
                    return null;
                }

                arguments[argDef.Name] = value;
            }
            else if (argDef.IsRequired)
            {
                this._lines.Add(new ConsoleLine(
                    $"Missing required argument: {argDef.Name}",
                    ConsoleLineKind.Error
                ));
                this._lines.Add(new ConsoleLine(
                    $"Usage: {command.GetUsage()}",
                    ConsoleLineKind.Error
                ));
                return null;
            }
            else if (argDef.DefaultValue != null)
            {
                arguments[argDef.Name] = argDef.DefaultValue;
            }
        }

        return arguments;
    }

    private string GetCommandHint(string name)
    {
        var similar = this._registry.FindSimilarCommands(name);
        return similar.Count > 0
            ? $"Did you mean: {string.Join(", ", similar)}?"
            : "Type 'help' for available commands.";
    }

    private static string GetValueHint(CommandArgument argument, string text)
    {
        var names = argument.GetValues().Select(value => value.Name).ToList();
        if (names.Count == 0) return "There are no values to choose from.";
        if (names.Count <= MaxListedValues) return $"Valid values: {string.Join(", ", names)}.";

        var similar = text.FindSimilar(names);
        return similar.Count > 0
            ? $"Did you mean: {string.Join(", ", similar)}?"
            : $"Valid values: {string.Join(", ", names.Take(MaxListedValues))}, ...";
    }
}
