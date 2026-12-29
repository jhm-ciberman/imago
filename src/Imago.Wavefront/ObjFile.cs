using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Imago.Graphics3D.Meshes;

namespace Imago.Wavefront;

/// <summary>
/// An open Wavefront OBJ file. Gives access to its models and meshes. It does not use the GPU.
/// </summary>
/// <remarks>
/// The results keep working after the file is disposed.
/// </remarks>
public sealed class ObjFile : IDisposable
{
    /// <summary>
    /// Gets the names of all the groups in the file.
    /// </summary>
    public IReadOnlyList<string> GroupNames => this._groupNames;

    private const int MaxVertices = ushort.MaxValue + 1;

    private readonly string _path;
    private readonly List<Vector3> _positions = new List<Vector3>();
    private readonly List<Vector3> _normals = new List<Vector3>();
    private readonly List<Vector2> _texCoords = new List<Vector2>();
    private readonly Dictionary<string, List<(int positionIndex, int? texCoordIndex, int? normalIndex)>> _groups = new Dictionary<string, List<(int, int?, int?)>>();
    private readonly List<string> _groupNames = new List<string>();
    private string _currentGroup = "default";
    private bool _isDisposed;

    /// <summary>
    /// Initializes a new instance of the <see cref="ObjFile"/> class.
    /// </summary>
    /// <param name="path">The path to the OBJ file.</param>
    public ObjFile(string path)
    {
        this._path = path;

        using (var reader = new StreamReader(path))
        {
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                this.ProcessLine(line);
            }
        }
    }

    /// <summary>
    /// Reads the whole file, or a single group.
    /// </summary>
    /// <param name="groupName">The name of the group to read. If null, all the groups are read.</param>
    /// <returns>The root node of the model. Each group is a child node, unless only one group is read.</returns>
    /// <exception cref="KeyNotFoundException">Thrown if the group is not found.</exception>
    /// <exception cref="NotSupportedException">Thrown if a group has too many vertices.</exception>
    public NodeData ReadModel(string? groupName = null)
    {
        ObjectDisposedException.ThrowIf(this._isDisposed, this);

        if (groupName != null)
        {
            return this._groups.ContainsKey(groupName)
                ? this.CreateNode(groupName)
                : throw new KeyNotFoundException($"Could not find group with name {groupName}");
        }

        var model = new NodeData { Name = "OBJ_Root" };
        foreach (string name in this._groupNames)
        {
            model.Children.Add(this.CreateNode(name));
        }

        return model;
    }

    /// <summary>
    /// Reads the mesh of a group.
    /// </summary>
    /// <param name="groupName">The name of the group.</param>
    /// <returns>The mesh data, or null if the group is not found.</returns>
    /// <exception cref="NotSupportedException">Thrown if the group has too many vertices.</exception>
    public MeshData? ReadMesh(string groupName)
    {
        ObjectDisposedException.ThrowIf(this._isDisposed, this);

        if (this._groups.TryGetValue(groupName, out var groupData))
        {
            return this.CreateMesh(groupData);
        }

        return null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        this._isDisposed = true;
        this._positions.Clear();
        this._normals.Clear();
        this._texCoords.Clear();
        this._groups.Clear();
    }

    private void ProcessLine(string line)
    {
        line = line.Trim();
        if (string.IsNullOrEmpty(line) || line.StartsWith('#')) return;

        string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        var args = new Span<string>(parts, 1, parts.Length - 1);

        switch (parts[0])
        {
            case "v":
                this._positions.Add(ParseVector3(args));
                break;
            case "vn":
                this._normals.Add(ParseVector3(args));
                break;
            case "vt":
                var texCoord = ParseVector2(args);
                this._texCoords.Add(new Vector2(texCoord.X, 1f - texCoord.Y));
                break;
            case "f":
                this.ProcessFace(args);
                break;
            case "g":
            case "o":
                var group = args.Length > 0 ? args[0] : "unnamed_" + this._groups.Count;
                this.ProcessGroup(group);
                break;
            case "usemtl":
            case "mtllib":
                break; // Ignored. Materials should be defined by code.
            case "s":
                break; // Ignored. Smoothing groups are not supported. Just use normals.
            default:
#if DEBUG
                throw new NotSupportedException($"Unsupported OBJ directive '{parts[0]}' on line: {line}");
#else
                break;
#endif
        }
    }

    private void ProcessGroup(string groupName)
    {
        this._currentGroup = groupName;
        if (!this._groups.ContainsKey(this._currentGroup))
        {
            this._groups[this._currentGroup] = new List<(int, int?, int?)>();
            this._groupNames.Add(this._currentGroup);
        }
    }

    private static Vector3 ParseVector3(Span<string> args)
    {
        return new Vector3(
            float.Parse(args[0], CultureInfo.InvariantCulture),
            float.Parse(args[1], CultureInfo.InvariantCulture),
            float.Parse(args[2], CultureInfo.InvariantCulture)
        );
    }

    private static Vector2 ParseVector2(Span<string> args)
    {
        return new Vector2(
            float.Parse(args[0], CultureInfo.InvariantCulture),
            float.Parse(args[1], CultureInfo.InvariantCulture)
        );
    }

    private void ProcessFace(Span<string> args)
    {
        if (args.Length < 3) throw new InvalidOperationException("Face must have at least 3 vertices.");
        if (args.Length > 3) args = TriangulateFace(args);

        this.ProcessGroup(this._currentGroup);

        for (int i = 0; i < args.Length; i++)
        {
            string[] vertexData = args[i].Split('/');

            int positionIndex = ParseIndex(vertexData[0], this._positions.Count);
            int? texCoordIndex = ParseOptionalIndex(vertexData, 1, this._texCoords.Count);
            int? normalIndex = ParseOptionalIndex(vertexData, 2, this._normals.Count);

            this._groups[this._currentGroup].Add((positionIndex, texCoordIndex, normalIndex));
        }
    }

    private static int? ParseOptionalIndex(string[] vertexData, int part, int count)
    {
        if (part >= vertexData.Length || vertexData[part].Length == 0) return null;

        return ParseIndex(vertexData[part], count);
    }

    private static int ParseIndex(string text, int count)
    {
        // Indices start at 1. A negative index counts back from the last item read so far.
        int index = int.Parse(text, CultureInfo.InvariantCulture);
        return index < 0 ? count + index : index - 1;
    }

    private static Span<string> TriangulateFace(Span<string> args)
    {
        // Triangulate the face by creating a triangle fan.
        int size = (args.Length - 2) * 3;
        var result = new string[size];

        result[0] = args[0];
        result[1] = args[1];
        result[2] = args[2];
        int j = 3;
        for (int i = 3; i < args.Length; i++)
        {
            result[j++] = args[0];
            result[j++] = args[i - 1];
            result[j++] = args[i];
        }

        return result;
    }

    private NodeData CreateNode(string groupName)
    {
        var node = new NodeData { Name = groupName };
        var groupData = this._groups[groupName];
        if (groupData.Count > 0)
        {
            node.Meshes.Add(this.CreateMesh(groupData));
        }

        return node;
    }

    private MeshData CreateMesh(List<(int positionIndex, int? texCoordIndex, int? normalIndex)> groupData)
    {
        var uniqueVertices = new Dictionary<(int, int?, int?), int>();
        var positions = new List<Vector3>();
        var texCoords = new List<Vector2>();
        var normals = new List<Vector3?>();
        var indices = new List<int>();

        foreach (var vertex in groupData)
        {
            if (!uniqueVertices.TryGetValue(vertex, out int index))
            {
                index = positions.Count;
                uniqueVertices[vertex] = index;

                positions.Add(this._positions[vertex.positionIndex]);
                texCoords.Add(vertex.texCoordIndex is int texCoordIndex ? this._texCoords[texCoordIndex] : Vector2.Zero);
                normals.Add(vertex.normalIndex is int normalIndex ? this._normals[normalIndex] : null);
            }

            indices.Add(index);
        }

        if (positions.Count > MaxVertices)
        {
            throw new NotSupportedException($"A group in {this._path} has {positions.Count} vertices. The maximum is {MaxVertices}.");
        }

        var mesh = new BasicMeshData(
            indices.Select(i => (ushort)i).ToArray(),
            positions.ToArray(),
            normals: null,
            texCoords.ToArray()
        );

        // Vertices with no normal in the file keep the normal of their triangle.
        for (int i = 0; i < normals.Count; i++)
        {
            mesh.Normals[i] = normals[i] ?? mesh.Normals[i];
        }

        return mesh;
    }
}
