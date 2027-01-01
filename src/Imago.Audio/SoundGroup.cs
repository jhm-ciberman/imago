using System;
using OneAudio;

namespace Imago.Audio;

/// <summary>
/// The echo of a room.
/// </summary>
public sealed record Reverb
{
    /// <summary>
    /// Gets the size of the room, from 0 to 1.
    /// </summary>
    public float RoomSize { get; init; } = 0.5f;

    /// <summary>
    /// Gets how long the echo lasts, in seconds, from 0.05 to 30.
    /// </summary>
    public float Duration { get; init; } = 1.5f;

    /// <summary>
    /// Gets how much the room absorbs the high tones, from 0 to 1. Stone is low, and a room with carpets is high.
    /// </summary>
    public float Damping { get; init; } = 0.4f;

    /// <summary>
    /// Gets the volume of the echo, from 0 to 4.
    /// </summary>
    public float Volume { get; init; } = 0.25f;
}

/// <summary>
/// Makes a group quieter while another group is loud, like music while a character talks.
/// </summary>
public sealed record Ducking
{
    /// <summary>
    /// Gets the group that is listened to.
    /// </summary>
    public SoundGroup Trigger { get; }

    /// <summary>
    /// Gets the volume that is left while the other group is loud, from 0 to 1.
    /// </summary>
    public float Volume { get; init; } = 0.3f;

    /// <summary>
    /// Gets how loud the other group must be, from 0 to 1.
    /// </summary>
    public float Threshold { get; init; } = 0.03f;

    /// <summary>
    /// Gets the time the volume takes to go down, in seconds.
    /// </summary>
    public float FadeOut { get; init; } = 0.05f;

    /// <summary>
    /// Gets the time the volume takes to come back, in seconds.
    /// </summary>
    public float FadeIn { get; init; } = 0.5f;

    /// <summary>
    /// Initializes a new instance of the <see cref="Ducking"/> class.
    /// </summary>
    /// <param name="trigger">The group that is listened to.</param>
    public Ducking(SoundGroup trigger)
    {
        this.Trigger = trigger;
    }
}

/// <summary>
/// A group of sounds that share their volume, effects and pause. A group can be inside another group.
/// </summary>
/// <remarks>
/// Create one with <see cref="AudioManager.CreateGroup"/>.
/// </remarks>
public sealed class SoundGroup
{
    private const float MinVolumeForDecibels = 0.001f;

    /// <summary>
    /// Gets the group that contains this one, or null for <see cref="AudioManager.Master"/>.
    /// </summary>
    public SoundGroup? Parent { get; }

    /// <summary>
    /// Gets or sets the volume. 0 is silence, and 1 does not change the sounds.
    /// </summary>
    public float Volume
    {
        get => this._volume;
        set
        {
            if (this._volume == value) return;
            this._volume = value;
            this._mixer.SetBusGain(this.Index, value);
        }
    }

    /// <summary>
    /// Gets or sets a value indicating whether the group is silent. The sounds continue, and the volume does not change.
    /// </summary>
    public bool IsMuted
    {
        get => this._isMuted;
        set
        {
            if (this._isMuted == value) return;
            this._isMuted = value;
            this._mixer.SetBusMute(this.Index, value);
        }
    }

    /// <summary>
    /// Gets a value indicating whether this group was paused. It does not look at the groups that contain it.
    /// </summary>
    public bool IsPaused { get; private set; }

    /// <summary>
    /// Gets or sets the frequency, in hertz, where the high tones are cut, or null to keep them all.
    /// </summary>
    public float? LowPass
    {
        get => this._lowPass;
        set
        {
            if (this._lowPass == value) return;
            this._lowPass = value;

            if (value is float cutoff)
            {
                this._mixer.SetBusFilter(this.Index, FilterType.LowPass, cutoff);
            }
            else
            {
                this._mixer.ClearBusFilter(this.Index, FilterType.LowPass);
            }
        }
    }

    /// <summary>
    /// Gets or sets the echo, or null for no echo.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown if 4 other groups already have an echo.</exception>
    public Reverb? Reverb
    {
        get => this._reverb;
        set
        {
            if (this._reverb == value) return;

            if (value is Reverb reverb)
            {
                this._mixer.SetBusReverb(this.Index, new ReverbSettings
                {
                    RoomSize = reverb.RoomSize,
                    DecaySeconds = reverb.Duration,
                    Damping = reverb.Damping,
                    Wet = reverb.Volume,
                });
            }
            else
            {
                this._mixer.ClearBusReverb(this.Index);
            }

            this._reverb = value;
        }
    }

    /// <summary>
    /// Gets or sets when this group gets quieter because of another group, or null for never.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown if the other group is this one, contains it, or gets quieter because of it.</exception>
    public Ducking? Ducking
    {
        get => this._ducking;
        set
        {
            if (this._ducking == value) return;

            if (value is Ducking ducking)
            {
                this._mixer.SetDucking(this.Index, ducking.Trigger.Index, new DuckingSettings
                {
                    ThresholdDb = ToDecibels(ducking.Threshold),
                    ReductionDb = -ToDecibels(ducking.Volume),
                    AttackMs = ducking.FadeOut * 1000f,
                    ReleaseMs = ducking.FadeIn * 1000f,
                });
            }
            else
            {
                this._mixer.ClearDucking(this.Index);
            }

            this._ducking = value;
        }
    }

    internal int Index { get; }

    internal bool IsPausedByTree => this.IsPaused || this.Parent?.IsPausedByTree == true;

    private readonly AudioMixer _mixer;

    private float _volume = 1f;

    private bool _isMuted;

    private float? _lowPass;

    private Reverb? _reverb;

    private Ducking? _ducking;

    internal SoundGroup(AudioMixer mixer, int index, SoundGroup? parent)
    {
        this._mixer = mixer;
        this.Index = index;
        this.Parent = parent;

        if (parent != null)
        {
            mixer.SetBusOutput(index, parent.Index);
        }
    }

    /// <summary>
    /// Pauses the sounds of this group and of the groups inside it. A sound that starts now waits until the group resumes.
    /// </summary>
    public void Pause()
    {
        this.IsPaused = true;
    }

    /// <summary>
    /// Continues the sounds from the point where they were paused.
    /// </summary>
    public void Resume()
    {
        this.IsPaused = false;
    }

    private static float ToDecibels(float volume)
    {
        return 20f * float.Log10(float.Max(volume, MinVolumeForDecibels));
    }
}
