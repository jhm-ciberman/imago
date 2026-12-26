using System;
using System.IO;
using glTFLoader;
using Imago.Graphics3D.Meshes;

namespace Imago.Gltf;

/// <summary>
/// Saves models as glTF 2.0 binary files. It does not use the GPU.
/// </summary>
/// <remarks>
/// Files have no materials, no textures and no animations. The light of a <see cref="LitMeshData"/> is not saved.
/// </remarks>
public static class GltfWriter
{
    /// <summary>
    /// Saves a model as a .glb file. If the file exists, it is replaced.
    /// </summary>
    /// <param name="root">The root node of the model. A root that only groups other nodes becomes the scene of the file.</param>
    /// <param name="path">The path of the file.</param>
    /// <exception cref="ArgumentException">Thrown if the model has no meshes, if a mesh has no triangles or has arrays of different sizes, or if a skin does not have one matrix for each joint.</exception>
    /// <exception cref="InvalidOperationException">Thrown if a skin uses a joint that is not part of the model, or if a node is in the model more than once.</exception>
    public static void Write(NodeData root, string path)
    {
        var builder = new GltfBuilder(root);

        // The file is only opened when everything else worked, so an error does not break an existing file.
        using var stream = new MemoryStream();
        Interface.SaveBinaryModel(builder.Model, builder.Buffer, stream);
        File.WriteAllBytes(path, stream.ToArray());
    }
}
