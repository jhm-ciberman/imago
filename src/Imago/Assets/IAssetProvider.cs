using System.Collections.Generic;
using Imago.Support.Assets;

namespace Imago.Assets;

/// <summary>
/// Gives access to the assets that are already loaded. It can be used from any thread.
/// </summary>
public interface IAssetProvider
{
    /// <summary>
    /// Gets an asset that is already loaded. It never loads the asset.
    /// </summary>
    /// <typeparam name="T">The type of the asset.</typeparam>
    /// <param name="uri">The URI of the asset.</param>
    /// <returns>The asset.</returns>
    /// <exception cref="KeyNotFoundException">Thrown if the asset is not loaded with this type.</exception>
    public T Get<T>(AssetUri uri) where T : class;
}
