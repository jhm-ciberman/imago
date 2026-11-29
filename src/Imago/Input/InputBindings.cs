using System;
using System.Collections.Generic;
using System.Numerics;
using System.Windows.Input;

namespace Imago.Input;

/// <summary>
/// Defines something that has input bindings. Its bindings receive input while it is mounted.
/// </summary>
public interface IInputBindingsOwner
{
    /// <summary>
    /// Gets the input bindings.
    /// </summary>
    public InputBindings Input { get; }
}

/// <summary>
/// Manages input bindings that map input actions to commands using a fluent API.
/// </summary>
/// <remarks>
/// The press of an action is handled only if its command can run.
/// </remarks>
public sealed class InputBindings : IInputHandler, IInputStateReader
{
    private enum ActionState { Pressed, Released }

    private readonly record struct BindingKey(InputAction Action, ActionState State);

    private readonly record struct CommandBinding(Func<bool> CanExecute, Action Execute);

    private readonly record struct AxisBinding(InputAxis2D Axis, Action<Vector2> Callback);

    private readonly Dictionary<BindingKey, CommandBinding> _bindings = new();

    private readonly List<InputAction> _actions = new();

    private readonly HashSet<InputAction> _heldActions = new();

    private readonly List<AxisBinding> _axisBindings = new();

    /// <summary>
    /// Gets or sets a value indicating whether this input binding is enabled.
    /// </summary>
    public bool IsEnabled { get; set; } = true;

    /// <summary>
    /// Binds a command to execute when the specified action is pressed.
    /// </summary>
    /// <param name="action">The input action to bind.</param>
    /// <param name="command">The command to execute.</param>
    /// <param name="parameter">Optional parameter to pass to the command.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public InputBindings Pressed(InputAction action, ICommand command, object? parameter = null)
    {
        return this.Add(action, ActionState.Pressed, () => command.CanExecute(parameter), () => command.Execute(parameter));
    }

    /// <summary>
    /// Binds a callback to execute when the specified action is pressed.
    /// </summary>
    /// <param name="action">The input action to bind.</param>
    /// <param name="callback">The callback to execute.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public InputBindings Pressed(InputAction action, Action callback)
    {
        return this.Add(action, ActionState.Pressed, () => true, callback);
    }

    /// <summary>
    /// Binds a command to execute when the specified action is released.
    /// </summary>
    /// <param name="action">The input action to bind.</param>
    /// <param name="command">The command to execute.</param>
    /// <param name="parameter">Optional parameter to pass to the command.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public InputBindings Released(InputAction action, ICommand command, object? parameter = null)
    {
        return this.Add(action, ActionState.Released, () => command.CanExecute(parameter), () => command.Execute(parameter));
    }

    /// <summary>
    /// Binds a callback to execute when the specified action is released.
    /// </summary>
    /// <param name="action">The input action to bind.</param>
    /// <param name="callback">The callback to execute.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public InputBindings Released(InputAction action, Action callback)
    {
        return this.Add(action, ActionState.Released, () => true, callback);
    }

    /// <summary>
    /// Binds a callback to execute when the specified action changes between pressed and released.
    /// </summary>
    /// <remarks>
    /// The callback also runs one time right away with the current state.
    /// </remarks>
    /// <param name="action">The input action to bind.</param>
    /// <param name="callback">The callback to execute with a boolean parameter indicating whether the action is down.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public InputBindings Changed(InputAction action, Action<bool> callback)
    {
        this.Add(action, ActionState.Pressed, () => true, () => callback(true));
        this.Add(action, ActionState.Released, () => true, () => callback(false));

        bool isDown = action.IsDown(InputManager.Instance);
        if (isDown)
        {
            this._heldActions.Add(action);
        }

        callback(isDown);
        return this;
    }

    /// <summary>
    /// Binds a callback to execute every frame with the current value of the specified axis.
    /// </summary>
    /// <remarks>
    /// The callback does not run while input does not reach these bindings.
    /// </remarks>
    /// <param name="axis">The input axis to bind.</param>
    /// <param name="callback">The callback to execute with the value of the axis.</param>
    /// <returns>This instance for fluent chaining.</returns>
    public InputBindings Axis(InputAxis2D axis, Action<Vector2> callback)
    {
        this._axisBindings.Add(new AxisBinding(axis, callback));
        return this;
    }

    /// <summary>
    /// Enables this input binding.
    /// </summary>
    /// <returns>This instance for fluent chaining.</returns>
    public InputBindings Enabled()
    {
        this.IsEnabled = true;
        return this;
    }

    /// <summary>
    /// Disables this input binding.
    /// </summary>
    /// <returns>This instance for fluent chaining.</returns>
    public InputBindings Disabled()
    {
        this.IsEnabled = false;
        return this;
    }

    /// <inheritdoc/>
    public void HandleInput(InputEventArgs e)
    {
        if (!this.IsEnabled) return;

        foreach (var action in this._actions)
        {
            if (this._heldActions.Contains(action) && action.IsReleasedBy(e))
            {
                // An action with many triggers is released when the last one goes up.
                if (action.IsDown(InputManager.Instance)) continue;

                this._heldActions.Remove(action);
                this.TryExecute(action, ActionState.Released);
                e.Handled = true;
                return;
            }

            if (action.IsPressedBy(e) && this.TryExecute(action, ActionState.Pressed))
            {
                if (this._bindings.ContainsKey(new BindingKey(action, ActionState.Released)))
                {
                    this._heldActions.Add(action);
                }

                e.Handled = true;
                return;
            }
        }
    }

    /// <inheritdoc/>
    public void ReadInputState(InputManager input)
    {
        if (!this.IsEnabled) return;

        foreach (var binding in this._axisBindings)
        {
            binding.Callback(input.ReadAxis(binding.Axis));
        }
    }

    private InputBindings Add(InputAction action, ActionState state, Func<bool> canExecute, Action execute)
    {
        this._bindings.Add(new BindingKey(action, state), new CommandBinding(canExecute, execute));

        if (!this._actions.Contains(action))
        {
            this._actions.Add(action);
        }

        return this;
    }

    private bool TryExecute(InputAction action, ActionState state)
    {
        // An action with no binding for the state has nothing to run, and nothing stops it.
        if (!this._bindings.TryGetValue(new BindingKey(action, state), out var binding)) return true;
        if (!binding.CanExecute()) return false;

        binding.Execute();
        return true;
    }
}
