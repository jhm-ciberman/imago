using Imago.Assets;
using Imago.Graphics3D.Meshes;
using Imago.Wavefront.Loaders;
using Microsoft.Extensions.DependencyInjection;

namespace Imago.Wavefront;

/// <summary>
/// Adds the loaders of Wavefront OBJ files, so the <see cref="AssetManager"/> can load their models.
/// </summary>
public sealed class WavefrontModule : Module
{
    /// <inheritdoc />
    public override void Register(IServiceCollection services)
    {
        services.AddSingleton<IAssetLoader<ObjFile>, ObjFileLoader>();
        services.AddSingleton<IAssetLoader<NodeData>, ObjModelLoader>();
    }
}
