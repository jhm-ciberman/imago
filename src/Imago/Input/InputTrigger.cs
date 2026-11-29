using NeoVeldrid;

namespace Imago.Input;

/// <summary>
/// Something the player does that starts an action, like pressing a key.
/// </summary>
/// <remarks>
/// A trigger with modifier keys needs all of them to be down. Other modifier keys can be down too.
/// </remarks>
public readonly struct InputTrigger
{
    private enum TriggerKind
    {
        Key,
        MouseButton,
        WheelUp,
        WheelDown,
    }

    private readonly TriggerKind _kind;

    private readonly Key _key;

    private readonly MouseButton _button;

    private readonly ModifierKeys _modifiers;

    private InputTrigger(TriggerKind kind, Key key, MouseButton button, ModifierKeys modifiers)
    {
        this._kind = kind;
        this._key = key;
        this._button = button;
        this._modifiers = modifiers;
    }

    /// <summary>
    /// Gets the trigger for one step of the mouse wheel up.
    /// </summary>
    public static InputTrigger WheelUp { get; } = new InputTrigger(TriggerKind.WheelUp, default, default, ModifierKeys.None);

    /// <summary>
    /// Gets the trigger for one step of the mouse wheel down.
    /// </summary>
    public static InputTrigger WheelDown { get; } = new InputTrigger(TriggerKind.WheelDown, default, default, ModifierKeys.None);

    /// <summary>
    /// Creates the trigger for a keyboard key.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys that must be down with the key.</param>
    /// <returns>The trigger.</returns>
    public static InputTrigger Key(Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        return new InputTrigger(TriggerKind.Key, key, default, modifiers);
    }

    /// <summary>
    /// Creates the trigger for a mouse button.
    /// </summary>
    /// <param name="button">The mouse button.</param>
    /// <param name="modifiers">The modifier keys that must be down with the button.</param>
    /// <returns>The trigger.</returns>
    public static InputTrigger Mouse(MouseButton button, ModifierKeys modifiers = ModifierKeys.None)
    {
        return new InputTrigger(TriggerKind.MouseButton, default, button, modifiers);
    }

    internal bool IsPressedBy(InputEventArgs e)
    {
        return this._kind switch
        {
            TriggerKind.Key => e is KeyboardEventArgs key && key.IsDown && !key.IsRepeat && key.Key == this._key && key.Modifiers.HasFlag(this._modifiers),
            TriggerKind.MouseButton => e is MouseButtonEventArgs mouse && mouse.IsDown && mouse.Button == this._button && mouse.Modifiers.HasFlag(this._modifiers),
            TriggerKind.WheelUp => e is MouseWheelEventArgs wheel && wheel.WheelDelta > 0f && wheel.Modifiers.HasFlag(this._modifiers),
            TriggerKind.WheelDown => e is MouseWheelEventArgs wheel && wheel.WheelDelta < 0f && wheel.Modifiers.HasFlag(this._modifiers),
            _ => false,
        };
    }

    internal bool IsReleasedBy(InputEventArgs e)
    {
        return this._kind switch
        {
            TriggerKind.Key => e is KeyboardEventArgs key && !key.IsDown && key.Key == this._key,
            TriggerKind.MouseButton => e is MouseButtonEventArgs mouse && !mouse.IsDown && mouse.Button == this._button,
            _ => false,
        };
    }

    internal bool IsDown(InputManager input)
    {
        bool isDown = this._kind switch
        {
            TriggerKind.Key => input.IsKeyDown(this._key),
            TriggerKind.MouseButton => input.IsMouseButtonDown(this._button),
            _ => false,
        };

        return isDown && input.Modifiers.HasFlag(this._modifiers);
    }
}
