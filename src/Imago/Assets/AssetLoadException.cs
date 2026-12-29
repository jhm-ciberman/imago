using System;
using Imago.Support.Assets;

namespace Imago.Assets;

/// <summary>
/// The error of an asset that can't be loaded.
/// </summary>
public class AssetLoadException : Exception
{
    /// <summary>
    /// Gets the URI of the asset.
    /// </summary>
    public AssetUri Uri { get; }

    /// <summary>
    /// Gets the type of the asset.
    /// </summary>
    public Type AssetType { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetLoadException"/> class.
    /// </summary>
    /// <param name="uri">The URI of the asset.</param>
    /// <param name="assetType">The type of the asset.</param>
    /// <param name="message">The message that describes the error.</param>
    /// <param name="innerException">The error that stopped the loading, or null if there is none.</param>
    public AssetLoadException(AssetUri uri, Type assetType, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        this.Uri = uri;
        this.AssetType = assetType;
    }

    /// <summary>
    /// Creates the error of an asset that no loader supports.
    /// </summary>
    /// <param name="uri">The URI of the asset.</param>
    /// <param name="assetType">The type of the asset.</param>
    /// <returns>The error.</returns>
    internal static AssetLoadException NoLoader(AssetUri uri, Type assetType)
    {
        return new AssetLoadException(
            uri,
            assetType,
            $"No loader supports '{uri}' as {assetType.Name}. Check that the application has the module for this kind of asset."
        );
    }
}
