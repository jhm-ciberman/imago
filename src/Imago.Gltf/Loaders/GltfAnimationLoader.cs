using Imago.Assets;
using Imago.Graphics3D.Animations;
using Imago.Support.Assets;

namespace Imago.Gltf.Loaders;

internal sealed class GltfAnimationLoader : IAssetLoader<Animation>
{
    private readonly AssetManager _assets;

    public GltfAnimationLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return uri.HasFileExtension(".glb", ".gltf");
    }

    public Animation Load(AssetUri uri)
    {
        var file = this._assets.Load<GltfFile>(uri.WithoutOptions());
        return file.ReadAnimation(uri.GetString("animation") ?? uri.Fragment);
    }
}
