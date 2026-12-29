using Imago.Assets;
using Imago.Graphics3D.Meshes;
using Imago.Support.Assets;

namespace Imago.Gltf.Loaders;

internal sealed class GltfMeshLoader : IAssetLoader<MeshData>
{
    private readonly AssetManager _assets;

    public GltfMeshLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return uri.HasFileExtension(".glb", ".gltf");
    }

    public MeshData Load(AssetUri uri)
    {
        var file = this._assets.Load<GltfFile>(uri.WithoutOptions());
        return file.ReadMesh(uri.GetString("scene"), uri.GetString("node") ?? uri.Fragment);
    }
}
