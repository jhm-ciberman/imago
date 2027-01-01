using System;
using OneAudio;

namespace Imago.Audio.Playback;

/// <summary>
/// The place where the mixed sound goes.
/// </summary>
internal abstract class AudioOutput : IDisposable
{
    /// <summary>
    /// Gets how many times the sound had a gap because the next part was not ready.
    /// </summary>
    public abstract long GapCount { get; }

    /// <summary>
    /// Updates the output. Called on every frame.
    /// </summary>
    /// <param name="deltaTime">The time since the last frame, in seconds.</param>
    public abstract void Update(float deltaTime);

    /// <inheritdoc />
    public abstract void Dispose();
}

/// <summary>
/// Mixes the sounds at the speed of the game and throws the result away.
/// </summary>
internal sealed class SilentOutput : AudioOutput
{
    private const float MaxDeltaTime = 1f;

    private const int BlockFrames = 4096;

    /// <summary>
    /// Gets the last part that was mixed, with the left and right samples together.
    /// </summary>
    public ReadOnlySpan<float> LastSamples => this._buffer.AsSpan(0, this._sampleCount);

    /// <inheritdoc />
    public override long GapCount => 0;

    private readonly AudioMixer _mixer;

    private readonly StreamingPump _pump;

    private readonly float[] _buffer;

    private int _sampleCount;

    private float _pendingFrames;

    /// <summary>
    /// Initializes a new instance of the <see cref="SilentOutput"/> class.
    /// </summary>
    /// <param name="mixer">The mixer to read from.</param>
    /// <param name="pump">The reader of the streamed sounds. It must not run on its own thread.</param>
    public SilentOutput(AudioMixer mixer, StreamingPump pump)
    {
        this._mixer = mixer;
        this._pump = pump;
        this._buffer = new float[BlockFrames * mixer.Channels];
    }

    /// <inheritdoc />
    public override void Update(float deltaTime)
    {
        this._pendingFrames += float.Min(deltaTime, MaxDeltaTime) * this._mixer.SampleRate;
        int frames = (int)this._pendingFrames;
        this._pendingFrames -= frames;

        while (frames > 0)
        {
            // The game can run faster than real time here, so the files are read at the speed of the mixer.
            this._pump.PumpOnce();

            int blockFrames = int.Min(frames, BlockFrames);
            this._sampleCount = blockFrames * this._mixer.Channels;
            this._mixer.Render(this._buffer.AsSpan(0, this._sampleCount));
            frames -= blockFrames;
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        //
    }
}
