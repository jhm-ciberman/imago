using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using Imago.Support.Assets;
using Microsoft.Extensions.DependencyInjection;

namespace Imago.Assets;

/// <summary>
/// Loads assets and keeps them in memory. It can be used from any thread.
/// </summary>
public sealed class AssetManager : IDisposable
{
    private readonly IServiceProvider _services;

    private readonly string _rootPath;

    private readonly ConcurrentDictionary<AssetUri, ConcurrentDictionary<Type, Lazy<object>>> _loadedAssets = new();

    private readonly ConcurrentDictionary<AssetUri, object> _registeredAssets = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetManager"/> class.
    /// </summary>
    /// <param name="services">The services that contain the asset loaders.</param>
    /// <param name="rootPath">The folder that relative paths start from. If empty, they start from the working directory.</param>
    internal AssetManager(IServiceProvider services, string rootPath)
    {
        this._services = services;
        this._rootPath = rootPath;
    }

    /// <summary>
    /// Gets an asset. The first call loads it. The next calls return the same object.
    /// </summary>
    /// <remarks>
    /// The manager owns the asset. Do not dispose it.
    /// </remarks>
    /// <typeparam name="T">The type of the asset.</typeparam>
    /// <param name="uri">The URI of the asset.</param>
    /// <returns>The asset.</returns>
    /// <exception cref="AssetLoadException">Thrown if no loader supports the asset, or if the loader fails.</exception>
    public T Load<T>(AssetUri uri) where T : class
    {
        return this.TryGet<T>(uri, out var asset) ? asset : this.LoadOnce<T>(uri);
    }

    /// <summary>
    /// Gets an asset that is already loaded. It never loads the asset.
    /// </summary>
    /// <typeparam name="T">The type of the asset.</typeparam>
    /// <param name="uri">The URI of the asset.</param>
    /// <returns>The asset.</returns>
    /// <exception cref="KeyNotFoundException">Thrown if the asset is not loaded with this type.</exception>
    public T Get<T>(AssetUri uri) where T : class
    {
        return this.TryGet<T>(uri, out var asset)
            ? asset
            : throw new KeyNotFoundException($"The asset '{uri}' is not loaded as {typeof(T).Name}.");
    }

    /// <summary>
    /// Adds an asset that was created in code, so it can be used like a loaded asset.
    /// </summary>
    /// <remarks>
    /// The manager owns the asset. Do not dispose it.
    /// </remarks>
    /// <param name="uri">The URI of the asset.</param>
    /// <param name="asset">The asset.</param>
    /// <exception cref="ArgumentException">Thrown if the URI is already in use.</exception>
    public void Register(AssetUri uri, object asset)
    {
        if (this._loadedAssets.ContainsKey(uri) || !this._registeredAssets.TryAdd(uri, asset))
        {
            throw new ArgumentException($"There is already an asset '{uri}'.", nameof(uri));
        }
    }

    /// <summary>
    /// Checks if an asset is already loaded or has a loader. It does not check that the file exists.
    /// </summary>
    /// <typeparam name="T">The type of the asset.</typeparam>
    /// <param name="uri">The URI of the asset.</param>
    /// <returns>True if the asset is loaded or a loader supports it, false otherwise.</returns>
    public bool CanLoad<T>(AssetUri uri) where T : class
    {
        return this.TryGet<T>(uri, out _) || this.FindLoader<T>(uri) != null;
    }

    /// <summary>
    /// Creates an empty batch, to load many assets together.
    /// </summary>
    /// <returns>The new batch.</returns>
    public AssetBatch CreateBatch()
    {
        return new AssetBatch(this);
    }

    /// <summary>
    /// Gets the path on disk of the file of an asset.
    /// </summary>
    /// <param name="uri">The URI of the asset.</param>
    /// <returns>The path of the file.</returns>
    /// <exception cref="ArgumentException">Thrown if the URI is not a file.</exception>
    public string GetFilePath(AssetUri uri)
    {
        if (uri.Scheme != AssetUri.FileScheme)
        {
            throw new ArgumentException($"The asset '{uri}' is not a file.", nameof(uri));
        }

        return Path.Combine(this._rootPath, uri.Path);
    }

    /// <summary>
    /// Disposes all the loaded and registered assets.
    /// </summary>
    public void Dispose()
    {
        var loadedAssets = this._loadedAssets.Values
            .SelectMany(assetsByType => assetsByType.Values)
            .Where(asset => asset.IsValueCreated)
            .Select(asset => asset.Value);

        foreach (var disposable in loadedAssets.Concat(this._registeredAssets.Values).OfType<IDisposable>())
        {
            disposable.Dispose();
        }

        this._loadedAssets.Clear();
        this._registeredAssets.Clear();
    }

    /// <summary>
    /// Throws if an asset is not loaded and has no loader.
    /// </summary>
    /// <typeparam name="T">The type of the asset.</typeparam>
    /// <param name="uri">The URI of the asset.</param>
    /// <exception cref="AssetLoadException">Thrown if the asset is not loaded and no loader supports it.</exception>
    internal void ThrowIfCannotLoad<T>(AssetUri uri) where T : class
    {
        if (!this.CanLoad<T>(uri))
        {
            throw AssetLoadException.NoLoader(uri, typeof(T));
        }
    }

    private bool TryGet<T>(AssetUri uri, [NotNullWhen(true)] out T? asset) where T : class
    {
        if (this._registeredAssets.TryGetValue(uri, out var registeredAsset) && registeredAsset is T typedAsset)
        {
            asset = typedAsset;
            return true;
        }

        if (this._loadedAssets.TryGetValue(uri, out var assetsByType)
            && assetsByType.TryGetValue(typeof(T), out var loadedAsset)
            && loadedAsset.IsValueCreated)
        {
            asset = (T)loadedAsset.Value;
            return true;
        }

        asset = null;
        return false;
    }

    private T LoadOnce<T>(AssetUri uri) where T : class
    {
        var assetsByType = this._loadedAssets.GetOrAdd(uri, _ => new ConcurrentDictionary<Type, Lazy<object>>());

        // Two threads can get here with the same URI. The lazy value makes sure that only one of them loads the asset.
        var asset = assetsByType.GetOrAdd(typeof(T), new Lazy<object>(() => this.LoadWithLoader<T>(uri)));

        return (T)asset.Value;
    }

    private IAssetLoader<T>? FindLoader<T>(AssetUri uri) where T : class
    {
        return this._services.GetServices<IAssetLoader<T>>().LastOrDefault(loader => loader.CanLoad(uri));
    }

    private T LoadWithLoader<T>(AssetUri uri) where T : class
    {
        var loader = this.FindLoader<T>(uri) ?? throw AssetLoadException.NoLoader(uri, typeof(T));

        try
        {
            return loader.Load(uri);
        }
        catch (Exception e) when (e is not AssetLoadException)
        {
            throw new AssetLoadException(uri, typeof(T), $"Could not load '{uri}' as {typeof(T).Name}. {e.Message}", e);
        }
    }
}
