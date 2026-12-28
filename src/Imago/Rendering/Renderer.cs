using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using CommunityToolkit.Diagnostics;
using Imago.Metrics;
using Imago.Rendering.Passes;
using Imago.Rendering.Sprites;
using Imago.Support;
using Imago.Textures;
using NeoVeldrid;
using NeoVeldrid.Sdl2;
using NeoVeldrid.StartupUtilities;
using OneImage;
using RgbaFloat = NeoVeldrid.RgbaFloat;
using Texture = Imago.Textures.Texture;

namespace Imago.Rendering;

/// <summary>
/// The main engine renderer. This class is responsible for rendering the scene to the screen or to a texture
/// and orchestrating the rendering passes.
/// </summary>
public class Renderer : IDisposable
{
    /// <summary>
    /// Occurs each time a stage is rendered, when the GPU has finished all the work submitted before and the new
    /// work is not submitted yet. GPU resources written by the earlier work can be read here without waiting.
    /// </summary>
    public event EventHandler? FrameCompleted;

    /// <summary>
    /// Gets the global instance of the renderer.
    /// </summary>
    public static Renderer Instance { get; private set; } = null!;

    /// <summary>
    /// Creates a new graphics device.
    /// </summary>
    /// <param name="window">The window to render to.</param>
    /// <param name="graphicsBackend">The graphics backend to use.</param>
    /// <param name="debug">Whether to enable debug mode in the graphics device.</param>
    /// <returns>The created graphics device.</returns>
    public static GraphicsDevice CreateGraphicsDevice(Sdl2Window window, GraphicsBackend? graphicsBackend = null, bool debug = true)
    {
        GraphicsDeviceOptions options = new GraphicsDeviceOptions(
            debug: debug,
            swapchainDepthFormat: null, // no default depth buffer, we are doing a full screen final pass
            syncToVerticalBlank: true,
            resourceBindingModel: ResourceBindingModel.Improved,
            preferDepthRangeZeroToOne: true,
            preferStandardClipSpaceYDirection: true,
            swapchainSrgbFormat: false
        );

        return NeoVeldridStartup.CreateGraphicsDevice(window, options, graphicsBackend ?? GraphicsDevice.GetPlatformDefaultBackend());
    }

    /// <summary>
    /// Gets the current backend used by the renderer.
    /// </summary>
    public GraphicsBackend BackendType => this.GraphicsDevice.BackendType;

    /// <summary>
    /// Gets the main Viewport.
    /// </summary>
    public Viewport MainViewport { get; }

    /// <summary>
    /// Gets the GUI Viewport.
    /// </summary>
    public Viewport GuiViewport { get; }

    /// <summary>
    /// Gets the current GraphicsDevice.
    /// </summary>
    public GraphicsDevice GraphicsDevice { get; }

    /// <summary>
    /// Gets the render texture that the main layers draw into.
    /// </summary>
    public RenderTexture MainRenderTexture { get; }

    /// <summary>
    /// Gets the GUI render texture.
    /// </summary>
    internal RenderTexture GuiRenderTexture { get; }

    /// <summary>
    /// Gets the full screen render texture.
    /// </summary>
    public IRenderTexture FullScreenRenderTexture { get; }

    private readonly CommandList _commandList;
    private readonly DisposeCollector _disposeCollector;
    private readonly object _disposeCollectorLock = new();
    private readonly FullScreenPass _fullScreenPass;
    private readonly FullScreenPass _fullScreenPixelArtPass;

    private readonly SpritesPass _spritesPass;
    private readonly Dictionary<OutputDescription, SpritesPass> _overlaySpritesPasses = new();

    private readonly List<Texture> _dirtyTextures = [];
    private readonly object _dirtyTexturesLock = new();
    private readonly HashSet<IDisposable> _disposables = new HashSet<IDisposable>();
    private readonly object _disposablesLock = new();
    private readonly Dictionary<ResourceLayoutDescription, ResourceLayout> _resourceLayoutCache = new();
    private float _totalTime;

