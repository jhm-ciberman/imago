using Imago.Assets;
using Imago.Support.Assets;

namespace Imago.Wavefront.Loaders;

internal sealed class ObjFileLoader : IAssetLoader<ObjFile>
{
    private readonly AssetManager _assets;

    public ObjFileLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return uri.HasFileExtension(".obj");
    }

    public ObjFile Load(AssetUri uri)
    {
        return new ObjFile(this._assets.GetFilePath(uri));
    }
}
