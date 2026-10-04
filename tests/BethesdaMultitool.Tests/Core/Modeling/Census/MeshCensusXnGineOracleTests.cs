using BethesdaMultitool.Core.Modeling.Census;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Modeling.RealAsset;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     Bucket B, the XnGine <c>.3D</c> census against the cut-1c cover manifest (plan section 8 item 5): every static
///     mesh row read through the route the cut-1c oracle uses (<see cref="Cut1cXnGineCover.ReadAsync" />: the archive
///     entry with its container facts, the loose file with its install's game, or an in-memory copy of a shadowed
///     duplicate entry with the manifest's game), then the census key and tagger applied to that read: the key is the
///     catalog variant of the row's tag and its game's plane header, and the tags carry the row's <c>tag</c>,
///     <c>game</c> and <c>container</c>.
/// </summary>
/// <remarks>
///     A shadowed duplicate (an ARCH3D id whose later entry the archive path cannot address) is read from memory, where
///     no container answers, so its census container is <c>loose</c> and the comparison says so rather than skipping
///     the row. Control (<see cref="Control_AnotherGameOrTag_IsNotTheRows" />): the row's tag and game swapped for others
///     are absent from the census tags, so a tagger that emitted every value would fail.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class MeshCensusXnGineOracleTests
{
    private const string ShadowedRoute = "shadowed-duplicate";

    /// <summary>The static mesh rows of the cut-1c manifest.</summary>
    public static TheoryData<string, string> StaticRows()
    {
        return Cut1cXnGineCover.StaticRows();
    }

    [Theory]
    [MemberData(nameof(StaticRows))]
    public async Task TheKeyAndTheTagGameAndContainer_AgreeWithTheManifest(string name, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var (file, read, tags, key) = await CensusAsync(name, sha256);

        Assert.Equal(XnGineModelFormatMetadata.DescribeVariant(file.Tag!, read.PlaneHeaderLength), key);
        Assert.Contains("tag=" + file.Tag, tags);
        Assert.Contains("game=" + file.Game, tags);
        var container = read.Route == ShadowedRoute ? XnGineCensusTags.LooseContainer : file.Container;
        Assert.Contains("container=" + container, tags);
        Assert.Contains("planeheader=" + read.PlaneHeaderLength, tags);
        Assert.Single(tags, static tag => tag.StartsWith("container=", StringComparison.Ordinal));
        Assert.Single(tags, static tag => tag.StartsWith("game=", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Control_AnotherGameOrTag_IsNotTheRows()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var row = Cut1cCoverManifest.Files.FirstOrDefault(Cut1cXnGineCover.IsStaticMesh);
        Assert.SkipWhen(row is null, "The cut-1c cover manifest is not present.");
        var (file, _, tags, _) = await CensusAsync(row!.Name, row.Sha256);

        Assert.DoesNotContain("game=" + (file.Game == "Battlespire" ? "Daggerfall" : "Battlespire"), tags);
        Assert.DoesNotContain("tag=" + (file.Tag == "v2.7" ? "v2.6" : "v2.7"), tags);
    }

    /// <summary>Reads one row through the cut-1c route and applies the census key and tagger.</summary>
    private static async Task<(Cut1cCoverFile File, Cut1cXnGineCover.Read Read, IReadOnlyList<string> Tags, string Key)>
        CensusAsync(string name, string sha256)
    {
        var file = Cut1cCoverManifest.Files.Single(f => string.Equals(f.Name, name, StringComparison.Ordinal));
        Assert.Equal(sha256, file.Sha256);
        var owned = new List<IAsyncDisposable>();
        try
        {
            var read = await Cut1cXnGineCover.ReadAsync(file, ModelNativeDetail.Metadata, owned,
                purpose: ModelReadPurpose.Inspection);
            var tags = MeshCensusTagger.Tag(MeshCensusVocabulary.XnGineFormatId, read.Result, Probe(read.Bytes), null,
                read.Bytes.Length);
            var (key, _) = MeshCensusFacts.KeyAndVariants(MeshCensusVocabulary.XnGineFormatId, read.Result.Document,
                null);
            return (file, read, tags.SortedTags(), key);
        }
        finally
        {
            foreach (var resource in owned)
            {
                await resource.DisposeAsync();
            }
        }
    }

    /// <summary>The XnGine reader's own probe of the record (the tagger takes the result the read was selected with).</summary>
    private static ModelProbeResult Probe(byte[] bytes)
    {
        var length = Math.Min(bytes.Length, ModelSourceCandidate.MaximumProbeBytes);
        var entry = new AssetEntry(new AssetReference("census-oracle", "probe/record.3d"), bytes.Length);
        return new XnGineModelReader().Probe(new ModelSourceCandidate(entry, bytes.AsSpan(0, length),
            length == bytes.Length));
    }
}
