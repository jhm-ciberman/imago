using System.Collections.Generic;
using System.Numerics;

namespace Imago.Graphics3D.Meshes;

/// <summary>
/// The joints that move the skinned meshes of a <see cref="NodeData"/>.
/// </summary>
public sealed class SkinData
{
    /// <summary>
    /// Gets the nodes used as joints. They must be part of the same model as the skin.
    /// </summary>
    public IReadOnlyList<NodeData> Joints { get; }

    /// <summary>
    /// Gets the inverse bind matrix of each joint, in the order of <see cref="Joints"/>.
    /// </summary>
    public IReadOnlyList<Matrix4x4> InverseBindMatrices { get; }

    /// <summary>
    /// Gets or sets the root node of the skeleton, or null if the model has none.
    /// </summary>
    public NodeData? Root { get; set; }

    /// <summary>
    /// Initializes a new instance of the <see cref="SkinData"/> class.
    /// </summary>
    /// <param name="joints">The nodes used as joints.</param>
    /// <param name="inverseBindMatrices">The inverse bind matrix of each joint.</param>
    public SkinData(IReadOnlyList<NodeData> joints, IReadOnlyList<Matrix4x4> inverseBindMatrices)
    {
        this.Joints = joints;
        this.InverseBindMatrices = inverseBindMatrices;
    }
}

/// <summary>
/// Represents a node of a 3D model in memory, with its meshes and child nodes. It does not use the GPU.
/// </summary>
public sealed class NodeData
{
    /// <summary>
    /// Gets or sets the name of the node.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the position of the node, relative to its parent.
    /// </summary>
    public Vector3 Position { get; set; } = Vector3.Zero;

    /// <summary>
    /// Gets or sets the rotation of the node, relative to its parent.
    /// </summary>
    public Quaternion Rotation { get; set; } = Quaternion.Identity;

    /// <summary>
    /// Gets or sets the scale of the node, relative to its parent.
    /// </summary>
    public Vector3 Scale { get; set; } = Vector3.One;

    /// <summary>
    /// Gets the local transform of the node.
    /// </summary>
    public Matrix4x4 LocalMatrix => Matrix4x4.CreateScale(this.Scale)
        * Matrix4x4.CreateFromQuaternion(this.Rotation)
        * Matrix4x4.CreateTranslation(this.Position);

    /// <summary>
    /// Gets the meshes of the node. Many nodes can use the same mesh.
    /// </summary>
    public IList<MeshData> Meshes { get; } = new List<MeshData>();

    /// <summary>
    /// Gets or sets the skin of the meshes, or null if they are not skinned.
    /// </summary>
    public SkinData? Skin { get; set; }

    /// <summary>
    /// Gets the child nodes.
    /// </summary>
    public IList<NodeData> Children { get; } = new List<NodeData>();
}
