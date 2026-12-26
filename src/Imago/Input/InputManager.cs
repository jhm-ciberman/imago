using System;
using System.Collections.Generic;
using System.Numerics;
using Imago.Support.Numerics;
using NeoVeldrid;
using NeoVeldrid.Sdl2;

namespace Imago.Input;

/// <summary>
/// Captures and manages mouse and keyboard input from a window.
/// </summary>
public class InputManager : IDisposable
{
    /// <summary>
    /// Gets the singleton instance of the input manager.
    /// </summary>
    public static InputManager Instance { get; private set; } = null!;

    /// <summary>
    /// Gets or sets a value indicating whether the engine ignores the physical mouse and keyboard and uses a
    /// software cursor instead. Enable it for headless or automated runs so a person can move the real mouse
    /// and type freely while the run proceeds, with none of it taking effect and the real cursor left untouched.
    /// </summary>
    /// <remarks>
    /// When enabled, the physical keyboard and mouse buttons are ignored, real mouse movement no longer moves
    /// the cursor (<see cref="CursorPosition"/> is driven solely by <see cref="SetCursorPosition"/>), and
    /// neither warping nor relative mode touches the OS cursor.
    /// </remarks>
    public static bool UseVirtualInput { get; set; } = false;

    /// <summary>
    /// Occurs when a key or a mouse button is pressed or released, or the mouse wheel is scrolled.
    /// It occurs before the event of that input.
    /// </summary>
    public event EventHandler<InputEventArgs>? InputReceived;

    /// <summary>
    /// Occurs when a keyboard key is pressed.
    /// </summary>
    public event EventHandler<KeyboardEventArgs>? KeyPressed;

    /// <summary>
    /// Occurs when a keyboard key is released.
    /// </summary>
    public event EventHandler<KeyboardEventArgs>? KeyReleased;

    /// <summary>
    /// Occurs when a mouse button is pressed.
    /// </summary>
    public event EventHandler<MouseButtonEventArgs>? MouseButtonPressed;

    /// <summary>
    /// Occurs when a mouse button is released.
    /// </summary>
    public event EventHandler<MouseButtonEventArgs>? MouseButtonReleased;

    /// <summary>
    /// Occurs when one or more characters are typed.
    /// </summary>
    public event EventHandler<TextEventArgs>? TextEntered;

    /// <summary>
    /// Occurs when the mouse wheel is scrolled.
    /// </summary>
    public event EventHandler<MouseWheelEventArgs>? MouseWheelScrolled;

    /// <summary>
    /// Gets the mouse wheel scroll delta for the current frame.
    /// </summary>
    public float MouseScrollDelta { get; private set; }

    /// <summary>
    /// Gets the complete input snapshot for the current frame. When <see cref="UseVirtualInput"/> is enabled, it has
    /// only the virtual input.
    /// </summary>
    public InputSnapshot InputSnapshot { get; private set; }

    private readonly Sdl2Window _window;

    private readonly HashSet<Key> _keysDown = new();

    private readonly HashSet<Key> _keysPressedThisFrame = new();

    private readonly HashSet<Key> _keysReleasedThisFrame = new();

    private readonly HashSet<MouseButton> _mouseButtonsDown = new();

    private readonly HashSet<MouseButton> _mouseButtonsPressedThisFrame = new();

    private readonly HashSet<MouseButton> _mouseButtonsReleasedThisFrame = new();

    private IReadOnlyList<char> _charactersTypedThisFrame = Array.Empty<char>();

    private readonly List<(Key Key, bool IsDown)> _queuedKeys = new();

    private readonly List<(MouseButton Button, bool IsDown)> _queuedMouseButtons = new();

    private readonly List<char> _queuedCharacters = new();

    private float _queuedWheelDelta;

    private Vector2 _queuedMouseMovement;

    private Vector2 _virtualMouseDelta;

    private readonly VirtualInputSnapshot _virtualSnapshot = new();

    private Vector2 _cursorPosition;

    private bool _relativeMouseMode;

    private bool _isCursorInsideWindow = true;

