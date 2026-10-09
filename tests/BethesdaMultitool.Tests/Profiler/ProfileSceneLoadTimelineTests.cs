using System.Diagnostics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaRendererProfiler;
using Xunit;

namespace BethesdaMultitool.Tests.Profiler;

/// <summary>
///     The scene-load milestones the profiler writes for the renderer merge's gate A load time. Timestamps are built
///     from <see cref="Stopwatch.Frequency" /> so every expected millisecond value is known independently of the code
///     under test.
/// </summary>
public sealed class ProfileSceneLoadTimelineTests
{
    private static readonly string[] ExpectedMilestones =
    [
        "data-load-start", "data-loaded", "cell-grid-built", "first-presented-frame", "streaming-quiescent", "summary"
    ];

    private const long EntryTimestamp = 1_000_000;
    private const double ProcessStartToEntryMs = 125.5;

    [Fact]
    public void DataLoadStart_IsTheZeroAndPlacesItselfAfterProcessStart()
    {
        var timeline = Timeline();

        var fields = timeline.MarkDataLoadStart(At(2_000));

        Assert.NotNull(fields);
        Assert.Equal(ProfileSceneLoadTimeline.DataLoadStart, fields["milestone"]);
        Assert.Equal(ProcessStartToEntryMs + 2_000, (double)fields["sinceProcessStartMs"]!, 6);
        Assert.Equal(0d, (double)fields["sinceDataLoadStartMs"]!, 6);
        Assert.Equal(ProcessStartToEntryMs, (double)fields["processStartToEntryPointMs"]!, 6);
    }

    [Fact]
    public void Milestones_CarryTheirOwnOffsetsFrameAndSceneGeneration()
    {
        var timeline = Timeline();
        timeline.MarkDataLoadStart(At(2_000));

        var loaded = timeline.MarkDataLoaded(At(9_000));
        var grid = timeline.MarkCellGridBuilt(At(9_400), 3);
        var presented = timeline.MarkFirstPresentedFrame(At(9_450), 812, 3);
        var quiescent = timeline.MarkStreamingQuiescent(At(15_250), 1_190, 3);

        Assert.Equal(7_000d, (double)loaded!["sinceDataLoadStartMs"]!, 6);
        Assert.False(loaded.ContainsKey("frame"));
        Assert.False(loaded.ContainsKey("sceneGeneration"));

        Assert.Equal(ProfileSceneLoadTimeline.CellGridBuilt, grid!["milestone"]);
        Assert.Equal(7_400d, (double)grid["sinceDataLoadStartMs"]!, 6);
        Assert.Equal(3, grid["sceneGeneration"]);

        Assert.Equal(ProfileSceneLoadTimeline.FirstPresentedFrame, presented!["milestone"]);
        Assert.Equal(7_450d, (double)presented["sinceDataLoadStartMs"]!, 6);
        Assert.Equal(812L, presented["frame"]);

        Assert.Equal(ProfileSceneLoadTimeline.StreamingQuiescent, quiescent!["milestone"]);
        Assert.Equal(13_250d, (double)quiescent["sinceDataLoadStartMs"]!, 6);
        Assert.Equal(ProcessStartToEntryMs + 15_250, (double)quiescent["sinceProcessStartMs"]!, 6);
        Assert.Equal(1_190L, quiescent["frame"]);
    }

    [Fact]
    public void Summary_ReportsTheThreeGateDurationsAndTheParse()
    {
        var timeline = Completed(sceneGeneration: 7);

        var summary = timeline.BuildSummary();

        Assert.NotNull(summary);
        Assert.Equal(ProfileSceneLoadTimeline.Summary, summary["milestone"]);
        Assert.True((bool)summary["complete"]!);
        Assert.Equal(7_000d, (double)summary["dataLoadToDataLoadedMs"]!, 6);
        Assert.Equal(7_400d, (double)summary["dataLoadToCellGridBuiltMs"]!, 6);
        Assert.Equal(7_450d, (double)summary["dataLoadToFirstPresentedFrameMs"]!, 6);
        Assert.Equal(13_250d, (double)summary["dataLoadToStreamingQuiescentMs"]!, 6);
        Assert.Equal(13_250d, (double)summary["sinceDataLoadStartMs"]!, 6);
        Assert.Equal(ProcessStartToEntryMs + 2_000, (double)summary["dataLoadStartSinceProcessStartMs"]!, 6);
        Assert.Equal(812L, summary["firstPresentedFrame"]);
        Assert.Equal(1_190L, summary["quiescentFrame"]);
        Assert.Equal(7, summary["sceneGeneration"]);
    }

    [Fact]
    public void Summary_IsWrittenOnceAndOnlyAfterQuiescence()
    {
        var timeline = Timeline();
        timeline.MarkDataLoadStart(At(0));
        timeline.MarkDataLoaded(At(10));
        timeline.MarkCellGridBuilt(At(20), 1);
        timeline.MarkFirstPresentedFrame(At(30), 5, 1);

        Assert.Null(timeline.BuildSummary());

        timeline.MarkStreamingQuiescent(At(40), 9, 1);

        Assert.NotNull(timeline.BuildSummary());
        Assert.Null(timeline.BuildSummary());
    }

    [Fact]
    public void Summary_SpanningTwoSceneSelections_IsIncomplete()
    {
        var timeline = Timeline();
        timeline.MarkDataLoadStart(At(0));
        timeline.MarkDataLoaded(At(10));
        timeline.MarkCellGridBuilt(At(20), 1);
        timeline.MarkFirstPresentedFrame(At(30), 5, 2);
        timeline.MarkStreamingQuiescent(At(40), 9, 2);

        var summary = timeline.BuildSummary();

        Assert.False((bool)summary!["complete"]!);
        Assert.Equal(40d, (double)summary["dataLoadToStreamingQuiescentMs"]!, 6);
    }

