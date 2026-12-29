using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using glTFLoader;
using Imago.Graphics3D.Animations;
using Imago.Graphics3D.Meshes;
using static glTFLoader.Schema.AnimationChannelTarget;
using static glTFLoader.Schema.AnimationSampler;

namespace Imago.Gltf;

/// <summary>
/// An open glTF 2.0 file. Gives access to its models, meshes and animations. It does not use the GPU.
/// </summary>
/// <remarks>
/// It can be used from any thread. The results keep working after the file is disposed.
/// </remarks>
public sealed class GltfFile : IDisposable
{
    /// <summary>
    /// Gets the default scene of the file.
    /// </summary>
    public GltfNodeInfo Scene => this._scenes[this._model.Scene ?? 0];

    /// <summary>
    /// Gets all the scenes of the file.
    /// </summary>
    public IReadOnlyList<GltfNodeInfo> Scenes => this._scenes;

    /// <summary>
    /// Gets the names of all the animations in the file.
    /// </summary>
    public IReadOnlyList<string> AnimationNames => this._animationNames;

    private const int MaxVertices = ushort.MaxValue + 1;

    private readonly string _path;
    private readonly glTFLoader.Schema.Gltf _model;
    private readonly GltfBuffer?[] _buffersCache;
    private readonly Dictionary<int, GltfAccessor> _accessorsCache = new();
    private readonly GltfNodeInfo[] _nodes;
    private readonly GltfNodeInfo[] _scenes;
    private readonly string[] _animationNames;
    private readonly object _lock = new();
    private bool _isDisposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="GltfFile"/> class.
    /// </summary>
    /// <param name="path">The path to the glTF file.</param>
    public GltfFile(string path)
    {
        this._path = path;
        this._model = Interface.LoadModel(path);
        this._buffersCache = new GltfBuffer[this._model.Buffers?.Length ?? 0];
        this._nodes = this.CreateNodes();
        this._scenes = this.CreateScenes();

        this._animationNames = new string[this._model.Animations?.Length ?? 0];
        for (int i = 0; i < this._animationNames.Length; i++)
        {
            this._animationNames[i] = this.GetAnimationName(i);
        }
    }

    /// <summary>
    /// Reads a scene, or a single node and its children.
    /// </summary>
    /// <param name="sceneName">The name of the scene. If null, the default scene is used.</param>
    /// <param name="nodeName">The name of the node to use as the root. If null, the whole scene is read.</param>
    /// <returns>The root node of the model.</returns>
    /// <exception cref="KeyNotFoundException">Thrown if the scene or the node is not found.</exception>
    /// <exception cref="InvalidOperationException">Thrown if a skin uses a joint that is outside the node.</exception>
    /// <exception cref="NotSupportedException">Thrown if a mesh has too many vertices, or if it uses a glTF feature that is not supported.</exception>
    public NodeData ReadModel(string? sceneName = null, string? nodeName = null)
    {
        lock (this._lock)
        {
            ObjectDisposedException.ThrowIf(this._isDisposed, this);

            GltfNodeInfo root = this.FindNode(sceneName, nodeName);
            var nodes = new Dictionary<GltfNodeInfo, NodeData>();
            var meshes = new Dictionary<int, MeshData[]>();
            NodeData model = this.CreateModel(root, nodes, meshes);
            this.AddSkins(nodes);

            return model;
        }
    }