    /// <summary>
    /// Initializes a new instance of the <see cref="InputManager"/> class.
    /// </summary>
    /// <param name="window">The window to capture input from.</param>
    /// <exception cref="Exception">Thrown if an InputManager instance has already been created.</exception>
    public InputManager(Sdl2Window window)
    {
        if (Instance != null)
            throw new Exception("Input already initialized");

        Instance = this;
        this._window = window;
        this.InputSnapshot = window.PumpEvents();

        // Virtual input has no physical cursor, so start it off-screen: nothing is hovered and the software
        // cursor is not drawn until a caller positions it with SetCursorPosition.
        this._cursorPosition = UseVirtualInput ? new Vector2(-1, -1) : this.InputSnapshot.MousePosition;

        this._window.MouseMove += this.Window_MouseMove;
        this._window.MouseEntered += this.Window_MouseEntered;
        this._window.MouseLeft += this.Window_MouseLeft;
    }

    /// <summary>
    /// Disposes the input manager and releases all resources.
    /// </summary>
    public void Dispose()
    {
        this._window.MouseMove -= this.Window_MouseMove;
        this._window.MouseEntered -= this.Window_MouseEntered;
        this._window.MouseLeft -= this.Window_MouseLeft;
        Instance = null!;
    }

    private void Window_MouseEntered()
    {
        this._isCursorInsideWindow = true;
    }

    private void Window_MouseLeft()
    {
        this._isCursorInsideWindow = false;
    }

    private void Window_MouseMove(MouseMoveEventArgs args)
    {
        if (this._relativeMouseMode || UseVirtualInput)
        {
            return;
        }

        // Why using this event instead of InputSnapshot.MousePosition?
        // Well, there is a bug in which InputSnapshot.MousePosition is updated 2 frames after the mouse is moved with this._window.SetMousePosition().
        // I don't know if it's a bug in Veldrid or if I'm doing something wrong, but this event is a workaround and it works. ¯\_(ツ)_/¯
        this._cursorPosition = args.MousePosition;
    }

    /// <summary>
    /// Updates the input state for the current frame, processing all new events.
    /// </summary>
    public void UpdateState()
    {
        this.InputSnapshot = this._window.PumpEvents();

        this._keysPressedThisFrame.Clear();
        this._keysReleasedThisFrame.Clear();
        this._mouseButtonsPressedThisFrame.Clear();
        this._mouseButtonsReleasedThisFrame.Clear();

        if (UseVirtualInput)
        {
            // The run is driven programmatically, so ignore the physical keyboard and mouse buttons. PumpEvents
            // above still runs, so the window stays responsive while a person moves the real mouse or types.
            this.MouseScrollDelta = 0f;
            this._charactersTypedThisFrame = Array.Empty<char>();
            this.UpdateVirtualMouse();
            this.UpdateVirtualSnapshot();
        }
        else
        {
            this.ApplySnapshot();
        }

        this.ApplyQueuedInput();
    }

    private void UpdateVirtualMouse()
    {
        this._virtualMouseDelta = this._queuedMouseMovement;
        this._queuedMouseMovement = Vector2.Zero;

        if (!this._relativeMouseMode)
        {
            this._cursorPosition += this._virtualMouseDelta;
        }
    }

    private void UpdateVirtualSnapshot()
    {
        this._virtualSnapshot.StartFrame(this._cursorPosition, this._queuedWheelDelta);

        foreach (var (key, isDown) in this._queuedKeys)
        {
            this._virtualSnapshot.AddKey(new KeyEvent(key, isDown, this.Modifiers));
        }

        foreach (var (button, isDown) in this._queuedMouseButtons)
        {
            this._virtualSnapshot.AddMouseButton(new MouseEvent(button, isDown));
        }

        this._virtualSnapshot.AddText(this._queuedCharacters);
        this.InputSnapshot = this._virtualSnapshot;
    }

