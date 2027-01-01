using System.Numerics;
using OneAudio;

namespace Imago.Audio.Playback;

/// <summary>
/// One sound that is playing. It uses a voice of the mixer only while it can be heard.
/// </summary>
internal sealed class SoundVoice
{
    private const float MinPitch = 0.25f;

    private const float MaxPitch = 4f;

    private const float MaxPan = 0.85f;

    private const int ClickFadeFrames = Sound.SampleRate / 100;

    private const int VolumeFadeFrames = Sound.SampleRate / 50;

    public Sound Sound { get; private set; } = null!;

    public SoundGroup Group { get; private set; } = null!;

    public SoundSource? Owner { get; }

    public float Volume { get; set; }

    public float Pitch { get; set; }

    public float MinDistance { get; set; }

    public float MaxDistance { get; set; }

    public float? LowPass { get; set; }

    public Vector3? Position { get; set; }

    public bool IsPaused { get; set; }

    public bool IsActive { get; private set; }

    public bool IsListed { get; set; }

    public float CurrentTime
    {
        get => this.IsActive ? (float)(this.CurrentFrame / this.SourceRate) : 0f;
        set => this.Seek(value);
    }

    private double CurrentFrame => this._stream?.PositionFrames ?? this._frame;

    private int SourceRate => this.Source.Format.SampleRate;

    private AudioSource Source => (AudioSource?)this._stream ?? this.Sound.Clip!;

    private float EffectivePitch => float.Clamp(this.Pitch, MinPitch, MaxPitch);

    private readonly AudioManager _audio;

    private readonly AudioMixer _mixer;

    private int _priority;

    private bool _isLooping;

    private bool _isAdvancing;

    private bool _wasCut;

    private double _frame;

    private long _lastTimeline;

    private float _fadeDuration;

    private float _fadeElapsed;

    private StreamingSource? _stream;

    private VoiceHandle _handle;

    private VoiceHandle _fadingHandle;

    private float _sentVolume;

    private float _sentPan;

    private float _sentPitch;

    private float? _sentLowPass;

    public SoundVoice(AudioManager audio, SoundSource? owner)
    {
        this._audio = audio;
        this._mixer = audio.Mixer;
        this.Owner = owner;
    }

    public void Configure(Sound sound, in SoundOptions options, Vector3? position)
    {
        this.Sound = sound;
        this.Group = options.Group ?? this._audio.Master;
        this.Volume = options.Volume;
        this.Pitch = options.Pitch;
        this.MinDistance = options.MinDistance;
        this.MaxDistance = options.MaxDistance;
        this.LowPass = options.LowPass;
        this.Position = position;
        this._priority = options.Priority;
    }

    public void Start(bool isLooping, float fadeIn)
    {
        this.Stop(0f);

        this.IsActive = true;
        this._isLooping = isLooping;
        this._frame = 0.0;
        this._fadeDuration = fadeIn;
        this._fadeElapsed = 0f;
        this._lastTimeline = this._mixer.TimelineFrames;

        if (this.Sound.IsStreamed)
        {
            this._stream = this._audio.OpenStream(this.Sound, 0, isLooping);
        }

        this.Update();
    }

    public void Stop(float fadeOut)
    {
        if (!this.IsActive) return;

        int fadeFrames = int.Max((int)(fadeOut * Sound.SampleRate), ClickFadeFrames);
        this.ReleaseMixerVoice(fadeFrames);
        this.CloseStream(fadeFrames);
        this.IsActive = false;
        this.IsPaused = false;
    }

    /// <summary>
    /// Updates the sound. When it reaches its end, it is not active anymore.
    /// </summary>
    /// <returns>True if the sound reached its end in this call, false otherwise.</returns>
    public bool Update()
    {
        this.AdvanceTime();

        if (this.HasEnded())
        {
            this._handle = default;
            this.CloseStream(ClickFadeFrames);
            this.IsActive = false;
            this.IsPaused = false;
            return true;
        }

        this._isAdvancing = !this.IsPaused && !this.Group.IsPausedByTree;

        float distanceVolume = this.ComputeDistanceVolume(out float pan);

        // A stream only moves forward while the mixer reads it, so it plays even when it can't be heard.
        bool canBeHeard = this.Sound.IsStreamed || this.Volume * distanceVolume > 0f;

        if (!this._isAdvancing || !canBeHeard)
        {
            this.ReleaseMixerVoice(ClickFadeFrames);
            return false;
        }

        float fade = this._fadeDuration > 0f
            ? float.Min(this._fadeElapsed / this._fadeDuration, 1f)
            : 1f;
        float volume = this.Volume * distanceVolume * fade;

        if (this._handle.IsValid)
        {
            this.UpdateMixerVoice(volume, pan);
        }
        else if (!this._wasCut || this._audio.TryTakeFreeVoice())
        {
            this.StartMixerVoice(volume, pan);
        }

        return false;
    }

    /// <summary>
    /// Tells the sound that the mixer gave a voice to a more important sound.
    /// </summary>
    /// <param name="voiceId">The id of the voice of the mixer.</param>
    /// <returns>True if the voice was used by this sound, false otherwise.</returns>
    public bool NotifyVoiceCut(long voiceId)
    {
        if (this._handle.Id != voiceId) return false;

        this._handle = default;
        this._wasCut = true;
        return true;
    }

