namespace Imago.Input;

/// <summary>
/// Defines something that reads the state of the input one time per frame.
/// </summary>
/// <remarks>
/// The state is read after the input events of the frame and before the game updates.
/// It is not read while input does not reach the reader, like under a layer that blocks input.
/// </remarks>
public interface IInputStateReader
{
    /// <summary>
    /// Reads the input state of the current frame.
    /// </summary>
    /// <param name="input">The input manager to read the state from.</param>
    public void ReadInputState(InputManager input);
}
