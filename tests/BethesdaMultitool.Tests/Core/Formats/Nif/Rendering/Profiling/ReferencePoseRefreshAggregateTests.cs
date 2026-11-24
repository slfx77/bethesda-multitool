using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     The per-interval pose-refresh figures the frame profile accumulator emits, fed hand-built frame stats: counts,
///     publications by how they were built and by trigger, and the frames and slack of in-budget pose refreshes.
/// </summary>
public sealed class ReferencePoseRefreshAggregateTests
{
    private const int PoseRefresh = 11;

    [Fact]
    public void Counts_starts_unneeded_and_envelope_frames()
    {
        var aggregate = new ReferencePoseRefreshAggregate();
        aggregate.Add(new WorldRenderStats
        {
            ReferencePoseRefreshStarted = true,
            ReferencePublishedEnvelopeLeft = true,
        });
        aggregate.Add(new WorldRenderStats
        {
            ReferencePoseRefreshStarted = true,
            ReferencePoseRefreshUnneeded = true,
        });
        aggregate.Add(new WorldRenderStats
        {
            ReferencePoseRefreshStarted = true,
            ReferencePublishedEnvelopeLeft = true,
        });

        Assert.Equal(3, aggregate.Starts);
        Assert.Equal(1, aggregate.Unneeded);
        Assert.Equal(2, aggregate.EnvelopeLeftFrames);
    }

    [Fact]
    public void A_spread_pose_refresh_feeds_frames_and_slack()
    {
        var aggregate = new ReferencePoseRefreshAggregate();
        aggregate.Add(Publication(PoseRefresh, 7, slack: 96));
        aggregate.Add(Publication(PoseRefresh, 9, slack: -4));

        Assert.Equal(2, aggregate.PoseRefreshPublications);
        Assert.Equal(16, aggregate.PoseRefreshBuildFramesSum);
        Assert.Equal(9, aggregate.PoseRefreshBuildFramesMax);
        // A negative slack is kept: it means a set was drawn outside its envelope.
        Assert.Equal<double?>(-4.0, aggregate.PoseRefreshSlackLeftMin);
        Assert.Equal(new Dictionary<string, int> { ["11"] = 2 }, aggregate.SpreadByTrigger());
    }

    [Fact]
    public void No_pose_refresh_gives_a_null_slack()
    {
        var aggregate = new ReferencePoseRefreshAggregate();
        aggregate.Add(Publication(10, 12, slack: 50));

        Assert.Null(aggregate.PoseRefreshSlackLeftMin);
        Assert.Equal(0, aggregate.PoseRefreshPublications);
        Assert.Equal(new Dictionary<string, int> { ["10"] = 1 }, aggregate.SpreadByTrigger());
    }

    [Fact]
    public void An_early_finish_is_its_own_class()
    {
        var aggregate = new ReferencePoseRefreshAggregate();
        var stats = Publication(PoseRefresh, 4, slack: -30);
        stats.ReferenceStagedBuildFinishedEarly = true;
        aggregate.Add(stats);

        Assert.Equal(new Dictionary<string, int> { ["11"] = 1 }, aggregate.FinishedEarlyByTrigger());
        Assert.Empty(aggregate.SpreadByTrigger());
        Assert.Null(aggregate.PoseRefreshSlackLeftMin);
        Assert.Equal(0, aggregate.PoseRefreshPublications);
    }

    [Fact]
    public void A_synchronous_fallback_and_a_one_frame_build_are_one_frame()
    {
        var aggregate = new ReferencePoseRefreshAggregate();
        var fallback = Publication(5, 6, slack: 0);
        fallback.ReferenceBatchBuildSynchronousFallback = true;
        aggregate.Add(fallback);
        aggregate.Add(Publication(2, 1, slack: 0));

        Assert.Equal(new Dictionary<string, int> { ["5"] = 1, ["2"] = 1 }, aggregate.OneFrameByTrigger());
        Assert.Empty(aggregate.SpreadByTrigger());
        Assert.Empty(aggregate.FinishedEarlyByTrigger());
    }

