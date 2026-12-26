using Imago.Support.Numerics;
using OneImage;

namespace Imago.TexturePacking;

/// <summary>
/// Defines a contract for drawing operations that can be performed on texture atlases.
/// </summary>
public interface IDrawOperation
{
    /// <summary>
    /// Gets the size of the texture to be drawn.
    /// </summary>
    public Vector2Int Size { get; }

    /// <summary>
    /// Draws the texture to the specified canvas.
    /// </summary>
    /// <param name="destination">The canvas to draw to. It has 8-bit RGBA pixels.</param>
    /// <param name="position">The position to draw the texture at.</param>
    public void Draw(Canvas destination, Vector2Int position);
}
