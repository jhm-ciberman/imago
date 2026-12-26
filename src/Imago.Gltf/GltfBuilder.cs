using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using glTFLoader.Schema;
using Imago.Graphics3D.Meshes;
using Imago.Support.Numerics;
using static glTFLoader.Schema.Accessor;
using static glTFLoader.Schema.BufferView;
using Mesh = glTFLoader.Schema.Mesh;

namespace Imago.Gltf;

/// <summary>
/// Converts a model to the glTF schema and its binary buffer.
/// </summary>
internal sealed class GltfBuilder
{
    private sealed class MeshListComparer : IEqualityComparer<IList<MeshData>>
    {
        public bool Equals(IList<MeshData>? x, IList<MeshData>? y)
        {
            return x != null && y != null && x.SequenceEqual(y);
        }

        public int GetHashCode(IList<MeshData> meshes)
        {
            var hash = new HashCode();
            foreach (MeshData mesh in meshes)
            {
                hash.Add(mesh);
            }

            return hash.ToHashCode();
        }
    }

    /// <summary>
    /// Gets the glTF document.
    /// </summary>
    public glTFLoader.Schema.Gltf Model { get; }

    /// <summary>
    /// Gets the bytes of the only buffer of the document.
    /// </summary>
    public byte[] Buffer { get; }

    private readonly List<byte> _buffer = new List<byte>();
    private readonly List<BufferView> _bufferViews = new List<BufferView>();
    private readonly List<Accessor> _accessors = new List<Accessor>();
    private readonly List<Node> _nodes = new List<Node>();
    private readonly List<Mesh> _meshes = new List<Mesh>();
    private readonly List<Skin> _skins = new List<Skin>();
    private readonly Dictionary<IList<MeshData>, int> _meshIndices = new Dictionary<IList<MeshData>, int>(new MeshListComparer());
    private readonly Dictionary<MeshData, MeshPrimitive> _primitives = new Dictionary<MeshData, MeshPrimitive>();
    private readonly Dictionary<NodeData, int> _nodeIndices = new Dictionary<NodeData, int>();

    /// <summary>
    /// Initializes a new instance of the <see cref="GltfBuilder"/> class.
    /// </summary>
    /// <param name="root">The root node of the model.</param>
    public GltfBuilder(NodeData root)
    {
        int[] sceneNodes = IsScene(root)
            ? root.Children.Select(this.AddNode).ToArray()
            : [this.AddNode(root)];

        if (this._meshes.Count == 0)
        {
            throw new ArgumentException("The model has no meshes.", nameof(root));
        }

        this.AddSkins();

        this.Buffer = this._buffer.ToArray();
        this.Model = new glTFLoader.Schema.Gltf
        {
            Asset = new Asset { Version = "2.0", Generator = "Imago" },
            Scene = 0,
            Scenes = [new Scene { Name = GetName(root), Nodes = sceneNodes }],
            Nodes = this._nodes.ToArray(),
            Meshes = this._meshes.ToArray(),
            Skins = this._skins.Count > 0 ? this._skins.ToArray() : null,
            Accessors = this._accessors.ToArray(),
            BufferViews = this._bufferViews.ToArray(),
            Buffers = [new glTFLoader.Schema.Buffer { ByteLength = this.Buffer.Length }],
        };
    }

    private static bool IsScene(NodeData root)
    {
        return root.Meshes.Count == 0
            && root.Children.Count > 0
            && root.LocalMatrix.IsIdentity
            && !IsUsedBySkins(root, root);
    }

    private static bool IsUsedBySkins(NodeData node, NodeData model)
    {
        return (model.Skin is SkinData skin && (skin.Root == node || skin.Joints.Contains(node)))
            || model.Children.Any(child => IsUsedBySkins(node, child));
    }

    private static string? GetName(NodeData node)
    {
        return node.Name.Length > 0 ? node.Name : null;
    }

    private int AddNode(NodeData data)
    {
        // Rounding can make a component a bit bigger than 1, and glTF does not allow it.
        Quaternion rotation = Quaternion.Normalize(data.Rotation);
        float[] components = [rotation.X, rotation.Y, rotation.Z, rotation.W];

        var node = new Node
        {
            Name = GetName(data),
            Translation = [data.Position.X, data.Position.Y, data.Position.Z],
            Rotation = Array.ConvertAll(components, component => float.Clamp(component, -1f, 1f)),
            Scale = [data.Scale.X, data.Scale.Y, data.Scale.Z],
            Mesh = data.Meshes.Count > 0 ? this.GetMesh(data) : null,
        };

        int index = this._nodes.Count;
        this._nodes.Add(node);
        if (!this._nodeIndices.TryAdd(data, index))
        {
            throw new InvalidOperationException($"The node '{data.Name}' is in the model more than once.");
        }

        if (data.Children.Count > 0)
        {
            node.Children = data.Children.Select(this.AddNode).ToArray();
        }

        return index;
    }

    private int GetMesh(NodeData node)
    {
        if (!this._meshIndices.TryGetValue(node.Meshes, out int index))
        {
            index = this._meshes.Count;
            this._meshes.Add(new Mesh { Name = GetName(node), Primitives = node.Meshes.Select(this.GetPrimitive).ToArray() });
            this._meshIndices.Add(node.Meshes, index);
        }

        return index;
    }

    private MeshPrimitive GetPrimitive(MeshData mesh)
    {
        if (!this._primitives.TryGetValue(mesh, out MeshPrimitive? primitive))
        {
            primitive = this.CreatePrimitive(mesh);
            this._primitives.Add(mesh, primitive);
        }

        return primitive;
    }

