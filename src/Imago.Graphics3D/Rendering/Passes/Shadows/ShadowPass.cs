using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using Imago.Graphics3D.Materials;
using Imago.Graphics3D.Meshes;
using Imago.Graphics3D.Rendering.Internals;
using Imago.Graphics3D.SceneGraph.Cameras;
using Imago.Graphics3D.SceneGraph.Lighting;
using Imago.Graphics3D.Utilities;
using Imago.Rendering;
using NeoVeldrid;

namespace Imago.Graphics3D.Rendering.Passes.Shadows;

internal class ShadowPass : IDisposable, IPipelineProvider
{
    [StructLayout(LayoutKind.Sequential)]
    private struct ShadowMapDataBuffer
    {
        public Matrix4x4 ShadowMapMatrix { get; set; }
        public Vector4 LightDirection { get; set; } // xyz = light direction, w = depth bias
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GlobalData
    {
        public Vector3 CameraPosition { get; set; }
        public float Time { get; set; }
    }

    /// <summary>
    /// Gets the texture that holds the shadows of the last rendered scene.
    /// </summary>
    public ShadowMapTexture ShadowmapTexture { get; private set; } = null!;

    private readonly ShadowMapTexturePool _texturePool = new();

    private readonly ResourceLayout _resourceLayout;

    private readonly ResourceSet _resourceSet;

    private readonly GraphicsDevice _gd;

    private readonly Renderer _renderer;

    private readonly Forward3DRenderer _forward3DRenderer;

    private readonly DeviceBuffer _shadowmapInfoBuffer;

    private readonly DeviceBuffer _globalDataBuffer;

    private readonly RenderBatcher _renderBatcher;

    private readonly ShadowCascade[] _cascades = new ShadowCascade[4];

    private readonly Matrix4x4 _scalingMatrix;

    public ShadowPass(Renderer renderer, Forward3DRenderer forward3DRenderer)
    {
        this._renderer = renderer;
        this._forward3DRenderer = forward3DRenderer;
        this._gd = renderer.GraphicsDevice;
        var factory = this._gd.ResourceFactory;

        this._resourceLayout = factory.CreateResourceLayout(new ResourceLayoutDescription(
            new ResourceLayoutElementDescription("ShadowMapDataBuffer", ResourceKind.UniformBuffer, ShaderStages.Vertex),
            new ResourceLayoutElementDescription("GlobalDataBuffer", ResourceKind.UniformBuffer, ShaderStages.Vertex)
        ));

        this._shadowmapInfoBuffer = factory.CreateBuffer(new BufferDescription((uint)Marshal.SizeOf<ShadowMapDataBuffer>(), BufferUsage.UniformBuffer | BufferUsage.Dynamic));
        this._globalDataBuffer = factory.CreateBuffer(new BufferDescription((uint)Marshal.SizeOf<GlobalData>(), BufferUsage.UniformBuffer | BufferUsage.Dynamic));

        this._resourceSet = factory.CreateResourceSet(new ResourceSetDescription(this._resourceLayout, this._shadowmapInfoBuffer, this._globalDataBuffer));

        this._renderBatcher = new RenderBatcher(this._gd, RenderBatchPassType.ShadowMap, forward3DRenderer.Metrics.ShadowDrawCallCount);

        float verticalFlip = this._gd.IsUvOriginTopLeft ? -1.0f : 1.0f;
        this._scalingMatrix = Matrix4x4.CreateScale(.5f, .5f * verticalFlip, 1f) * Matrix4x4.CreateTranslation(0.5f, 0.5f, 0f);

        for (int i = 0; i < this._cascades.Length; i++)
        {
            this._cascades[i] = new ShadowCascade();
        }
    }

    /// <summary>
    /// Renders the shadow map for the given camera and light.
    /// </summary>
    /// <param name="cl">The command list to render with.</param>
    /// <param name="camera">The camera to render from.</param>
    /// <param name="mainLight">The light to render shadows for.</param>
    /// <param name="shadowCasterRenderQueues">The render queues for shadow casters. One queue per cascade.</param>
    public void Render(CommandList cl, Camera camera, DirectionalLight mainLight, Span<RenderQueue> shadowCasterRenderQueues)
    {
        var shadowMap = mainLight.ShadowMap;

        this.ShadowmapTexture = this._texturePool.Get(shadowMap.Size, (uint)shadowCasterRenderQueues.Length);

        for (int i = 0; i < shadowCasterRenderQueues.Length; i++)
        {
            cl.SetFramebuffer(this.ShadowmapTexture.Framebuffers[i]);
            cl.ClearDepthStencil(1f);

            float near = shadowMap.SplitDistances[i];
            float far = shadowMap.SplitDistances[i + 1];

            this._cascades[i].UpdateCascadeMatrix(i, camera, mainLight.Direction, near, far, shadowMap);

            BoundingFrustum shadowFrustum = new BoundingFrustum(this._cascades[i].ViewProjectionMatrix);

            var renderQueue = shadowCasterRenderQueues[i];
            renderQueue.Update(shadowFrustum, camera.Position);

            ShadowMapDataBuffer data = new ShadowMapDataBuffer();
            data.ShadowMapMatrix = this._cascades[i].ViewProjectionMatrix;
            data.LightDirection = new Vector4(mainLight.Direction, this._cascades[i].DepthBias);

            GlobalData globalData = new GlobalData();
            globalData.CameraPosition = camera.Position;
            globalData.Time = this._renderer.TotalTime;

            cl.UpdateBuffer(this._shadowmapInfoBuffer, 0, data);
            cl.UpdateBuffer(this._globalDataBuffer, 0, globalData);
            this._renderBatcher.DrawRenderList(cl, this._resourceSet, renderQueue);
        }
    }

