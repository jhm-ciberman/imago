using System.Numerics;
using FontStashSharp;
using Imago.Rendering.Sprites;

namespace Imago.DevConsole;

/// <summary>
/// Shows the suggestions for the command line and the usage of the current command, above the input row.
/// </summary>
/// <param name="registry">The commands to suggest.</param>
internal sealed class AutocompletePopup(CommandRegistry registry)
{
    private const int MaxVisible = 8;
    private const float ItemHeight = 20f;
    private const float PaddingX = 8f;
    private const float ColumnGap = 16f;

    private readonly CommandCompleter _completer = new(registry);
    private int _selectedIndex;
    private int _scrollOffset;

    /// <summary>
    /// Gets a value indicating whether the popup has any content to display.
    /// </summary>
    public bool IsVisible => this.HasSuggestions || this._completer.Command != null;

    /// <summary>
    /// Gets a value indicating whether there are suggestions to select.
    /// </summary>
    public bool HasSuggestions => this._completer.Suggestions.Count > 0;

    /// <summary>
    /// Updates the popup for the given command line and selects the first suggestion.
    /// </summary>
    /// <param name="input">The command line.</param>
    /// <param name="caret">The position of the caret in the command line.</param>
    public void Update(string input, int caret)
    {
        this.ResetSelection();
        this._completer.Update(input, caret);
    }

    /// <summary>
    /// Shows all the commands.
    /// </summary>
    /// <param name="input">The command line.</param>
    public void ShowAllCommands(string input)
    {
        this.ResetSelection();
        this._completer.ShowAllCommands(input);
    }

    /// <summary>
    /// Moves the selection by the given direction, wrapping around at the edges.
    /// </summary>
    /// <param name="direction">Negative to move up, positive to move down.</param>
    public void Navigate(int direction)
    {
        int count = this._completer.Suggestions.Count;
        if (count == 0) return;

        this._selectedIndex = (this._selectedIndex + direction + count) % count;
        this._scrollOffset = int.Clamp(
            this._scrollOffset,
            int.Max(0, this._selectedIndex - MaxVisible + 1),
            this._selectedIndex
        );
    }

    /// <summary>
    /// Puts the selected suggestion in the command line, and updates the popup for what comes next.
    /// </summary>
    /// <param name="input">The command line.</param>
    /// <returns>The new command line, and the position of the caret in it.</returns>
    public (string Text, int Caret) Accept(string input)
    {
        var result = this._completer.Complete(input, this._completer.Suggestions[this._selectedIndex]);
        this.Update(result.Text, result.Caret);

        bool isOnNextWord = result.Text[result.Caret - 1] == ' ';
        if (!isOnNextWord)
        {
            this._completer.ClearSuggestions();
        }

        return result;
    }

    /// <summary>
    /// Hides the popup.
    /// </summary>
    public void Dismiss()
    {
        this.ResetSelection();
        this._completer.Clear();
    }

    /// <summary>
    /// Draws the popup above the input row.
    /// </summary>
    /// <param name="batch">The sprite batch.</param>
    /// <param name="font">The font to render text with.</param>
    /// <param name="bottomLeft">The bottom-left corner of the popup.</param>
    /// <param name="width">The width of the popup.</param>
    public void Draw(SpriteBatch batch, SpriteFontBase font, Vector2 bottomLeft, float width)
    {
        if (!this.IsVisible) return;

        int visibleCount = int.Min(this._completer.Suggestions.Count, MaxVisible);
        int rowCount = this._completer.Command != null ? visibleCount + 1 : visibleCount;
        var position = bottomLeft - new Vector2(0f, rowCount * ItemHeight);

        batch.DrawRectangle(position, new Vector2(width, rowCount * ItemHeight), ConsoleColors.PopupBackground);
        batch.DrawRectangle(position, new Vector2(width, 1f), ConsoleColors.PopupBorder);

        this.DrawSuggestions(batch, font, position, width, visibleCount);

        if (this._completer.Command is ConsoleCommand command)
        {
            var usagePosition = position + new Vector2(0f, visibleCount * ItemHeight);
            if (visibleCount > 0)
            {
                batch.DrawRectangle(usagePosition, new Vector2(width, 1f), ConsoleColors.PopupBorder);
            }

            this.DrawUsage(batch, font, usagePosition, command);
        }
    }

    private void DrawSuggestions(SpriteBatch batch, SpriteFontBase font, Vector2 position, float width, int visibleCount)
    {
        var suggestions = this._completer.Suggestions;
        float nameWidth = 0f;
        for (int i = 0; i < suggestions.Count; i++)
        {
            nameWidth = float.Max(nameWidth, font.MeasureString(suggestions[i].Text).X);
        }

        for (int i = 0; i < visibleCount; i++)
        {
            int index = this._scrollOffset + i;
            var rowPosition = position + new Vector2(0f, i * ItemHeight);
            var textPosition = GetTextPosition(rowPosition);

            if (index == this._selectedIndex)
            {
                batch.DrawRectangle(rowPosition, new Vector2(width, ItemHeight), ConsoleColors.PopupSelected);
            }

            batch.DrawText(font, suggestions[index].Text, textPosition, ConsoleColors.CommandText);
            textPosition.X += nameWidth + ColumnGap;
            batch.DrawText(font, suggestions[index].Description, textPosition, ConsoleColors.PopupDescription);
        }

        if (suggestions.Count > MaxVisible)
        {
            var counter = $"{this._selectedIndex + 1}/{suggestions.Count}";
            var counterPosition = GetTextPosition(position + new Vector2(0f, (visibleCount - 1) * ItemHeight));
            counterPosition.X = position.X + width - PaddingX - font.MeasureString(counter).X;
            batch.DrawText(font, counter, counterPosition, ConsoleColors.PopupDescription);
        }
    }

    private void DrawUsage(SpriteBatch batch, SpriteFontBase font, Vector2 position, ConsoleCommand command)
    {
        var activeArgument = this._completer.ActiveArgument;
        float spaceWidth = font.MeasureString(" ").X;
        var textPosition = GetTextPosition(position);

        batch.DrawText(font, command.FullName, textPosition, ConsoleColors.CommandText);
        textPosition.X += font.MeasureString(command.FullName).X;

        foreach (var argument in command.Arguments)
        {
            var usage = argument.GetUsage();
            var color = argument == activeArgument ? ConsoleColors.Prompt : ConsoleColors.CommandText;
            textPosition.X += spaceWidth;
            batch.DrawText(font, usage, textPosition, color);
            textPosition.X += font.MeasureString(usage).X;
        }

        textPosition.X += ColumnGap;
        var description = activeArgument?.Description ?? command.Description;
        batch.DrawText(font, description, textPosition, ConsoleColors.PopupDescription);
    }

    private void ResetSelection()
    {
        this._selectedIndex = 0;
        this._scrollOffset = 0;
    }

    private static Vector2 GetTextPosition(Vector2 rowPosition)
    {
        float offsetY = (ItemHeight - DeveloperConsoleView.ConsoleFont.LineHeight) / 2f;
        return rowPosition + new Vector2(PaddingX, offsetY);
    }
}
