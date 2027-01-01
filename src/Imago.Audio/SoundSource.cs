using System;
using System.Numerics;
using Imago.Audio.Playback;

namespace Imago.Audio;

/// <summary>
/// Plays one sound that can change while it plays, like music or the sound of a fire.
/// </summary>
/// <remarks>
/// Create one with <see cref="AudioManager.CreateSource"/>. A source that is playing continues even if nothing uses it. Stop it or dispose it when it is not needed anymore.
/// </remarks>
public sealed class SoundSource : IDisposable
{
    /// <summary>
    /// Occurs when the sound reaches its end. It does not occur when the sound loops or is stopped.
    /// </summary>
    public event EventHandler? Ended;

    /// <summary>
    /// Gets the sound.
    /// </summary>
    public Sound Sound => this._voice.Sound;

    /// <summary>
    /// Gets the group of the sound.
    /// </summary>
    public SoundGroup Group => this._voice.Group;

    /// <summary>
    /// Gets or sets a value indicating whether the sound starts again when it ends. A change is used the next time the sound
    /// starts.
    /// </summary>
    public bool IsLooping { get; set; }

    /// <summary>
    /// Gets a value indicating whether the sound has started and has not ended. It is also true while the sound is paused.
    /// </summary>
    public bool IsPlaying => this._voice.IsActive;

    /// <summary>
    /// Gets a value indicating whether this source was paused. It does not look at the group.
    /// </summary>
    public bool IsPaused => this._voice.IsPaused;

    /// <summary>
    /// Gets or sets the volume. 0 is silence, and 1 is the volume of the file.
    /// </summary>
    public float Volume
    {
        get => this._voice.Volume;
        set => this._voice.Volume = value;
    }

    /// <summary>
    /// Gets or sets the pitch, which is also the speed: 2 is one octave higher and two times faster. It is limited to the range from 0.25 to 4.
    /// </summary>
    public float Pitch
    {
        get => this._voice.Pitch;
        set => this._voice.Pitch = value;
    }

    /// <summary>
    /// Gets or sets the frequency, in hertz, where the high tones are cut, or null to keep them all.
    /// </summary>
    public float? LowPass
    {
        get => this._voice.LowPass;
        set => this._voice.LowPass = value;
    }

    /// <summary>
    /// Gets or sets the position in the world, or null to hear the sound with the same volume everywhere.
    /// </summary>
    public Vector3? Position
    {
        get => this._voice.Position;
        set => this._voice.Position = value;
    }

    /// <summary>
    /// Gets or sets the distance where the sound starts to get quieter. Only used with a position.
    /// </summary>
    public float MinDistance
    {
        get => this._voice.MinDistance;
        set => this._voice.MinDistance = value;
    }

    /// <summary>
    /// Gets or sets the distance where the sound can't be heard anymore. Only used with a position.
    /// </summary>
    public float MaxDistance
    {
        get => this._voice.MaxDistance;
        set => this._voice.MaxDistance = value;
    }

    /// <summary>
    /// Gets or sets the current time of the sound, in seconds. It is zero when the sound is not playing, and then the setter does nothing.
    /// </summary>
    public float CurrentTime
    {
        get => this._voice.CurrentTime;
        set => this._voice.CurrentTime = value;
    }

    private readonly AudioManager _audio;

    private readonly SoundVoice _voice;

    internal SoundSource(AudioManager audio, Sound sound, in SoundOptions options)
    {
        this._audio = audio;
        this._voice = new SoundVoice(audio, this);
        this._voice.Configure(sound, options, null);
    }

    /// <summary>
    /// Plays the sound from the start. If it is already playing, it starts again.
    /// </summary>
    /// <param name="fadeIn">The time it takes to reach the full volume, in seconds.</param>
    public void Play(float fadeIn = 0f)
    {
        this._audio.Start(this._voice, this.IsLooping, fadeIn);
    }

    /// <summary>
    /// Stops the sound.
    /// </summary>
    /// <param name="fadeOut">The time it takes to become silent, in seconds.</param>
    public void Stop(float fadeOut = 0f)
    {
        this._voice.Stop(fadeOut);
    }

    /// <summary>
    /// Pauses the sound. Does nothing if it is not playing.
    /// </summary>
    public void Pause()
    {
        this._voice.IsPaused = this._voice.IsActive;
    }

    /// <summary>
    /// Continues the sound from the point where it was paused.
    /// </summary>
    public void Resume()
    {
        this._voice.IsPaused = false;
    }

    /// <summary>
    /// Stops the sound.
    /// </summary>
    public void Dispose()
    {
        this.Stop();
    }

    internal void NotifyEnded()
    {
        this.Ended?.Invoke(this, EventArgs.Empty);
    }
}
