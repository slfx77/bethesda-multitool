using System.Diagnostics;

namespace BethesdaRendererProfiler;

/// <summary>
///     Records the profiler's scene-load milestones on one monotonic clock and builds their <c>scene-load</c> trace
///     events, for the renderer merge's gate A load-time check ("data load to first quiescent presented frame").
///     <para>
///         Milestones, in the order a run reaches them: <see cref="DataLoadStart" />, <see cref="DataLoaded" />,
///         <see cref="CellGridBuilt" />, <see cref="FirstPresentedFrame" /> and <see cref="StreamingQuiescent" />, then
///         one <see cref="Summary" />. Every milestone takes the <see cref="Stopwatch" /> timestamp at which it
///         happened, which is not always when the profiler learns of it (the World tab stamps the ready point and the
///         first presented frame itself), so a milestone event carries its own times and the trace line's
///         <c>timestamp</c> header is only when it was written.
///     </para>
///     <para>
///         Each event carries <c>milestone</c>, <c>sinceProcessStartMs</c> (see <see cref="ProfileClockOrigin" />) and
///         <c>sinceDataLoadStartMs</c>. A milestone is recorded once: marking it again returns <see langword="null" />
///         and changes nothing. Marking anything before <see cref="DataLoadStart" />, or at a time before it, throws:
///         either means a hook is in the wrong place, and a load time built on it would be wrong.
///     </para>
/// </summary>
internal sealed class ProfileSceneLoadTimeline
{
    /// <summary>The trace event name every milestone and the summary are written under.</summary>
    internal const string EventName = "scene-load";

    /// <summary>The profiler queued the data loader (immediately before it starts parsing the input).</summary>
    internal const string DataLoadStart = "data-load-start";

    /// <summary>The data loader returned, before the World tab receives the data.</summary>
    internal const string DataLoaded = "data-loaded";

    /// <summary>
    ///     The World tab marked its scene selection ready: the cell grid is built (<c>TryBuildCellGrid</c>), the camera
    ///     framed and the atmosphere refreshed.
    /// </summary>
    internal const string CellGridBuilt = "cell-grid-built";

    /// <summary>The first frame the World tab presented after its scene selection became ready.</summary>
    internal const string FirstPresentedFrame = "first-presented-frame";

    /// <summary>
    ///     The live profile's settle logic admitted the scene: four clean, unchanged streaming censuses in a row
    ///     (<see cref="ProfileSceneSettlementTracker" />).
    /// </summary>
    internal const string StreamingQuiescent = "streaming-quiescent";

    /// <summary>The summary event, written once, after <see cref="StreamingQuiescent" />.</summary>
    internal const string Summary = "summary";

    private readonly ProfileClockOrigin _origin;
    private Milestone? _cellGridBuilt;
    private Milestone? _dataLoaded;
    private long? _dataLoadStart;
    private Milestone? _firstPresentedFrame;
    private Milestone? _streamingQuiescent;
    private bool _summaryBuilt;

    /// <summary>Creates an empty timeline on <paramref name="origin" />'s clock.</summary>
    /// <param name="origin">The profiler's clock origin, captured at its entry point.</param>
    internal ProfileSceneLoadTimeline(ProfileClockOrigin origin)
    {
        _origin = origin;
    }

    /// <summary>Records <see cref="DataLoadStart" />, the zero of every <c>sinceDataLoadStartMs</c>.</summary>
    /// <param name="timestamp">The <see cref="Stopwatch" /> timestamp of the milestone.</param>
    /// <returns>
    ///     The event's fields, with <c>processStartToEntryPointMs</c>; <see langword="null" /> when already recorded.
    /// </returns>
    internal Dictionary<string, object?>? MarkDataLoadStart(long timestamp)
    {
        if (_dataLoadStart is not null)
        {
            return null;
        }

        _dataLoadStart = timestamp;
        var fields = Fields(DataLoadStart, timestamp);
        fields["processStartToEntryPointMs"] = _origin.ProcessStartToEntryMilliseconds;
        return fields;
    }

    /// <summary>Records <see cref="DataLoaded" />.</summary>
    /// <param name="timestamp">The <see cref="Stopwatch" /> timestamp of the milestone.</param>
    /// <returns>The event's fields; <see langword="null" /> when already recorded.</returns>
    internal Dictionary<string, object?>? MarkDataLoaded(long timestamp)
    {
        return Mark(ref _dataLoaded, DataLoaded, new Milestone(timestamp, null, null));
    }

    /// <summary>Records <see cref="CellGridBuilt" /> for scene selection <paramref name="sceneGeneration" />.</summary>
    /// <param name="timestamp">The World tab's ready stamp.</param>
    /// <param name="sceneGeneration">The World tab's scene-selection generation the stamp belongs to.</param>
    /// <returns>The event's fields, with <c>sceneGeneration</c>; <see langword="null" /> when already recorded.</returns>
    internal Dictionary<string, object?>? MarkCellGridBuilt(long timestamp, int sceneGeneration)
    {
        return Mark(ref _cellGridBuilt, CellGridBuilt, new Milestone(timestamp, null, sceneGeneration));
    }

    /// <summary>Records <see cref="FirstPresentedFrame" /> for scene selection <paramref name="sceneGeneration" />.</summary>
    /// <param name="timestamp">The World tab's post-Present stamp of that frame.</param>
    /// <param name="frame">The frame's number.</param>
    /// <param name="sceneGeneration">The World tab's scene-selection generation the frame belongs to.</param>
    /// <returns>
    ///     The event's fields, with <c>frame</c> and <c>sceneGeneration</c>; <see langword="null" /> when already
    ///     recorded.
    /// </returns>
    internal Dictionary<string, object?>? MarkFirstPresentedFrame(long timestamp, long frame, int sceneGeneration)
    {
        return Mark(ref _firstPresentedFrame, FirstPresentedFrame, new Milestone(timestamp, frame, sceneGeneration));
    }

