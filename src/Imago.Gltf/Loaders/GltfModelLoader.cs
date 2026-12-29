using Imago.Assets;
using Imago.Graphics3D.Meshes;
using Imago.Support.Assets;

namespace Imago.Gltf.Loaders;

internal sealed class GltfModelLoader : IAssetLoader<NodeData>
{
    private readonly AssetManager _assets;

    public GltfModelLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return uri.HasFileExtension(".glb", ".gltf");
    }

    public NodeData Load(AssetUri uri)
    {
        var file = this._assets.Load<GltfFile>(uri.WithoutOptions());
        return file.ReadModel(uri.GetString("scene"), uri.GetString("node") ?? uri.Fragment);
    }
}
