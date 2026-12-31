using System;
using System.ComponentModel;
using System.Numerics;
using FontStashSharp;
using Imago.Gui;
using Imago.Gui.Drawing;
using Imago.Input;
using Imago.Rendering.Sprites;
using Imago.Support.Drawing;
using Imago.Support.Numerics;
using NeoVeldrid;

namespace Imago.DevConsole;

/// <summary>
/// The view for the developer console, rendering the console model.
/// </summary>
public class DeveloperConsoleView : DockPanel
{
    private const string EmbeddedConsoleFontResource = "Imago.DevConsole.Resources.Fonts.basis33.ttf";
    private static TextFont? _consoleFont;

    /// <summary>
    /// Gets or sets the font used by the developer console.
    /// </summary>
    /// <remarks>
    /// Defaults to a pixel bitmap font (basis33) embedded in the Imago.DevConsole assembly,
    /// intended for small sizes. Set this before the first console view is created
    /// to use a different font.
    /// </remarks>
    public static TextFont ConsoleFont
    {
        get => _consoleFont ??= LoadDefaultConsoleFont();
        set => _consoleFont = value ?? throw new ArgumentNullException(nameof(value));
    }

    private static TextFont LoadDefaultConsoleFont()
    {
        var fontSystem = FontLoader.LoadEmbedded(
            typeof(DeveloperConsoleView).Assembly,
            EmbeddedConsoleFontResource
        );
        return new TextFont(fontSystem, 16f, 16f);
    }

    private const float OutputPadding = 8f;
    private const float InputRowHeight = 28f;
    private const string PromptSymbol = "> ";

    private readonly DeveloperConsole _console;
    private readonly TextBox _inputBox;
    private readonly InputManager _input;
    private readonly AutocompletePopup _autocomplete;

    private int _scrollOffset;
    private bool _autoScrollToBottom = true;
    private int _historyIndex = -1;
    private string _savedInput = string.Empty;
    private bool _hasInputChanged;
    private int _lastCaretIndex;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeveloperConsoleView"/> class.
    /// </summary>
    /// <param name="console">The console model to render.</param>
    public DeveloperConsoleView(DeveloperConsole console)
    {
        this._console = console;
        this._autocomplete = new AutocompletePopup(console.Registry);

        this.VerticalAlignment = VerticalAlignment.Top;
        this.HorizontalAlignment = HorizontalAlignment.Stretch;
        this.Height = 300;
        this.Background = new ColorBackground(ConsoleColors.Background);
        this.LastChildFill = true;

        var promptLabel = new TextBlock(PromptSymbol)
        {
            Font = ConsoleFont,
            Foreground = ConsoleColors.Prompt,
            Dock = Dock.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
        };

        this._inputBox = new TextBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(2, 4, 8, 4),
        };
        this._inputBox.TextBlock.Font = ConsoleFont;
        this._inputBox.TextBlock.Foreground = ConsoleColors.CommandText;
        this._inputBox.CaretColor = ConsoleColors.Prompt;
        this._inputBox.TextBlock.PropertyChanged += this.InputBox_TextChanged;

        var inputRow = new DockPanel
        {
            Dock = Dock.Bottom,
            Height = InputRowHeight,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Background = new ColorBackground(ConsoleColors.InputBackground),
            LastChildFill = true,
        };
        inputRow.Items.Add(promptLabel);
        inputRow.Items.Add(this._inputBox);

        var separator = new Control
        {
            Dock = Dock.Bottom,
            Height = 1,
            Background = new ColorBackground(ConsoleColors.Separator),
        };

        var outputPanel = new ConsoleOutputControl(this)
        {
            Margin = new Thickness(OutputPadding),
            VerticalAlignment = VerticalAlignment.Top,
        };

        this.Items.Add(inputRow);
        this.Items.Add(separator);
        this.Items.Add(outputPanel);

