using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Commands.Esm;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>What the CLI gives a dump's recovery view: analyze's JSON rows, and esm reports refusing a dump.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class CarverCliOutputTests : IDisposable
{
    private readonly CliExeRunner.TempDirectory _directory = CliExeRunner.CreateTempDirectory();

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    /// <summary>
    ///     analyze -f json carries each carved file's category and truncation, and every main record by offset with
    ///     its whole length (header plus data: 24 bytes of header, 20 in Oblivion) and its mapped name.
    /// </summary>
    [Fact]
    public void AnalyzeJson_CarriesCategoryTruncationAndTheMainRecordRows()
    {
        var result = new AnalysisResult { FilePath = "synthetic.dmp", FileSize = 4096 };
        result.CarvedFiles.Add(new CarvedFileInfo
        {
            Offset = 0x200,
            Length = 64,
            FileType = "DDS Texture",
            Category = FileCategory.Texture,
            IsTruncated = true
        });
        result.EsmRecords = new EsmRecordScanResult
        {
            MainRecords =
            [
                new DetectedMainRecord("NPC_", 100, 0, 0x0001_2345, 0x800, true),
                new DetectedMainRecord("CELL", 40, 0, 0x0000_0042, 0x400, false) { HeaderSize = 20 }
            ]
        };
        result.FormIdMap[0x0001_2345] = "SyntheticNpc";

        using var json = JsonDocument.Parse(AnalyzeCommand.SerializeResultToJson(result));

        var carved = Assert.Single(json.RootElement.GetProperty("carvedFiles").EnumerateArray());
        Assert.Equal("Texture", carved.GetProperty("category").GetString());
        Assert.True(carved.GetProperty("isTruncated").GetBoolean());
        var records = json.RootElement.GetProperty("esmMainRecords").EnumerateArray().ToList();
        Assert.Equal(2, records.Count);
        Assert.Equal(0x400, records[0].GetProperty("offset").GetInt64());
        Assert.Equal("CELL", records[0].GetProperty("recordType").GetString());
        Assert.Equal(60, records[0].GetProperty("length").GetInt64());
        Assert.False(records[0].TryGetProperty("name", out _));
        Assert.Equal(0x800, records[1].GetProperty("offset").GetInt64());
        Assert.Equal(124, records[1].GetProperty("length").GetInt64());
        Assert.Equal(0x0001_2345u, records[1].GetProperty("formId").GetUInt32());
        Assert.Equal("SyntheticNpc", records[1].GetProperty("name").GetString());
        Assert.True(records[1].GetProperty("isBigEndian").GetBoolean());
    }

    /// <summary>
    ///     A file with the minidump magic is refused with the command that does read it; nothing is written.
    /// </summary>
    [Fact]
    public async Task EsmReports_RefusesAMemoryDumpWithoutWritingReports()
    {
        var dump = Path.Combine(_directory.Path, "synthetic.dmp");
        var bytes = new byte[64];
        "MDMP"u8.CopyTo(bytes);
        await File.WriteAllBytesAsync(dump, bytes, TestContext.Current.CancellationToken);
        var output = Path.Combine(_directory.Path, "reports");

        var result = await SemanticTes3CommandInvoker.InvokeAsync(EsmReportsCommand.Create(), [dump, "-o", output],
            TestContext.Current.CancellationToken);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains("analyze <dump> -e <directory>", result.Output, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }
}
