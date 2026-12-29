using Imago.Support.Assets;

namespace Imago.Assets;

/// <summary>
/// Loads one type of asset. Register it as a service to use it.
/// </summary>
/// <remarks>
/// If many loaders support the same asset, the last one registered is used.
/// </remarks>
/// <typeparam name="T">The type of the asset.</typeparam>
public interface IAssetLoader<T> where T : class
{
    /// <summary>
    /// Checks if this loader supports an asset.
    /// </summary>
    /// <param name="uri">The URI of the asset.</param>
    /// <returns>True if the loader supports the asset, false otherwise.</returns>
    public bool CanLoad(AssetUri uri);

    /// <summary>
    /// Loads an asset. It can be called from many threads at the same time.
    /// </summary>
    /// <param name="uri">The URI of the asset.</param>
    /// <returns>The new asset.</returns>
    public T Load(AssetUri uri);
}