        this._input = InputManager.Instance;
        this._input.KeyPressed += this.InputManager_KeyPressed;
        this._console.OutputChanged += this.Console_OutputChanged;
        this._console.ExitRequested += (s, e) =>
        {
            if (this.Layer != null) this.Layer.IsVisible = false;
        };
    }

    private int VisibleLineCount
    {
        get
        {
            const float separatorHeight = 1f;
            float availableHeight = this.ActualSize.Y - InputRowHeight - separatorHeight - (OutputPadding * 2);
            return Math.Max(1, (int)(availableHeight / ConsoleFont.LineHeight));
        }
    }

    private int MaxScrollOffset => Math.Max(0, this._console.Lines.Count - this.VisibleLineCount);

    private void Console_OutputChanged(object? sender, EventArgs e)
    {
        if (this._autoScrollToBottom)
        {
            this._scrollOffset = this.MaxScrollOffset;
        }
    }

    private void Scroll(int delta)
    {
        int oldOffset = this._scrollOffset;
        this._scrollOffset = Math.Clamp(this._scrollOffset + delta, 0, this.MaxScrollOffset);

        if (this._scrollOffset != oldOffset)
        {
            this._autoScrollToBottom = this._scrollOffset >= this.MaxScrollOffset;
        }
    }

    /// <inheritdoc/>
    public override void Update(float deltaTime)
    {
        base.Update(deltaTime);

        if (this.Layer?.IsReceivingInput != true) return;

        this.UpdateSuggestions();

        float wheelDelta = this.Layer.Input.MouseScrollDelta;
        if (wheelDelta != 0)
        {
            int scrollLines = wheelDelta > 0 ? -3 : 3;
            this.Scroll(scrollLines);
        }
    }

    private void SubmitCommand()
    {
        var command = this._inputBox.Text.Trim();
        this.SetInput(string.Empty, 0);
        this._historyIndex = -1;
        this._savedInput = string.Empty;
        this._autocomplete.Dismiss();

        this._console.SubmitCommand(command);
    }

    private void NavigateHistory(int direction)
    {
        var history = this._console.History;
        if (history.Count == 0)
        {
            return;
        }

        if (this._historyIndex == -1)
        {
            this._savedInput = this._inputBox.Text;
        }

        int newIndex = this._historyIndex + direction;
        newIndex = Math.Clamp(newIndex, -1, history.Count - 1);

        if (newIndex == this._historyIndex)
        {
            return;
        }

        this._historyIndex = newIndex;

        var input = this._historyIndex == -1
            ? this._savedInput
            : history[history.Count - 1 - this._historyIndex];

        this.SetInput(input, input.Length);
        this._autocomplete.Dismiss();
    }

    private void AcceptSuggestion()
    {
        var (text, caret) = this._autocomplete.Accept(this._inputBox.Text);
        this.SetInput(text, caret);
    }

    private void SetInput(string text, int caret)
    {
        this._inputBox.Text = text;
        this._inputBox.CaretIndex = caret;
        this._lastCaretIndex = caret;
        this._hasInputChanged = false;
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            this._input.KeyPressed -= this.InputManager_KeyPressed;
            this._console.OutputChanged -= this.Console_OutputChanged;
            this._inputBox.TextBlock.PropertyChanged -= this.InputBox_TextChanged;
        }

        base.Dispose(disposing);
    }

    private void InputManager_KeyPressed(object? sender, KeyboardEventArgs e)
    {
        if (this.Layer?.IsReceivingInput != true) return;

        this.UpdateSuggestions();

        if (e.Key == Key.Escape)
        {
            if (this._autocomplete.IsVisible)
            {
                this._autocomplete.Dismiss();
            }
            else
            {
                if (this.Layer != null) this.Layer.IsVisible = false;
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Tab)
        {
            if (this._autocomplete.HasSuggestions)
            {
                this.AcceptSuggestion();
            }
            else if (string.IsNullOrWhiteSpace(this._inputBox.Text))
            {
                this._autocomplete.ShowAllCommands(this._inputBox.Text);
            }
            else
            {
                this._autocomplete.Update(this._inputBox.Text, this._inputBox.CaretIndex);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            this.SubmitCommand();
            e.Handled = true;
        }
        else if (e.Key == Key.Up)
        {
            if (this._autocomplete.HasSuggestions)
            {
                this._autocomplete.Navigate(-1);
            }
            else
            {
                this.NavigateHistory(1);
            }

            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            if (this._autocomplete.HasSuggestions)
            {
                this._autocomplete.Navigate(1);
            }
            else
            {
                this.NavigateHistory(-1);
            }

            e.Handled = true;
        }
    }

    private void InputBox_TextChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TextBlock.Text))
        {
            this._hasInputChanged = true;
        }
    }

    private void UpdateSuggestions()
    {
        int caret = this._inputBox.CaretIndex;
        bool hasCaretMoved = caret != this._lastCaretIndex && this._autocomplete.IsVisible;
        if (!this._hasInputChanged && !hasCaretMoved) return;

        this._hasInputChanged = false;
        this._lastCaretIndex = caret;
        this._autocomplete.Update(this._inputBox.Text, caret);
    }

    /// <inheritdoc/>
    protected override void DrawCore(SpriteBatch batch)
    {
        base.DrawCore(batch);

        var font = ConsoleFont.System.GetFont(ConsoleFont.Size);
        float popupBottomY = this.Position.Y + this.ActualSize.Y - InputRowHeight - 1f;
        this._autocomplete.Draw(batch, font, new Vector2(this.Position.X, popupBottomY), this.ActualSize.X);
    }

    /// <summary>
    /// Renders the console output with per-line coloring based on line kind.
    /// Uses <see cref="TextLayout"/> for proper inline content (emoji) rendering.
    /// </summary>
    private sealed class ConsoleOutputControl : Control
    {
        private readonly DeveloperConsoleView _owner;
        private readonly TextLayout _layout = new()
        {
            FontSize = ConsoleFont.Size,
            LineHeight = ConsoleFont.LineHeight,
        };

        private float _promptWidth = -1f;

        public ConsoleOutputControl(DeveloperConsoleView owner)
        {
            this._owner = owner;
        }

        /// <inheritdoc/>
        protected override void DrawCore(SpriteBatch batch)
        {
            base.DrawCore(batch);

            var console = this._owner._console;
            var lines = console.Lines;
            if (lines.Count == 0) return;

            int startLine = Math.Clamp(this._owner._scrollOffset, 0, Math.Max(0, lines.Count - 1));
            int endLine = Math.Min(startLine + this._owner.VisibleLineCount, lines.Count);

            var font = ConsoleFont.System.GetFont(ConsoleFont.Size);
            this._layout.Font = font;

            if (this._promptWidth < 0f)
            {
                this._layout.Text = PromptSymbol;
                this._promptWidth = this._layout.GetLineWidth(0);
            }

            for (int i = startLine; i < endLine; i++)
            {
                var line = lines[i];
                float x = this.Position.X;
                float y = this.Position.Y + (i - startLine) * ConsoleFont.LineHeight;

                switch (line.Kind)
                {
                    case ConsoleLineKind.Command:
                        this.DrawSegmentedText(batch, font, PromptSymbol, x, y, ConsoleColors.Prompt);
                        this.DrawSegmentedText(batch, font, line.Text, x + this._promptWidth, y, ConsoleColors.CommandText);
                        break;

                    case ConsoleLineKind.Error:
                        this.DrawSegmentedText(batch, font, line.Text, x, y, ConsoleColors.ErrorText);
                        break;

                    default:
                        this.DrawSegmentedText(batch, font, line.Text, x, y, ConsoleColors.OutputText);
                        break;
                }
            }
        }

        private void DrawSegmentedText(SpriteBatch batch, SpriteFontBase font, string text, float x, float y, Color color)
        {
            this._layout.Text = text;

            var yOffset = MathF.Ceiling(this._layout.LineSpacing / 2f);
            float cursorX = x;
            float lineY = y + yOffset;

            for (int lineIdx = 0; lineIdx < this._layout.LineCount; lineIdx++)
            {
                var lineText = this._layout.GetLineText(lineIdx);
                int segCount = this._layout.GetLineSegmentCount(lineIdx);

                for (int s = 0; s < segCount; s++)
                {
                    var segment = this._layout.GetLineSegment(lineIdx, s);
                    if (segment.IsInlineContent)
                    {
                        var inlineYOffset = (this._layout.ActualLineHeight - segment.Size.Y) / 2f;
                        batch.DrawTexture(
                            segment.Texture!,
                            new Vector2(cursorX, lineY + inlineYOffset - this._layout.LineSpacing / 2f),
                            segment.Size
                        );
                        cursorX += segment.Size.X;
                    }
                    else
                    {
                        var segText = lineText.Substring(segment.Start, segment.Length);
                        batch.DrawText(font, segText, new Vector2(cursorX, lineY), color);
                        cursorX += font.MeasureString(segText).X;
                    }
                }

                lineY += this._layout.ActualLineHeight;
                cursorX = x;
            }
        }
    }
}
