using System;
using Imago.Rendering;
using NeoVeldrid;

namespace Imago.Graphics3D.Rendering.Passes.Shadows;

internal class ShadowMapTexture : IDisposable
{
    private const PixelFormat Format = PixelFormat.R32_Float;

    /// <summary>
    /// Occurs when the texture is about to be disposed.
    /// </summary>
    public event EventHandler? Disposing;

    /// <summary>
    /// Gets the output description of the framebuffers of every shadow map texture.
    /// </summary>
    public static OutputDescription OutputDescription { get; } = new OutputDescription(new OutputAttachmentDescription(Format));

    public uint Size { get; }

    public uint CascadesCount { get; }

    public NeoVeldrid.Texture NativeTexture { get; }

    public Sampler ShadowSampler { get; }

    public Framebuffer[] Framebuffers { get; }

    internal ShadowMapTexture(uint size, uint cascadesCount)
    {
        var factory = Renderer.Instance.GraphicsDevice.ResourceFactory;
        this.Size = size;
        this.CascadesCount = cascadesCount;
        this.NativeTexture = factory.CreateTexture(TextureDescription.Texture2D(size, size, 1, cascadesCount, Format, TextureUsage.DepthStencil | TextureUsage.Sampled));

        this.ShadowSampler = factory.CreateSampler(new SamplerDescription(
            SamplerAddressMode.Border, SamplerAddressMode.Border, SamplerAddressMode.Border,
            SamplerFilter.MinLinear_MagLinear_MipPoint,
            ComparisonKind.Greater,
            0, 0, 0, 0, SamplerBorderColor.OpaqueWhite
        ));

        this.Framebuffers = new Framebuffer[cascadesCount];

        for (uint i = 0; i < cascadesCount; i++)
        {
            this.Framebuffers[i] = factory.CreateFramebuffer(new FramebufferDescription(
                new FramebufferAttachmentDescription(this.NativeTexture, i), []
            ));
        }
    }

    public void Dispose()
    {
        this.Disposing?.Invoke(this, EventArgs.Empty);

        foreach (Framebuffer fb in this.Framebuffers)
        {
            fb.Dispose();
        }

        this.ShadowSampler.Dispose();
        this.NativeTexture.Dispose();
    }
}
