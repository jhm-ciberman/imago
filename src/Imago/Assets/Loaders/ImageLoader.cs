using Imago.Support.Assets;
using OneImage;

namespace Imago.Assets.Loaders;

internal sealed class ImageLoader : IAssetLoader<Image>
{
    private readonly AssetManager _assets;

    public ImageLoader(AssetManager assets)
    {
        this._assets = assets;
    }

    public bool CanLoad(AssetUri uri)
    {
        return uri.Scheme == AssetUri.FileScheme;
    }

    public Image Load(AssetUri uri)
    {
        var image = Image.Load(this._assets.GetFilePath(uri));

        // A loaded image decodes its file again on every read. This one keeps the pixels in memory.
        return Image.FromPixels<Rgba32>(image.ToArray<Rgba32>(), image.Width, image.Height);
    }
}
