using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>The skeleton-folder idle probe order the static pose and the animated preview share.</summary>
public sealed class ActorIdlePoseCandidatesTests
{
    private const string MaleFolder = @"meshes\characters\_male\";
    private const string FemaleFolder = @"meshes\characters\_female\";

    private static readonly string[] MaleProbeOrder =
    [
        @"meshes\characters\_male\locomotion\mtidle.kf",
        @"meshes\characters\_male\idle.kf"
    ];

    private static readonly string[] FemaleProbeOrder =
    [
        @"meshes\characters\_female\locomotion\mtidle.kf",
        @"meshes\characters\_male\locomotion\mtidle.kf",
        @"meshes\characters\_female\idle.kf",
        @"meshes\characters\_male\idle.kf"
    ];

    /// <summary>Fallout's locomotion idle is probed before Oblivion's folder idle.</summary>
    [Fact]
    public void MaleFolderProbesMtidleThenIdle()
    {
        var candidates = ActorIdlePoseCandidates.Standard(MaleFolder);

        Assert.Equal(MaleProbeOrder, candidates.Select(static candidate => candidate.Path).ToArray());
        Assert.All(candidates, static candidate =>
            Assert.Equal(BethesdaViewerActorIdleReason.SkeletonFolderIdle, candidate.Reason));
    }

    /// <summary>Each file falls back to its male copy before the next file is tried.</summary>
    [Fact]
    public void FemaleFolderFallsBackPerFile()
    {
        var candidates = ActorIdlePoseCandidates.Standard(FemaleFolder);

        Assert.Equal(FemaleProbeOrder, candidates.Select(static candidate => candidate.Path).ToArray());
        Assert.Equal(BethesdaViewerActorIdleReason.SkeletonFolderIdle, candidates[0].Reason);
        Assert.Equal(BethesdaViewerActorIdleReason.MaleSkeletonFallback, candidates[1].Reason);
        Assert.Equal(BethesdaViewerActorIdleReason.SkeletonFolderIdle, candidates[2].Reason);
        Assert.Equal(BethesdaViewerActorIdleReason.MaleSkeletonFallback, candidates[3].Reason);
    }

    /// <summary>An Oblivion-like listing with only the male folder idle picks it for a female skeleton.</summary>
    [Fact]
    public void FirstPresentWinsInAFolderListing()
    {
        var listing = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"meshes\characters\_male\idle.kf" };

        var chosen = ActorIdlePoseCandidates.SelectFirst(ActorIdlePoseCandidates.Standard(FemaleFolder),
            listing.Contains);

        var selected = Assert.IsType<ActorIdlePoseCandidate>(chosen);
        Assert.Equal(@"meshes\characters\_male\idle.kf", selected.Path);
        Assert.Equal(BethesdaViewerActorIdleReason.MaleSkeletonFallback, selected.Reason);
        Assert.Null(ActorIdlePoseCandidates.SelectFirst(ActorIdlePoseCandidates.Standard(FemaleFolder),
            static _ => false));
    }

    /// <summary>The Fallout creature last resort separates the walk cycle from the idles.</summary>
    [Fact]
    public void CreatureFallbackSeparatesMovement()
    {
        Assert.Equal(BethesdaViewerActorIdleReason.MovementClip,
            CreatureCompositionPlanner.ClassifyCreatureFallback("locomotion\\mtforward.kf"));
        Assert.Equal(BethesdaViewerActorIdleReason.CreatureFallbackIdle,
            CreatureCompositionPlanner.ClassifyCreatureFallback("idleanims\\specialidle_sniff.kf"));
    }
}
