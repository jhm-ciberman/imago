using System;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Imago.Support.Collections;
using Imago.Support.Numerics;
using Imago.Textures;
using OneImage;

namespace Imago.TexturePacking;

/// <summary>
/// The TexturePage class is a texture atlas. It is used to pack textures into a single texture.
/// </summary>
public class TexturePage : IDisposable
{
    private readonly uint _tileSize;
    private readonly BinPacker _binPacker;

    /// <summary>
    /// Whether the atlas texture is dirty and needs to be updated.
    /// </summary>
    public bool IsDirty { get; private set; } = false;

    /// <summary>
    /// The canvas that will be used to store the atlas.
    /// </summary>
    public Canvas Canvas { get; }

    /// <summary>
    /// The texture that contains the atlas.
    /// </summary>
    public Texture Texture { get; }

    /// <summary>
    /// Gets the group that this page belongs to.
    /// </summary>
    public TextureGroup Group { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="TexturePage"/> class.
    /// </summary>
    /// <param name="group">The group that the page belongs to.</param>
    public TexturePage(TextureGroup group)
    {
        this.Group = group;
        uint tileSize = NextPowOfTwo(group.TileSize);
        uint atlasSize = (uint)1 << BitOperations.Log2(group.AtlasSize);
        uint mipMapLevels = (uint)BitOperations.Log2(tileSize);

        uint size = atlasSize / tileSize;
        this._binPacker = new BinPacker(size, size);
        this._tileSize = tileSize;

        this.Canvas = new Canvas((int)atlasSize, (int)atlasSize, PixelFormat.Rgba8);
        this.Texture = new Texture((uint)this.Canvas.Width, (uint)this.Canvas.Height, mipMapLevels, group.IsSrgb);
        this.Texture.Name = $"Texture Page ({group.Name})";
    }

    /// <summary>
    /// Apply the changes to the texture.
    /// </summary>
    public void Apply()
    {
        if (this.IsDirty)
        {
            this.Texture.SetDataFromImage(this.Canvas.AsImage());
            this.IsDirty = false;
        }
    }

    /// <summary>
    /// Try to add an element to the atlas. Returns a result object containing the UV coordinates of the element.
    /// The method returns false if the element cannot be added to the atlas.
    /// </summary>
    /// <param name="operation">The element to add.</param>
    /// <param name="result">The result object containing the UV coordinates of the element.</param>
    /// <returns>True if the element was added to the atlas, false otherwise.</returns>
    public bool TryPack(IDrawOperation operation, [MaybeNullWhen(false)] out PackedTexture result)
    {
        if (this._binPacker.IsFull) // Early out if the atlas is full
        {
            result = default;
            return false;
        }

        uint w, h;
        w = (uint)MathF.Ceiling(operation.Size.X / (float)this._tileSize);
        h = (uint)MathF.Ceiling(operation.Size.Y / (float)this._tileSize);

        if (!this._binPacker.TryFit(w, h, out Vector2Int coords))
        {
            result = default;
            return false;
        }

        coords *= this._tileSize;

        operation.Draw(this.Canvas, coords);
        this.IsDirty = true;

        Vector2 imgSize = new Vector2(this.Canvas.Width, this.Canvas.Height);
        Vector2 uvTopLeft = coords / imgSize;
        Vector2 uvBottomRight = (coords + operation.Size) / imgSize;

        var texelEpsilon = Vector2.One / imgSize * this.Group.TexelInsetFactor;
        result = new PackedTexture(this.Texture, uvTopLeft + texelEpsilon, uvBottomRight - texelEpsilon);

        return true;
    }

    private static uint NextPowOfTwo(uint x)
    {
        --x;
        x |= x >> 1;
        x |= x >> 2;
        x |= x >> 4;
        x |= x >> 8;
        x |= x >> 16;
        return x + 1;
    }

    /// <summary>
    /// Releases the specified packed texture from the atlas and makes the space available for other textures.
    /// </summary>
    /// <param name="packedTexture">The packed texture to release.</param>
    /// <remarks>
    /// This method does not validate that the packed texture was actually packed in this atlas. It is the responsibility
    /// of the caller to ensure that the packed texture was actually packed in this atlas.
    /// </remarks>
    public void Release(PackedTexture packedTexture)
    {
        var size = packedTexture.PixelSize;
        var coords = packedTexture.PixelTopLeft / this._tileSize;

        var x = (int)MathF.Floor(coords.X);
        var y = (int)MathF.Floor(coords.Y);
        var w = (int)MathF.Ceiling(size.X / this._tileSize);
        var h = (int)MathF.Ceiling(size.Y / this._tileSize);

        this._binPacker.Release(new Vector2Int(x, y), new Vector2Int(w, h));

        // Clear the released region so freed slots are visible in atlas dumps
        var pixelTopLeft = packedTexture.PixelTopLeft;
        var region = new ImageRect(pixelTopLeft.X, pixelTopLeft.Y, size.X, size.Y);
        using (var pixels = this.Canvas.Lock<Rgba32>(region, LockAccess.Write))
        {
            for (int row = 0; row < pixels.Height; row++)
            {
                pixels.GetRow(row).Fill(new Rgba32(255, 0, 255, 255));
            }
        }

        this.IsDirty = true;
    }


    /// <summary>
    /// Redraws the texture contained in the specified packed texture. This is useful when you want to update the texture
    /// without having to release and repack it.
    /// </summary>
    /// <remarks>
    /// This method does not validate that the packed texture was actually packed in this atlas. It is the responsibility
    /// of the caller to ensure that the packed texture was actually packed in this atlas.
    /// </remarks>
    /// <param name="packedTexture">The packed texture to redraw.</param>
    /// <param name="operation">The operation that will be used to redraw the texture.</param>
    /// <exception cref="InvalidOperationException">Thrown when the packed texture has not enough size to contain the operation.</exception>
    public void Redraw(PackedTexture packedTexture, IDrawOperation operation)
    {
        var availableSize = packedTexture.PixelSize;
        availableSize.X = (int)MathF.Ceiling(availableSize.X / this._tileSize);
        availableSize.Y = (int)MathF.Ceiling(availableSize.Y / this._tileSize);

        Vector2Int requiredMinSize = operation.Size / this._tileSize;
        if (requiredMinSize.X > availableSize.X || requiredMinSize.Y > availableSize.Y)
        {
            throw new InvalidOperationException("The packed texture has not enough size to contain the operation.");
        }

        operation.Draw(this.Canvas, packedTexture.PixelTopLeft);
        this.IsDirty = true;
    }

    /// <summary>
    /// Saves the texture atlas to a PNG file.
    /// </summary>
    /// <param name="path">The path to save the PNG file to.</param>
    public void SaveToPng(string path)
    {
        this.Canvas.AsImage().Save(path);
    }

    /// <summary>
    /// Releases all resources used by the page.
    /// </summary>
    public void Dispose()
    {
        this.Canvas.Dispose();
        this.Texture.Dispose();
    }
}
