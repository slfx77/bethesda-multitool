namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     Maps a clip's per-track Gamebryo clocks onto one viewer timeline without wrapping the raw
///     clock before individual tracks have applied their authored frequency and phase.
/// </summary>
internal static class BethesdaViewerAnimationClockPolicy
{
    internal static Window Resolve(BethesdaViewerAnimationClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);

        var localSpan = (double)clip.EndTime - clip.StartTime;
        if (!double.IsFinite(localSpan) || localSpan <= 0d)
        {
            return default;
        }

        var hasNodeTrack = false;
        var hasDynamicClock = false;
        var earliestEntry = double.PositiveInfinity;
        var latestExit = double.NegativeInfinity;
        var longestPeriod = 0d;
        var clocks = clip.NodeTracks.Select(static track => (track.Frequency, track.Phase))
            .Concat((clip.GeometryMorphTracks ?? []).Select(static track =>
                (track.Morph.Frequency, track.Morph.Phase)));
        foreach (var track in clocks)
        {
            hasNodeTrack = true;
            var frequency = (double)track.Frequency;
            var phase = (double)track.Phase;
            // Exactly zero frequency is the authored dormant/static controller, not a slow one.
            if (!double.IsFinite(frequency) || !double.IsFinite(phase) || frequency is 0d)
            {
                continue;
            }

            // A positive controller enters at Start and exits at End. A negative controller runs
            // the same authored window backwards, so its entry and terminal boundaries swap.
            var entry = frequency > 0d
                ? (clip.StartTime - phase) / frequency
                : (clip.EndTime - phase) / frequency;
            var exit = frequency > 0d
                ? (clip.EndTime - phase) / frequency
                : (clip.StartTime - phase) / frequency;
            var period = localSpan / Math.Abs(frequency);
            if (!double.IsFinite(entry) || !double.IsFinite(exit) ||
                !double.IsFinite(period) || exit < entry || period <= 0d)
            {
                continue;
            }

            hasDynamicClock = true;
            earliestEntry = Math.Min(earliestEntry, entry);
            latestExit = Math.Max(latestExit, exit);
            longestPeriod = Math.Max(longestPeriod, period);
        }

        if (!hasNodeTrack)
        {
            // Legacy sampled-weight/text-only clips retain their authored presentation window.
            return new Window(clip.StartTime, (float)localSpan, clip.EndTime);
        }

        if (!hasDynamicClock)
        {
            // Zero-frequency node controllers are dormant/static. They must not request an endless
            // render loop merely because the source still carries keys.
            return new Window(clip.StartTime, 0f, clip.StartTime);
        }

        double duration;
        if (clip.Loops)
        {
            duration = longestPeriod * (clip.PingPongs ? 2d : 1d);
        }
        else
        {
            duration = latestExit - earliestEntry;
        }

        return new Window(
            ToFiniteFloat(earliestEntry),
            ToFiniteNonNegativeFloat(duration),
            ToFiniteFloat(latestExit));
    }

    internal static float GetDisplayTime(
        BethesdaViewerAnimationClip clip,
        in Window window,
        float rawClockSeconds)
    {
        var duration = (double)window.PresentationDurationSeconds;
        if (!double.IsFinite(duration) || duration <= 0d)
        {
            return 0f;
        }

        var elapsed = (double)rawClockSeconds - window.RawOriginSeconds;
        if (!double.IsFinite(elapsed))
        {
            return 0f;
        }

        if (!clip.Loops || clip.MeshFrames is not null)
        {
            return (float)Math.Clamp(elapsed, 0d, duration);
        }

        // This is a display/seek horizon, not a claim that mixed or incommensurate track rates
        // share a joint period. The raw evaluation clock is intentionally never wrapped here.
        var wrapped = elapsed % duration;
        return (float)(wrapped < 0d ? wrapped + duration : wrapped);
    }

    internal static float GetSeekClock(in Window window, float localTimeSeconds)
    {
        var duration = MathF.Max(window.PresentationDurationSeconds, 0f);
        var local = float.IsFinite(localTimeSeconds)
            ? Math.Clamp(localTimeSeconds, 0f, duration)
            : 0f;
        return ToFiniteFloat((double)window.RawOriginSeconds + local);
    }

    /// <summary>End of the current preview pass when repetition is disabled; authored track clocks stay unchanged.</summary>
    internal static float GetPlaybackStopClock(BethesdaViewerAnimationClip clip, in Window window, float rawClockSeconds)
    {
        if (!clip.Loops || clip.MeshFrames is not null || window.PresentationDurationSeconds <= 0f)
            return window.ClampEndClockSeconds;
        var elapsed = Math.Max(0d, (double)rawClockSeconds - window.RawOriginSeconds);
        var pass = Math.Floor(elapsed / window.PresentationDurationSeconds) + 1d;
        return ToFiniteFloat(window.RawOriginSeconds + pass * window.PresentationDurationSeconds);
    }

    /// <summary>Advances viewer transport without changing source loop, phase or frequency semantics.</summary>
    internal static float AdvancePlayback(BethesdaViewerAnimationClip clip, in Window window,
        float rawClockSeconds, float deltaSeconds, bool repeat, float stopClockSeconds, out bool ended)
    {
        var next = (double)rawClockSeconds + deltaSeconds;
        ended = !repeat && next >= stopClockSeconds;
        if (ended) return stopClockSeconds;
        if (repeat && clip.MeshFrames is { } frames && next >= clip.EndTime)
        {
            var start = frames.LoopStartTime ?? clip.StartTime;
            return (float)(start + (next - clip.EndTime) % ((double)clip.EndTime - start));
        }
        if (!clip.Loops && repeat && window.PresentationDurationSeconds > 0f &&
            next >= window.ClampEndClockSeconds)
        {
            next = window.RawOriginSeconds + (next - window.RawOriginSeconds) % window.PresentationDurationSeconds;
        }
        return ToFiniteFloat(next);
    }

    private static float ToFiniteNonNegativeFloat(double value)
    {
        if (double.IsNaN(value) || value <= 0d)
        {
            return 0f;
        }

        return value >= float.MaxValue ? float.MaxValue : (float)value;
    }

    private static float ToFiniteFloat(double value)
    {
        if (double.IsNaN(value))
        {
            return 0f;
        }

        return value switch
        {
            >= float.MaxValue => float.MaxValue,
            <= -float.MaxValue => -float.MaxValue,
            _ => (float)value
        };
    }

    internal readonly record struct Window(
        float RawOriginSeconds,
        float PresentationDurationSeconds,
        float ClampEndClockSeconds);
}