    [Fact]
    public void Discards_are_counted_by_trigger()
    {
        var aggregate = new ReferencePoseRefreshAggregate();
        aggregate.Add(new WorldRenderStats { ReferenceDiscardedBuildTrigger = 10 });
        aggregate.Add(new WorldRenderStats { ReferenceDiscardedBuildTrigger = 10 });
        aggregate.Add(new WorldRenderStats { ReferenceDiscardedBuildTrigger = PoseRefresh });
        aggregate.Add(new WorldRenderStats());

        Assert.Equal(new Dictionary<string, int> { ["10"] = 2, ["11"] = 1 }, aggregate.DiscardedByTrigger());
    }

    [Fact]
    public void Shadow_prefix_state()
    {
        var aggregate = new ReferencePoseRefreshAggregate();
        foreach (var state in new[] { 0, 1, 2, 2 })
        {
            aggregate.Add(new WorldRenderStats { ReferenceShadowCascadePrefixState = state });
        }

        Assert.Equal(3, aggregate.ShadowArmedFrames);
        Assert.Equal(2, aggregate.ShadowPrefixFrames);
    }

    [Fact]
    public void The_estimate_is_the_one_of_the_last_frame()
    {
        var aggregate = new ReferencePoseRefreshAggregate();
        aggregate.Add(new WorldRenderStats { ReferencePoseRefreshEstimateMilliseconds = 200 });
        aggregate.Add(new WorldRenderStats { ReferencePoseRefreshEstimateMilliseconds = 160 });

        Assert.Equal(160.0, aggregate.EstimateMilliseconds);
    }

    [Fact]
    public void Reset_clears_everything()
    {
        var aggregate = new ReferencePoseRefreshAggregate();
        var early = Publication(PoseRefresh, 4, slack: 1);
        early.ReferenceStagedBuildFinishedEarly = true;
        aggregate.Add(early);
        aggregate.Add(Publication(PoseRefresh, 7, slack: 96));
        aggregate.Add(Publication(2, 1, slack: 0));
        aggregate.Add(new WorldRenderStats
        {
            ReferencePoseRefreshStarted = true,
            ReferencePoseRefreshUnneeded = true,
            ReferencePublishedEnvelopeLeft = true,
            ReferenceDiscardedBuildTrigger = 10,
            ReferenceShadowCascadePrefixState = 2,
            ReferencePoseRefreshEstimateMilliseconds = 120,
        });

        aggregate.Reset();

        Assert.Equal(0, aggregate.Starts);
        Assert.Equal(0, aggregate.Unneeded);
        Assert.Equal(0, aggregate.EnvelopeLeftFrames);
        Assert.Equal(0, aggregate.PoseRefreshPublications);
        Assert.Equal(0, aggregate.PoseRefreshBuildFramesSum);
        Assert.Equal(0, aggregate.PoseRefreshBuildFramesMax);
        Assert.Null(aggregate.PoseRefreshSlackLeftMin);
        Assert.Equal(0.0, aggregate.EstimateMilliseconds);
        Assert.Equal(0, aggregate.ShadowArmedFrames);
        Assert.Equal(0, aggregate.ShadowPrefixFrames);
        Assert.Empty(aggregate.DiscardedByTrigger());
        Assert.Empty(aggregate.SpreadByTrigger());
        Assert.Empty(aggregate.FinishedEarlyByTrigger());
        Assert.Empty(aggregate.OneFrameByTrigger());
    }

    private static WorldRenderStats Publication(int trigger, int frames, double slack)
    {
        return new WorldRenderStats
        {
            ReferenceBatchBuildPublished = true,
            ReferenceBatchBuildTrigger = trigger,
            ReferencePublishedBuildFrames = frames,
            ReferencePublishedSlackLeft = slack,
        };
    }
}
