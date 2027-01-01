namespace Imago.Audio;

/// <summary>
/// Describes how to play a sound. The same options can be used for many sounds.
/// </summary>
/// <remarks>
/// Create it with <c>new</c>. The <c>default</c> value has no volume.
/// </remarks>
public readonly record struct SoundOptions
{
    /// <summary>
    /// Gets the group of the sound, or null for <see cref="AudioManager.Master"/>.
    /// </summary>
    public SoundGroup? Group { get; init; }

    /// <summary>
    /// Gets the volume. 0 is silence, and 1 is the volume of the file.
    /// </summary>
    public float Volume { get; init; } = 1f;

    /// <summary>
    /// Gets the pitch, which is also the speed: 2 is one octave higher and two times faster. It is limited to the range from 0.25 to 4.
    /// </summary>
    public float Pitch { get; init; } = 1f;

    /// <summary>
    /// Gets the distance where the sound starts to get quieter. Only used with a position.
    /// </summary>
    public float MinDistance { get; init; } = 1f;

    /// <summary>
    /// Gets the distance where the sound can't be heard anymore. Only used with a position.
    /// </summary>
    public float MaxDistance { get; init; } = 20f;

    /// <summary>
    /// Gets the frequency, in hertz, where the high tones are cut, or null to keep them all. With 800, it sounds like it is
    /// behind a wall.
    /// </summary>
    public float? LowPass { get; init; }

    /// <summary>
    /// Gets the priority. When too many sounds play at the same time, the ones with the lowest priority are cut first.
    /// </summary>
    public int Priority { get; init; }

    /// <summary>
    /// Initializes a new instance of the <see cref="SoundOptions"/> struct with the default values.
    /// </summary>
    public SoundOptions()
    {
        //
    }
}
