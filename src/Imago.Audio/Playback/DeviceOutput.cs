using Imago.Support;
using Microsoft.Extensions.Logging;
using OneAudio;
using OneAudio.Devices;

namespace Imago.Audio.Playback;

/// <summary>
/// Plays the sounds on the speakers. It follows the default device of the system.
/// </summary>
internal sealed class DeviceOutput : AudioOutput
{
    /// <inheritdoc />
    public override long GapCount => this._device.Counters.Underruns;

    private readonly AudioOutputDevice _device;

    private string? _lastError;

    /// <summary>
    /// Initializes a new instance of the <see cref="DeviceOutput"/> class.
    /// </summary>
    /// <param name="mixer">The mixer to read from.</param>
    /// <param name="latency">How much sound is prepared before it is heard, in milliseconds.</param>
    public DeviceOutput(AudioMixer mixer, int latency)
    {
        this._device = AudioOutputDevice.Open(mixer, new DeviceStreamOptions { LatencyMilliseconds = latency });
        this._device.Start();
    }

    /// <inheritdoc />
    public override void Update(float deltaTime)
    {
        string? error = this._device.LastError;
        if (error == this._lastError) return;

        this._lastError = error;
        if (error != null)
        {
            Log.Default.LogWarning("There is no sound: {Error}", error);
        }
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        this._device.Dispose();
    }
}
