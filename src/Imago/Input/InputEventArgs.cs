using System;
using System.Collections.Generic;
using System.ComponentModel;
using NeoVeldrid;

namespace Imago.Input;

/// <summary>
/// Provides data for input events.
/// </summary>
public abstract class InputEventArgs : HandledEventArgs
{
}

/// <summary>
/// Provides data for the events of a key or button, which is pressed and later released.
/// </summary>
public abstract class ButtonEventArgs : InputEventArgs
{
    /// <summary>
    /// Gets a value indicating whether the key or button is now in the down state.
    /// </summary>
    public bool IsDown { get; internal set; } = false;
}

/// <summary>
/// Provides data for keyboard-related events.
/// </summary>
public class KeyboardEventArgs : ButtonEventArgs
{
    /// <summary>
    /// Gets the key that was pressed or released.
    /// </summary>
    public Key Key { get; internal set; } = default;

    /// <summary>
    /// Gets a value indicating whether the key was already down. The system repeats the press of a key that is held.
    /// </summary>
    public bool IsRepeat { get; internal set; } = false;

    /// <summary>
    /// Gets the modifier keys that were down when the key was pressed or released.
    /// </summary>
    public ModifierKeys Modifiers { get; internal set; } = ModifierKeys.None;

    /// <inheritdoc/>
    public override string ToString()
    {
        return $"Key: {this.Key}, Handled: {this.Handled}";
    }
}

/// <summary>
/// Provides data for mouse button-related events.
/// </summary>
public class MouseButtonEventArgs : ButtonEventArgs
{
    /// <summary>
    /// Gets the mouse button that was pressed or released.
    /// </summary>
    public MouseButton Button { get; internal set; } = default;

    /// <summary>
    /// Gets the modifier keys that were down when the mouse button was pressed or released.
    /// </summary>
    public ModifierKeys Modifiers { get; internal set; } = ModifierKeys.None;

    /// <inheritdoc/>
    public override string ToString()
    {
        return $"Button: {this.Button}, IsDown: {this.IsDown}, Handled: {this.Handled}";
    }
}

/// <summary>
/// Provides data for mouse wheel-related events.
/// </summary>
public class MouseWheelEventArgs : InputEventArgs
{
    /// <summary>
    /// Gets the delta of the mouse wheel scroll. This indicates the amount and direction the wheel was scrolled.
    /// </summary>
    public float WheelDelta { get; internal set; } = 0f;

    /// <summary>
    /// Gets the modifier keys that were down when the mouse wheel was scrolled.
    /// </summary>
    public ModifierKeys Modifiers { get; internal set; } = ModifierKeys.None;
}

/// <summary>
/// Provides data for text input events.
/// </summary>
public class TextEventArgs : EventArgs
{
    /// <summary>
    /// Gets the characters that were typed.
    /// </summary>
    public IReadOnlyList<char> TypedCharacters { get; internal set; } = [];
}
