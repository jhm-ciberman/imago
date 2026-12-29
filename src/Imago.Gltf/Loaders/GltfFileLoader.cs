using Imago.Assets;
using Imago.Support.Assets;

namespace Imago.Gltf.Loaders;

internal sealed class GltfFileLoader : IAssetLoader<GltfFile>
{
    private readonly AssetManager _assets;

    public GltfFileLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return uri.HasFileExtension(".glb", ".gltf");
    }

    public GltfFile Load(AssetUri uri)
    {
        return new GltfFile(this._assets.GetFilePath(uri));
    }
}
