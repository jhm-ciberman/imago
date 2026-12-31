using System;
using System.Collections.Generic;

namespace Imago.Graphics3D.Rendering.Passes.Shadows;

/// <summary>
/// Keeps one shadow map texture for each size and cascade count that the scenes use.
/// </summary>
internal class ShadowMapTexturePool : IDisposable
{
    private readonly List<ShadowMapTexture> _textures = new();

    private readonly HashSet<ShadowMapTexture> _usedTextures = new();

    /// <summary>
    /// Gets a texture with the given size and cascade count. Scenes that ask for the same values share the texture.
    /// </summary>
    /// <param name="size">The width and height of the texture, in pixels.</param>
    /// <param name="cascadesCount">The number of cascades.</param>
    /// <returns>The texture. It is valid at least until the next call to <see cref="DisposeUnused"/>.</returns>
    public ShadowMapTexture Get(uint size, uint cascadesCount)
    {
        var texture = this.Find(size, cascadesCount);
        if (texture == null)
        {
            texture = new ShadowMapTexture(size, cascadesCount);
            this._textures.Add(texture);
        }

        this._usedTextures.Add(texture);
        return texture;
    }

    /// <summary>
    /// Disposes the textures that nobody asked for since the last call.
    /// </summary>
    /// <remarks>
    /// Must be called when the GPU has finished all the submitted work.
    /// </remarks>
    public void DisposeUnused()
    {
        for (int i = this._textures.Count - 1; i >= 0; i--)
        {
            var texture = this._textures[i];
            if (!this._usedTextures.Contains(texture))
            {
                this._textures.RemoveAt(i);
                texture.Dispose();
            }
        }

        this._usedTextures.Clear();
    }

    public void Dispose()
    {
        foreach (var texture in this._textures)
        {
            texture.Dispose();
        }

        this._textures.Clear();
        this._usedTextures.Clear();
    }

    private ShadowMapTexture? Find(uint size, uint cascadesCount)
    {
        foreach (var texture in this._textures)
        {
            if (texture.Size == size && texture.CascadesCount == cascadesCount)
            {
                return texture;
            }
        }

        return null;
    }
}
