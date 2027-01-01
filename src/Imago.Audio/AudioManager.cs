using System;
using System.Collections.Generic;
using System.Numerics;
using Imago.Audio.Playback;
using Imago.Support;
using Microsoft.Extensions.Logging;
using OneAudio;

namespace Imago.Audio;

/// <summary>
/// Plays sounds. Use it only from the thread of the game.
/// </summary>
/// <remarks>
/// Use <see cref="Play"/> and <see cref="PlayAt"/> for short sounds that do not change after they start. For a sound that
/// loops, moves or stops early, use <see cref="CreateSource"/>.
/// </remarks>
public sealed class AudioManager : IDisposable
{
    private const int MaxGroups = 64;

    private const int MaxReverbs = 4;

    private const int CommandCapacity = 4096;

    private const double MinConverterRatio = 0.25;

    private static readonly ConverterReservation[] _converters =
    [
        new(1, ResamplerQuality.Linear, 16),
        new(2, ResamplerQuality.Linear, 8),
        new(2, ResamplerQuality.PolyphaseFast, 2),
    ];

    /// <summary>
    /// A stream that waits for its last fade before it is closed.
    /// </summary>
    private readonly record struct ClosingStream(StreamingSource Stream, long CloseAt);

    /// <summary>
    /// Gets the group that contains all the other groups.
    /// </summary>
    public SoundGroup Master { get; }

    /// <summary>
    /// Gets the point where the sounds of the world are heard from.
    /// </summary>
    public AudioListener Listener { get; } = new();

    /// <summary>
    /// Gets the number of sounds that are playing. It includes paused sounds and sounds that are too far to be heard.
    /// </summary>
    public int PlayingSoundCount => this._voices.Count;

    internal AudioMixer Mixer { get; }

    internal AudioOutput Output { get; }

    private readonly StreamingPump _pump = new();

    private readonly List<SoundVoice> _voices = [];

    private readonly Stack<SoundVoice> _freeVoices = [];

    private readonly List<ClosingStream> _closingStreams = [];

    private readonly int _maxVoices;

    private int _groupCount;

    private int _freeMixerVoices;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudioManager"/> class.
    /// </summary>
    /// <param name="maxVoices">The number of sounds that can be heard at the same time.</param>
    /// <param name="latency">How much sound is prepared before it is heard, in milliseconds.</param>
    /// <param name="isSilent">Whether the sounds are not sent to the speakers.</param>
    internal AudioManager(int maxVoices, int latency, bool isSilent)
    {
        this._maxVoices = maxVoices;
        this.Mixer = new AudioMixer(new MixerOptions
        {
            SampleRate = Sound.SampleRate,
            MaxVoices = maxVoices,
            MaxBuses = MaxGroups,
            MaxReverbs = MaxReverbs,
            CommandCapacity = CommandCapacity,
            ConverterMinRatio = MinConverterRatio,
            PreallocatedConverters = maxVoices >= 32 ? _converters : null,
        });

        this.Master = this.AddGroup(null);

        if (isSilent)
        {
            this.Output = new SilentOutput(this.Mixer, this._pump);
        }
        else
        {
            this._pump.Start();
            this.Output = new DeviceOutput(this.Mixer, latency);
        }
    }

    /// <summary>
    /// Plays a sound once, with the same volume everywhere.
    /// </summary>
    /// <param name="sound">The sound.</param>
    /// <param name="options">The options, or null for the default ones.</param>
    public void Play(Sound sound, SoundOptions? options = null)
    {
        this.PlayOnce(sound, null, options ?? new SoundOptions());
    }

    /// <summary>
    /// Plays a sound once, at a position in the world.
    /// </summary>
    /// <param name="sound">The sound.</param>
    /// <param name="position">The position in the world.</param>
    /// <param name="options">The options, or null for the default ones.</param>
    public void PlayAt(Sound sound, Vector3 position, SoundOptions? options = null)
    {
        this.PlayOnce(sound, position, options ?? new SoundOptions());
    }

    /// <summary>
    /// Creates a source, to control a sound while it plays. The sound does not start yet.
    /// </summary>
    /// <param name="sound">The sound.</param>
    /// <param name="options">The group and the first values of the source, or null for the default ones.</param>
    /// <returns>The new source.</returns>
    public SoundSource CreateSource(Sound sound, SoundOptions? options = null)
    {
        return new SoundSource(this, sound, options ?? new SoundOptions());
    }