    private void ApplySnapshot()
    {
        this.MouseScrollDelta = this.InputSnapshot.WheelDelta;

        for (int i = 0; i < this.InputSnapshot.KeyEvents.Count; i++)
        {
            KeyEvent ke = this.InputSnapshot.KeyEvents[i];
            if (ke.Down)
            {
                bool isRepeat = !this.SetKeyDown(ke.Key);
                this.OnKeyPressed(ke.Key, isRepeat);
            }
            else
            {
                this.SetKeyUp(ke.Key);
                this.OnKeyReleased(ke.Key);
            }
        }

        for (int i = 0; i < this.InputSnapshot.MouseEvents.Count; i++)
        {
            MouseEvent me = this.InputSnapshot.MouseEvents[i];
            if (me.Down)
            {
                this.SetMouseButtonDown(me.MouseButton);
                this.OnMouseButtonPressed(me.MouseButton);
            }
            else
            {
                this.SetMouseButtonUp(me.MouseButton);
                this.OnMouseButtonReleased(me.MouseButton);
            }
        }

        this._charactersTypedThisFrame = this.InputSnapshot.KeyCharPresses;

        if (this._charactersTypedThisFrame.Count > 0)
        {
            this.OnTextEntered(this._charactersTypedThisFrame);
        }

        if (this.InputSnapshot.WheelDelta != 0f)
        {
            this.OnMouseWheelScrolled(this.InputSnapshot.WheelDelta);
        }
    }

    private void ApplyQueuedInput()
    {
        foreach (var (key, isDown) in this._queuedKeys)
        {
            if (isDown)
            {
                bool isRepeat = !this.SetKeyDown(key);
                this.OnKeyPressed(key, isRepeat);
            }
            else
            {
                this.SetKeyUp(key);
                this.OnKeyReleased(key);
            }
        }

        this._queuedKeys.Clear();

        foreach (var (button, isDown) in this._queuedMouseButtons)
        {
            if (isDown)
            {
                this.SetMouseButtonDown(button);
                this.OnMouseButtonPressed(button);
            }
            else
            {
                this.SetMouseButtonUp(button);
                this.OnMouseButtonReleased(button);
            }
        }

        this._queuedMouseButtons.Clear();

        if (this._queuedCharacters.Count > 0)
        {
            this._charactersTypedThisFrame = [.. this._charactersTypedThisFrame, .. this._queuedCharacters];
            this._queuedCharacters.Clear();
            this.OnTextEntered(this._charactersTypedThisFrame);
        }

        if (this._queuedWheelDelta != 0f)
        {
            this.MouseScrollDelta += this._queuedWheelDelta;
            this.OnMouseWheelScrolled(this._queuedWheelDelta);
            this._queuedWheelDelta = 0f;
        }
    }

    /// <summary>
    /// Gets the size of the display used for capturing input.
    /// </summary>
    public Vector2Int DisplaySize => new(this._window.Width, this._window.Height);

    /// <summary>
    /// Moves the mouse cursor to the specified position relative to the window.
    /// </summary>
    /// <param name="position">The new position of the mouse cursor.</param>
    public void SetCursorPosition(Vector2 position)
    {
        position.X = (int)position.X;
        position.Y = (int)position.Y;
        // In relative mode, moving the physical cursor can be reported as a mouse movement.
        if (!UseVirtualInput && !this._relativeMouseMode)
        {
            this._window.SetMousePosition(position);
        }

        this._cursorPosition = position;
    }

    /// <summary>
    /// Gets the current mouse position in window client space.
    /// </summary>
    public Vector2 CursorPosition => this._cursorPosition;

    /// <summary>
    /// Gets a value indicating whether the cursor is over the window. Always true when
    /// <see cref="UseVirtualInput"/> is enabled.
    /// </summary>
    public bool IsCursorInsideWindow => UseVirtualInput || this._isCursorInsideWindow;

    /// <summary>
    /// Gets the mouse movement delta for the current frame. Only meaningful when relative mouse mode is enabled.
    /// </summary>
    public Vector2 MouseDelta => UseVirtualInput ? this._virtualMouseDelta : this._window.MouseDelta;

    /// <summary>
    /// Gets a value indicating whether relative mouse mode is enabled.
    /// </summary>
    public bool IsRelativeMouseMode => this._relativeMouseMode;