    private void AdvanceTime()
    {
        long timeline = this._mixer.TimelineFrames;
        long elapsed = timeline - this._lastTimeline;
        this._lastTimeline = timeline;

        if (!this._isAdvancing) return;

        this._fadeElapsed += (float)elapsed / Sound.SampleRate;

        if (this.Sound.Clip is AudioClip clip)
        {
            double speed = (double)clip.Format.SampleRate / Sound.SampleRate * this._sentPitch;
            this._frame += elapsed * speed;

            if (this._isLooping && clip.Frames > 0)
            {
                this._frame %= clip.Frames;
            }
        }
    }

    private bool HasEnded()
    {
        if (this._stream is StreamingSource stream) return stream.Ended;

        return !this._isLooping && this._frame >= this.Sound.Clip!.Frames;
    }

    private float ComputeDistanceVolume(out float pan)
    {
        pan = 0f;
        if (this.Position is not Vector3 position) return 1f;

        var listener = this._audio.Listener;
        var offset = position - listener.Position;
        float distance = offset.Length();
        if (distance >= this.MaxDistance) return 0f;

        // Closer than the minimum distance, the sound moves to the center. If not, it would jump from ear to ear.
        float panDistance = float.Max(float.Max(distance, this.MinDistance), 0.001f);

        // It never reaches only one ear, because that is unpleasant with headphones.
        pan = Vector3.Dot(offset, listener.Right) / panDistance * MaxPan;

        if (distance <= this.MinDistance) return 1f;

        float closeness = (this.MaxDistance - distance) / (this.MaxDistance - this.MinDistance);
        return closeness * closeness;
    }

    private void StartMixerVoice(float volume, float pan)
    {
        // A stream can only be read by one voice.
        if (this._stream != null && this._fadingHandle.IsValid)
        {
            this._mixer.Stop(this._fadingHandle);
        }

        bool isResuming = this.CurrentFrame > 0.0;
        float pitch = this.EffectivePitch;
        bool hasOtherRate = this.SourceRate != Sound.SampleRate;

        this._handle = this._mixer.Play(new PlayParams(this.Source)
        {
            Gain = volume,
            Pan = pan,
            Pitch = pitch,
            VariablePitch = this.Owner != null,
            Resampling = hasOtherRate ? ResamplerQuality.PolyphaseFast : ResamplerQuality.Linear,
            Loop = this._isLooping,
            StartOffsetFrame = this._stream == null ? (long)this._frame : 0,
            FadeInFrames = isResuming ? ClickFadeFrames : 0,
            Bus = this.Group.Index,
            Priority = this._priority,
        });

        this._wasCut = false;
        this._sentVolume = volume;
        this._sentPan = pan;
        this._sentPitch = pitch;
        this._sentLowPass = this.LowPass;

        if (this.LowPass is float cutoff)
        {
            this._mixer.SetVoiceFilter(this._handle, FilterType.LowPass, cutoff, rampFrames: 0);
        }
    }

    private void UpdateMixerVoice(float volume, float pan)
    {
        if (volume != this._sentVolume)
        {
            this._mixer.SetGain(this._handle, volume, VolumeFadeFrames);
            this._sentVolume = volume;
        }

        if (pan != this._sentPan)
        {
            this._mixer.SetPan(this._handle, pan);
            this._sentPan = pan;
        }

        float pitch = this.EffectivePitch;
        if (pitch != this._sentPitch)
        {
            this._mixer.SetPitch(this._handle, pitch);
            this._sentPitch = pitch;
        }

        if (this.LowPass != this._sentLowPass)
        {
            this._sentLowPass = this.LowPass;

            if (this.LowPass is float cutoff)
            {
                this._mixer.SetVoiceFilter(this._handle, FilterType.LowPass, cutoff);
            }
            else
            {
                this._mixer.ClearVoiceFilter(this._handle, FilterType.LowPass);
            }
        }
    }

    private void ReleaseMixerVoice(int fadeFrames)
    {
        if (!this._handle.IsValid) return;

        this._mixer.Stop(this._handle, fadeFrames);
        this._fadingHandle = this._handle;
        this._handle = default;
    }

    private void CloseStream(int fadeFrames)
    {
        if (this._stream == null) return;

        this._audio.CloseStream(this._stream, fadeFrames);
        this._stream = null;
        this._fadingHandle = default;
    }

    private void Seek(float time)
    {
        if (!this.IsActive) return;

        long frame = (long)(float.Max(time, 0f) * this.SourceRate);
        this.ReleaseMixerVoice(ClickFadeFrames);

        if (this._stream != null)
        {
            this.CloseStream(ClickFadeFrames);
            this._stream = this._audio.OpenStream(this.Sound, frame, this._isLooping);
        }
        else
        {
            this._frame = this._isLooping ? frame % this.Sound.Clip!.Frames : frame;
        }

        this._lastTimeline = this._mixer.TimelineFrames;
    }
}
