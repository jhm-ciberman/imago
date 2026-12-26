using System.Collections.Generic;
using System.Numerics;
using NeoVeldrid;

namespace Imago.Input;

/// <summary>
/// The input of one frame that did not come from the physical mouse and keyboard.
/// </summary>
internal sealed class VirtualInputSnapshot : InputSnapshot
{
    private readonly List<KeyEvent> _keyEvents = [];
    private readonly List<MouseEvent> _mouseEvents = [];
    private readonly List<char> _keyCharPresses = [];
    private readonly HashSet<MouseButton> _mouseButtonsDown = [];

    /// <inheritdoc />
    public IReadOnlyList<KeyEvent> KeyEvents => this._keyEvents;

    /// <inheritdoc />
    public IReadOnlyList<MouseEvent> MouseEvents => this._mouseEvents;

    /// <inheritdoc />
    public IReadOnlyList<char> KeyCharPresses => this._keyCharPresses;

    /// <inheritdoc />
    public Vector2 MousePosition { get; private set; }

    /// <inheritdoc />
    public float WheelDelta { get; private set; }

    /// <inheritdoc />
    public bool IsMouseDown(MouseButton button)
    {
        return this._mouseButtonsDown.Contains(button);
    }

    /// <summary>
    /// Starts a new frame without key, button or text events. Buttons that are held stay down.
    /// </summary>
    /// <param name="mousePosition">The position of the mouse in this frame.</param>
    /// <param name="wheelDelta">The scroll of the mouse wheel in this frame.</param>
    public void StartFrame(Vector2 mousePosition, float wheelDelta)
    {
        this._keyEvents.Clear();
        this._mouseEvents.Clear();
        this._keyCharPresses.Clear();
        this.MousePosition = mousePosition;
        this.WheelDelta = wheelDelta;
    }

    /// <summary>
    /// Adds a key press or release to this frame.
    /// </summary>
    /// <param name="keyEvent">The key event.</param>
    public void AddKey(KeyEvent keyEvent)
    {
        this._keyEvents.Add(keyEvent);
    }

    /// <summary>
    /// Adds a mouse button press or release to this frame.
    /// </summary>
    /// <param name="mouseEvent">The mouse button event.</param>
    public void AddMouseButton(MouseEvent mouseEvent)
    {
        this._mouseEvents.Add(mouseEvent);

        if (mouseEvent.Down)
        {
            this._mouseButtonsDown.Add(mouseEvent.MouseButton);
        }
        else
        {
            this._mouseButtonsDown.Remove(mouseEvent.MouseButton);
        }
    }

    /// <summary>
    /// Adds typed text to this frame.
    /// </summary>
    /// <param name="characters">The typed characters.</param>
    public void AddText(IEnumerable<char> characters)
    {
        this._keyCharPresses.AddRange(characters);
    }
}
