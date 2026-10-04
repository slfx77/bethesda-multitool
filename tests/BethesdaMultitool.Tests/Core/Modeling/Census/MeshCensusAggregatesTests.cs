using BethesdaMultitool.Core.Modeling.Census;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     The per-key and global counters (plan section 7.1) over hand-built records: counts are of distinct files (the
///     SHA-256), so a file seen in two inputs counts once; a record without a digest counts as itself; a key's block
///     types and tags count the files carrying them.
/// </summary>
/// <remarks>Control: changing one tag of one file moves exactly that count, so the counts read the tags.</remarks>
public sealed class MeshCensusAggregatesTests
{
    [Fact]
    public void Counts_PerKeyAndGlobal_AreOfDistinctFiles()
    {
        var records = Records("b");

        var keys = MeshCensusAggregates.ByKey(records);
        var tags = MeshCensusAggregates.Tags(records);

        Assert.Equal(["k1", "k2"], keys.Select(static k => k.Key).ToArray());
        var k1 = keys[0];
        Assert.Equal("bmt.nif", k1.Reader);
        Assert.Equal(2, k1.Files);
        Assert.Equal(2, k1.Supported);
        Assert.Equal(0, k1.Declined);
        Assert.Equal(2, k1.BlockTypes["NiNode"]);
        Assert.Equal(1, k1.BlockTypes["NiTriShape"]);
        Assert.Equal(2, k1.Tags["a"]);
        Assert.Equal(1, k1.Tags["b"]);

        var k2 = keys[1];
        Assert.Equal(1, k2.Files);
        Assert.Equal(1, k2.Declined);
        Assert.Empty(k2.BlockTypes);

        Assert.Equal(2, tags["a"]);
        Assert.Equal(1, tags["b"]);
        Assert.Equal(4, MeshCensusAggregates.Distinct(records).Count);
    }

    [Fact]
    public void Control_AChangedTag_MovesExactlyThatCount()
    {
        var before = MeshCensusAggregates.Tags(Records("b"));
        var after = MeshCensusAggregates.Tags(Records("c"));

        Assert.Equal(1, before["b"]);
        Assert.False(after.ContainsKey("b"));
        Assert.Equal(1, after["c"]);
        Assert.Equal(before["a"], after["a"]);
    }

    [Fact]
    public void FailureVerdicts_AreFailedNotAttemptedAndCanceled()
    {
        Assert.True(MeshCensusAggregates.IsFailure(MeshCensusVerdict.Failed));
        Assert.True(MeshCensusAggregates.IsFailure(MeshCensusVerdict.NotAttempted));
        Assert.True(MeshCensusAggregates.IsFailure(MeshCensusVerdict.Canceled));
        Assert.False(MeshCensusAggregates.IsFailure(MeshCensusVerdict.Supported));
        Assert.False(MeshCensusAggregates.IsFailure(MeshCensusVerdict.Unsupported));
        Assert.False(MeshCensusAggregates.IsFailure(MeshCensusVerdict.NotAModel));
        Assert.False(MeshCensusAggregates.IsFailure(MeshCensusVerdict.Ambiguous));
    }

    /// <summary>
    ///     Five records: s1 read twice (inputs 0 and 1) with tag a; s2 read with tags a and <paramref name="secondTag" />;
    ///     s3 declined under k2; and a non-model with no digest, which has no key.
    /// </summary>
    private static MeshCensusRecord[] Records(string secondTag)
    {
        return
        [
            Read(0, "one.nif", "s1", ["a"], ["NiNode"]),
            Read(1, "again/one.nif", "s1", ["a"], ["NiNode"]),
            Read(0, "two.nif", "s2", ["a", secondTag], ["NiNode", "NiTriShape"]),
            new MeshCensusRecord
            {
                InputIndex = 0, Entry = "old.nif", SourcePath = "old.nif", Verdict = MeshCensusVerdict.Unsupported,
                Key = "k2", Sha256 = "s3", Size = 3, Reader = "bmt.nif"
            },
            new MeshCensusRecord
            {
                InputIndex = 0, Entry = "notes.txt", SourcePath = "notes.txt", Verdict = MeshCensusVerdict.NotAModel
            }
        ];
    }

    /// <summary>A Supported k1 record.</summary>
    private static MeshCensusRecord Read(int input, string entry, string sha256, string[] tags, string[] types)
    {
        return new MeshCensusRecord
        {
            InputIndex = input,
            Entry = entry,
            SourcePath = entry,
            Verdict = MeshCensusVerdict.Supported,
            Key = "k1",
            Sha256 = sha256,
            Size = 10,
            Reader = "bmt.nif",
            BlockTypes = types.ToDictionary(static t => t, static _ => 1, StringComparer.Ordinal),
            Tags = tags
        };
    }
}
