using Imago.Assets;
using Imago.Graphics3D.Meshes;
using Imago.Support.Assets;

namespace Imago.Wavefront.Loaders;

internal sealed class ObjModelLoader : IAssetLoader<NodeData>
{
    private readonly AssetManager _assets;

    public ObjModelLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return uri.HasFileExtension(".obj");
    }

    public NodeData Load(AssetUri uri)
    {
        var file = this._assets.Load<ObjFile>(uri.WithoutOptions());
        return file.ReadModel(uri.GetString("node") ?? uri.Fragment);
    }
}
