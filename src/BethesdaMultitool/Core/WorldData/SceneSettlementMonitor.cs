using System.Diagnostics;
using BethesdaMultitool.Core.Diagnostics;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     The live world view's scene-ready flag. Every <see cref="SampleInterval" /> the view hands this monitor
///     its scene census (<see cref="CaptureSceneCensus" />), and <see cref="IsSettled" /> is true while the scene
///     holds the capture gate's fixpoint: a clean census, unchanged across
///     <see cref="SceneSettlementTracker.RequiredConsecutive" /> samples in a row (about one second). The first
///     sample that is dirty or moved clears it, and <see cref="UnsettledTerms" /> names what is still loading.
///     The rule is the capture gate's own (<see cref="SceneSettlementTracker.ObserveForCapture" />), so the flag
///     and a profiler capture agree on when a scene is ready.
///     <para>
///         Meant to be watched: in a debugger (the view's <c>IsSceneSettled</c>, or this object), and in the log,
///         which gets one line when the scene settles and one when it stops being settled. The flag describes the
///         last frames the view rendered; while the view renders nothing it keeps its last value.
///     </para>
/// </summary>
internal sealed class SceneSettlementMonitor
{
    /// <summary>The sampling cadence, the profiler capture gate's.</summary>
    internal static readonly TimeSpan SampleInterval = TimeSpan.FromMilliseconds(250);

    private static readonly Logger Log = Logger.Instance;

    private readonly SceneSettlementTracker _tracker = new();
    private long _lastSampleTimestamp;
    private long _unsettledSinceTimestamp;

    /// <summary>
    ///     True while the scene holds the capture gate's fixpoint; false from the first dirty or moved sample.
    /// </summary>
    internal bool IsSettled { get; private set; }

    /// <summary>The <see cref="Stopwatch" /> timestamp of the settling sample; 0 while unsettled.</summary>
    internal long SettledTimestamp { get; private set; }

    /// <summary>How long the scene last took to settle, from its first unsettled sample.</summary>
    internal TimeSpan LastSettleDuration { get; private set; }

    /// <summary>The terms that last kept the scene from settling (pending work, or demand that moved).</summary>
    internal string UnsettledTerms => _tracker.LastDirt;

    /// <summary>Samples taken so far.</summary>
    internal long Samples { get; private set; }

    /// <summary>True when the next sample is due at <paramref name="timestamp" /> (the first one always is).</summary>
    /// <param name="timestamp">A <see cref="Stopwatch.GetTimestamp" /> value.</param>
    internal bool IsSampleDue(long timestamp)
    {
        return Samples == 0 || Stopwatch.GetElapsedTime(_lastSampleTimestamp, timestamp) >= SampleInterval;
    }

    /// <summary>
    ///     Takes one sample. Returns true when <see cref="IsSettled" /> changed, and writes the log line for the
    ///     change.
    /// </summary>
    /// <param name="census">This frame's scene census.</param>
    /// <param name="referenceBatchBuildTrigger">The reference renderer's batch-build trigger code this frame.</param>
    /// <param name="timestamp">A <see cref="Stopwatch.GetTimestamp" /> value.</param>
    internal bool Observe(in CaptureSceneCensus census, int referenceBatchBuildTrigger, long timestamp)
    {
        if (Samples == 0)
        {
            _unsettledSinceTimestamp = timestamp;
        }

        Samples++;
        _lastSampleTimestamp = timestamp;
        var settled = _tracker.ObserveForCapture(census, referenceBatchBuildTrigger);
        if (settled == IsSettled)
        {
            return false;
        }

        IsSettled = settled;
        if (settled)
        {
            SettledTimestamp = timestamp;
            LastSettleDuration = Stopwatch.GetElapsedTime(_unsettledSinceTimestamp, timestamp);
            Log.Info("[World3D] scene settled after {0:N0} ms.", LastSettleDuration.TotalMilliseconds);
        }
        else
        {
            SettledTimestamp = 0;
            _unsettledSinceTimestamp = timestamp;
            Log.Info("[World3D] scene no longer settled: {0}", UnsettledTerms);
        }

        return true;
    }
}