    /// <summary>
    /// Reads one mesh of a node.
    /// </summary>
    /// <param name="sceneName">The name of the scene. If null, the default scene is used.</param>
    /// <param name="nodeName">The name of the node. If null, the scene root is used.</param>
    /// <param name="index">The index of the mesh in the node, for nodes that have more than one.</param>
    /// <returns>The mesh data.</returns>
    /// <exception cref="KeyNotFoundException">Thrown if the scene or the node is not found.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the node has no mesh.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if the node has no mesh at the given index.</exception>
    /// <exception cref="NotSupportedException">Thrown if the mesh has too many vertices, or if it uses a glTF feature that is not supported.</exception>
    public MeshData ReadMesh(string? sceneName = null, string? nodeName = null, int index = 0)
    {
        lock (this._lock)
        {
            ObjectDisposedException.ThrowIf(this._isDisposed, this);

            GltfNodeInfo node = this.FindNode(sceneName, nodeName);
            if (node.MeshIndex is not int meshIndex)
            {
                throw new InvalidOperationException($"The node {node.Name} has no mesh.");
            }

            var primitives = this._model.Meshes[meshIndex].Primitives;
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, primitives.Length);

            return this.GetPrimitiveData(primitives[index]);
        }
    }

    /// <summary>
    /// Reads an animation.
    /// </summary>
    /// <param name="name">The name of the animation. If null, the first animation is read.</param>
    /// <returns>The animation.</returns>
    /// <exception cref="KeyNotFoundException">Thrown if the animation is not found.</exception>
    /// <exception cref="InvalidOperationException">Thrown if the name is null and the file has no animations.</exception>
    /// <exception cref="NotSupportedException">Thrown if the animation moves something that is not supported, like morph targets.</exception>
    public Animation ReadAnimation(string? name = null)
    {
        lock (this._lock)
        {
            ObjectDisposedException.ThrowIf(this._isDisposed, this);

            if (string.IsNullOrEmpty(name))
            {
                if (this._animationNames.Length == 0)
                {
                    throw new InvalidOperationException("The file has no animations.");
                }

                return this.LoadAnimation(0);
            }

            int index = Array.IndexOf(this._animationNames, name);
            if (index < 0)
            {
                throw new KeyNotFoundException($"Could not find animation with name {name}");
            }

            return this.LoadAnimation(index);
        }
    }

    /// <summary>
    /// Reads all the animations of the file.
    /// </summary>
    /// <returns>The animations, in the order of <see cref="AnimationNames"/>.</returns>
    /// <exception cref="NotSupportedException">Thrown if an animation moves something that is not supported, like morph targets.</exception>
    public IReadOnlyList<Animation> ReadAnimations()
    {
        lock (this._lock)
        {
            ObjectDisposedException.ThrowIf(this._isDisposed, this);

            var animations = new Animation[this._animationNames.Length];
            for (int i = 0; i < animations.Length; i++)
            {
                animations[i] = this.LoadAnimation(i);
            }
            return animations;
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        lock (this._lock)
        {
            this._isDisposed = true;
            Array.Clear(this._buffersCache);
            this._accessorsCache.Clear();
        }
    }

    private GltfNodeInfo FindNode(string? sceneName, string? nodeName)
    {
        GltfNodeInfo scene = string.IsNullOrEmpty(sceneName)
            ? this.Scene
            : Array.Find(this._scenes, s => s.Name == sceneName) ?? throw new KeyNotFoundException($"Could not find scene with name {sceneName}");

        return string.IsNullOrEmpty(nodeName)
            ? scene
            : scene.Find(nodeName) ?? throw new KeyNotFoundException($"Could not find node with name {nodeName}");
    }

    private NodeData CreateModel(GltfNodeInfo node, Dictionary<GltfNodeInfo, NodeData> nodes, Dictionary<int, MeshData[]> meshes)
    {
        var model = new NodeData
        {
            Name = node.Name,
            Position = node.Position,
            Rotation = node.Rotation,
            Scale = node.Scale,
        };
        nodes.Add(node, model);

        if (node.MeshIndex is int meshIndex)
        {
            if (!meshes.TryGetValue(meshIndex, out MeshData[]? primitives))
            {
                primitives = this.GetMeshes(meshIndex);
                meshes.Add(meshIndex, primitives);
            }

            foreach (MeshData primitive in primitives)
            {
                model.Meshes.Add(primitive);
            }
        }

        foreach (GltfNodeInfo child in node.Children)
        {
            model.Children.Add(this.CreateModel(child, nodes, meshes));
        }

        return model;
    }

    private GltfNodeInfo[] CreateNodes()
    {
        var nodes = new GltfNodeInfo[this._model.Nodes?.Length ?? 0];
        for (int i = 0; i < nodes.Length; i++)
        {
            nodes[i] = this.CreateNode(i);
        }

        for (int i = 0; i < nodes.Length; i++)
        {
            foreach (int child in this._model.Nodes![i].Children ?? Array.Empty<int>())
            {
                nodes[i].Add(nodes[child]);
            }
        }

        return nodes;
    }

    private GltfNodeInfo[] CreateScenes()
    {
        var scenes = new GltfNodeInfo[this._model.Scenes?.Length ?? 0];
        for (int i = 0; i < scenes.Length; i++)
        {
            var data = this._model.Scenes![i];
            scenes[i] = new GltfNodeInfo(data.Name ?? "Scene_" + i);

            foreach (int node in data.Nodes ?? Array.Empty<int>())
            {
                scenes[i].Add(this._nodes[node]);
            }
        }

        return scenes;
    }

    private string GetNodeName(int index)
    {
        var data = this._model.Nodes[index];
        return string.IsNullOrWhiteSpace(data.Name) ? "Node_" + index : data.Name;
    }

    private string GetAnimationName(int index)
    {
        var data = this._model.Animations[index];
        return string.IsNullOrWhiteSpace(data.Name) ? "Animation_" + index : data.Name;
    }

    private GltfNodeInfo CreateNode(int index)
    {
        var data = this._model.Nodes[index];

        Vector3 position;
        Quaternion rotation;
        Vector3 scale;

        if (ToMatrix(data.Matrix) != Matrix4x4.Identity)
        {
            Matrix4x4.Decompose(ToMatrix(data.Matrix), out scale, out rotation, out position);
        }
        else
        {
            var rot = data.Rotation;
            var scl = data.Scale;
            var trans = data.Translation;
            scale = new Vector3(scl[0], scl[1], scl[2]);
            rotation = new Quaternion(rot[0], rot[1], rot[2], rot[3]);
            position = new Vector3(trans[0], trans[1], trans[2]);
        }

        return new GltfNodeInfo(this.GetNodeName(index))
        {
            Position = position,
            Rotation = rotation,
            Scale = scale,
            MeshIndex = data.Mesh,
            SkinIndex = data.Mesh.HasValue ? data.Skin : null,
        };
    }

    private static Matrix4x4 ToMatrix(float[] m)
    {
        return new Matrix4x4(
            m[0], m[1], m[2], m[3],
            m[4], m[5], m[6], m[7],
            m[8], m[9], m[10], m[11],
            m[12], m[13], m[14], m[15]
        );
    }

    private Animation LoadAnimation(int index)
    {
        var animationData = this._model.Animations[index];
        List<IChannel> list = new List<IChannel>();

        foreach (var channelData in animationData.Channels)
        {
            var targetIndex = channelData.Target.Node;
            if (!targetIndex.HasValue) continue;

            var targetName = this.GetNodeName(targetIndex.Value);
            var samplerData = animationData.Samplers[channelData.Sampler];
            var input = this.GetAccessor(samplerData.Input).AsFloatArray();
            var output = this.GetAccessor(samplerData.Output);
            var channel = MakeChannel(targetName, channelData.Target.Path, input, output, samplerData.Interpolation);
            list.Add(channel);
        }

        return new Animation(this._animationNames[index], list);
    }

    private static IChannel MakeChannel(string targetName, PathEnum path, float[] input, GltfAccessor output, InterpolationEnum typeEnum)
    {
        var type = ToInterpolationMode(typeEnum);

        if (path == PathEnum.translation)
        {
            return new PositionChannel(targetName, input, output.AsVector3Array(), type);
        }

        if (path == PathEnum.rotation)
        {
            return new RotationChannel(targetName, input, output.AsQuaternionArray(), type);
        }

        if (path == PathEnum.scale)
        {
            return new ScaleChannel(targetName, input, output.AsVector3Array(), type);
        }

        throw new NotSupportedException($"Animations of {path} are not supported.");
    }

    private static InterpolationMode ToInterpolationMode(InterpolationEnum interpolation)
    {
        if (interpolation == InterpolationEnum.STEP)
        {
            return InterpolationMode.Step;
        }

        if (interpolation == InterpolationEnum.CUBICSPLINE)
        {
            return InterpolationMode.CubicSpline;
        }

        return InterpolationMode.Linear;
    }

    private void AddSkins(Dictionary<GltfNodeInfo, NodeData> nodes)
    {
        var skins = new Dictionary<int, SkinData>();
        foreach (var (node, model) in nodes)
        {
            if (node.SkinIndex is not int skinIndex)
            {
                continue;
            }

            if (!skins.TryGetValue(skinIndex, out SkinData? skin))
            {
                skin = this.GetSkin(skinIndex, nodes);
                skins.Add(skinIndex, skin);
            }

            model.Skin = skin;
        }
    }

    private SkinData GetSkin(int index, Dictionary<GltfNodeInfo, NodeData> nodes)
    {
        var data = this._model.Skins[index];

        int? matricesIndex = data.InverseBindMatrices;

        Matrix4x4[] matrices = matricesIndex == null
            ? GltfBufferViewZeroed.Instance.ReadMatrix4x4Array(0, data.Joints.Length)
            : this.GetAccessor(matricesIndex.Value).AsMatrix4x4();

        var joints = new NodeData[data.Joints.Length];
        for (int i = 0; i < joints.Length; i++)
        {
            GltfNodeInfo joint = this._nodes[data.Joints[i]];
            joints[i] = nodes.GetValueOrDefault(joint)
                ?? throw new InvalidOperationException($"The joint {joint.Name} is outside the node that was read.");
        }

        return new SkinData(joints, matrices)
        {
            Root = data.Skeleton.HasValue ? nodes.GetValueOrDefault(this._nodes[data.Skeleton.Value]) : null,
        };
    }

    private MeshData[] GetMeshes(int index)
    {
        var mesh = this._model.Meshes[index];
        var primitives = new MeshData[mesh.Primitives.Length];

        for (int i = 0; i < primitives.Length; i++)
        {
            primitives[i] = this.GetPrimitiveData(mesh.Primitives[i]);
        }

        return primitives;
    }

    private MeshData GetPrimitiveData(glTFLoader.Schema.MeshPrimitive data)
    {
        if (data.Mode != glTFLoader.Schema.MeshPrimitive.ModeEnum.TRIANGLES)
        {
            throw new NotSupportedException($"A mesh in {this._path} is made of {data.Mode}. Only TRIANGLES are supported.");
        }

        var indicesAccessor = data.Indices.HasValue ? this.GetAccessor(data.Indices.Value) : null;
        var attributes = data.Attributes;

        var positionAccessor = this.GetPrimitiveAttributeAccessor(attributes, "POSITION");
        Debug.Assert(positionAccessor != null);
        var positions = positionAccessor.AsVector3Array();
        if (positions.Length > MaxVertices)
        {
            throw new NotSupportedException($"A mesh in {this._path} has {positions.Length} vertices. The maximum is {MaxVertices}.");
        }

        var texCoordAccessor = this.GetPrimitiveAttributeAccessor(attributes, "TEXCOORD_0");
        var texCoords = texCoordAccessor?.AsVector2Array();

        var normalAccessor   = this.GetPrimitiveAttributeAccessor(attributes, "NORMAL");
        var normals = normalAccessor?.AsVector3Array();

        var jointsAccessor   = this.GetPrimitiveAttributeAccessor(attributes, "JOINTS_0");
        var weightsAccessor  = this.GetPrimitiveAttributeAccessor(attributes, "WEIGHTS_0");

        var indices = indicesAccessor == null
            ? MakeFakeIndices(positions.Length)
            : indicesAccessor.AsIndicesArray();

        if (weightsAccessor != null && jointsAccessor != null)
        {
            var joints = jointsAccessor.AsUShort4Array();
            var weights = weightsAccessor.AsVector4Array();
            return new SkinnedMeshData(indices, positions, normals, texCoords, joints, weights);
        }
        else
        {
            return new BasicMeshData(indices, positions, normals, texCoords);
        }
    }

    private GltfAccessor? GetPrimitiveAttributeAccessor(Dictionary<string, int> attributes, string name)
    {
        if (attributes.TryGetValue(name, out int attributeId))
        {
            return this.GetAccessor(attributeId);
        }
        return null;
    }

    private GltfAccessor GetAccessor(int index)
    {
        if (!this._accessorsCache.TryGetValue(index, out GltfAccessor? accessor))
        {
            var data = this._model.Accessors[index];
            if (data.Sparse != null)
            {
                throw new NotSupportedException($"{this._path} has sparse data. It is not supported.");
            }

            var bufferView = this.GetBufferView(data.BufferView);
            accessor = new GltfAccessor(bufferView, data.ByteOffset, data.Count, data.ComponentType, data.Type, data.Normalized);
            this._accessorsCache.Add(index, accessor);
        }

        return accessor;
    }

    private GltfBuffer GetBuffer(int index)
    {
        GltfBuffer? buffer = this._buffersCache[index];
        if (buffer != null) return buffer;

        var bytes = this._model.LoadBinaryBuffer(index, this._path);
        buffer = new GltfBuffer(bytes);
        this._buffersCache[index] = buffer;
        return buffer;
    }

    private IGltfBufferView GetBufferView(int? index)
    {
        if (!index.HasValue) return GltfBufferViewZeroed.Instance;

        var data = this._model.BufferViews[index.Value];
        var buffer = this.GetBuffer(data.Buffer);

        return new GltfBufferView(buffer, data.ByteOffset, data.ByteStride);
    }

    private static ushort[] MakeFakeIndices(int count)
    {
        var arr = new ushort[count];
        for (int i = 0; i < count; i++)
        {
            arr[i] = (ushort)i;
        }
        return arr;
    }

}
