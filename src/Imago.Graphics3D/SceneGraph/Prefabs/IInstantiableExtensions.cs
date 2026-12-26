using System.Numerics;
using Imago.Graphics3D.Materials;
using Imago.Graphics3D.SceneGraph.Nodes;

namespace Imago.Graphics3D.SceneGraph.Prefabs;

/// <summary>
/// Provides extension methods for <see cref="IInstantiable"/>.
/// </summary>
public static class IInstantiableExtensions
{
    /// <summary>
    /// Instantiates the instantiable and sets the material for all meshes in a recursive fashion.
    /// </summary>
    /// <param name="instantiable">The instantiable resource.</param>
    /// <param name="material">The material to set.</param>
    /// <param name="textureST">The texture ST vector.</param>
    /// <returns>The root node of the instantiated scene.</returns>
    public static Node3D Instantiate(this IInstantiable instantiable, Material material, Vector4? textureST = null)
    {
        var node = instantiable.Instantiate();
        node.SetMaterial(material, textureST ?? new Vector4(1.0f, 1.0f, 0.0f, 0.0f));
        return node;
    }
}