    private MeshPrimitive CreatePrimitive(MeshData mesh)
    {
        if (mesh.Indices.Length == 0)
        {
            throw new ArgumentException("A mesh of the model has no triangles.");
        }

        mesh.Validate();

        var basic = mesh as BasicMeshData ?? new BasicMeshData(mesh.Indices, mesh.Positions, normals: null, texCoords: null);
        var attributes = new Dictionary<string, int>
        {
            ["POSITION"] = this.AddPositions(basic.Positions),
            ["NORMAL"] = this.AddAccessor<Vector3>(Array.ConvertAll(basic.Normals, ToValidNormal), TypeEnum.VEC3, ComponentTypeEnum.FLOAT, TargetEnum.ARRAY_BUFFER),
            ["TEXCOORD_0"] = this.AddAccessor<Vector2>(basic.TexCoords, TypeEnum.VEC2, ComponentTypeEnum.FLOAT, TargetEnum.ARRAY_BUFFER),
        };

        if (mesh is SkinnedMeshData skinned)
        {
            attributes["JOINTS_0"] = this.AddAccessor<Vector4UShort>(skinned.Joints, TypeEnum.VEC4, ComponentTypeEnum.UNSIGNED_SHORT, TargetEnum.ARRAY_BUFFER);
            attributes["WEIGHTS_0"] = this.AddAccessor<Vector4>(skinned.Weights, TypeEnum.VEC4, ComponentTypeEnum.FLOAT, TargetEnum.ARRAY_BUFFER);
        }

        return new MeshPrimitive { Attributes = attributes, Indices = this.AddIndices(mesh.Indices) };
    }

    // A triangle with no area has no normal, but glTF needs one.
    private static Vector3 ToValidNormal(Vector3 normal)
    {
        return float.IsNormal(normal.LengthSquared()) ? Vector3.Normalize(normal) : Vector3.UnitY;
    }

    private int AddPositions(Vector3[] positions)
    {
        int index = this.AddAccessor<Vector3>(positions, TypeEnum.VEC3, ComponentTypeEnum.FLOAT, TargetEnum.ARRAY_BUFFER);

        Vector3 min = positions[0];
        Vector3 max = positions[0];
        foreach (Vector3 position in positions)
        {
            min = Vector3.Min(min, position);
            max = Vector3.Max(max, position);
        }

        this._accessors[index].Min = [min.X, min.Y, min.Z];
        this._accessors[index].Max = [max.X, max.Y, max.Z];
        return index;
    }

    private int AddIndices(ushort[] indices)
    {
        // glTF does not allow the biggest number of a type as an index.
        if (indices.Contains(ushort.MaxValue))
        {
            uint[] wideIndices = Array.ConvertAll(indices, index => (uint)index);
            return this.AddAccessor<uint>(wideIndices, TypeEnum.SCALAR, ComponentTypeEnum.UNSIGNED_INT, TargetEnum.ELEMENT_ARRAY_BUFFER);
        }

        return this.AddAccessor<ushort>(indices, TypeEnum.SCALAR, ComponentTypeEnum.UNSIGNED_SHORT, TargetEnum.ELEMENT_ARRAY_BUFFER);
    }

    private int AddAccessor<T>(ReadOnlySpan<T> items, TypeEnum type, ComponentTypeEnum componentType, TargetEnum? target) where T : unmanaged
    {
        // Vertex data must start at a multiple of 4 bytes.
        while (this._buffer.Count % 4 != 0)
        {
            this._buffer.Add(0);
        }

        ReadOnlySpan<byte> bytes = MemoryMarshal.AsBytes(items);
        this._bufferViews.Add(new BufferView
        {
            Buffer = 0,
            ByteOffset = this._buffer.Count,
            ByteLength = bytes.Length,
            Target = target,
        });
        this._buffer.AddRange(bytes);

        this._accessors.Add(new Accessor
        {
            BufferView = this._bufferViews.Count - 1,
            ComponentType = componentType,
            Count = items.Length,
            Type = type,
        });
        return this._accessors.Count - 1;
    }

    private void AddSkins()
    {
        var skins = new Dictionary<SkinData, int>();
        foreach (var (data, index) in this._nodeIndices)
        {
            if (data.Skin is not SkinData skin || data.Meshes.Count == 0)
            {
                continue;
            }

            if (!skins.TryGetValue(skin, out int skinIndex))
            {
                skinIndex = this._skins.Count;
                this._skins.Add(this.CreateSkin(skin));
                skins.Add(skin, skinIndex);
            }

            this._nodes[index].Skin = skinIndex;
        }
    }

    private Skin CreateSkin(SkinData data)
    {
        if (data.Joints.Count == 0 || data.InverseBindMatrices.Count < data.Joints.Count)
        {
            throw new ArgumentException($"A skin of the model has {data.Joints.Count} joints and {data.InverseBindMatrices.Count} matrices.");
        }

        var joints = new int[data.Joints.Count];
        for (int i = 0; i < joints.Length; i++)
        {
            if (!this._nodeIndices.TryGetValue(data.Joints[i], out joints[i]))
            {
                throw new InvalidOperationException($"The joint '{data.Joints[i].Name}' is not part of the model.");
            }
        }

        return new Skin
        {
            Joints = joints,
            Skeleton = data.Root != null && this._nodeIndices.TryGetValue(data.Root, out int root) ? root : null,
            InverseBindMatrices = this.AddAccessor<Matrix4x4>(data.InverseBindMatrices.ToArray(), TypeEnum.MAT4, ComponentTypeEnum.FLOAT, target: null),
        };
    }
}
