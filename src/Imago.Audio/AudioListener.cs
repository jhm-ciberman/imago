using System.Numerics;

namespace Imago.Audio;

/// <summary>
/// The point where the sounds of the world are heard from. Most games move it with the camera on every frame.
/// </summary>
public sealed class AudioListener
{
    /// <summary>
    /// Gets or sets the position in the world.
    /// </summary>
    public Vector3 Position { get; set; }

    /// <summary>
    /// Gets or sets the direction of the right side, with a length of 1. The default is +X, which is the right side of the
    /// screen in most 2D games. In 3D, use the right side of the camera.
    /// </summary>
    public Vector3 Right { get; set; } = Vector3.UnitX;

    internal AudioListener()
    {
        //
    }
}
