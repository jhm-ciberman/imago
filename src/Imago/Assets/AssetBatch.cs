using System;
using System.Collections.Generic;
using System.Threading;
using Imago.Support.Assets;

namespace Imago.Assets;

/// <summary>
/// The progress of an <see cref="AssetBatch"/> that is loading.
/// </summary>
/// <param name="Loaded">The number of assets that are already loaded.</param>
/// <param name="Total">The number of assets in the batch.</param>
/// <param name="Current">The asset that is loading now, or null when the batch is finished.</param>
public sealed record AssetBatchProgress(int Loaded, int Total, AssetUri? Current)
{
    /// <summary>
    /// Gets the progress, from 0 to 1.
    /// </summary>
    public float Fraction => this.Total == 0 ? 1f : this.Loaded / (float)this.Total;
}

/// <summary>
/// A list of assets to load together, for example in a loading screen.
/// </summary>
public sealed class AssetBatch
{
    private interface IRequest
    {
        public AssetUri Uri { get; }

        public void ThrowIfCannotLoad(AssetManager assets);

        public void Load(AssetManager assets);
    }

    private sealed record Request<T>(AssetUri Uri) : IRequest where T : class
    {
        public void ThrowIfCannotLoad(AssetManager assets)
        {
            assets.ThrowIfCannotLoad<T>(this.Uri);
        }

        public void Load(AssetManager assets)
        {
            assets.Load<T>(this.Uri);
        }
    }

    /// <summary>
    /// Gets the number of assets in the batch.
    /// </summary>
    public int Count => this._requests.Count;

    private readonly AssetManager _assets;

    private readonly List<IRequest> _requests = new();

    private readonly HashSet<IRequest> _uniqueRequests = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetBatch"/> class.
    /// </summary>
    /// <param name="assets">The manager that loads the assets.</param>
    internal AssetBatch(AssetManager assets)
    {
        this._assets = assets;
    }

    /// <summary>
    /// Adds an asset to the batch. An asset that is already in the batch is not added again.
    /// </summary>
    /// <typeparam name="T">The type of the asset.</typeparam>
    /// <param name="uri">The URI of the asset.</param>
    public void Add<T>(AssetUri uri) where T : class
    {
        var request = new Request<T>(uri);
        if (this._uniqueRequests.Add(request))
        {
            this._requests.Add(request);
        }
    }

    /// <summary>
    /// Loads all the assets of the batch. If an asset has no loader, nothing is loaded.
    /// </summary>
    /// <param name="progress">Receives the progress before each asset, and when the batch is finished. It is called on the loading thread.</param>
    /// <param name="cancellationToken">Stops the loading before the next asset.</param>
    /// <exception cref="AssetLoadException">Thrown if an asset can't be loaded.</exception>
    /// <exception cref="OperationCanceledException">Thrown if the loading is canceled.</exception>
    public void Load(IProgress<AssetBatchProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        foreach (var request in this._requests)
        {
            request.ThrowIfCannotLoad(this._assets);
        }

        for (int i = 0; i < this._requests.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var request = this._requests[i];
            progress?.Report(new AssetBatchProgress(i, this._requests.Count, request.Uri));
            request.Load(this._assets);
        }

        progress?.Report(new AssetBatchProgress(this._requests.Count, this._requests.Count, null));
    }
}
