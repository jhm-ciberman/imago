using Imago.Assets;
using Imago.Support.Assets;

namespace Imago.Audio;

internal sealed class SoundLoader : IAssetLoader<Sound>
{
    private readonly AssetManager _assets;

    public SoundLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return uri.HasFileExtension(".ogg", ".wav", ".mp3", ".flac", ".opus");
    }

    public Sound Load(AssetUri uri)
    {
        string path = this._assets.GetFilePath(uri);
        if (uri.GetBool("stream") == true)
        {
            return Sound.Stream(path);
        }

        return Sound.Load(path, isMono: uri.GetBool("mono") ?? false);
    }
}
