namespace BethesdaMultitool.Core.Media.Audio.Lip;

/// <summary>An incremental, allocation-free evaluator of one <see cref="LipSpeechSchedule" /> at a fixed cadence.</summary>
/// <remarks>
///     The cursor retains only complete cadence steps. A transport sample between two steps is evaluated by
///     applying one fractional step to a copy written into the caller's buffer, so the retained state never holds a
///     fractional update. A forward seek continues from the retained steps; a backward seek replays from neutral.
///     Every sample therefore equals <see cref="LipSpeechSchedule.EvaluateByReplay" /> at the same cadence, bit for
///     bit. One cursor is not safe for concurrent use; a replaced source needs a new schedule and a new cursor.
/// </remarks>
public sealed class LipSpeechCursor
{
    private readonly float[] _retained;
    private readonly double _stepSeconds;
    private int _head;
    private double _headElapsed;

    /// <summary>Starts a neutral cursor over an immutable schedule.</summary>
    /// <param name="schedule">The queue to evaluate.</param>
    /// <param name="updatesPerSecond">The explicit preview cadence, 1 to <see cref="LipSpeechSchedule.MaximumUpdatesPerSecond" />.</param>
    /// <exception cref="ArgumentNullException">The schedule is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The cadence is outside the supported range.</exception>
    public LipSpeechCursor(LipSpeechSchedule schedule, int updatesPerSecond)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        LipSpeechSchedule.ValidateCadence(updatesPerSecond);
        Schedule = schedule;
        UpdatesPerSecond = updatesPerSecond;
        _stepSeconds = 1d / updatesPerSecond;
        _retained = new float[LipSpeechSchedule.ChannelCount];
    }

    /// <summary>The queue this cursor evaluates.</summary>
    public LipSpeechSchedule Schedule { get; }

    /// <summary>The fixed preview cadence, in updates per second.</summary>
    public int UpdatesPerSecond { get; }

    /// <summary>The number of complete cadence steps the retained state holds since queue submission.</summary>
    public long CompletedSteps { get; private set; }

    /// <summary>Writes the 33 weights at a decoded audio position without allocating.</summary>
    /// <param name="audioPositionSeconds">Seconds since the first decoded audio sample; earlier positions read neutral.</param>
    /// <param name="destination">Receives the weights in LIP track order; at least <see cref="LipSpeechSchedule.ChannelCount" /> long.</param>
    /// <param name="cancellationToken">Cancels a long replay; the retained state stays at a complete step.</param>
    /// <exception cref="ArgumentException">The position is not finite or the destination is too short.</exception>
    public void Evaluate(double audioPositionSeconds, Span<float> destination, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        LipSpeechSchedule.RequireDestination(destination);
        Schedule.Partition(audioPositionSeconds, UpdatesPerSecond, out var steps, out var remainder);
        if (steps < CompletedSteps)
        {
            Reset();
        }

        while (CompletedSteps < steps)
        {
            if ((CompletedSteps & 4095) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            Schedule.Advance(ref _head, ref _headElapsed, _retained, _stepSeconds);
            CompletedSteps++;
        }

        var sample = destination[..LipSpeechSchedule.ChannelCount];
        _retained.CopyTo(sample);
        if (remainder > 0d)
        {
            var head = _head;
            var headElapsed = _headElapsed;
            Schedule.Advance(ref head, ref headElapsed, sample, remainder);
        }
    }

    /// <summary>Returns the cursor to neutral at queue submission.</summary>
    public void Reset()
    {
        Array.Clear(_retained);
        _head = 0;
        _headElapsed = 0d;
        CompletedSteps = 0;
    }
}
