using System;
using System.Buffers;
using System.Collections.Generic;
using System.Numerics;
using Imago.Rendering;
using Imago.Support.Numerics;
using NeoVeldrid;
using OneImage;
using Color = Imago.Support.Drawing.Color;
using PixelFormat = NeoVeldrid.PixelFormat;

namespace Imago.Textures;

/// <summary>
/// Represents a 2D texture that can be used for rendering.
/// Wraps a NeoVeldrid texture and provides methods for updating its content.
/// </summary>
public class Texture : ITexture, ITextureRegion, IDisposable
{
    private const int BytesPerPixel = 4;

    // Many small uploads cost more than a single upload of the whole texture.
    private const int MaxDirtyAreas = 64;

    private static Texture? _white = null;
    private static Texture? _black = null;
    private static Texture? _transparent = null;
    private static Texture? _magenta = null;


    /// <summary>
    /// Gets a singleton 2x2 white texture.
    /// </summary>
    public static Texture White => _white ??= MakeSolid(new Rgba32(255, 255, 255, 255));

    /// <summary>
    /// Gets a singleton 2x2 black texture.
    /// </summary>
    public static Texture Black => _black ??= MakeSolid(new Rgba32(0, 0, 0, 255));

    /// <summary>
    /// Gets a singleton 2x2 transparent texture.
    /// </summary>
    public static Texture Transparent => _transparent ??= MakeSolid(new Rgba32(0, 0, 0, 0));

    /// <summary>
    /// Gets a singleton 2x2 magenta texture, often used to indicate missing textures.
    /// </summary>
    public static Texture Magenta => _magenta ??= MakeSolid(new Rgba32(255, 0, 255, 255));

    private static Texture MakeSolid(Rgba32 color)
    {
        return new ImageTexture(Image.FromPixels<Rgba32>([color, color, color, color], 2, 2));
    }

    /// <summary>
    /// Occurs when the texture is resized.
    /// </summary>
    public event EventHandler? Resized;

    /// <summary>
    /// Gets the underlying NeoVeldrid texture object.
    /// </summary>
    public NeoVeldrid.Texture NativeTexture { get; protected set; }

    /// <summary>
    /// Gets the NeoVeldrid sampler object used for sampling this texture.
    /// </summary>
    public Sampler NativeSampler { get; private set; }

    /// <summary>
    /// Gets the width of the texture in pixels.
    /// </summary>
    public uint Width { get; protected set; }

    /// <summary>
    /// Gets the height of the texture in pixels.
    /// </summary>
    public uint Height { get; protected set; }

    /// <summary>
    /// Gets the number of mipmap levels.
    /// </summary>
    public uint MipLevels { get; protected set; }

    private readonly uint _requestedMipLevels;

    private byte[] _data;

    private readonly List<RectInt> _dirtyAreas = [];

    // Protects the data and the dirty areas, because loading threads can write while the render thread uploads.
    private readonly object _dataLock = new();

    private readonly Renderer _renderer;

    /// <summary>
    /// Initializes a new instance of the <see cref="Texture"/> class.
    /// </summary>
    /// <param name="width">The width of the texture in pixels.</param>
    /// <param name="height">The height of the texture in pixels.</param>
    /// <param name="mipLevels">The number of mipmap levels. If 0, a full mipmap chain is generated. If the texture is too small for this number, it gets fewer levels.</param>
    /// <param name="srgb">A value indicating whether the texture uses the sRGB color space.</param>
    public Texture(uint width, uint height, uint mipLevels = 0, bool srgb = true)
    {
        this._renderer = Renderer.Instance;
        this.Width = width;
        this.Height = height;
        this._requestedMipLevels = mipLevels;
        this.MipLevels = GetValidMipLevels(mipLevels, width, height);

        this._data = new byte[width * height * BytesPerPixel];
        PixelFormat pixelFormat = srgb ? PixelFormat.R8_G8_B8_A8_UNorm_SRgb : PixelFormat.R8_G8_B8_A8_UNorm;

        var gd = this._renderer.GraphicsDevice;
        this.NativeTexture = gd.ResourceFactory.CreateTexture(TextureDescription.Texture2D(
            this.Width, this.Height, this.MipLevels, 1,
            pixelFormat, TextureUsage.Sampled | TextureUsage.GenerateMipmaps
        ));
        this.NativeSampler = gd.PointSampler;

        lock (this._dataLock)
        {
            this.MarkAllDirty();
        }

        this._renderer.RegisterDisposable(this);
    }

