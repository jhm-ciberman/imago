using Imago.Support.Metrics;

namespace Imago.Audio;

/// <summary>
/// The metrics of the sounds.
/// </summary>
public sealed class AudioMetrics : MetricGroup
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AudioMetrics"/> class.
    /// </summary>
    public AudioMetrics()
        : base("Audio")
    {
        this.UpdateTime = this.Timer("Update time");
        this.PlayingSoundCount = this.Counter("Playing sound count");
        this.GapCount = this.Counter("Gap count");
    }

    /// <summary>
    /// Gets the time spent updating the sounds.
    /// </summary>
    public TimerMetric UpdateTime { get; }

    /// <summary>
    /// Gets the number of sounds that are playing.
    /// </summary>
    public CounterMetric PlayingSoundCount { get; }

    /// <summary>
    /// Gets how many times the sound had a gap. A long garbage collection can cause one.
    /// </summary>
    public CounterMetric GapCount { get; }
}
