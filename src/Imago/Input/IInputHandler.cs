namespace Imago.Input;

/// <summary>
/// Defines something that receives input.
/// </summary>
/// <remarks>
/// A handler takes an event by marking it as handled. Then nothing else receives the event.
/// A handler must only take the release of a press that it took.
/// </remarks>
public interface IInputHandler
{
    /// <summary>
    /// Handles an input event.
    /// </summary>
    /// <param name="e">The input event.</param>
    public void HandleInput(InputEventArgs e);
}
