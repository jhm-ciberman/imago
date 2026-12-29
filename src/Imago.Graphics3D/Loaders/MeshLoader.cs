using Imago.Assets;
using Imago.Graphics3D.Meshes;
using Imago.Support.Assets;

namespace Imago.Graphics3D.Loaders;

internal sealed class MeshLoader : IAssetLoader<Mesh>
{
    private readonly AssetManager _assets;

    public MeshLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return this._assets.CanLoad<MeshData>(uri);
    }

    public Mesh Load(AssetUri uri)
    {
        return new Mesh(this._assets.Load<MeshData>(uri));
    }
}
