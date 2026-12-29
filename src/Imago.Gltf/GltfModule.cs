using Imago.Assets;
using Imago.Gltf.Loaders;
using Imago.Graphics3D.Animations;
using Imago.Graphics3D.Meshes;
using Microsoft.Extensions.DependencyInjection;

namespace Imago.Gltf;

/// <summary>
/// Adds the loaders of glTF files, so the <see cref="AssetManager"/> can load their models, meshes and animations.
/// </summary>
public sealed class GltfModule : Module
{
    /// <inheritdoc />
    public override void Register(IServiceCollection services)
    {
        services.AddSingleton<IAssetLoader<GltfFile>, GltfFileLoader>();
        services.AddSingleton<IAssetLoader<NodeData>, GltfModelLoader>();
        services.AddSingleton<IAssetLoader<MeshData>, GltfMeshLoader>();
        services.AddSingleton<IAssetLoader<Animation>, GltfAnimationLoader>();
    }
}