    /// <summary>Records <see cref="StreamingQuiescent" /> for scene selection <paramref name="sceneGeneration" />.</summary>
    /// <param name="timestamp">The timestamp at which the settle logic admitted the scene.</param>
    /// <param name="frame">The rendered frame whose census completed the run of clean, unchanged censuses.</param>
    /// <param name="sceneGeneration">The World tab's scene-selection generation at that point.</param>
    /// <returns>
    ///     The event's fields, with <c>frame</c> and <c>sceneGeneration</c>; <see langword="null" /> when already
    ///     recorded.
    /// </returns>
    internal Dictionary<string, object?>? MarkStreamingQuiescent(long timestamp, long frame, int sceneGeneration)
    {
        return Mark(ref _streamingQuiescent, StreamingQuiescent, new Milestone(timestamp, frame, sceneGeneration));
    }

    /// <summary>
    ///     Builds the summary once <see cref="StreamingQuiescent" /> is recorded: the three gate durations
    ///     <c>dataLoadToCellGridBuiltMs</c>, <c>dataLoadToFirstPresentedFrameMs</c> and
    ///     <c>dataLoadToStreamingQuiescentMs</c> (the last is gate A's load time), plus the parse alone
    ///     (<c>dataLoadToDataLoadedMs</c>). <c>complete</c> is <see langword="true" /> only when every milestone was
    ///     recorded and the three World tab milestones belong to one scene selection; a duration whose milestone is
    ///     missing is <see langword="null" />.
    /// </summary>
    /// <returns>The summary's fields; <see langword="null" /> before quiescence or when already built.</returns>
    internal Dictionary<string, object?>? BuildSummary()
    {
        if (_summaryBuilt || _dataLoadStart is not { } dataLoadStart || _streamingQuiescent is not { } quiescent)
        {
            return null;
        }

        _summaryBuilt = true;
        var complete = _dataLoaded is not null &&
                       _cellGridBuilt is { } cellGrid &&
                       _firstPresentedFrame is { } firstPresented &&
                       cellGrid.SceneGeneration == firstPresented.SceneGeneration &&
                       firstPresented.SceneGeneration == quiescent.SceneGeneration;
        var fields = Fields(Summary, quiescent.Timestamp);
        fields["complete"] = complete;
        fields["processStartToEntryPointMs"] = _origin.ProcessStartToEntryMilliseconds;
        fields["dataLoadStartSinceProcessStartMs"] = SinceProcessStart(dataLoadStart);
        fields["dataLoadToDataLoadedMs"] = OffsetOf(_dataLoaded);
        fields["dataLoadToCellGridBuiltMs"] = OffsetOf(_cellGridBuilt);
        fields["dataLoadToFirstPresentedFrameMs"] = OffsetOf(_firstPresentedFrame);
        fields["dataLoadToStreamingQuiescentMs"] = OffsetOf(quiescent);
        fields["firstPresentedFrame"] = _firstPresentedFrame?.Frame;
        fields["quiescentFrame"] = quiescent.Frame;
        fields["sceneGeneration"] = quiescent.SceneGeneration;
        return fields;
    }

    private Dictionary<string, object?>? Mark(ref Milestone? slot, string name, Milestone milestone)
    {
        if (_dataLoadStart is not { } dataLoadStart)
        {
            throw new InvalidOperationException(
                $"Scene-load milestone '{name}' was marked before '{DataLoadStart}'.");
        }

        if (milestone.Timestamp < dataLoadStart)
        {
            throw new ArgumentOutOfRangeException(
                nameof(milestone),
                milestone.Timestamp,
                $"Scene-load milestone '{name}' is stamped before '{DataLoadStart}' ({dataLoadStart}).");
        }

        if (slot is not null)
        {
            return null;
        }

        slot = milestone;
        var fields = Fields(name, milestone.Timestamp);
        if (milestone.Frame is { } frame)
        {
            fields["frame"] = frame;
        }

        if (milestone.SceneGeneration is { } generation)
        {
            fields["sceneGeneration"] = generation;
        }

        return fields;
    }

    private Dictionary<string, object?> Fields(string milestone, long timestamp)
    {
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["milestone"] = milestone,
            ["sinceProcessStartMs"] = SinceProcessStart(timestamp),
            ["sinceDataLoadStartMs"] = SinceDataLoadStart(timestamp)
        };
    }

    private double SinceProcessStart(long timestamp)
    {
        return (_origin.ProcessStartToEntryMilliseconds ?? 0d) +
               Stopwatch.GetElapsedTime(_origin.EntryTimestamp, timestamp).TotalMilliseconds;
    }

    private double SinceDataLoadStart(long timestamp)
    {
        return _dataLoadStart is { } dataLoadStart
            ? Stopwatch.GetElapsedTime(dataLoadStart, timestamp).TotalMilliseconds
            : 0d;
    }

    private double? OffsetOf(Milestone? milestone)
    {
        return milestone is { } recorded ? SinceDataLoadStart(recorded.Timestamp) : null;
    }

    /// <summary>One recorded milestone: when, and for the World tab milestones which frame and scene selection.</summary>
    private readonly record struct Milestone(long Timestamp, long? Frame, int? SceneGeneration);
}
