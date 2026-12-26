using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using Imago.Graphics3D.Meshes;

namespace Imago.Wavefront;

/// <summary>
/// Saves models as Wavefront OBJ files. It does not use the GPU.
/// </summary>
/// <remarks>
/// OBJ files have no node tree and no transforms, so each mesh is saved as one object with the transforms applied to
/// its vertices. Files have no materials and no skins. The light of a <see cref="LitMeshData"/> is not saved.
/// </remarks>
public sealed class ObjWriter
{
    private readonly TextWriter _writer;
    private readonly Dictionary<string, int> _nameCounts = new Dictionary<string, int>();
    private int _vertexCount;

    private ObjWriter(TextWriter writer)
    {
        this._writer = writer;
    }

    /// <summary>
    /// Saves a model as an .obj file. If the file exists, it is replaced.
    /// </summary>
    /// <remarks>
    /// Each object has the name of its node. Spaces become underscores, and repeated names get a number at the end.
    /// </remarks>
    /// <param name="root">The root node of the model.</param>
    /// <param name="path">The path of the file.</param>
    /// <exception cref="ArgumentException">Thrown if the model has no meshes, or if a mesh has no triangles or has arrays of different sizes.</exception>
    public static void Write(NodeData root, string path)
    {
        // The file is only opened when everything else worked, so an error does not break an existing file.
        using var text = new StringWriter { NewLine = "\n" };
        var writer = new ObjWriter(text);
        writer.WriteNode(root, Matrix4x4.Identity);
        if (writer._vertexCount == 0)
        {
            throw new ArgumentException("The model has no meshes.", nameof(root));
        }

        File.WriteAllText(path, text.ToString());
    }

    private void WriteNode(NodeData node, Matrix4x4 parentMatrix)
    {
        Matrix4x4 matrix = node.LocalMatrix * parentMatrix;
        foreach (MeshData mesh in node.Meshes)
        {
            this.WriteMesh(mesh, matrix, this.GetUniqueName(node.Name));
        }

        foreach (NodeData child in node.Children)
        {
            this.WriteNode(child, matrix);
        }
    }

    private void WriteMesh(MeshData mesh, Matrix4x4 matrix, string name)
    {
        if (mesh.Indices.Length == 0)
        {
            throw new ArgumentException("A mesh of the model has no triangles.");
        }

        mesh.Validate();
        var basic = mesh as BasicMeshData ?? new BasicMeshData(mesh.Indices, mesh.Positions, normals: null, texCoords: null);
        this._writer.WriteLine($"o {name}");

        foreach (Vector3 position in basic.Positions)
        {
            Vector3 p = Vector3.Transform(position, matrix);
            this.WriteLine($"v {p.X} {p.Y} {p.Z}");
        }

        foreach (Vector2 uv in basic.TexCoords)
        {
            this.WriteLine($"vt {uv.X} {1f - uv.Y}");
        }

        Matrix4x4 normalMatrix = GetNormalMatrix(matrix);
        foreach (Vector3 normal in basic.Normals)
        {
            Vector3 n = Vector3.TransformNormal(normal, normalMatrix);
            n = float.IsNormal(n.LengthSquared()) ? Vector3.Normalize(n) : Vector3.UnitY;
            this.WriteLine($"vn {n.X} {n.Y} {n.Z}");
        }

        // A mirrored mesh needs the opposite winding to keep its faces on the same side.
        bool isMirrored = matrix.GetDeterminant() < 0f;
        for (int i = 0; i < basic.Indices.Length; i += 3)
        {
            // OBJ indices start at 1 and count all the vertices of the file.
            int a = this._vertexCount + basic.Indices[i] + 1;
            int b = this._vertexCount + basic.Indices[i + 1] + 1;
            int c = this._vertexCount + basic.Indices[i + 2] + 1;
            if (isMirrored)
            {
                (a, c) = (c, a);
            }

            this._writer.WriteLine($"f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}");
        }

        this._vertexCount += basic.Positions.Length;
    }

    private void WriteLine(FormattableString line)
    {
        this._writer.WriteLine(line.ToString(CultureInfo.InvariantCulture));
    }

    private string GetUniqueName(string nodeName)
    {
        string baseName = nodeName.Length > 0 ? string.Join('_', nodeName.Split((char[]?)null)) : "mesh";
        string name = baseName;
        while (!this._nameCounts.TryAdd(name, 0))
        {
            this._nameCounts[baseName]++;
            name = $"{baseName}_{this._nameCounts[baseName]}";
        }


        return name;
    }

    private static Matrix4x4 GetNormalMatrix(Matrix4x4 matrix)
    {
        return Matrix4x4.Invert(matrix, out Matrix4x4 inverse) ? Matrix4x4.Transpose(inverse) : matrix;
    }
}
