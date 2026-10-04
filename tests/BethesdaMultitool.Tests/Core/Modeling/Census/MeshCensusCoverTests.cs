using BethesdaMultitool.Core.Modeling.Census;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     The cover selector (plan section 7.2) on hand-built item sets: the cover tool's own greedy-3 instance
///     (<c>tools/scripts/nif_cover.py</c> selftest T1: two disjoint four-item halves and a five-item distractor that
///     overlaps both), where greedy picks three and reverse-delete pruning keeps the two halves; the tie rules in
///     isolation; the collapse of identical item sets; the per-key wiring with the declined control and
///     <c>alsoIn</c>; and determinism.
/// </summary>
/// <remarks>
///     Controls: a cover that drops one chosen file leaves an item uncovered (so the uncovered check can fail), and
///     swapping two sizes flips the tie-broken choice (so the size rule is what decides it).
/// </remarks>
public sealed class MeshCensusCoverTests
{
    private static readonly string[] Items = ["i0", "i1", "i2", "i3", "i4", "i5", "i6", "i7"];

    [Fact]
    public void TheToolsGreedyThreeInstance_GreedyPicksThree_AndPruningKeepsTheTwoHalves()
    {
        var selection = MeshCensusCover.Select(SelftestInstance());

        Assert.Equal(["distractor", "half2", "half1"], selection.Greedy.Select(static c => c.Sha256).ToArray());
        Assert.Equal(["half2", "half1"], selection.Chosen.Select(static c => c.Sha256).ToArray());
        Assert.Equal(200, selection.Chosen.Sum(static c => c.Size));
        Assert.Empty(selection.Uncovered);
        Assert.Equal(8, selection.Universe.Count);
        Assert.Equal(3, selection.Candidates);
        Assert.Equal(3, selection.DistinctItemSets);
    }

    /// <summary>Control: without one of the pruned cover's files an item is left uncovered, which the check sees.</summary>
    [Fact]
    public void Control_DroppingAChosenFile_LeavesAnItemUncovered()
    {
        var selection = MeshCensusCover.Select(SelftestInstance());
        var universe = selection.Universe.ToHashSet(StringComparer.Ordinal);

        foreach (var dropped in selection.Chosen)
        {
            var covered = selection.Chosen.Where(c => !ReferenceEquals(c, dropped)).SelectMany(static c => c.Items)
                .ToHashSet(StringComparer.Ordinal);
            Assert.NotEmpty(universe.Except(covered));
        }

        Assert.Empty(universe.Except(selection.Chosen.SelectMany(static c => c.Items)));
    }

    [Fact]
    public void EqualGain_FewerBytesWins_AndSwappingTheSizesFlipsTheChoice()
    {
        var first = MeshCensusCover.Select([new("aaa", 50, ["x"]), new("bbb", 40, ["x"]), new("ccc", 90, ["y"])]);
        var swapped = MeshCensusCover.Select([new("aaa", 40, ["x"]), new("bbb", 50, ["x"]), new("ccc", 90, ["y"])]);

        Assert.Contains(first.Chosen, static c => c.Sha256 == "bbb");
        Assert.DoesNotContain(first.Chosen, static c => c.Sha256 == "aaa");
        Assert.Contains(swapped.Chosen, static c => c.Sha256 == "aaa");
        Assert.DoesNotContain(swapped.Chosen, static c => c.Sha256 == "bbb");
    }

    [Fact]
    public void EqualGainAndBytes_TheLowerSha256Wins()
    {
        var selection = MeshCensusCover.Select([new("bbbb", 10, ["x", "z"]), new("aaaa", 10, ["x", "y"])]);

        Assert.Equal("aaaa", selection.Greedy[0].Sha256);
    }

    [Fact]
    public void MoreNewItems_WinOverFewerBytes()
    {
        var selection = MeshCensusCover.Select([new("small", 1, ["a"]), new("large", 1000, ["a", "b"])]);

        Assert.Equal(["large"], selection.Chosen.Select(static c => c.Sha256).ToArray());
    }

    [Fact]
    public void IdenticalItemSets_CollapseToTheSmallestFile()
    {
        var selection = MeshCensusCover.Select(
        [
            new("ffff", 30, ["a", "b"]), new("eeee", 20, ["b", "a"]), new("dddd", 20, ["a", "b"]),
            new("cccc", 5, ["c"])
        ]);

        Assert.Equal(4, selection.Candidates);
        Assert.Equal(2, selection.DistinctItemSets);
        Assert.Equal(["dddd", "cccc"], selection.Chosen.Select(static c => c.Sha256).ToArray());
    }

