using Imago.Support.Numerics;
using OneImage;

namespace Imago.TexturePacking;

/// <summary>
/// Represents a drawing operation that can render an image onto a texture atlas.
/// </summary>
public class TextureDrawOperation : IDrawOperation
{
    /// <inheritdoc />
    public Vector2Int Size { get; }

    private readonly Image _image;

    /// <summary>
    /// Creates a new <see cref="TextureDrawOperation"/> from the given <see cref="Image"/>.
    /// </summary>
    /// <param name="image">The image to draw.</param>
    public TextureDrawOperation(Image image)
    {
        this._image = image;
        this.Size = new Vector2Int(image.Width, image.Height);
    }

    /// <summary>
    /// Creates a new <see cref="TextureDrawOperation"/> from an image loaded from disk.
    /// </summary>
    /// <param name="path">The path to the image to load.</param>
    public TextureDrawOperation(string path) : this(Image.Load(path))
    {
    }

    /// <inheritdoc />
    void IDrawOperation.Draw(Canvas destination, Vector2Int position)
    {
        // A copy, not a blend: the atlas keeps the alpha of the image.
        destination.CopyFrom<Rgba32>(
            this._image.ToArray<Rgba32>(),
            new ImageRect(position.X, position.Y, this._image.Width, this._image.Height)
        );
    }
}
