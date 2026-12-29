using Imago.Support.Assets;
using Imago.Textures;

namespace Imago.Assets.Loaders;

internal sealed class TextureLoader : IAssetLoader<Texture>
{
    private readonly AssetManager _assets;

    public TextureLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return uri.Scheme == AssetUri.FileScheme;
    }

    public Texture Load(AssetUri uri)
    {
        return ImageTexture.Load(this._assets.GetFilePath(uri), srgb: uri.GetBool("srgb") ?? true);
    }
}