    /// <summary>
    /// Gets the size of the texture as a <see cref="Vector2Int"/>.
    /// </summary>
    public Vector2Int Size => new Vector2Int((int)this.Width, (int)this.Height);

    /// <summary>
    /// Gets or sets the name of the texture, used for debugging purposes.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets a value indicating whether this texture has been disposed.
    /// </summary>
    public bool IsDisposed => this.NativeTexture.IsDisposed;

    internal static uint GetValidMipLevels(uint requestedMipLevels, uint width, uint height)
    {
        if (requestedMipLevels == 0)
        {
            return (uint)int.Max(1, BitOperations.Log2(uint.Min(width, height)));
        }

        uint maxMipLevels = (uint)BitOperations.Log2(uint.Max(width, height)) + 1;
        return uint.Min(requestedMipLevels, maxMipLevels);
    }

    /// <summary>
    /// Fills the entire texture with a single color.
    /// </summary>
    /// <param name="fillColor">The color to fill the texture with.</param>
    public void Fill(Color fillColor)
    {
        lock (this._dataLock)
        {
            for (int i = 0; i < this._data.Length; i += BytesPerPixel)
            {
                this._data[i] = fillColor.R;
                this._data[i + 1] = fillColor.G;
                this._data[i + 2] = fillColor.B;
                this._data[i + 3] = fillColor.A;
            }

            this.MarkAllDirty();
        }
    }

    /// <summary>
    /// Sets all the pixels of the texture from an <see cref="Image"/>.
    /// </summary>
    /// <param name="image">The image to copy from. It must have the same size as the texture.</param>
    /// <exception cref="ArgumentException">Thrown if the image does not have the same size as the texture.</exception>
    public void SetData(Image image)
    {
        this.SetData(image, new RectInt(Vector2Int.Zero, this.Size));
    }

    /// <summary>
    /// Sets a region of the texture from the same region of an <see cref="Image"/>.
    /// </summary>
    /// <param name="image">The image to copy from. It must have the same size as the texture.</param>
    /// <param name="area">The region to copy, in pixels.</param>
    /// <exception cref="ArgumentException">Thrown if the image does not have the same size as the texture, or if the region is not inside the texture.</exception>
    public void SetData(Image image, RectInt area)
    {
        if (image.Width != this.Width || image.Height != this.Height)
            throw new ArgumentException("Image size does not match texture size.");

        int byteCount = area.Width * area.Height * BytesPerPixel;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(byteCount);
        Span<byte> pixels = buffer.AsSpan(0, byteCount);

        image.CopyPixelsTo(pixels, new ImageRect(area.X, area.Y, area.Width, area.Height));
        this.SetData(pixels, area);

        ArrayPool<byte>.Shared.Return(buffer);
    }

    /// <summary>
    /// Sets a region of the texture from RGBA pixels.
    /// </summary>
    /// <param name="pixels">The pixels of the region, row by row, with 4 bytes per pixel.</param>
    /// <param name="area">The region to set, in pixels.</param>
    /// <exception cref="ArgumentException">Thrown if the region is not inside the texture, or if the number of pixels does not match the region.</exception>
    public void SetData(ReadOnlySpan<byte> pixels, RectInt area)
    {
        int rowBytes = area.Width * BytesPerPixel;

        if (!new RectInt(Vector2Int.Zero, this.Size).Contains(area))
            throw new ArgumentException("The region is not inside the texture.");

        if (pixels.Length != area.Height * rowBytes)
            throw new ArgumentException("The number of pixels does not match the region.");

        lock (this._dataLock)
        {
            // Copy each row of data into the correct place in the texture
            for (int row = 0; row < area.Height; row++)
            {
                pixels.Slice(row * rowBytes, rowBytes).CopyTo(this.GetRow(area, row));
            }

            this.MarkDirty(area);
        }
    }

    private void MarkAllDirty()
    {
        this.MarkDirty(new RectInt(Vector2Int.Zero, this.Size));
    }

