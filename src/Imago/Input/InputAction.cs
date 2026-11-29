using System.Collections.Generic;
using NeoVeldrid;

namespace Imago.Input;

/// <summary>
/// A name for one or more triggers that do the same thing.
/// </summary>
public sealed class InputAction
{
    private readonly List<InputTrigger> _triggers = new();

    /// <summary>
    /// Gets the name of the action.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the triggers of the action.
    /// </summary>
    public IReadOnlyList<InputTrigger> Triggers => this._triggers;

    /// <summary>
    /// Initializes a new instance of the <see cref="InputAction"/> class.
    /// </summary>
    /// <param name="name">The name of the action.</param>
    public InputAction(string name)
    {
        this.Name = name;
    }

    /// <summary>
    /// Adds a trigger to the action.
    /// </summary>
    /// <param name="trigger">The trigger to add.</param>
    /// <returns>This instance for method chaining.</returns>
    public InputAction Add(InputTrigger trigger)
    {
        this._triggers.Add(trigger);
        return this;
    }

    /// <summary>
    /// Adds a keyboard key to the action.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifier keys that must be down with the key.</param>
    /// <returns>This instance for method chaining.</returns>
    public InputAction Key(Key key, ModifierKeys modifiers = ModifierKeys.None)
    {
        return this.Add(InputTrigger.Key(key, modifiers));
    }

    /// <summary>
    /// Adds a mouse button to the action.
    /// </summary>
    /// <param name="button">The mouse button.</param>
    /// <param name="modifiers">The modifier keys that must be down with the button.</param>
    /// <returns>This instance for method chaining.</returns>
    public InputAction Mouse(MouseButton button, ModifierKeys modifiers = ModifierKeys.None)
    {
        return this.Add(InputTrigger.Mouse(button, modifiers));
    }

    /// <summary>
    /// Adds one step of the mouse wheel up to the action.
    /// </summary>
    /// <returns>This instance for method chaining.</returns>
    public InputAction WheelUp()
    {
        return this.Add(InputTrigger.WheelUp);
    }

    /// <summary>
    /// Adds one step of the mouse wheel down to the action.
    /// </summary>
    /// <returns>This instance for method chaining.</returns>
    public InputAction WheelDown()
    {
        return this.Add(InputTrigger.WheelDown);
    }

    internal bool IsPressedBy(InputEventArgs e)
    {
        foreach (var trigger in this._triggers)
        {
            if (trigger.IsPressedBy(e)) return true;
        }

        return false;
    }

    internal bool IsReleasedBy(InputEventArgs e)
    {
        foreach (var trigger in this._triggers)
        {
            if (trigger.IsReleasedBy(e)) return true;
        }

        return false;
    }

    internal bool IsDown(InputManager input)
    {
        foreach (var trigger in this._triggers)
        {
            if (trigger.IsDown(input)) return true;
        }

        return false;
    }
}
