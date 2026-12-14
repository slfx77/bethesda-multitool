using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Dmp;
using BethesdaMultitool.Core.Coverage;
using BethesdaMultitool.Core.Recovery;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Dmp;

/// <summary>
///     <c>dmp coverage -f json</c> and the app's Coverage tab read one set of tables (CoverageTables): the summary,
///     the classification breakdown and each gap's Classification, Recoverable and Evidence columns. The fixture has
///     two gaps (0x1000, 600 bytes, asset management; 0x2000, 400 bytes, zero fill) and three recoverable candidates:
///     two in the first gap (one promoted), one at the second gap's offset with another size.
/// </summary>
public sealed class DmpCoverageJsonTests
{
    /// <summary>
    ///     The classification table names each class as the tab does and orders them by bytes; the Recoverable and
    ///     Evidence columns count the candidates of their own gap only. Near misses: the enum name
    ///     ("AssetManagement") in place of the tab's name; candidates matched by offset alone, which would give the
    ///     second gap the stray candidate.
    /// </summary>
    [Fact]
    public void TheTablesNameEachClassificationAndCountTheCandidatesOfItsOwnGap()
    {
        var classification = CoverageTables.ClassificationRows(Coverage());

        Assert.Equal("Classification|Bytes|Share|Regions", string.Join("|", classification[0]));
        Assert.Equal("Asset Mgmt", classification[1][0]);
        Assert.Equal("1", classification[1][3]);
        Assert.Equal("Zero Fill", classification[2][0]);

        var byGap = CoverageTables.CandidatesByGap(Candidates());
        byGap.TryGetValue((0x1000, 600), out var first);
        byGap.TryGetValue((0x2000, 400), out var second);
        Assert.Equal("2 (1 eligible)", CoverageTables.RecoverableSummary(first));
        Assert.Equal("Raw ESM NPC_ x2", CoverageTables.RecoverableEvidence(first));
        Assert.Equal("", CoverageTables.RecoverableSummary(second));
        Assert.Equal("", CoverageTables.RecoverableEvidence(second));
    }

    /// <summary>
    ///     The document holds the summary table (its last row Uncovered), every gap with the tab's columns and its
    ///     context only where it has one, and no PDB section without <c>--pdb</c>.
    /// </summary>
    [Fact]
    public void TheJsonDocumentHoldsTheTabsTablesAndEveryGap()
    {
        using var stream = new MemoryStream();
        CoverageCommand.WriteJson(stream, "coverage.dmp", Coverage(), Candidates(),
            TestContext.Current.CancellationToken);

        using var document = JsonDocument.Parse(stream.ToArray());
        var root = document.RootElement;
        Assert.False(root.TryGetProperty("error", out _));
        Assert.Equal(3, root.GetProperty("recoverableCandidates").GetInt32());
        var summary = root.GetProperty("summary");
        Assert.Equal("Coverage", summary.GetProperty("columns")[0].GetString());
        var summaryRows = summary.GetProperty("rows");
        Assert.Equal("Uncovered", summaryRows[summaryRows.GetArrayLength() - 1][0].GetString());
        Assert.Equal("Asset Mgmt", root.GetProperty("classification").GetProperty("rows")[0][0].GetString());

        var gaps = root.GetProperty("gaps");
        Assert.Equal(2, gaps.GetArrayLength());
        var first = gaps[0];
        Assert.Equal(1, first.GetProperty("index").GetInt32());
        Assert.Equal(0x1000, first.GetProperty("fileOffset").GetInt64());
        Assert.Equal("0x00001000", first.GetProperty("fileOffsetText").GetString());
        Assert.Equal(600, first.GetProperty("size").GetInt64());
        Assert.Equal("Asset Mgmt", first.GetProperty("classification").GetString());
        Assert.Equal("2 (1 eligible)", first.GetProperty("recoverable").GetString());
        Assert.Equal("Raw ESM NPC_ x2", first.GetProperty("evidence").GetString());
        Assert.Equal(@"textures\a.dds", first.GetProperty("context").GetString());
        var second = gaps[1];
        Assert.Equal("Zero Fill", second.GetProperty("classification").GetString());
        Assert.Equal("", second.GetProperty("recoverable").GetString());
        Assert.False(second.TryGetProperty("context", out _));
        Assert.False(root.TryGetProperty("pdbGlobals", out _));
    }