    [Fact]
    public void Summary_WithoutAFirstPresentedFrame_IsIncompleteAndLeavesItsDurationNull()
    {
        var timeline = Timeline();
        timeline.MarkDataLoadStart(At(0));
        timeline.MarkDataLoaded(At(10));
        timeline.MarkCellGridBuilt(At(20), 1);
        timeline.MarkStreamingQuiescent(At(40), 9, 1);

        var summary = timeline.BuildSummary();

        Assert.False((bool)summary!["complete"]!);
        Assert.Null(summary["dataLoadToFirstPresentedFrameMs"]);
        Assert.Null(summary["firstPresentedFrame"]);
    }

    [Fact]
    public void Milestone_MarkedTwice_KeepsTheFirstAndWritesNothing()
    {
        var timeline = Timeline();
        timeline.MarkDataLoadStart(At(0));
        Assert.NotNull(timeline.MarkCellGridBuilt(At(20), 1));

        Assert.Null(timeline.MarkCellGridBuilt(At(90), 1));
        Assert.Null(timeline.MarkDataLoadStart(At(50)));

        timeline.MarkDataLoaded(At(10));
        timeline.MarkFirstPresentedFrame(At(30), 5, 1);
        timeline.MarkStreamingQuiescent(At(40), 9, 1);
        var summary = timeline.BuildSummary();
        Assert.Equal(20d, (double)summary!["dataLoadToCellGridBuiltMs"]!, 6);
        Assert.Equal(40d, (double)summary["dataLoadToStreamingQuiescentMs"]!, 6);
    }

    [Fact]
    public void Milestone_BeforeDataLoadStart_Throws()
    {
        var timeline = Timeline();

        Assert.Throws<InvalidOperationException>(() => timeline.MarkCellGridBuilt(At(20), 1));
    }

    [Fact]
    public void Milestone_StampedBeforeDataLoadStart_Throws()
    {
        var timeline = Timeline();
        timeline.MarkDataLoadStart(At(1_000));

        Assert.Throws<ArgumentOutOfRangeException>(() => timeline.MarkFirstPresentedFrame(At(999), 4, 1));
    }

    [Fact]
    public void UnknownProcessStart_FallsBackToTheEntryPointAndSaysSo()
    {
        var timeline = new ProfileSceneLoadTimeline(new ProfileClockOrigin(EntryTimestamp, null));

        var fields = timeline.MarkDataLoadStart(At(2_000));

        Assert.Equal(2_000d, (double)fields!["sinceProcessStartMs"]!, 6);
        Assert.Null(fields["processStartToEntryPointMs"]);
    }

    [Fact]
    public void EveryEvent_SerializesThroughTheTraceWriter()
    {
        var timeline = Timeline();
        var events = new List<Dictionary<string, object?>?>
        {
            timeline.MarkDataLoadStart(At(0)),
            timeline.MarkDataLoaded(At(10)),
            timeline.MarkCellGridBuilt(At(20), 1),
            timeline.MarkFirstPresentedFrame(At(30), 5, 1),
            timeline.MarkStreamingQuiescent(At(40), 9, 1),
            timeline.BuildSummary()
        };

        var milestones = new List<string>();
        foreach (var fields in events)
        {
            Assert.NotNull(fields);
            using var document = JsonDocument.Parse(RendererProfilerTraceJson.Serialize(fields));
            var root = document.RootElement;
            milestones.Add(root.GetProperty("milestone").GetString()!);
            Assert.Equal(JsonValueKind.Number, root.GetProperty("sinceProcessStartMs").ValueKind);
            Assert.Equal(JsonValueKind.Number, root.GetProperty("sinceDataLoadStartMs").ValueKind);
        }

        Assert.Equal(ExpectedMilestones, milestones);
        Assert.Equal("scene-load", ProfileSceneLoadTimeline.EventName);
    }

    [Fact]
    public void Capture_RecordsANonNegativeOffsetBeforeAMonotonicEntryTimestamp()
    {
        var before = Stopwatch.GetTimestamp();

        var origin = ProfileClockOrigin.Capture();

        Assert.InRange(origin.EntryTimestamp, before, Stopwatch.GetTimestamp());
        if (origin.ProcessStartToEntryMilliseconds is { } offset)
        {
            Assert.True(offset >= 0d, $"offset {offset}");
        }
    }

    private static ProfileSceneLoadTimeline Timeline()
    {
        return new ProfileSceneLoadTimeline(new ProfileClockOrigin(EntryTimestamp, ProcessStartToEntryMs));
    }

    private static ProfileSceneLoadTimeline Completed(int sceneGeneration)
    {
        var timeline = Timeline();
        timeline.MarkDataLoadStart(At(2_000));
        timeline.MarkDataLoaded(At(9_000));
        timeline.MarkCellGridBuilt(At(9_400), sceneGeneration);
        timeline.MarkFirstPresentedFrame(At(9_450), 812, sceneGeneration);
        timeline.MarkStreamingQuiescent(At(15_250), 1_190, sceneGeneration);
        return timeline;
    }

    /// <summary>The <see cref="Stopwatch" /> timestamp <paramref name="milliseconds" /> after the entry point.</summary>
    private static long At(long milliseconds)
    {
        return EntryTimestamp + milliseconds * Stopwatch.Frequency / 1000;
    }
}
