using System.Buffers.Binary;
using System.IO.Compression;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>Nav mesh bytes are read from the plugin when asked for, and equal the ones a load in memory keeps.</summary>
[Collection("Logger")]
public sealed class PluginRecordSourceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-plugin-records-").FullName;

    private string Plugin => Path.Combine(_folder, "NavMeshes.esm");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task NavMeshBytesAreReadFromTheFileAndEqualTheKeptOnes()
    {
        var (kept, read) = await LoadBothAsync();

        Assert.Equal(2, kept.Count);
        Assert.All(kept, static navMesh => Assert.Null(navMesh.RawSubrecordsSource));
        Assert.All(read, static navMesh => Assert.NotNull(navMesh.RawSubrecordsSource));
        AssertSame(kept, read); // The load that read them is closed by now.
        Assert.Equal((3u, 1u), (read[0].VertexCount, read[0].TriangleCount));
        Assert.NotNull(NavMeshGeometry.TryParse(read[1]));
    }

    [Fact]
    public async Task ALoadOrderCopyStillReadsFromTheFile()
    {
        var (kept, read) = await LoadBothAsync();

        var copies = read.Select(static navMesh =>
            RecordCollectionFormIdRebaser.RebaseModel(navMesh, static id => id | 0x05000000, default)).ToList();

        Assert.All(copies, static navMesh => Assert.NotNull(navMesh.RawSubrecordsSource));
        Assert.Equal(kept.Select(static navMesh => navMesh.FormId | 0x05000000), copies.Select(static copy => copy.FormId));
        Assert.Equal(kept.Select(static navMesh => navMesh.CellFormId | 0x05000000),
            copies.Select(static copy => copy.CellFormId));
        AssertSame(kept, copies);
    }

    [Fact]
    public async Task AReplacedPluginIsStillReadAsLoadedAndAChangedOneIsRefused()
    {
        var (kept, read) = await LoadBothAsync();
        var loaded = Path.Combine(_folder, "Loaded.esm");
        File.Move(Plugin, loaded);
        await File.WriteAllBytesAsync(Plugin, new byte[64], TestContext.Current.CancellationToken);
        AssertSame(kept, read);

        File.SetLastWriteTimeUtc(loaded, DateTime.UtcNow.AddMinutes(5));
        Assert.Contains("NavMeshes.esm was changed", Assert.Throws<IOException>(() => read[0].RawSubrecords).Message,
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task ACanceledLoadLetsGoOfThePlugin()
    {
        await File.WriteAllBytesAsync(Plugin, PluginBytes(), TestContext.Current.CancellationToken);
        var analysis = await EsmFileAnalyzer.AnalyzeAsync(Plugin, cancellationToken: TestContext.Current.CancellationToken);
        using var canceled = new CancellationTokenSource();
        var options = new SemanticFileLoadOptions { ParseProgress = new SemanticParseProgressProbe(canceled.Cancel) };

        Assert.ThrowsAny<OperationCanceledException>(() => SemanticFileLoader.LoadFromAnalysisResult(Plugin, analysis,
            AnalysisFileType.EsmFile, options, canceled.Token));

        using var exclusive = new FileStream(Plugin, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(analysis.FileSize, exclusive.Length);
    }

    private static void AssertSame(List<NavMeshRecord> expected, List<NavMeshRecord> actual) => Assert.Equal(
        expected.Select(static navMesh => navMesh.RawSubrecords.Select(static sub =>
            (sub.Signature, Convert.ToHexString(sub.Bytes))).ToList()),
        actual.Select(static navMesh => navMesh.RawSubrecords.Select(static sub =>
            (sub.Signature, Convert.ToHexString(sub.Bytes))).ToList()));

    /// <summary>The same plugin loaded from memory, where its bytes are kept, and from disk, with that load closed.</summary>
    private async Task<(List<NavMeshRecord> Kept, List<NavMeshRecord> Read)> LoadBothAsync()
    {
        var bytes = PluginBytes();
        await File.WriteAllBytesAsync(Plugin, bytes, TestContext.Current.CancellationToken);
        var analysis = await EsmFileAnalyzer.AnalyzeAsync(Plugin, cancellationToken: TestContext.Current.CancellationToken);
        using var inMemory = SemanticFileLoader.LoadFromAnalysisResult(Path.Combine(_folder, "Absent.esm"), analysis,
            AnalysisFileType.EsmFile, null, new ByteArrayMemoryAccessor(bytes), bytes.Length);
        using var onDisk = SemanticFileLoader.LoadFromAnalysisResult(Plugin, analysis, AnalysisFileType.EsmFile,
            (SemanticFileLoadOptions?)null);
        return (inMemory.Records.NavMeshes, onDisk.Records.NavMeshes);
    }

    private static byte[] PluginBytes()
    {
        const uint compressed = 0x00040000;
        return new EsmTestFileBuilder().AddTopLevelGrup("NAVM",
            EsmTestFileBuilder.BuildRecord("NAVM", 0x00006000, 0, NavMesh(0x00001000)),
            Compressed(EsmTestFileBuilder.BuildRecord("NAVM", 0x00006001, compressed, NavMesh(0x00001001)))).Build();
    }

    private static (string, byte[])[] NavMesh(uint cell)
    {
        var data = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(data, cell);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), 3); // vertices
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), 1); // triangles
        var triangle = new byte[16];
        triangle[2] = 1;
        triangle[4] = 2;
        return
        [
            ("NVER", [11, 0, 0, 0]),
            ("DATA", data),
            ("NVVX", Enumerable.Range(0, 36).Select(i => (byte)(i + cell)).ToArray()),
            ("NVTR", triangle)
        ];
    }

    /// <summary>Stores a record's payload as the game does: its size, then a zlib stream.</summary>
    private static byte[] Compressed(byte[] record)
    {
        const int header = 24;
        using var stored = new MemoryStream();
        stored.Write(record, 0, header);
        stored.Write(BitConverter.GetBytes(record.Length - header));
        using (var zlib = new ZLibStream(stored, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(record, header, record.Length - header);
        }

        var result = stored.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4), result.Length - header);
        return result;
    }
}
