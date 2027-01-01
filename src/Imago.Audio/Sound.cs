using OneAudio;

namespace Imago.Audio;

/// <summary>
/// A sound that can be played many times, even at the same time.
/// </summary>
/// <remarks>
/// Use a mono sound for a position in the world. A stereo sound keeps its left and right sides, so its direction is less
/// clear.
/// </remarks>
public sealed class Sound
{
    internal const int SampleRate = 48000;

    /// <summary>
    /// Gets the length of the sound, in seconds, or zero if the file does not say it.
    /// </summary>
    public float Duration { get; }

    /// <summary>
    /// Gets a value indicating whether the sound is read from disk while it plays.
    /// </summary>
    public bool IsStreamed => this.StreamPath != null;

    internal AudioClip? Clip { get; }

    internal string? StreamPath { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="Sound"/> class from samples made in code.
    /// </summary>
    /// <param name="samples">The samples, from -1 to 1. With many channels, the samples of each moment go together. Do not change the array later.</param>
    /// <param name="sampleRate">The number of samples per second of each channel.</param>
    /// <param name="channels">The number of channels: 1 for mono, 2 for stereo.</param>
    public Sound(float[] samples, int sampleRate = SampleRate, int channels = 1)
        : this(new AudioClip(new AudioFormat(sampleRate, channels), samples))
    {
        //
    }

    private Sound(AudioClip clip)
    {
        this.Clip = clip;
        this.Duration = (float)clip.Frames / clip.Format.SampleRate;
    }

    private Sound(string streamPath, float duration)
    {
        this.StreamPath = streamPath;
        this.Duration = duration;
    }

    /// <summary>
    /// Reads a whole sound file into memory.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="isMono">Whether to mix all the channels into one.</param>
    /// <returns>The sound.</returns>
    public static Sound Load(string path, bool isMono = false)
    {
        var options = new LoadOptions
        {
            SampleRate = SampleRate,
            Channels = isMono ? 1 : 0,
        };

        return new Sound(OneAudio.Audio.Load(path, options));
    }

    /// <summary>
    /// Opens a sound file that is read from disk while it plays. Use it for music and other long sounds.
    /// </summary>
    /// <param name="path">The path of the file. The file must stay there while the sound is in use.</param>
    /// <returns>The sound.</returns>
    public static Sound Stream(string path)
    {
        using var decoder = OneAudio.Audio.Open(path);
        float duration = decoder.LengthFrames > 0
            ? (float)decoder.LengthFrames / decoder.Format.SampleRate
            : 0f;

        return new Sound(path, duration);
    }
}