    internal ImagoMetrics Metrics { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Renderer"/> class.
    /// </summary>
    /// <param name="window">The window to render to.</param>
    /// <param name="metrics">The metrics to record the frame times into.</param>
    /// <param name="graphicsBackend">The graphics backend to use.</param>
    /// <param name="debug">Whether to enable debug mode in the graphics device.</param>
    /// <exception cref="InvalidOperationException">Thrown if the renderer is already initialized.</exception>
    public Renderer(Sdl2Window window, ImagoMetrics metrics, GraphicsBackend? graphicsBackend = null, bool debug = false)
        : this(CreateGraphicsDevice(window, graphicsBackend, debug), metrics) { }


    /// <summary>
    /// Initializes a new instance of the <see cref="Renderer"/> class.
    /// </summary>
    /// <param name="gd">The graphics device to use.</param>
    /// <param name="metrics">The metrics to record the frame times into.</param>
    /// <param name="swapchain">The swapchain to use. If null, the main swapchain of the graphics device is used.</param>
    /// <exception cref="InvalidOperationException">Thrown if the renderer is already initialized.</exception>
    public Renderer(GraphicsDevice gd, ImagoMetrics metrics, Swapchain? swapchain = null)
    {
        if (Instance != null)
        {
            throw new InvalidOperationException("Only one instance of Renderer can be created.");
        }

        Instance = this;

        this.GraphicsDevice = gd;
        this.Metrics = metrics;

        swapchain ??= this.GraphicsDevice.MainSwapchain;

        var framebuffer = swapchain.Framebuffer;

        this.MainViewport = new Viewport(new Vector2(framebuffer.Width, framebuffer.Height));
        this.GuiViewport = new Viewport(new Vector2(framebuffer.Width, framebuffer.Height));

        this.FullScreenRenderTexture = new SwapchainRenderTexture(gd, swapchain);
        this.MainRenderTexture = new RenderTexture(framebuffer.Width, framebuffer.Height);
        this.GuiRenderTexture = new RenderTexture(framebuffer.Width, framebuffer.Height);

        this._disposeCollector = new DisposeCollector();

        this._spritesPass = new SpritesPass(this, depthTested: false);
        this._overlaySpritesPasses[this.FullScreenRenderTexture.OutputDescription] = new SpritesPass(this, this.FullScreenRenderTexture, capacity: 64, depthTested: false);
        this._fullScreenPass = new FullScreenPass(this, isPixelArt: false, isOverlay: false);
        this._fullScreenPixelArtPass = new FullScreenPass(this, isPixelArt: true, isOverlay: true);



        var factory = this.GraphicsDevice.ResourceFactory;
        this._commandList = factory.CreateCommandList();
    }

    /// <summary>
    /// Gets the total elapsed time since the renderer was created, in seconds.
    /// </summary>
    public float TotalTime => this._totalTime;

    /// <summary>
    /// Updates the state of the renderer and its components.
    /// </summary>
    /// <param name="deltaTime">The time elapsed since the last frame, in seconds.</param>
    public void Update(float deltaTime)
    {
        this._totalTime += deltaTime;
    }

    /// <summary>
    /// Schedules a disposable resource to be released when the GPU is idle.
    /// </summary>
    /// <param name="disposable">The object to dispose.</param>
    public void DisposeWhenIdle(IDisposable disposable)
    {
        lock (this._disposeCollectorLock)
        {
            this._disposeCollector.Add(disposable);
        }
    }

    /// <summary>
    /// Renders a <see cref="Stage"/> to the screen.
    /// </summary>
    /// <param name="stage">The stage to render.</param>
    public void Render(Stage stage)
    {
        this.RenderStage(stage, this.FullScreenRenderTexture, RenderOutputMode.Screen);

        if (this.GraphicsDevice.MainSwapchain != null)
        {
            using var timer = this.Metrics.PresentTime.StartTimer();
            this.GraphicsDevice.SwapBuffers();
        }
    }

    /// <summary>
    /// Renders a <see cref="Stage"/> into the given render target.
    /// </summary>
    /// <param name="stage">The stage to render.</param>
    /// <param name="target">The target to render into.</param>
    public void RenderStageOffscreen(Stage stage, IRenderTexture target)
    {
        this.RenderStage(stage, target, RenderOutputMode.Offscreen);
    }

    private void RenderStage(Stage stage, IRenderTexture target, RenderOutputMode outputMode)
    {
        using (this.Metrics.RenderTime.StartTimer())
        {
            this.RecordStage(stage, target, outputMode);
        }

        using (this.Metrics.GpuSyncTime.StartTimer())
        {
            this.GraphicsDevice.WaitForIdle();
            this.FrameCompleted?.Invoke(this, EventArgs.Empty);
            this.GraphicsDevice.SubmitCommands(this._commandList);

            lock (this._disposeCollectorLock)
            {
                this._disposeCollector.DisposeAll();
            }
        }
    }

    private void RecordStage(Stage stage, IRenderTexture target, RenderOutputMode outputMode)
    {
        var metrics = this.Metrics;
        var cl = this._commandList;

        using (metrics.PrepareTime.StartTimer())
        {
            cl.Begin();
            this.UpdateDirtyTextures(cl);
        }

        using (metrics.MainLayersTime.StartTimer())
        {
            cl.SetFramebuffer(this.MainRenderTexture.Framebuffer);
            var col = stage.DefaultClearColor;
            cl.ClearColorTarget(0, new RgbaFloat(col.R / 255f, col.G / 255f, col.B / 255f, col.A / 255f));
            cl.ClearDepthStencil(1f);

            this._spritesPass.SpriteBatch.SetRenderTarget(cl, this.MainRenderTexture);
            foreach (var layer in stage.MainLayers)
            {
                if (layer.IsVisible)
                {
                    layer.Render(new RenderContext(this.GraphicsDevice, cl, this.MainRenderTexture, outputMode, this._spritesPass.SpriteBatch));
                }
            }
        }

        using (metrics.GuiLayersTime.StartTimer())
        {
            cl.SetFramebuffer(this.GuiRenderTexture.Framebuffer);
            cl.ClearColorTarget(0, RgbaFloat.Clear);
            cl.ClearDepthStencil(1f);

            this._spritesPass.SpriteBatch.SetRenderTarget(cl, this.GuiRenderTexture);
            foreach (var layer in stage.GuiLayers)
            {
                if (layer.IsVisible)
                {
                    layer.Render(new RenderContext(this.GraphicsDevice, cl, this.GuiRenderTexture, outputMode, this._spritesPass.SpriteBatch));
                }
            }

            this._fullScreenPass.Render(cl, this.MainRenderTexture, target);
            this._fullScreenPixelArtPass.Render(cl, this.GuiRenderTexture, target);

            var overlayPass = this.GetOverlaySpritesPass(target);
            overlayPass.SpriteBatch.SetRenderTarget(cl, target);
            foreach (var layer in stage.OverlayLayers)
            {
                if (layer.IsVisible)
                {
                    layer.Render(new RenderContext(this.GraphicsDevice, cl, target, outputMode, overlayPass.SpriteBatch));
                }
            }

            cl.End();
        }
    }

    private SpritesPass GetOverlaySpritesPass(IRenderTexture target)
    {
        if (!this._overlaySpritesPasses.TryGetValue(target.OutputDescription, out var pass))
        {
            pass = new SpritesPass(this, target, capacity: 64, depthTested: false);
            this._overlaySpritesPasses.Add(target.OutputDescription, pass);
        }

        return pass;
    }


    /// <summary>
    /// Renders a single layer into the given render texture. The layer does not need to be on a stage.
    /// </summary>
    /// <remarks>
    /// The target is cleared to transparent first.
    /// </remarks>
    /// <param name="layer">The layer to render.</param>
    /// <param name="target">The render texture to render into.</param>
    public void RenderLayerOffscreen(IOffscreenLayer layer, RenderTexture target)
    {
        var cl = this._commandList;

        cl.Begin();
        this.UpdateDirtyTextures(cl);

        cl.SetFramebuffer(target.Framebuffer);
        cl.ClearColorTarget(0, RgbaFloat.Clear);
        cl.ClearDepthStencil(1f);

        var pass = this.GetOverlaySpritesPass(target);
        pass.SpriteBatch.SetRenderTarget(cl, target);
        layer.Render(new RenderContext(this.GraphicsDevice, cl, target, RenderOutputMode.Offscreen, pass.SpriteBatch));

        cl.End();

        this.GraphicsDevice.WaitForIdle();

        this.GraphicsDevice.SubmitCommands(cl);
    }

    /// <summary>
    /// Resolves a multisampled render texture into a non-multisampled texture.
    /// </summary>
    /// <remarks>
    /// If the source render texture is not multisampled, this method performs a copy.
    /// </remarks>
    /// <param name="renderTexture">The multisampled render texture to resolve.</param>
    /// <param name="resolvedTexture">The target non-multisampled texture.</param>
    public void ResolveTexture(RenderTexture renderTexture, Texture resolvedTexture)
    {
        var cl = this._commandList;

        cl.Begin();

        if (renderTexture.SampleCount == TextureSampleCount.Count1)
        {
            // Nothing to resolve, just copy the texture.
            cl.CopyTexture(renderTexture.ForwardColorTexture, resolvedTexture.NativeTexture);
        }
        else
        {
            cl.ResolveTexture(renderTexture.ForwardColorTexture, resolvedTexture.NativeTexture);
        }

        cl.End();

        this.GraphicsDevice.SubmitCommands(cl);
    }

    /// <summary>
    /// Copies the color contents of a render texture back into a newly allocated CPU-side image.
    /// </summary>
    /// <remarks>
    /// Issues a GPU copy into a staging texture and blocks until it completes, so this is meant for
    /// occasional offscreen captures (thumbnails, atlas bakes), not per-frame use. The returned image
    /// has a top-left origin regardless of the backend's framebuffer orientation.
    /// </remarks>
    /// <param name="renderTexture">The render texture whose color target is read back.</param>
    /// <returns>A new image holding a copy of the render texture's color contents.</returns>
    public Image ReadColorToImage(RenderTexture renderTexture)
    {
        using var canvas = new Canvas((int)renderTexture.Width, (int)renderTexture.Height, OneImage.PixelFormat.Rgba8);
        this.ReadColorToCanvas(renderTexture, canvas);
        return canvas.Snapshot();
    }

    /// <summary>
    /// Copies the color contents of a render texture back into an existing canvas.
    /// </summary>
    /// <remarks>
    /// Lets the caller reuse a single canvas across captures instead of allocating one each time.
    /// Issues a GPU copy into a staging texture and blocks until it completes, so this is meant for
    /// occasional offscreen captures (thumbnails, atlas bakes), not per-frame use. The destination
    /// receives the pixels with a top-left origin regardless of the backend's framebuffer orientation.
    /// </remarks>
    /// <param name="renderTexture">The render texture whose color target is read back.</param>
    /// <param name="destination">The canvas to fill. It must have 8-bit RGBA pixels and the size of the render texture.</param>
    public void ReadColorToCanvas(RenderTexture renderTexture, Canvas destination)
    {
        Guard.IsEqualTo(destination.Width, (int)renderTexture.Width);
        Guard.IsEqualTo(destination.Height, (int)renderTexture.Height);

        var source = renderTexture.ForwardColorTexture;
        uint width = renderTexture.Width;
        uint height = renderTexture.Height;
        var gd = this.GraphicsDevice;

        var staging = gd.ResourceFactory.CreateTexture(new TextureDescription(
            width, height, depth: 1, mipLevels: 1, arrayLayers: 1,
            source.Format, TextureUsage.Staging, TextureType.Texture2D
        ));

        var cl = this._commandList;
        cl.Begin();
        cl.CopyTexture(source, staging);
        cl.End();
        gd.SubmitCommands(cl);
        gd.WaitForIdle();

        bool flipY = !gd.IsUvOriginTopLeft;

        var view = gd.Map<Rgba32>(staging, MapMode.Read);
        try
        {
            using var pixels = destination.Lock<Rgba32>(new ImageRect(0, 0, (int)width, (int)height), LockAccess.Write);

            for (int y = 0; y < height; y++)
            {
                int sourceY = flipY ? (int)height - 1 - y : y;
                Span<Rgba32> row = pixels.GetRow(y);
                for (int x = 0; x < width; x++)
                {
                    row[x] = view[x, sourceY];
                }
            }
        }
        finally
        {
            gd.Unmap(staging);
        }

        staging.Dispose();
    }

    /// <summary>
    /// Gets or creates a cached <see cref="ResourceLayout"/> for the given description.
    /// </summary>
    /// <param name="description">The description of the resource layout.</param>
    /// <returns>The cached or newly created resource layout.</returns>
    public ResourceLayout GetResourceLayout(ResourceLayoutDescription description)
    {
        if (!this._resourceLayoutCache.TryGetValue(description, out ResourceLayout? layout))
        {
            layout = this.GraphicsDevice.ResourceFactory.CreateResourceLayout(description);
            this._resourceLayoutCache.Add(description, layout);
        }
        return layout;
    }

    /// <summary>
    /// Resizes the main viewport and all related textures.
    /// </summary>
    /// <param name="width">The new width of the viewport.</param>
    /// <param name="height">The new height of the viewport.</param>
    public void Resize(uint width, uint height)
    {
        this.GraphicsDevice.ResizeMainWindow(width, height);
        this.GraphicsDevice.WaitForIdle();
        this.FullScreenRenderTexture.Resize(width, height);
        this.MainRenderTexture.Resize(width, height);
    }

    /// <summary>
    /// Resizes the GUI viewport and its related textures.
    /// </summary>
    /// <param name="width">The new width of the GUI viewport.</param>
    /// <param name="height">The new height of the GUI viewport.</param>
    public void ResizeGui(uint width, uint height)
    {
        this.GuiRenderTexture.Resize(width, height);
    }

    /// <summary>
    /// Registers a disposable object to be disposed when the renderer is disposed.
    /// </summary>
    /// <param name="disposable">The object to register.</param>
    public void RegisterDisposable(IDisposable disposable)
    {
        lock (this._disposablesLock)
        {
            this._disposables.Add(disposable);
        }
    }

    /// <summary>
    /// Unregisters a disposable object.
    /// </summary>
    /// <param name="disposable">The object to unregister.</param>
    public void UnregisterDisposable(IDisposable disposable)
    {
        lock (this._disposablesLock)
        {
            this._disposables.Remove(disposable);
        }
    }

    /// <summary>
    /// Notifies the renderer that the given texture is dirty and needs to be updated.
    /// </summary>
    /// <param name="texture">The texture to update.</param>
    internal void NotifyTextureDirty(Texture texture)
    {
        lock (this._dirtyTexturesLock)
        {
            this._dirtyTextures.Add(texture);
        }
    }

    private void UpdateDirtyTextures(CommandList cl)
    {
        // Snapshot and clear the dirty list under lock, then process without lock
        Texture[] dirtyTextures;

        lock (this._dirtyTexturesLock)
        {
            dirtyTextures = this._dirtyTextures.Count > 0 ? [.. this._dirtyTextures] : [];
            this._dirtyTextures.Clear();
        }

        foreach (var texture in dirtyTextures)
        {
            texture.Update(cl);
        }

        this.Metrics.TextureUploadCount.Add(dirtyTextures.Length);
    }

    /// <summary>
    /// Gets a value identifying whether texture coordinates begin in the top left corner of a Texture.
    /// If true, (0, 0) refers to the top-left texel of a Texture. If false, (0, 0) refers to the bottom-left
    /// texel of a Texture. This property is useful for determining how the output of a Framebuffer should be sampled.
    /// </summary>
    public bool IsUvOriginTopLeft => this.GraphicsDevice.IsUvOriginTopLeft;

    /// <summary>
    /// Disposes the renderer.
    /// </summary>
    public void Dispose()
    {
        if (Instance == null) return;

        try
        {
            this.GraphicsDevice.WaitForIdle();
            this.FullScreenRenderTexture.Dispose();
            this.MainRenderTexture.Dispose();
            this.GuiRenderTexture.Dispose();
            this._commandList.Dispose();

            IDisposable[] disposables;
            lock (this._disposablesLock)
            {
                disposables = this._disposables.ToArray();
            }

            foreach (var disposable in disposables)
            {
                disposable.Dispose();
            }

            // Passes
            this._spritesPass.Dispose();
            foreach (var pass in this._overlaySpritesPasses.Values)
            {
                pass.Dispose();
            }
            this._fullScreenPass.Dispose();

            // The last thing to dispose is the graphics device.
            // Otherwise AccessViolationException is thrown.
            this.GraphicsDevice.Dispose();
        }
        catch (Exception e)
        {
            Log.Report(e);
#if DEBUG
            throw; // We want to fix any issues in debug mode.
#endif
        }
        finally
        {
            Instance = null!;
        }
    }
}