    [Fact]
    public void ARepeatedSha256_IsOneCandidate()
    {
        var selection = MeshCensusCover.Select([new("same", 10, ["a"]), new("same", 10, ["a"])]);

        Assert.Equal(1, selection.Candidates);
        Assert.Single(selection.Chosen);
    }

    [Fact]
    public void ForKeys_CoversSupportedKeys_DeclinedKeysGetTheirSmallestControl_AndAlsoInListsRepeats()
    {
        MeshCensusRecord[] records =
        [
            Record(0, "a.nif", "k1", "s1", 100, MeshCensusVerdict.Supported, ["t1"]),
            Record(1, "copy/a.nif", "k1", "s1", 100, MeshCensusVerdict.Supported, ["t1"]),
            Record(0, "b.nif", "k1", "s2", 50, MeshCensusVerdict.Supported, ["t2"]),
            Record(0, "old1.nif", "k0", "s3", 70, MeshCensusVerdict.Unsupported, []),
            Record(0, "old2.nif", "k0", "s4", 60, MeshCensusVerdict.Unsupported, []),
            Record(0, "broken.nif", "k2", "s5", 10, MeshCensusVerdict.Failed, [])
        ];

        var covers = MeshCensusCover.ForKeys(records);

        Assert.Equal(["k0", "k1"], covers.Select(static k => k.Key).ToArray());
        var declined = Assert.Single(covers[0].Files);
        Assert.Equal(MeshCensusCoverFile.DeclinedControlRole, declined.Role);
        Assert.Equal("old2.nif", declined.Entry);
        Assert.Equal(0, declined.ItemCount);

        var cover = covers[1];
        Assert.Equal(2, cover.Files.Count);
        Assert.All(cover.Files, static f => Assert.Equal(MeshCensusCoverFile.CoverRole, f.Role));
        var repeated = Assert.Single(cover.Files, static f => f.Sha256 == "s1");
        Assert.Equal("a.nif", repeated.Entry);
        Assert.Equal(0, repeated.Input);
        Assert.Equal([(1, "copy/a.nif")], repeated.AlsoIn.ToArray());
        Assert.Equal(2, cover.Candidates);
        Assert.Equal(1, cover.BlockTypeItems);
        Assert.Equal(2, cover.TagItems);
    }

    [Fact]
    public void TwoSelections_OverTheSameCandidatesInAnotherOrder_AreIdentical()
    {
        var forward = MeshCensusCover.Select(SelftestInstance());
        var reversed = MeshCensusCover.Select(SelftestInstance().Reverse());

        Assert.Equal(forward.Chosen.Select(static c => c.Sha256), reversed.Chosen.Select(static c => c.Sha256));
        Assert.Equal(forward.Greedy.Select(static c => c.Sha256), reversed.Greedy.Select(static c => c.Sha256));
    }

    /// <summary>The cover tool's T1 instance: half1 = i0..i3 and half2 = i4..i7 (100 B each), distractor = i0, i1, i2, i4, i5 (90 B).</summary>
    private static IEnumerable<MeshCensusCoverCandidate> SelftestInstance()
    {
        return
        [
            new MeshCensusCoverCandidate("half1", 100, Items[..4]),
            new MeshCensusCoverCandidate("half2", 100, Items[4..]),
            new MeshCensusCoverCandidate("distractor", 90, [Items[0], Items[1], Items[2], Items[4], Items[5]])
        ];
    }

    /// <summary>A census record with one block type (<c>NiNode</c>) and the given tags.</summary>
    private static MeshCensusRecord Record(int input, string entry, string key, string sha256, long size,
        MeshCensusVerdict verdict, string[] tags)
    {
        return new MeshCensusRecord
        {
            InputIndex = input,
            Entry = entry,
            SourcePath = entry,
            Verdict = verdict,
            Key = key,
            Sha256 = sha256,
            Size = size,
            Reader = "bmt.nif",
            BlockTypes = verdict == MeshCensusVerdict.Supported
                ? new Dictionary<string, int>(StringComparer.Ordinal) { ["NiNode"] = 1 }
                : null,
            Tags = tags
        };
    }
}