    /// <summary>A dump the analysis cannot read gives its error and no tables.</summary>
    [Fact]
    public void AnUnreadableDumpWritesItsErrorAndNoTables()
    {
        using var stream = new MemoryStream();
        CoverageCommand.WriteJson(stream, "coverage.dmp",
            new CoverageResult { Error = "Invalid or missing minidump info" }, null,
            TestContext.Current.CancellationToken);

        using var document = JsonDocument.Parse(stream.ToArray());
        Assert.Equal("Invalid or missing minidump info", document.RootElement.GetProperty("error").GetString());
        Assert.False(document.RootElement.TryGetProperty("gaps", out _));
    }

    /// <summary>
    ///     The shipped exe writes exactly one document on stdout for a dump (progress and the log go to stderr). Near
    ///     miss: a progress or log line on stdout, which makes the document unparsable.
    /// </summary>
    [Fact]
    public async Task TheShippedExeWritesOneDocumentOnStdout()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var dump = Path.Combine(directory.Path, "coverage.dmp");
        await File.WriteAllBytesAsync(dump,
            new SyntheticMinidumpBuilder().AddRegion(0x82000000, new byte[64 * 1024]).Build(), cancellationToken);

        var run = await CliExeRunner.RunAsync(["dmp", "coverage", dump, "-f", "json"], cancellationToken);

        Assert.True(run.ExitCode == 0, run.Describe());
        using var document = JsonDocument.Parse(run.StandardOutput);
        var root = document.RootElement;
        Assert.False(root.TryGetProperty("error", out _), run.StandardOutput);
        Assert.Equal(new FileInfo(dump).Length, root.GetProperty("fileSize").GetInt64());
        Assert.Equal("Coverage", root.GetProperty("summary").GetProperty("columns")[0].GetString());
        Assert.Equal(JsonValueKind.Array, root.GetProperty("gaps").ValueKind);
    }

    private static CoverageResult Coverage() => new()
    {
        FileSize = 900,
        TotalMemoryRegions = 2,
        TotalRegionBytes = 800,
        MinidumpOverhead = 100,
        TotalRecognizedBytes = 300,
        CategoryBytes = { [CoverageCategory.Module] = 200, [CoverageCategory.CarvedFile] = 100 },
        Gaps =
        [
            new CoverageGap
            {
                FileOffset = 0x1000, Size = 600, Classification = GapClassification.AssetManagement,
                Context = @"textures\a.dds"
            },
            new CoverageGap { FileOffset = 0x2000, Size = 400, Classification = GapClassification.ZeroFill }
        ]
    };

    private static List<DmpGapRecoveryCandidate> Candidates() =>
    [
        new()
        {
            Kind = DmpGapRecoveryCandidateKind.RawEsmRecord, RecordType = "NPC_", GapFileOffset = 0x1000,
            GapSize = 600, Disposition = DmpGapRecoveryDisposition.AuditOnly
        },
        new()
        {
            Kind = DmpGapRecoveryCandidateKind.RawEsmRecord, RecordType = "NPC_", GapFileOffset = 0x1000,
            GapSize = 600, Disposition = DmpGapRecoveryDisposition.PromoteRawRecord
        },
        new()
        {
            Kind = DmpGapRecoveryCandidateKind.RawEsmRecord, RecordType = "WEAP", GapFileOffset = 0x2000,
            GapSize = 999, Disposition = DmpGapRecoveryDisposition.PromoteRawRecord
        }
    ];
}
