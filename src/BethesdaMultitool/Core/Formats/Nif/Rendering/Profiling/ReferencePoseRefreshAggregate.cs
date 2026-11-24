using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

/// <summary>
///     Per-interval figures of the reference renderer's staged pose refresh, fed one frame's reference stats at a
///     time by the frame profile accumulator: refreshes started and not needed, publications by how they were built
///     and by trigger, and the build length and envelope margin of the pose refreshes that published inside their
///     budget.
/// </summary>
internal sealed class ReferencePoseRefreshAggregate
{
    private readonly Dictionary<int, int> _discarded = [];
    private readonly Dictionary<int, int> _finishedEarly = [];
    private readonly Dictionary<int, int> _oneFrame = [];
    private readonly Dictionary<int, int> _spread = [];

    /// <summary>Frames that started a staged pose refresh.</summary>
    internal int Starts { get; private set; }

    /// <summary>Pose refreshes whose replaced envelope the camera did not leave.</summary>
    internal int Unneeded { get; private set; }

    /// <summary>Frames whose camera was outside the published envelope.</summary>
    internal int EnvelopeLeftFrames { get; private set; }

    /// <summary>Pose refreshes published by a staged build inside its budget.</summary>
    internal int PoseRefreshPublications { get; private set; }

    /// <summary>Sum of the frames those builds advanced over.</summary>
    internal int PoseRefreshBuildFramesSum { get; private set; }

    /// <summary>Longest of those builds, in frames.</summary>
    internal int PoseRefreshBuildFramesMax { get; private set; }

    /// <summary>Least slack (units) left in the replaced envelope at those publications; null when there was none.
    /// A negative value means a set was drawn outside its envelope.</summary>
    internal double? PoseRefreshSlackLeftMin { get; private set; }

    /// <summary>The build estimate (ms) of the last frame added.</summary>
    internal double EstimateMilliseconds { get; private set; }

    /// <summary>Frames whose shadow capture was armed.</summary>
    internal int ShadowArmedFrames { get; private set; }

    /// <summary>Armed frames whose shadow replay could use the per-cascade prefixes.</summary>
    internal int ShadowPrefixFrames { get; private set; }

    /// <summary>Adds one frame's reference stats.</summary>
    internal void Add(WorldRenderStats references)
    {
        if (references.ReferencePoseRefreshStarted)
        {
            Starts++;
        }

        if (references.ReferencePoseRefreshUnneeded)
        {
            Unneeded++;
        }

        if (references.ReferencePublishedEnvelopeLeft)
        {
            EnvelopeLeftFrames++;
        }

        if (references.ReferenceDiscardedBuildTrigger != 0)
        {
            Increment(_discarded, references.ReferenceDiscardedBuildTrigger);
        }

        if (references.ReferenceShadowCascadePrefixState != 0)
        {
            ShadowArmedFrames++;
            if (references.ReferenceShadowCascadePrefixState == 2)
            {
                ShadowPrefixFrames++;
            }
        }

        EstimateMilliseconds = references.ReferencePoseRefreshEstimateMilliseconds;
        if (!references.ReferenceBatchBuildPublished)
        {
            return;
        }

        var trigger = references.ReferenceBatchBuildTrigger;
        var frames = references.ReferencePublishedBuildFrames;
        if (references.ReferenceBatchBuildSynchronousFallback || frames <= 1)
        {
            // Built in this one frame: a synchronous rebuild, or a staged build its first slice completed.
            Increment(_oneFrame, trigger);
            return;
        }

        if (references.ReferenceStagedBuildFinishedEarly)
        {
            Increment(_finishedEarly, trigger);
            return;
        }

        Increment(_spread, trigger);
        if (trigger != ReferenceBatchBuildPolicy.PoseRefreshTriggerCode)
        {
            return;
        }

        PoseRefreshPublications++;
        PoseRefreshBuildFramesSum += frames;
        PoseRefreshBuildFramesMax = Math.Max(PoseRefreshBuildFramesMax, frames);
        var slack = references.ReferencePublishedSlackLeft;
        PoseRefreshSlackLeftMin = PoseRefreshSlackLeftMin is { } least ? Math.Min(least, slack) : slack;
    }

    /// <summary>Staged builds discarded inside Render, by trigger code.</summary>
    internal Dictionary<string, int> DiscardedByTrigger() => Snapshot(_discarded);

    /// <summary>Publications of builds staged over several frames inside their budget, by trigger code.</summary>
    internal Dictionary<string, int> SpreadByTrigger() => Snapshot(_spread);

    /// <summary>Publications of staged builds finished unbudgeted (envelope left), by trigger code.</summary>
    internal Dictionary<string, int> FinishedEarlyByTrigger() => Snapshot(_finishedEarly);

    /// <summary>Publications built in one frame, by trigger code.</summary>
    internal Dictionary<string, int> OneFrameByTrigger() => Snapshot(_oneFrame);

    /// <summary>Starts a new interval.</summary>
    internal void Reset()
    {
        _discarded.Clear();
        _finishedEarly.Clear();
        _oneFrame.Clear();
        _spread.Clear();
        Starts = 0;
        Unneeded = 0;
        EnvelopeLeftFrames = 0;
        PoseRefreshPublications = 0;
        PoseRefreshBuildFramesSum = 0;
        PoseRefreshBuildFramesMax = 0;
        PoseRefreshSlackLeftMin = null;
        EstimateMilliseconds = 0;
        ShadowArmedFrames = 0;
        ShadowPrefixFrames = 0;
    }

    private static void Increment(Dictionary<int, int> histogram, int key)
    {
        histogram[key] = histogram.TryGetValue(key, out var count) ? count + 1 : 1;
    }

    private static Dictionary<string, int> Snapshot(Dictionary<int, int> histogram)
    {
        return histogram.ToDictionary(
            pair => pair.Key.ToString(CultureInfo.InvariantCulture),
            pair => pair.Value,
            StringComparer.Ordinal);
    }
}
