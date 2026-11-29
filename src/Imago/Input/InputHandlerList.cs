using System.Collections.Generic;

namespace Imago.Input;

/// <summary>
/// A list of input handlers. The handler that was added last receives the input first.
/// </summary>
public sealed class InputHandlerList : IInputHandler
{
    private readonly List<IInputHandler> _handlers = new();

    private readonly List<IInputHandler> _receivers = new();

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
}
