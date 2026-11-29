using System.Collections.Generic;

namespace Imago.Input;

/// <summary>
/// A list of input handlers and input state readers. The one that was added last receives the input first.
/// </summary>
public sealed class InputHandlerList : IInputHandler, IInputStateReader
{
    private readonly List<IInputHandler> _handlers = new();

    private readonly List<IInputHandler> _receivers = new();

    private readonly List<IInputStateReader> _stateReaders = new();

    private readonly List<IInputStateReader> _stateReceivers = new();

    /// <summary>
    /// Adds a handler to the list.
    /// </summary>
    /// <param name="handler">The handler to add.</param>
    public void Add(IInputHandler handler)
    {
        this._handlers.Add(handler);
    }

    /// <summary>
    /// Removes a handler from the list.
    /// </summary>
    /// <param name="handler">The handler to remove.</param>
    public void Remove(IInputHandler handler)
    {
        this._handlers.Remove(handler);
    }

    /// <summary>
    /// Adds a state reader to the list.
    /// </summary>
    /// <param name="reader">The state reader to add.</param>
    public void AddStateReader(IInputStateReader reader)
    {
        this._stateReaders.Add(reader);
    }

    /// <summary>
    /// Removes a state reader from the list.
    /// </summary>
    /// <param name="reader">The state reader to remove.</param>
    public void RemoveStateReader(IInputStateReader reader)
    {
        this._stateReaders.Remove(reader);
    }

    /// <inheritdoc/>
    public void HandleInput(InputEventArgs e)
    {
        // A handler can add or remove handlers while it handles the event.
        this._receivers.Clear();
        this._receivers.AddRange(this._handlers);

        for (int i = this._receivers.Count - 1; i >= 0; i--)
        {
            var handler = this._receivers[i];
            if (!this._handlers.Contains(handler)) continue;

            handler.HandleInput(e);
            if (e.Handled) return;
        }
    }

    /// <inheritdoc/>
    public void ReadInputState(InputManager input)
    {
        // A reader can add or remove readers while it reads the state.
        this._stateReceivers.Clear();
        this._stateReceivers.AddRange(this._stateReaders);

        for (int i = this._stateReceivers.Count - 1; i >= 0; i--)
        {
            var reader = this._stateReceivers[i];
            if (!this._stateReaders.Contains(reader)) continue;

            reader.ReadInputState(input);
        }
    }
}
