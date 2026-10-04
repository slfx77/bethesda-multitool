using BethesdaMultitool.Core.Modeling.Census;
using BethesdaMultitool.Tests.Core.Modeling.Shadowkey;
using BethesdaMultitool.Tests.Core.Modeling.Starfield;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     Bucket B, the gate-2 readers' census against their cover manifests (plan section 8 item 5): every Starfield
///     <c>.mesh</c> cover and edge file (its cell string and its file-level tags, two-way), every Shadowkey pack slot
///     (cell and tags) and every Shadowkey zone (the cell dimensions the reader exposes and the tags), each read by the
///     census from bytes verified against the manifest pin. A family the reader's static vocabulary lists as absent (for
///     example <c>cullOvershoot</c>, <c>duplicate-payload</c>, <c>cell:painted</c>) is skipped and counted.
/// </summary>
/// <remarks>
///     Control (<see cref="Control_APlantedCellDimension_IsReported" />): the first Starfield row's manifest cell with one
///     dimension changed must differ from the census cell, so the cell comparison can fail.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class MeshCensusGateTwoOracleTests
{
    /// <summary>The Starfield cover and edge files.</summary>
    public static TheoryData<string, string> StarfieldRows()
    {
        return Cut2MeshCoverManifest.MeshRows();
    }

    /// <summary>The Shadowkey pack slots.</summary>
    public static TheoryData<string, string> ShadowkeySlotRows()
    {
        return Cut2ShadowkeyCoverManifest.SlotRows();
    }

    /// <summary>The Shadowkey zones.</summary>
    public static TheoryData<string, string> ShadowkeyZoneRows()
    {
        return Cut2ShadowkeyCoverManifest.ZoneRows();
    }

    [Theory]
    [MemberData(nameof(StarfieldRows))]
    public async Task Starfield_TheCellAndTheTagsAgreeWithTheManifest(string name, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut2MeshCoverManifest.Require(name);
        Assert.Equal(sha256, file.Sha256);
        var bytes = Cut2MeshFixtureResolver.Require(file);

        var record = await MeshCensusOracleRuns.CensusAsync(bytes, file.Primary.Entry);

        Assert.True(record.Verdict == MeshCensusVerdict.Supported, $"{file}: {record.Verdict} ({record.Reason})");
        Assert.Equal(sha256, record.Sha256);
        Assert.Equal(file.Cell, StarfieldCell(record.Tags));
        var comparison = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.StarfieldFormatId, file.Tags,
            record.Tags, record.Undecidable, IsNotCell);
        MeshCensusOracleRuns.Report(name, comparison);
        Assert.True(comparison.Agrees, $"{file}:\n{comparison.Describe()}");
    }

    [Theory]
    [MemberData(nameof(ShadowkeySlotRows))]
    public async Task Shadowkey_ASlotsCellAndTagsAgreeWithTheManifest(string name, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = Cut2ShadowkeyFixtureResolver.RequireRoot();
        var row = Cut2ShadowkeyCoverManifest.RequireSlot(name);
        Assert.Equal(sha256, row.Sha256);
        var bytes = Cut2ShadowkeyFixtureResolver.Require(root, row);

        var record = await MeshCensusOracleRuns.CensusAsync(bytes, row.Entry);

        Assert.True(record.Verdict == MeshCensusVerdict.Supported, $"{name}: {record.Verdict} ({record.Reason})");
        Assert.Equal(MeshCensusVocabulary.ShadowkeyMeshFormatId, record.Reader);
        Assert.Equal(ExpectedCell(MeshCensusVocabulary.ShadowkeyMeshFormatId, row.Cell), NamedCell(record.Tags));
        var comparison = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.ShadowkeyMeshFormatId, row.Tags,
            record.Tags, record.Undecidable, IsNotCell);
        MeshCensusOracleRuns.Report(name, comparison);
        Assert.True(comparison.Agrees, $"{name}:\n{comparison.Describe()}");
    }

    /// <summary>
    ///     A zone read the way the shell reads a loose <c>.zmp</c>: the census of the file in its own directory, so the
    ///     reader finds its sibling files there; every pinned file of the zone is verified first.
    /// </summary>
    [Theory]
    [MemberData(nameof(ShadowkeyZoneRows))]
    public async Task Shadowkey_AZonesCellAndTagsAgreeWithTheManifest(string name, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = Cut2ShadowkeyFixtureResolver.RequireRoot();
        var row = Cut2ShadowkeyCoverManifest.RequireZone(name);
        Assert.Equal(sha256, row.Sha256);
        foreach (var (file, pin) in row.Files)
        {
            Cut2ShadowkeyFixtureResolver.RequireFile(root, file, pin);
        }

        var document = await MeshCensusWorkflow.RunAsync([Path.Combine(root, row.Stem + ".zmp")],
            MeshCensusOptions.Default, new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024)),
            TestContext.Current.CancellationToken);

        var record = Assert.Single(document.Files);
        Assert.True(record.Verdict == MeshCensusVerdict.Supported, $"{name}: {record.Verdict} ({record.Reason})");
        Assert.Equal(MeshCensusVocabulary.ShadowkeyZoneFormatId, record.Reader);
        Assert.Equal(ExpectedCell(MeshCensusVocabulary.ShadowkeyZoneFormatId, row.Cell), NamedCell(record.Tags));
        var comparison = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.ShadowkeyZoneFormatId, row.Tags,
            record.Tags, record.Undecidable, IsNotCell);
        MeshCensusOracleRuns.Report(name, comparison);
        Assert.True(comparison.Agrees, $"{name}:\n{comparison.Describe()}");
    }

    [Fact]
    public async Task Control_APlantedCellDimension_IsReported()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut2MeshCoverManifest.Files.FirstOrDefault(static f => f.IsMesh);
        Assert.SkipWhen(file is null, "The cut-2 Starfield cover manifest is not present.");
        var record = await MeshCensusOracleRuns.CensusAsync(Cut2MeshFixtureResolver.Require(file!),
            file!.Primary.Entry);
        var cell = StarfieldCell(record.Tags);
        var parts = file.Cell!.Split('|');
        parts[1] = parts[1] == "w0" ? "w1" : "w0";

        Assert.Equal(file.Cell, cell);
        Assert.NotEqual(string.Join('|', parts), cell);
    }

    /// <summary>The Starfield cell string: the six dimension values in the script's order, joined with <c>|</c>.</summary>
    private static string StarfieldCell(IReadOnlyList<string> tags)
    {
        return string.Join('|', StarfieldCensusTags.CellDimensions.Select(dimension =>
        {
            var prefix = MeshCensusTagFamily.CellPrefix + dimension + "=";
            return tags.SingleOrDefault(tag => tag.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..] ??
                   "?";
        }));
    }

    /// <summary>The census cell as the Shadowkey script spells it: <c>name=value</c> pairs by name, joined with <c>|</c>.</summary>
    private static string NamedCell(IReadOnlyList<string> tags)
    {
        return string.Join('|', tags.Where(static tag => tag.StartsWith(MeshCensusTagFamily.CellPrefix,
                StringComparison.Ordinal))
            .Select(static tag => tag[MeshCensusTagFamily.CellPrefix.Length..]).Order(StringComparer.Ordinal));
    }

    /// <summary>A manifest cell without the dimensions the reader's vocabulary lists as absent.</summary>
    private static string ExpectedCell(string formatId, string cell)
    {
        return string.Join('|', cell.Split('|').Where(pair =>
            !MeshCensusVocabulary.IsAbsent(formatId, MeshCensusTagFamily.CellPrefix + pair[..pair.IndexOf('=')])));
    }

    /// <summary>True for a tag that is not a cell dimension (the manifests list cells and tags apart).</summary>
    private static bool IsNotCell(string tag)
    {
        return !tag.StartsWith(MeshCensusTagFamily.CellPrefix, StringComparison.Ordinal);
    }
}
