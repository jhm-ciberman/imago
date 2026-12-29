using System.Numerics;
using Imago.Assets;
using Imago.Graphics3D.Meshes;
using Imago.Graphics3D.SceneGraph.Prefabs;
using Imago.Support.Assets;

namespace Imago.Graphics3D.Loaders;

internal sealed class ModelPrefabLoader : IAssetLoader<ModelPrefab>
{
    private readonly AssetManager _assets;

    public ModelPrefabLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return this._assets.CanLoad<NodeData>(uri);
    }

    public ModelPrefab Load(AssetUri uri)
    {
        var model = this._assets.Load<NodeData>(uri);
        var origin = uri.GetVector3("origin") ?? Vector3.Zero;
        var scale = uri.GetVector3("scale") ?? Vector3.One;

        if (origin == Vector3.Zero && scale == Vector3.One)
        {
            return new ModelPrefab(model);
        }

        return new ModelPrefab(new NodeData
        {
            Position = -origin,
            Scale = scale,
            Children = { model },
        });
    }
}
