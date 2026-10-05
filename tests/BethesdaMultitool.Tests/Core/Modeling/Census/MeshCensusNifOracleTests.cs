using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Census;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.RealAsset;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     Bucket B, the NIF census against the independent probe (plan section 8): every file of the cut-1a cover manifest
///     against <c>cut1a-probe-expectations.jsonl</c> (the default scope, so no <c>anim:</c> tag is compared) and every
///     file of the cut-1b cover manifest against <c>cut1b-probe-expectations.jsonl.gz</c> (scope <c>cut1b</c> with
///     payloads, the <c>anim:</c> vocabulary included, a <c>.kf</c> read with its pinned skeleton). Per file: the key, the
///     verdict (a declined file is Unsupported; a cut-1a <c>.kf</c>, read with no skeleton in reach, is Unsupported with
///     the reader's skeleton reason), the block-type multiset, and the tags two-way, a family the reader's vocabulary
///     lists as absent or the census marked undecidable for the file skipped and counted. Since cut-2 slice K1 the one
///     cut-1a row the probe's default scope declines and the reader reads, the 20.0.0.4 scene graph
///     collisionboxstatic.nif, is Supported with the probe's block table; its tags are not compared (the declined record
///     carries none, and the nodes-only read types no geometry or material to tag).
/// </summary>
/// <remarks>
///     Controls (<see cref="Control_ThePlantedMutations_AreEachReported" />), on the first comparable real row: the
///     probe's tags with <c>blend=ONE/ONE</c> planted, the census tags with one tag removed, and the census block types
///     with one count decremented must each be reported. Fixtures and expectations resolve through the existing
///     resolvers, so <c>BETHESDA_TEST_DATA_ROOT</c> applies; an absent fixture skips, never returns early.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class MeshCensusNifOracleTests
{
    private const string MeshesPrefix = "meshes/";
    private const string ExplicitPrefix = "fo3-fallback/";

    [Theory]
    [MemberData(nameof(Cut1aCoverManifest.Rows), MemberType = typeof(Cut1aCoverManifest))]
    public async Task Cut1a_TheCensusAgreesWithTheProbe(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut1aCoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var expectation = Cut1aProbeExpectations.Require(file);
        var bytes = Cut1aFixtureResolver.Require(file);
        // The probe tags speccompanion from the source path on every key (little-endian files ship inside the X360
        // archive too), so the census takes the expectation row's platform, as the cut-1b theory below does.
        var platform = MeshCensusOracleRuns.ConsolePlatform(Text(expectation, "platform"));

        var record = await MeshCensusOracleRuns.CensusAsync(bytes, file.DataRelativePath, platform);

        Assert.Equal(Text(expectation, "key"), record.Key);
        Assert.Equal(sha256, record.Sha256);
        if (expectation["declined"] is not null && IsReadLegacySceneGraph(bytes))
        {
            Assert.True(record.Verdict == MeshCensusVerdict.Supported, $"{file}: {record.Verdict} ({record.Reason})");
            var mismatch = MeshCensusOracleComparison.BlockTypeMismatch(
                MeshCensusOracleComparison.ExpectedBlockTypes(expectation), record.BlockTypes);
            Assert.True(mismatch is null, $"{file}: block types differ: {mismatch}");
        }
        else if (expectation["declined"] is not null)
        {
            Assert.Equal(MeshCensusVerdict.Unsupported, record.Verdict);
        }
        else if (file.IsAnimationStream)
        {
            Assert.Equal(MeshCensusVerdict.Unsupported, record.Verdict);
            Assert.StartsWith(NifModelSkeletonResolver.NoSkeletonReason, record.Reason, StringComparison.Ordinal);
        }
        else
        {
            AssertAgrees(file.ToString(), expectation, record, static tag =>
                !tag.StartsWith(MeshCensusTagFamily.AnimationPrefix, StringComparison.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(Cut1bCoverManifest.Rows), MemberType = typeof(Cut1bCoverManifest))]
    public async Task Cut1b_TheCensusAgreesWithTheProbe_AnimationTagsIncluded(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut1bCoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var expectation = Cut1bProbeExpectations.Require(file);
        var bytes = Cut1bFixtureResolver.Require(file);
        var platform = MeshCensusOracleRuns.ConsolePlatform(Text(expectation, "platform"));

        var record = await CensusAsync(file, bytes, platform);

        Assert.Equal(Text(expectation, "key"), record.Key);
        Assert.Equal(sha256, record.Sha256);
        if (expectation["declined"] is not null)
        {
            Assert.Equal(MeshCensusVerdict.Unsupported, record.Verdict);
        }
        else if (Cut1bAnimationStage.KnownRefusals.TryGetValue(sha256, out var refusal))
        {
            // The probe parses this file and the NIF reader refuses it before any tag exists (the documented
            // non-finite transform; Cut1bAnimationStage.KnownRefusals is the one list): the census must report that
            // refusal, and a listed file that reads Supported fails, so the list cannot go stale.
            Assert.NotEqual(MeshCensusVerdict.Supported, record.Verdict);
            Assert.Contains(refusal, record.Reason ?? string.Empty, StringComparison.Ordinal);
            Assert.Skip($"{file}: the NIF reader refuses it, so the census derives no tags: {record.Reason}");
        }
        else
        {
            AssertAgrees(file.ToString(), expectation, record, null);
        }
    }

    /// <summary>
    ///     The three planted mutations of plan section 8 item 4 on the first cut-1a cover file the census reads with tags
    ///     and no blend: each must be reported by the same comparison the theories make.
    /// </summary>
    [Fact]
    public async Task Control_ThePlantedMutations_AreEachReported()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut1aCoverManifest.Files.FirstOrDefault(static f => !f.IsDeclinedControl && !f.IsAnimationStream &&
                                                                       !f.IsBigEndian);
        Assert.SkipWhen(file is null, "The cut-1a cover manifest is not present.");
        var expectation = Cut1aProbeExpectations.Require(file!);
        var record = await MeshCensusOracleRuns.CensusAsync(Cut1aFixtureResolver.Require(file!), file!.DataRelativePath);
        Assert.Equal(MeshCensusVerdict.Supported, record.Verdict);
        var expectedTags = Tags(expectation).Where(static t => !t.StartsWith(MeshCensusTagFamily.AnimationPrefix,
            StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(expectedTags, static t => MeshCensusTagFamily.Of(t) == "blend");
        Assert.NotEmpty(record.Tags);

        var planted = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId,
            [.. expectedTags, "blend=ONE/ONE"], record.Tags, record.Undecidable, NotAnimation);
        var removedTag = record.Tags.First(static t =>
            !t.StartsWith(MeshCensusTagFamily.AnimationPrefix, StringComparison.Ordinal));
        var removed = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId, expectedTags,
            record.Tags.Where(t => t != removedTag), record.Undecidable, NotAnimation);
        var blockTypes = MeshCensusOracleComparison.ExpectedBlockTypes(expectation);
        var decremented = new Dictionary<string, int>(record.BlockTypes!, StringComparer.Ordinal);
        var type = decremented.Keys.First();
        decremented[type]--;

        Assert.Contains("blend=ONE/ONE", planted.Missing);
        Assert.Contains(removedTag, removed.Missing);
        Assert.Null(MeshCensusOracleComparison.BlockTypeMismatch(blockTypes, record.BlockTypes));
        Assert.NotNull(MeshCensusOracleComparison.BlockTypeMismatch(blockTypes, decremented));
    }

    /// <summary>Asserts a read file agrees with its expectation: verdict, block types and tags (see the type summary).</summary>
    private static void AssertAgrees(string label, JsonObject expectation, MeshCensusRecord record,
        Func<string, bool>? inScope)
    {
        Assert.True(record.Verdict == MeshCensusVerdict.Supported, $"{label}: {record.Verdict} ({record.Reason})");
        var mismatch = MeshCensusOracleComparison.BlockTypeMismatch(
            MeshCensusOracleComparison.ExpectedBlockTypes(expectation), record.BlockTypes);
        Assert.True(mismatch is null, $"{label}: block types differ: {mismatch}");
        var comparison = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId, Tags(expectation),
            record.Tags, record.Undecidable, inScope);
        MeshCensusOracleRuns.Report(label, comparison);
        Assert.True(comparison.Agrees, $"{label}:\n{comparison.Describe()}");
    }

    /// <summary>
    ///     Censuses a cut-1b file: a <c>.kf</c> that needs a skeleton with its pinned skeleton (a walk-up pin through a
    ///     data-root resolver holding the skeleton at its pinned path, a Fallout 3 fallback pin through
    ///     <c>bmt.skeleton</c>), exactly as <see cref="NifAnimationA2EndToEndOracleTests" /> reads it; anything else alone.
    /// </summary>
    private static async Task<MeshCensusRecord> CensusAsync(Cut1bCoverFile file, byte[] bytes, string? platform)
    {
        var path = VirtualPath(file.Entry);
        if (!file.NeedsSkeleton)
        {
            return await MeshCensusOracleRuns.CensusAsync(bytes, path, platform);
        }

        Assert.SkipWhen(file.Skeleton is null, $"{file}: no pinned skeleton ({file.SkeletonMissing}).");
        var pin = file.Skeleton!;
        var skeletonBytes = Cut1bFixtureResolver.Require(Cut1bCoverManifest.Require(pin.Sha256));
        if (string.Equals(pin.Rule, Cut1bSkeletonCompanion.WalkUpRule, StringComparison.Ordinal))
        {
            await using var companions = NifModelTestSupport.Companions((VirtualPath(pin.Entry), skeletonBytes));
            return await MeshCensusOracleRuns.CensusAsync(bytes, path, platform,
                new ModelCompanionResolver(companions.ResolveAsync));
        }

        var name = ExplicitPrefix + VirtualPath(pin.Entry);
        return await MeshCensusOracleRuns.CensusAsync(bytes, path, platform,
            NifModelKfFixtures.OneFile(name, skeletonBytes), name);
    }

    /// <summary>
    ///     True when the reader's probe admits the file as a 20.0.0.4 scene graph read for its nodes (cut-2 slice K1), the
    ///     one kind of file the cut-1a probe scope declines that the reader now reads.
    /// </summary>
    private static bool IsReadLegacySceneGraph(byte[] bytes)
    {
        var probe = NifModelTestSupport.Probe(bytes);
        return probe.Kind == ModelProbeKind.Supported &&
               probe.Evidence!.Description.EndsWith(NifModelProbe.LegacySceneGraphSuffix, StringComparison.Ordinal);
    }

    /// <summary>True for a tag outside the animation vocabulary (the cut-1a probe ran at the default scope).</summary>
    private static bool NotAnimation(string tag)
    {
        return !tag.StartsWith(MeshCensusTagFamily.AnimationPrefix, StringComparison.Ordinal);
    }

    /// <summary>The expectation's tags.</summary>
    private static IEnumerable<string> Tags(JsonObject expectation)
    {
        return expectation["tags"]!.AsArray().Select(static t => t!.GetValue<string>());
    }

    /// <summary>A string member of an expectation, or null.</summary>
    private static string? Text(JsonObject expectation, string name)
    {
        return expectation[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    }

    /// <summary>A manifest entry as a Data-relative path under <c>meshes/</c>.</summary>
    private static string VirtualPath(string entry)
    {
        return entry.StartsWith(MeshesPrefix, StringComparison.OrdinalIgnoreCase) ? entry : MeshesPrefix + entry;
    }
}
