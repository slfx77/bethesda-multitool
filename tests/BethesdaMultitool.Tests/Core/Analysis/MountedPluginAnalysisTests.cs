using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Inspection;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.Core.Analysis;

public sealed class MountedPluginAnalysisTests
{
    [Fact]
    public async Task MountedTes3_ResolvesResponseAndNamedCellFromEachDisc()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        foreach (var disc in new[] { "first", "second" })
        {
            var identity = Path.Combine(directory.Path, disc, "data1.hdr", "4", "Tribunal.esm");
            var header = new byte[300];
            F32(1.3f).CopyTo(header, 0);
            S32(3).CopyTo(header, 296);
            var plugin = Join(Record("TES3", ("HEDR", header), ("MAST", Z("Morrowind.esm")), ("DATA", new byte[8])),
                Record("DIAL", ("NAME", Z("my greeting")), ("DATA", new byte[] { (byte)Tes3DialogType.Greeting })),
                Record("INFO", ("INAM", Z("1001")), ("PNAM", Z("")), ("NNAM", Z("")),
                    ("DATA", new byte[12]), ("NAME", Z("Hello from " + disc))),
                CellPlacing("door"));
            using var member = new MemoryStream(plugin, writable: false);
            using var loaded = await UnifiedAnalyzer.AnalyzeMountedPluginAsync(identity, () => member,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.False(member.CanRead);
            Assert.Equal(identity, loaded.FilePath);
            Assert.Equal(plugin.LongLength, loaded.RawResult.FileSize);
            Assert.Equal("Morrowind.esm", Assert.Single(loaded.RawResult.MountedPluginMasters!));
            Assert.Equal(BethesdaGame.Morrowind, loaded.Records.Game);
            var topic = Assert.Single(loaded.Records.DialogTopics);
            var line = Assert.Single(loaded.Records.Dialogues);
            Assert.Equal("my greeting", topic.EditorId);
            Assert.Equal(topic.FormId, line.TopicFormId);
            Assert.Equal("Hello from " + disc, Assert.Single(line.Responses).Text);
            Assert.Equal("Test Room", Assert.Single(loaded.Records.Cells).FullName);
        }
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    [Fact]
    public async Task MountedSupplement_DeferredPlacementReadsTheOriginalMemberAfterItCloses()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var identity = Path.Combine(directory.Path, "data1.hdr", "31", "Knights.esp");
        var hedr = Join(F32(0.8f), S32(2), U32(0x802));
        var plugin = Join(OblivionRecord(0, "TES4", ("HEDR", hedr), ("MAST", Z("Oblivion.esm")),
                ("DATA", new byte[8])),
            OblivionRecord(0x01000800, "STAT", ("EDID", Z("ChapelStatue"))),
            OblivionRecord(0x01000801, "REFR", ("EDID", Z("PlacedStatue")), ("NAME", U32(0x01000800)),
                ("DATA", Join(F32(2.5f), new byte[20]))));
        using var member = new MemoryStream(plugin, writable: false);
        var source = await SemanticSourceSetBuilder.LoadSourceAsync(new SemanticSourceRequest
        {
            FilePath = identity,
            MountedPluginOpenRead = () => member
        }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.False(member.CanRead);
        Assert.Equal(BethesdaGame.Oblivion, source.Records.Game);
        var raw = Assert.IsType<AnalysisResult>(source.RawResult);
        Assert.Equal("Oblivion.esm", raw.ResolveMountedPluginOwner(0x00000800));
        Assert.Equal("Knights.esp", raw.ResolveMountedPluginOwner(0x01000801));
        Assert.Null(raw.ResolveMountedPluginOwner(0x02000800));
        var snapshot = PlacementBrowserCatalog.FromSnapshot(identity, source.FileType, raw, source.Records, source.Resolver);
        var entry = Assert.Single(PlacementBrowserCatalog.Create([snapshot]));
        var row = Assert.IsType<PlacementOccurrence>(entry.Read());
        Assert.Equal(0x01000801u, entry.FormId);
        Assert.Equal("PlacedStatue", row.EditorId);
        Assert.Equal(0x01000800u, row.BaseFormId);
        Assert.Equal("ChapelStatue", row.BaseEditorId);
        Assert.Equal(2.5f, row.X);
        Assert.Empty(Directory.GetFileSystemEntries(directory.Path));
    }

    [Fact]
    public async Task CancellationDuringMemberReadClosesItBeforeParsing()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var member = new CancelDuringRead(Plugin(), cancel);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => UnifiedAnalyzer.AnalyzeMountedPluginAsync(
            "Morrowind.esm", () => member, cancellationToken: cancel.Token));
        Assert.False(member.CanRead);
        Assert.Equal(1, member.Reads);
    }

    [Fact]
    public async Task FailedMemberReadClosesItAndPropagatesTheSourceError()
    {
        using var member = new MemoryStream("ISc("u8.ToArray(), writable: false);
        await Assert.ThrowsAsync<InvalidDataException>(() => UnifiedAnalyzer.AnalyzeMountedPluginAsync(
            "Morrowind.esm", () => member, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(member.CanRead);
    }

    // A PC Oblivion record uses the same subrecords and first 20 header bytes as the 24-byte test writer.
    private static byte[] OblivionRecord(uint id, string signature, params (string, byte[])[] fields)
    {
        var bytes = EsmTestRecordBuilder.BuildRecordBytes(id, signature, false, fields);
        return [.. bytes[..20], .. bytes[24..]];
    }

    private sealed class CancelDuringRead(byte[] bytes, CancellationTokenSource cancel) : MemoryStream(bytes, false)
    {
        internal int Reads { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            Reads++;
            var read = base.Read(buffer, offset, Math.Min(8, count));
            cancel.Cancel();
            return read;
        }
    }
}