    private void MarkDirty(RectInt area)
    {
        if (this._dirtyAreas.Count == 0)
        {
            this._renderer.NotifyTextureDirty(this);
        }

        for (int i = this._dirtyAreas.Count - 1; i >= 0; i--)
        {
            if (this._dirtyAreas[i].Contains(area)) return;

            if (area.Contains(this._dirtyAreas[i]))
            {
                this._dirtyAreas.RemoveAt(i);
            }
        }

        if (this._dirtyAreas.Count == MaxDirtyAreas)
        {
            this._dirtyAreas.Clear();
            area = new RectInt(Vector2Int.Zero, this.Size);
        }

        this._dirtyAreas.Add(area);
    }

    private Span<byte> GetRow(RectInt area, int row)
    {
        int start = ((area.Y + row) * (int)this.Width + area.X) * BytesPerPixel;
        return this._data.AsSpan(start, area.Width * BytesPerPixel);
    }

    /// <summary>
    /// Uploads the texture data that changed since the last upload to the GPU.
    /// </summary>
    /// <param name="cl">The command list to use for the upload.</param>
    internal void Update(CommandList cl)
    {
        lock (this._dataLock)
        {
            if (this._dirtyAreas.Count == 0) return;

            this.RecreateNativeTextureIfResized();

            foreach (RectInt area in this._dirtyAreas)
            {
                this.UploadArea(area);
            }

            this._dirtyAreas.Clear();
        }

        if (this.MipLevels > 1)
            cl.GenerateMipmaps(this.NativeTexture);
    }

    private void RecreateNativeTextureIfResized()
    {
        if (this.Width == this.NativeTexture.Width && this.Height == this.NativeTexture.Height) return;

        PixelFormat pixelFormat = this.NativeTexture.Format;
        this.NativeTexture.Dispose();
        this.NativeTexture = this._renderer.GraphicsDevice.ResourceFactory.CreateTexture(TextureDescription.Texture2D(
            this.Width, this.Height, this.MipLevels, 1,
            pixelFormat, TextureUsage.Sampled | TextureUsage.GenerateMipmaps
        ));
    }

    private void UploadArea(RectInt area)
    {
        if (area.Size == this.Size)
        {
            this.UploadPixels(area, this._data);
            return;
        }

        // The GPU needs the rows of the area packed together, without the rest of the texture between them.
        int rowBytes = area.Width * BytesPerPixel;
        int byteCount = area.Height * rowBytes;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(byteCount);
        Span<byte> pixels = buffer.AsSpan(0, byteCount);

        for (int row = 0; row < area.Height; row++)
        {
            this.GetRow(area, row).CopyTo(pixels.Slice(row * rowBytes, rowBytes));
        }

        this.UploadPixels(area, pixels);

        ArrayPool<byte>.Shared.Return(buffer);
    }

    private void UploadPixels(RectInt area, ReadOnlySpan<byte> pixels)
    {
        this._renderer.GraphicsDevice.UpdateTexture(this.NativeTexture, pixels,
            x: (uint)area.X, y: (uint)area.Y, z: 0,
            width: (uint)area.Width, height: (uint)area.Height, depth: 1,
            arrayLayer: 0, mipLevel: 0);
    }

    /// <summary>
    /// Resizes the texture.
    /// </summary>
    /// <remarks>
    /// This operation discards the current texture content. The number of mipmap levels can change to fit the new size.
    /// </remarks>
    /// <param name="width">The new width in pixels.</param>
    /// <param name="height">The new height in pixels.</param>
    public void Resize(uint width, uint height)
    {
        lock (this._dataLock)
        {
            this.Width = width;
            this.Height = height;
            this.MipLevels = GetValidMipLevels(this._requestedMipLevels, width, height);
            this._data = new byte[width * height * BytesPerPixel];
            this._dirtyAreas.Clear();
            this.MarkAllDirty();
        }

        this.Resized?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Disposes the texture and releases its GPU resources.
    /// </summary>
    public virtual void Dispose()
    {
        if (this.IsDisposed) return;

        Renderer.Instance.DisposeWhenIdle(this.NativeTexture);
        Renderer.Instance.UnregisterDisposable(this);
    }

    // ITextureRegion implementation for the whole texture
    Texture ITextureRegion.Texture => this;
    Vector2 ITextureRegion.TopLeft => Vector2.Zero;
    Vector2 ITextureRegion.BottomRight => Vector2.One;
}