    /// <summary>
    /// Enables or disables relative mouse mode. When enabled, the cursor is hidden and confined to the window,
    /// and only movement deltas are reported. The mode is automatically released when the window loses focus.
    /// </summary>
    /// <param name="enabled">Whether to enable relative mouse mode.</param>
    public void SetRelativeMouseMode(bool enabled)
    {
        this._relativeMouseMode = enabled;
        if (!UseVirtualInput)
        {
            this._window.CursorRelativeMode = enabled;
        }
    }

    /// <summary>
    /// Gets the modifier keys that are currently held down.
    /// </summary>
    public ModifierKeys Modifiers
    {
        get
        {
            var modifiers = ModifierKeys.None;

            if (this.IsKeyDown(Key.AltLeft) || this.IsKeyDown(Key.AltRight))
            {
                modifiers |= ModifierKeys.Alt;
            }

            if (this.IsKeyDown(Key.ControlLeft) || this.IsKeyDown(Key.ControlRight))
            {
                modifiers |= ModifierKeys.Control;
            }

            if (this.IsKeyDown(Key.ShiftLeft) || this.IsKeyDown(Key.ShiftRight))
            {
                modifiers |= ModifierKeys.Shift;
            }

            if (this.IsKeyDown(Key.WinLeft) || this.IsKeyDown(Key.WinRight))
            {
                modifiers |= ModifierKeys.Gui;
            }

            return modifiers;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the specified key is currently held down.
    /// </summary>
    /// <param name="key">The key to check.</param>
    /// <returns>True if the key is down; otherwise, false.</returns>
    public bool IsKeyDown(Key key)
    {
        return this._keysDown.Contains(key);
    }

    /// <summary>
    /// Gets a value indicating whether the specified key was pressed during the current frame.
    /// </summary>
    /// <param name="key">The key to check.</param>
    /// <returns>True if the key was pressed this frame; otherwise, false.</returns>
    public bool WasKeyPressedThisFrame(Key key)
    {
        return this._keysPressedThisFrame.Contains(key);
    }

    /// <summary>
    /// Gets a value indicating whether the specified key was released during the current frame.
    /// </summary>
    /// <param name="key">The key to check.</param>
    /// <returns>True if the key was released this frame; otherwise, false.</returns>
    public bool WasKeyReleasedThisFrame(Key key)
    {
        return this._keysReleasedThisFrame.Contains(key);
    }

    /// <summary>
    /// Gets a value indicating whether the specified mouse button is currently held down.
    /// </summary>
    /// <param name="button">The mouse button to check.</param>
    /// <returns>True if the mouse button is down; otherwise, false.</returns>
    public bool IsMouseButtonDown(MouseButton button)
    {
        return this._mouseButtonsDown.Contains(button);
    }

    /// <summary>
    /// Gets a value indicating whether the specified mouse button was pressed during the current frame.
    /// </summary>
    /// <param name="button">The mouse button to check.</param>
    /// <returns>True if the mouse button was pressed this frame; otherwise, false.</returns>
    public bool WasMouseButtonPressedThisFrame(MouseButton button)
    {
        return this._mouseButtonsPressedThisFrame.Contains(button);
    }

    /// <summary>
    /// Gets a value indicating whether the specified mouse button was released during the current frame.
    /// </summary>
    /// <param name="button">The mouse button to check.</param>
    /// <returns>True if the mouse button was released this frame; otherwise, false.</returns>
    public bool WasMouseButtonReleasedThisFrame(MouseButton button)
    {
        return this._mouseButtonsReleasedThisFrame.Contains(button);
    }

    /// <summary>
    /// Gets a value indicating whether the specified action is currently held down.
    /// </summary>
    /// <param name="action">The action to check.</param>
    /// <returns>True if one of the triggers of the action is down; otherwise, false.</returns>
    public bool IsActionDown(InputAction action)
    {
        return action.IsDown(this);
    }

    /// <summary>
    /// Gets a value indicating whether the specified trigger is currently held down.
    /// </summary>
    /// <param name="trigger">The trigger to check.</param>
    /// <returns>True if the trigger is down; otherwise, false.</returns>
    public bool IsTriggerDown(InputTrigger trigger)
    {
        return trigger.IsDown(this);
    }

    /// <summary>
    /// Gets the current value of the specified axis.
    /// </summary>
    /// <param name="axis">The axis to read.</param>
    /// <returns>Keys give a vector of length 1, or zero if no direction is held. Mouse movement is added to it. Up is negative Y and right is positive X.</returns>
    public Vector2 ReadAxis(InputAxis2D axis)
    {
        return axis.Read(this);
    }

    /// <summary>
    /// Queues a key press. It is applied at the start of the next frame, like a press on the real keyboard.
    /// </summary>
    /// <param name="key">The key to press.</param>
    public void QueueKeyDown(Key key)
    {
        this._queuedKeys.Add((key, true));
    }

    /// <summary>
    /// Queues a key release. It is applied at the start of the next frame, like a release on the real keyboard.
    /// </summary>
    /// <param name="key">The key to release.</param>
    public void QueueKeyUp(Key key)
    {
        this._queuedKeys.Add((key, false));
    }

    /// <summary>
    /// Queues a mouse button press. It is applied at the start of the next frame, like a press on the real mouse.
    /// </summary>
    /// <param name="button">The mouse button to press.</param>
    public void QueueMouseButtonDown(MouseButton button)
    {
        this._queuedMouseButtons.Add((button, true));
    }

    /// <summary>
    /// Queues a mouse button release. It is applied at the start of the next frame, like a release on the real mouse.
    /// </summary>
    /// <param name="button">The mouse button to release.</param>
    public void QueueMouseButtonUp(MouseButton button)
    {
        this._queuedMouseButtons.Add((button, false));
    }

    /// <summary>
    /// Queues typed text. It is applied at the start of the next frame, like typing on the real keyboard.
    /// </summary>
    /// <param name="text">The text to type.</param>
    public void QueueText(string text)
    {
        this._queuedCharacters.AddRange(text);
    }

    /// <summary>
    /// Queues a mouse wheel scroll. It is applied at the start of the next frame, like a scroll on the real mouse.
    /// </summary>
    /// <param name="delta">The amount and direction to scroll.</param>
    public void QueueMouseWheel(float delta)
    {
        this._queuedWheelDelta += delta;
    }

    /// <summary>
    /// Queues a mouse movement. It is applied at the start of the next frame, like a movement of the real mouse.
    /// </summary>
    /// <remarks>
    /// It only has an effect when <see cref="UseVirtualInput"/> is enabled. In relative mouse mode the cursor stays in
    /// place.
    /// </remarks>
    /// <param name="delta">The distance to move, in window pixels.</param>
    public void QueueMouseMovement(Vector2 delta)
    {
        this._queuedMouseMovement += delta;
    }

    private bool SetKeyDown(Key key)
    {
        if (!this._keysDown.Add(key)) return false;

        this._keysPressedThisFrame.Add(key);
        this._keysReleasedThisFrame.Remove(key);
        return true;
    }

    private void SetKeyUp(Key key)
    {
        this._keysDown.Remove(key);
        this._keysPressedThisFrame.Remove(key);
        this._keysReleasedThisFrame.Add(key);
    }

    private void SetMouseButtonDown(MouseButton button)
    {
        if (this._mouseButtonsDown.Add(button))
        {
            this._mouseButtonsPressedThisFrame.Add(button);
            this._mouseButtonsReleasedThisFrame.Remove(button);
        }
    }

    private void SetMouseButtonUp(MouseButton button)
    {
        this._mouseButtonsDown.Remove(button);
        this._mouseButtonsPressedThisFrame.Remove(button);
        this._mouseButtonsReleasedThisFrame.Add(button);
    }

    /// <summary>
    /// Gets a read-only list of characters typed during the current frame.
    /// </summary>
    public IReadOnlyList<char> TypedCharacters => this._charactersTypedThisFrame;

    private readonly KeyboardEventArgs _keyboardEventArgs = new KeyboardEventArgs();
    private readonly MouseButtonEventArgs _mouseButtonEventArgs = new MouseButtonEventArgs();
    private readonly MouseWheelEventArgs _mouseWheelEventArgs = new MouseWheelEventArgs();
    private readonly TextEventArgs _textEventArgs = new TextEventArgs();

    /// <summary>
    /// Raises the <see cref="KeyPressed"/> event.
    /// </summary>
    /// <param name="key">The key that was pressed.</param>
    /// <param name="isRepeat">Whether the key was already down.</param>
    protected void OnKeyPressed(Key key, bool isRepeat)
    {
        this._keyboardEventArgs.Key = key;
        this._keyboardEventArgs.IsDown = true;
        this._keyboardEventArgs.IsRepeat = isRepeat;
        this._keyboardEventArgs.Modifiers = this.Modifiers;
        this._keyboardEventArgs.Handled = false;
        this.InputReceived?.Invoke(this, this._keyboardEventArgs);
        this.KeyPressed?.Invoke(this, this._keyboardEventArgs);
    }

    /// <summary>
    /// Raises the <see cref="KeyReleased"/> event.
    /// </summary>
    /// <param name="key">The key that was released.</param>
    protected void OnKeyReleased(Key key)
    {
        this._keyboardEventArgs.Key = key;
        this._keyboardEventArgs.IsDown = false;
        this._keyboardEventArgs.IsRepeat = false;
        this._keyboardEventArgs.Modifiers = this.Modifiers;
        this._keyboardEventArgs.Handled = false;
        this.InputReceived?.Invoke(this, this._keyboardEventArgs);
        this.KeyReleased?.Invoke(this, this._keyboardEventArgs);
    }

    /// <summary>
    /// Raises the <see cref="MouseButtonPressed"/> event.
    /// </summary>
    /// <param name="button">The mouse button that was pressed.</param>
    protected void OnMouseButtonPressed(MouseButton button)
    {
        this._mouseButtonEventArgs.Button = button;
        this._mouseButtonEventArgs.IsDown = true;
        this._mouseButtonEventArgs.Modifiers = this.Modifiers;
        this._mouseButtonEventArgs.Handled = false;
        this.InputReceived?.Invoke(this, this._mouseButtonEventArgs);
        this.MouseButtonPressed?.Invoke(this, this._mouseButtonEventArgs);
    }

    /// <summary>
    /// Raises the <see cref="MouseButtonReleased"/> event.
    /// </summary>
    /// <param name="button">The mouse button that was released.</param>
    protected virtual void OnMouseButtonReleased(MouseButton button)
    {
        this._mouseButtonEventArgs.Button = button;
        this._mouseButtonEventArgs.IsDown = false;
        this._mouseButtonEventArgs.Modifiers = this.Modifiers;
        this._mouseButtonEventArgs.Handled = false;
        this.InputReceived?.Invoke(this, this._mouseButtonEventArgs);
        this.MouseButtonReleased?.Invoke(this, this._mouseButtonEventArgs);
    }

    /// <summary>
    /// Raises the <see cref="TextEntered"/> event.
    /// </summary>
    /// <param name="characters">The characters that were typed.</param>
    protected void OnTextEntered(IReadOnlyList<char> characters)
    {
        this._textEventArgs.TypedCharacters = characters;
        this.TextEntered?.Invoke(this, this._textEventArgs);
    }

    /// <summary>
    /// Raises the <see cref="MouseWheelScrolled"/> event.
    /// </summary>
    /// <param name="delta">The amount the mouse wheel was scrolled.</param>
    protected void OnMouseWheelScrolled(float delta)
    {
        this._mouseWheelEventArgs.WheelDelta = delta;
        this._mouseWheelEventArgs.Modifiers = this.Modifiers;
        this._mouseWheelEventArgs.Handled = false;
        this.InputReceived?.Invoke(this, this._mouseWheelEventArgs);
        this.MouseWheelScrolled?.Invoke(this, this._mouseWheelEventArgs);
    }
}