    /// <summary>
    /// Creates a group of sounds. Groups can't be removed, so create them when the game starts.
    /// </summary>
    /// <param name="parent">The group that contains the new one, or null for <see cref="Master"/>.</param>
    /// <returns>The new group.</returns>
    /// <exception cref="InvalidOperationException">Thrown if there are already 64 groups.</exception>
    public SoundGroup CreateGroup(SoundGroup? parent = null)
    {
        return this.AddGroup(parent ?? this.Master);
    }

    /// <summary>
    /// Stops all the sounds and closes the speakers.
    /// </summary>
    public void Dispose()
    {
        this.Output.Dispose();
        this._pump.Dispose();

        foreach (var voice in this._voices)
        {
            voice.Stop(0f);
        }

        foreach (var closing in this._closingStreams)
        {
            closing.Stream.Dispose();
        }

        this._voices.Clear();
        this._closingStreams.Clear();
    }

    internal void Update(float deltaTime)
    {
        this.Output.Update(deltaTime);
        this.ReadMixerEvents();
        this._freeMixerVoices = this._maxVoices - this.Mixer.ActiveVoices;

        // The handler of an ended sound can start other sounds, so the list can grow here.
        for (int i = 0; i < this._voices.Count; i++)
        {
            var voice = this._voices[i];
            if (voice.IsActive && voice.Update())
            {
                voice.Owner?.NotifyEnded();
            }

            if (!voice.IsActive)
            {
                this.RemoveVoiceAt(i);
                i--;
            }
        }

        this.CloseFinishedStreams();
    }

    internal void Start(SoundVoice voice, bool isLooping, float fadeIn)
    {
        voice.Start(isLooping, fadeIn);

        if (!voice.IsListed)
        {
            voice.IsListed = true;
            this._voices.Add(voice);
        }
    }

    internal bool TryTakeFreeVoice()
    {
        if (this._freeMixerVoices <= 0) return false;

        this._freeMixerVoices--;
        return true;
    }

    internal StreamingSource OpenStream(Sound sound, long frame, bool isLooping)
    {
        var decoder = OneAudio.Audio.Open(sound.StreamPath!);
        if (frame > 0)
        {
            decoder.Seek(frame);
        }

        var stream = new StreamingSource(decoder, loop: isLooping);
        this._pump.Add(stream);
        return stream;
    }

    internal void CloseStream(StreamingSource stream, int fadeFrames)
    {
        if (stream.Fault is Exception fault)
        {
            Log.Default.LogError(fault, "A sound stopped because its file could not be read.");
        }

        // The mixer can be one block late, so wait a bit more than the fade.
        long closeAt = this.Mixer.TimelineFrames + fadeFrames + Sound.SampleRate / 10;
        this._closingStreams.Add(new ClosingStream(stream, closeAt));
    }

    private SoundGroup AddGroup(SoundGroup? parent)
    {
        if (this._groupCount == MaxGroups)
        {
            throw new InvalidOperationException($"There can't be more than {MaxGroups} sound groups.");
        }

        return new SoundGroup(this.Mixer, this._groupCount++, parent);
    }

    private void PlayOnce(Sound sound, Vector3? position, in SoundOptions options)
    {
        if (!this._freeVoices.TryPop(out var voice))
        {
            voice = new SoundVoice(this, null);
        }

        voice.Configure(sound, options, position);
        this.Start(voice, isLooping: false, fadeIn: 0f);
    }

    private void RemoveVoiceAt(int index)
    {
        var voice = this._voices[index];
        this._voices.RemoveAt(index);
        voice.IsListed = false;

        if (voice.Owner == null)
        {
            this._freeVoices.Push(voice);
        }
    }

    private void ReadMixerEvents()
    {
        while (this.Mixer.TryGetEvent(out var mixerEvent))
        {
            if (mixerEvent.Kind is not (MixerEventKind.VoiceStolen or MixerEventKind.PlayDropped)) continue;

            foreach (var voice in this._voices)
            {
                if (voice.NotifyVoiceCut(mixerEvent.VoiceId)) break;
            }
        }
    }

    private void CloseFinishedStreams()
    {
        for (int i = this._closingStreams.Count - 1; i >= 0; i--)
        {
            var closing = this._closingStreams[i];
            if (this.Mixer.TimelineFrames < closing.CloseAt) continue;

            this._pump.Remove(closing.Stream);
            closing.Stream.Dispose();
            this._closingStreams.RemoveAt(i);
        }
    }
}
