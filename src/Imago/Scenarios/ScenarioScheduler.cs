using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace Imago.Scenarios;

/// <summary>
/// Turns the application's frame loop into awaitable steps so scenario code can suspend until a later frame.
/// Callers advance it by calling <see cref="Tick"/> once per frame.
/// </summary>
/// <remarks>
/// Continuations resume on the thread that calls <see cref="Tick"/>, which is the game loop thread. That keeps
/// every scenario step on the loop thread, where touching view models and the renderer is safe.
/// </remarks>
internal sealed class ScenarioScheduler
{
    private readonly List<Wait> _waits = new();

    private int _frame;
    private double _elapsedSeconds;

    /// <summary>
    /// Gets the number of frames advanced so far.
    /// </summary>
    public int Frame => this._frame;

    /// <summary>
    /// Gets the total time advanced so far, in seconds.
    /// </summary>
    public double ElapsedSeconds => this._elapsedSeconds;

    /// <summary>
    /// Returns a task that completes once <paramref name="condition"/> holds on a later frame.
    /// </summary>
    /// <param name="condition">Polled once per frame until it returns true.</param>
    /// <param name="description">Label used in the timeout message.</param>
    /// <param name="timeoutSeconds">
    /// How long to wait before the task fails with a <see cref="TimeoutException"/>. It fails only when this time
    /// has passed both in real time and in advanced time.
    /// </param>
    /// <returns>A task that completes when the condition holds, or faults on timeout.</returns>
    public Task WaitUntil(Func<bool> condition, string description, double timeoutSeconds)
    {
        var wait = new Wait(
            condition: condition,
            description: description,
            startSeconds: this._elapsedSeconds,
            timeoutSeconds: timeoutSeconds
        );

        this._waits.Add(wait);
        return wait.Completion.Task;
    }

    /// <summary>
    /// Returns a task that completes after <paramref name="count"/> further frames.
    /// </summary>
    /// <param name="count">The number of frames to wait. Values below one are treated as one.</param>
    /// <returns>A task that completes once the target frame is reached.</returns>
    public Task WaitFrames(int count)
    {
        int target = this._frame + Math.Max(1, count);
        return this.WaitUntil(() => this._frame >= target, $"{count} frame(s)", double.PositiveInfinity);
    }

    /// <summary>
    /// Returns a task that completes after <paramref name="seconds"/> further seconds of advanced time.
    /// </summary>
    /// <param name="seconds">The number of seconds to wait. Negative values are treated as zero.</param>
    /// <returns>A task that completes once the target time is reached.</returns>
    public Task WaitSeconds(double seconds)
    {
        double target = this._elapsedSeconds + Math.Max(0.0, seconds);
        return this.WaitUntil(() => this._elapsedSeconds >= target, $"{seconds:0.##}s", double.PositiveInfinity);
    }

    /// <summary>
    /// Returns a task that completes on the first frame after <paramref name="seconds"/> further seconds of real time.
    /// </summary>
    /// <param name="seconds">The number of seconds to wait. Negative values are treated as zero.</param>
    /// <returns>A task that completes once the real time has passed.</returns>
    public Task WaitRealTime(double seconds)
    {
        long start = Stopwatch.GetTimestamp();
        return this.WaitUntil(
            () => Stopwatch.GetElapsedTime(start).TotalSeconds >= seconds,
            $"{seconds:0.##}s of real time",
            double.PositiveInfinity
        );
    }

    /// <summary>
    /// Advances the scheduler by one frame, resuming waits whose condition is met and failing any that timed out.
    /// </summary>
    /// <param name="deltaTime">The time elapsed since the previous frame, in seconds.</param>
    public void Tick(double deltaTime)
    {
        this._frame++;
        this._elapsedSeconds += deltaTime;

        if (this._waits.Count == 0)
        {
            return;
        }

        // A resumed continuation runs inline and may queue the next wait, so iterate a snapshot and let
        // newly added waits settle until the following frame.
        foreach (var wait in this._waits.ToArray())
        {
            if (wait.Condition())
            {
                this._waits.Remove(wait);
                wait.Completion.SetResult();
            }
            else if (wait.HasTimedOut(this._elapsedSeconds))
            {
                this._waits.Remove(wait);
                wait.Completion.SetException(new TimeoutException(
                    $"Timed out after {wait.TimeoutSeconds:0.##}s waiting for: {wait.Description}."));
            }
        }
    }

    private sealed class Wait
    {
        private readonly double _startSeconds;
        private readonly long _startTimestamp = Stopwatch.GetTimestamp();

        public Wait(Func<bool> condition, string description, double startSeconds, double timeoutSeconds)
        {
            this.Condition = condition;
            this.Description = description;
            this._startSeconds = startSeconds;
            this.TimeoutSeconds = timeoutSeconds;
        }

        public Func<bool> Condition { get; }

        public string Description { get; }

        public double TimeoutSeconds { get; }

        public TaskCompletionSource Completion { get; } = new();

        public bool HasTimedOut(double elapsedSeconds)
        {
            // Background work needs real time, and fast frames can use up the advanced time first. Animations need
            // frames, and slow frames can use up the real time first.
            return elapsedSeconds - this._startSeconds >= this.TimeoutSeconds
                && Stopwatch.GetElapsedTime(this._startTimestamp).TotalSeconds >= this.TimeoutSeconds;
        }
    }
}
