using System;
using System.Collections.Generic;
using System.Linq;

namespace Imago.DevConsole;

/// <summary>
/// Represents a text that can complete the word that the user is typing.
/// </summary>
/// <param name="Text">The text to insert.</param>
/// <param name="Description">The text to show next to it.</param>
internal readonly record struct Suggestion(string Text, string Description);

/// <summary>
/// Finds the commands and the argument values that can complete a command line.
/// </summary>
/// <param name="registry">The commands to search.</param>
internal sealed class CommandCompleter(CommandRegistry registry)
{
    private readonly List<Suggestion> _suggestions = [];
    private int _replaceStart;
    private int _replaceEnd;

    /// <summary>
    /// Gets the suggestions for the word at the caret, with the best one first.
    /// </summary>
    public IReadOnlyList<Suggestion> Suggestions => this._suggestions;

    /// <summary>
    /// Gets the command that the user is writing arguments for, or <see langword="null"/> if there is none.
    /// </summary>
    public ConsoleCommand? Command { get; private set; }

    /// <summary>
    /// Gets the argument at the caret, or <see langword="null"/> if the caret is not on an argument.
    /// </summary>
    public CommandArgument? ActiveArgument { get; private set; }

    /// <summary>
    /// Finds the suggestions for a command line.
    /// </summary>
    /// <param name="input">The command line.</param>
    /// <param name="caret">The position of the caret in the command line.</param>
    public void Update(string input, int caret)
    {
        this.Clear();

        var text = input[..caret];
        var tokens = CommandTokenizer.Tokenize(text);
        if (tokens.Count == 0) return;

        bool isNewWord = tokens[^1].End < caret;
        int nextSpace = input.IndexOf(' ', caret);
        this._replaceEnd = nextSpace < 0 ? input.Length : nextSpace;
        this._replaceStart = tokens[0].Start;

        var typed = text.Trim();
        this.AddCommands(registry.GetCommandsWithPrefix(typed), typed);
        if (this._suggestions.Count > 0) return;

        var words = tokens.Select(token => token.Text).ToArray();
        if (!registry.TryFindCommand(words, out var command, out var argumentWords))
        {
            this.AddCommands(registry.GetCommandsContaining(typed), typed);
            return;
        }

        if (command!.Arguments.Count == 0) return;

        this.Command = command;
        int argumentIndex = isNewWord ? argumentWords.Length : argumentWords.Length - 1;
        if (argumentIndex < 0 || argumentIndex >= command.Arguments.Count) return;

        this.ActiveArgument = command.Arguments[argumentIndex];
        this._replaceStart = isNewWord ? caret : tokens[^1].Start;
        this.AddValues(this.ActiveArgument, isNewWord ? string.Empty : tokens[^1].Text);
    }

    /// <summary>
    /// Suggests all the commands, to replace the whole command line.
    /// </summary>
    /// <param name="input">The command line.</param>
    public void ShowAllCommands(string input)
    {
        this.Clear();
        this._replaceStart = 0;
        this._replaceEnd = input.Length;
        this.AddCommands(registry.Commands, string.Empty);
    }

    /// <summary>
    /// Removes the suggestions, but keeps the command and its active argument.
    /// </summary>
    public void ClearSuggestions()
    {
        this._suggestions.Clear();
    }

    /// <summary>
    /// Removes the suggestions, the command and its active argument.
    /// </summary>
    public void Clear()
    {
        this._suggestions.Clear();
        this.Command = null;
        this.ActiveArgument = null;
    }

    /// <summary>
    /// Puts a suggestion in the command line, with a space after it if the command needs more words.
    /// </summary>
    /// <param name="input">The same command line that the suggestions were made for.</param>
    /// <param name="suggestion">The suggestion to insert.</param>
    /// <returns>The new command line, and the position of the caret in it.</returns>
    public (string Text, int Caret) Complete(string input, Suggestion suggestion)
    {
        var word = suggestion.Text;
        if (this.ActiveArgument != null && word.Contains(' '))
        {
            word = $"\"{word}\"";
        }

        var before = input[..this._replaceStart] + word;
        var after = input[this._replaceEnd..];

        bool isLastArgument = this.Command != null && this.Command.Arguments[^1] == this.ActiveArgument;
        if (isLastArgument) return (before + after, before.Length);

        return (before + " " + after.TrimStart(), before.Length + 1);
    }

    private void AddCommands(IEnumerable<ConsoleCommand> commands, string typed)
    {
        this._suggestions.AddRange(commands
            .Where(command => !command.IsHidden)
            .Where(command => !command.FullName.Equals(typed, StringComparison.OrdinalIgnoreCase))
            .OrderBy(command => command.FullName)
            .Select(command => new Suggestion(command.FullName, command.Description)));
    }

    private void AddValues(CommandArgument argument, string typed)
    {
        this._suggestions.AddRange(argument.GetValues()
            .Where(value => value.Name.Contains(typed, StringComparison.OrdinalIgnoreCase))
            .OrderBy(value => GetMatchRank(value.Name, typed))
            .Select(value => new Suggestion(value.Name, value.Description)));

        bool isComplete = this._suggestions.Count == 1 && GetMatchRank(this._suggestions[0].Text, typed) == 0;
        if (isComplete)
        {
            this._suggestions.Clear();
        }
    }

    private static int GetMatchRank(string name, string typed)
    {
        if (name.Equals(typed, StringComparison.OrdinalIgnoreCase)) return 0;

        return name.StartsWith(typed, StringComparison.OrdinalIgnoreCase) ? 1 : 2;
    }
}
