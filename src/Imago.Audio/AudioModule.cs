using System;
using CommunityToolkit.Diagnostics;
using Imago.Assets;
using Imago.Metrics;
using Microsoft.Extensions.DependencyInjection;

namespace Imago.Audio;

/// <summary>
/// Adds the <see cref="AudioManager"/> and the loader of sound files.
/// </summary>
/// <remarks>
/// When the window of the application is hidden, like in most scenarios, the sounds play without being heard.
/// </remarks>
public sealed class AudioModule : Module
{
    private int _maxVoices = 64;

    private int _latency = 30;

    private AudioManager _audio = null!;

    private AudioMetrics _metrics = null!;

    private long _gapCount;

    /// <summary>
    /// Sets how many sounds can be heard at the same time. The default is 64.
    /// </summary>
    /// <param name="maxVoices">The number of sounds.</param>
    /// <returns>This module.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if the number is not between 1 and 4096.</exception>
    public AudioModule WithMaxVoices(int maxVoices)
    {
        Guard.IsBetweenOrEqualTo(maxVoices, 1, 4096);
        this._maxVoices = maxVoices;
        return this;
    }

    /// <summary>
    /// Sets how much sound is prepared before it is heard. The default is 30 milliseconds.
    /// </summary>
    /// <remarks>
    /// With a low value, sounds start sooner. With a high value, a long garbage collection does not cut the sound.
    /// </remarks>
    /// <param name="milliseconds">The time in milliseconds.</param>
    /// <returns>This module.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Thrown if the time is not between 5 and 500.</exception>
    public AudioModule WithLatency(int milliseconds)
    {
        Guard.IsBetweenOrEqualTo(milliseconds, 5, 500);
        this._latency = milliseconds;
        return this;
    }

    /// <inheritdoc />
    public override void Register(IServiceCollection services)
    {
        services.AddSingleton<IAssetLoader<Sound>, SoundLoader>();
        services.AddSingleton(sp => new AudioManager(
            this._maxVoices,
            this._latency,
            isSilent: sp.GetRequiredService<Application>().IsHeadless
        ));
    }

    /// <inheritdoc />
    public override void Boot(Application app)
    {
        this._audio = app.Services.GetRequiredService<AudioManager>();
        this._metrics = app.Metrics.Add(new AudioMetrics());

        app.Metrics.Layout
            .Time("Audio", this._metrics.UpdateTime)
            .Count("Sounds", this._metrics.PlayingSoundCount)
            .Rate("Sound gaps", this._metrics.GapCount);

        // The ticker runs this after the frame of the application, when the camera and the objects are in their place.
        app.Ticker.Ticked += this.Ticker_Ticked;
    }

    private void Ticker_Ticked(object? sender, TickedEventArgs e)
    {
        using (this._metrics.UpdateTime.StartTimer())
        {
            this._audio.Update((float)e.DeltaTime);
        }

        long gapCount = this._audio.Output.GapCount;
        this._metrics.PlayingSoundCount.Add(this._audio.PlayingSoundCount);
        this._metrics.GapCount.Add((int)(gapCount - this._gapCount));
        this._gapCount = gapCount;
    }
}

/// <summary>
/// Provides the audio extensions for the core types.
/// </summary>
public static class AudioExtensions
{
    extension(Application app)
    {
        /// <summary>
        /// Gets the audio manager.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown if the application has no <see cref="AudioModule"/>.</exception>
        public AudioManager Audio => app.Services.GetRequiredService<AudioManager>();
    }

    extension(FrameMetrics metrics)
    {
        /// <summary>
        /// Gets the metrics of the sounds.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown if the application has no <see cref="AudioModule"/>.</exception>
        public AudioMetrics Audio => metrics.Group<AudioMetrics>();
    }
}
