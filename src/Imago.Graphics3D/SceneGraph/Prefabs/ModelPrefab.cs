using System;
using System.Collections.Generic;
using Imago.Graphics3D.Meshes;
using Imago.Graphics3D.SceneGraph.Nodes;

namespace Imago.Graphics3D.SceneGraph.Prefabs;

/// <summary>
/// A 3D model on the GPU, ready to be instantiated. The prefab owns its meshes.
/// </summary>
public sealed class ModelPrefab : IInstantiable, IDisposable
{
    /// <summary>
    /// Gets the root node of the model used to create this prefab.
    /// </summary>
    public NodeData Data { get; }

    private readonly Dictionary<MeshData, Mesh> _meshes = new Dictionary<MeshData, Mesh>();

    /// <summary>
    /// Initializes a new instance of the <see cref="ModelPrefab"/> class and uploads the meshes of the model to the GPU.
    /// </summary>
    /// <param name="data">The root node of the model. Do not change the model after this.</param>
    /// <exception cref="ArgumentException">Thrown if a mesh of the model has no indices.</exception>
    public ModelPrefab(NodeData data)
    {
        this.Data = data;
        this.UploadMeshes(data);
    }

    /// <summary>
    /// Creates a new node tree from this model.
    /// </summary>
    /// <remarks>All the trees created from this prefab share its meshes.</remarks>
    /// <returns>The root node of the new tree.</returns>
    /// <exception cref="InvalidOperationException">Thrown if a skin uses a joint that is not part of the model.</exception>
    public Node3D Instantiate()
    {
        var nodes = new Dictionary<NodeData, Node3D>();
        var skinnedNodes = new List<(RenderNode3D Node, SkinData Skin)>();
        Node3D root = this.CreateNode(this.Data, nodes, skinnedNodes);

        // A joint can come after the mesh it moves, so skeletons need the whole tree.
        foreach (var (node, skin) in skinnedNodes)
        {
            node.Skeleton = CreateSkeleton(skin, nodes);
        }

        return root;
    }

    /// <summary>
    /// Disposes the meshes of this prefab.
    /// </summary>
    /// <remarks>The trees created from this prefab can't be rendered after this.</remarks>
    public void Dispose()
    {
        foreach (Mesh mesh in this._meshes.Values)
        {
            mesh.Dispose();
        }
    }

    private void UploadMeshes(NodeData data)
    {
        foreach (MeshData meshData in data.Meshes)
        {
            if (!this._meshes.ContainsKey(meshData))
            {
                this._meshes.Add(meshData, new Mesh(meshData));
            }
        }

        foreach (NodeData child in data.Children)
        {
            this.UploadMeshes(child);
        }
    }

    private Node3D CreateNode(NodeData data, Dictionary<NodeData, Node3D> nodes, List<(RenderNode3D Node, SkinData Skin)> skinnedNodes)
    {
        Node3D node;
        if (data.Meshes.Count == 1)
        {
            node = this.CreateRenderNode(data, 0, skinnedNodes);
        }
        else
        {
            // A render node has only one mesh, so each mesh gets its own child node.
            node = new Node3D();
            for (int i = 0; i < data.Meshes.Count; i++)
            {
                RenderNode3D meshNode = this.CreateRenderNode(data, i, skinnedNodes);
                meshNode.Name = $"{data.Name}_{i}";
                node.AddChild(meshNode);
            }
        }

        node.Name = data.Name;
        node.Position = data.Position;
        node.Rotation = data.Rotation;
        node.Scale = data.Scale;
        nodes[data] = node;

        foreach (NodeData child in data.Children)
        {
            node.AddChild(this.CreateNode(child, nodes, skinnedNodes));
        }

        return node;
    }

    private RenderNode3D CreateRenderNode(NodeData data, int meshIndex, List<(RenderNode3D Node, SkinData Skin)> skinnedNodes)
    {
        var node = new RenderNode3D(this._meshes[data.Meshes[meshIndex]]);
        if (data.Skin != null)
        {
            skinnedNodes.Add((node, data.Skin));
        }

        return node;
    }

    private static Skeleton CreateSkeleton(SkinData skin, Dictionary<NodeData, Node3D> nodes)
    {
        var joints = new Node3D[skin.Joints.Count];
        for (int i = 0; i < joints.Length; i++)
        {
            NodeData joint = skin.Joints[i];
            joints[i] = nodes.GetValueOrDefault(joint)
                ?? throw new InvalidOperationException($"The joint {joint.Name} is not part of the model.");
        }

        return new Skeleton(joints, skin.InverseBindMatrices);
    }
}