    /// <summary>
    /// Returns the view-projection matrix for the shadow cascade at the given index.
    /// </summary>
    /// <param name="cascadeIndex">The index of the cascade to get the matrix for.</param>
    /// <returns>The view-projection matrix for the shadow cascade at the given index.</returns>
    public Matrix4x4 GetShadowCascadeViewProjectionMatrix(int cascadeIndex)
    {
        if (cascadeIndex < 0 || cascadeIndex >= this.ShadowmapTexture.CascadesCount)
        {
            return Matrix4x4.Identity;
        }

        return this._cascades[cascadeIndex].ViewProjectionMatrix * this._scalingMatrix;
    }

    /// <summary>
    /// Disposes the shadow map textures that were not used since the last call.
    /// </summary>
    /// <remarks>
    /// Must be called when the GPU has finished all the submitted work.
    /// </remarks>
    public void DisposeUnusedTextures()
    {
        this._texturePool.DisposeUnused();
    }

    public void Dispose()
    {
        this._resourceSet.Dispose();
        this._resourceLayout.Dispose();
        this._texturePool.Dispose();
        this._shadowmapInfoBuffer.Dispose();
        this._globalDataBuffer.Dispose();
        this._renderBatcher.Dispose();
    }

    /// <summary>
    /// Returns the world-space normal offset bias of each shadow cascade, one per component.
    /// </summary>
    internal Vector4 GetShadowNormalOffsets()
    {
        return new Vector4(
            this._cascades[0].NormalOffset,
            this._cascades[1].NormalOffset,
            this._cascades[2].NormalOffset,
            this._cascades[3].NormalOffset
        );
    }

    Pipeline IPipelineProvider.MakePipeline(ShaderVariant shaderVariant, RenderFlags flags, TextureSampleCount sampleCount)
    {
        return this._gd.ResourceFactory.CreateGraphicsPipeline(new GraphicsPipelineDescription()
        {
            DepthStencilState = DepthStencilStateDescription.DepthOnlyLessEqual,
            PrimitiveTopology = PrimitiveTopology.TriangleList,
            ShaderSet = new ShaderSetDescription(GetVertexLayout(shaderVariant.VertexFormat), shaderVariant.NativeShaders),
            BlendState = BlendStateDescription.Empty,
            RasterizerState = new RasterizerStateDescription(
                FaceCullMode.None, // Shadows are two-sided
                PolygonFillMode.Solid,
                FrontFace.CounterClockwise,
                depthClipEnabled: false, // Shadow pancaking! Love pancakes!
                scissorTestEnabled: false
            ),
            Outputs = ShadowMapTexture.OutputDescription,
            ResourceLayouts = this.GetResourceLayouts(shaderVariant),
        });
    }

    private static VertexLayoutDescription[] GetVertexLayout(VertexFormat vertexFormat)
    {
        var list = new List<VertexLayoutDescription>(vertexFormat.Layouts.Length + 1)
        {
            new VertexLayoutDescription(stride: 16, instanceStepRate: 1,
                new VertexElementDescription("Offsets", VertexElementSemantic.TextureCoordinate, VertexElementFormat.UInt4))
        };
        list.AddRange(vertexFormat.Layouts);
        return list.ToArray();
    }

    private ResourceLayout[] GetResourceLayouts(ShaderVariant shaderVariant)
    {
        var resources = new List<ResourceLayout>
        {
            this._resourceLayout,
            this._forward3DRenderer.TransformResourceLayout,
            shaderVariant.MaterialResourceLayout,
            this._forward3DRenderer.InstanceResourceLayout
        };

        if (shaderVariant.VertexFormat.IsSkinned)
            resources.Add(this._forward3DRenderer.SkeletonResourceLayout);

        return resources.ToArray();
    }
}
