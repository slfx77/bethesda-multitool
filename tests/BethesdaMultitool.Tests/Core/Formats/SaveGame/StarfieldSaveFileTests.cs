using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.SaveGame.Starfield;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

public sealed class StarfieldSaveFileTests
{
    private const int BlockSize = 262144;

    [Fact]
    public void ReadsHeaderAndFormIdCountAcrossBlockBoundary()
    {
        WithFile(Wrap(CreateBody()), path =>
        {
            Assert.True(StarfieldSaveFile.Probe(path));
            var save = Assert.IsType<ClassicSaveDetails>(StarfieldSaveFile.TryRead(path));
            Assert.Equal(BethesdaGame.Starfield, save.Game);
            Assert.Contains(save.Fields, field => field.Name == "Name" && field.Value == "Sample");
            Assert.Contains(save.Fields, field => field.Section == "Plugins" && field.Value == "Starfield.esm");
            Assert.Contains(save.Fields, field => field.Section == "Secondary plugins" && field.Value == "OldMars.esm");
            Assert.Contains(save.Fields, field => field.Name == "Form ID count" && field.Value == "2");
            Assert.Null(save.Picture);
        });
    }

    [Fact]
    public void RefusesMismatchedFormIdCount()
    {
        WithFile(Wrap(CreateBody(3)), path => Assert.Throws<InvalidDataException>(() => StarfieldSaveFile.TryRead(path)));
    }

    [Fact]
    public void RejectsTruncatedWrapperAndOtherBcpsContents()
    {
        var valid = Wrap(CreateBody());
        WithFile(valid[..^1], path => Assert.False(StarfieldSaveFile.Probe(path)));
        var unrelated = Wrap("not a Starfield save"u8.ToArray());
        WithFile(unrelated, path =>
        {
            Assert.False(StarfieldSaveFile.Probe(path));
            Assert.Null(StarfieldSaveFile.TryRead(path));
        });
    }

    [Fact]
    public void DirectSaveRoutesResolveStarfieldAndListItsOwnSlot()
    {
        WithFile(Wrap(CreateBody()), path =>
        {
            Assert.Equal(AnalysisFileType.ClassicGameData, FileTypeDetector.Detect(path));
            var plan = ExploreSourcePlanner.Create(path);
            Assert.Equal(path, plan.AnalysisPath);
            Assert.Equal(GameSourceKind.Save, plan.Resolution?.Kind);
            Assert.Equal(BethesdaGame.Starfield, plan.Resolution?.Game);
            var details = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(path));
            Assert.Equal(BethesdaGame.Starfield, details.Game);
            var slot = Assert.Single(ClassicSaveSlotRecord.Find(BethesdaGame.Starfield, path));
            Assert.Equal(path, slot.SavePath);
            var rows = slot.ReadRows(key => key);
            Assert.NotNull(rows);
            Assert.Contains(rows, row => row.Category == "Character" && row.Name == "Name" && row.Value == "Sample");
        });
    }

    private static void WithFile(byte[] bytes, Action<string> check)
    {
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(path, bytes);
            check(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static byte[] CreateBody(uint formIdCount = 2)
    {
        using var body = new MemoryStream();
        using var writer = new BinaryWriter(body);
        writer.Write("SFS_SAVEGAME"u8);
        var header = Encode(w =>
        {
            w.Write(27u);
            w.Write(7u);
            w.Write((byte)0);
            Text(w, "Sample");
            w.Write(5u);
            Text(w, "New Atlantis");
            Text(w, "0d.1h.30m");
            Text(w, "Human");
            w.Write((ushort)0);
            w.Write(10f);
            w.Write(100f);
            w.Write(new DateTime(2023, 9, 6, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc());
            w.Write(0u);
            w.Write(0u);
            w.Write(0u);
        });
        writer.Write(header.Length);
        writer.Write(header);
        writer.Write((byte)104);
        Text(writer, "1.7.36.0");
        Text(writer, "1.7.36.0");
        var plugins = Encode(w =>
        {
            w.Write((byte)1);
            Text(w, "Starfield.esm");
            w.Write((ushort)1);
            Text(w, "OldMars.esm");
            w.Write((ushort)1);
        });
        writer.Write(plugins.Length);
        writer.Write(plugins);
        var dataStart = (uint)body.Position + 100;
        const uint formStart = BlockSize - 2;
        const uint formEnd = formStart + 12;
        foreach (var word in new uint[] { formStart, formEnd, dataStart, dataStart, dataStart, dataStart, 0, 0, 0, 0, 0, formEnd + 8 })
            writer.Write(word);
        for (var index = 12; index < 25; index++) writer.Write(0u);
        body.SetLength(formEnd + 8);
        body.Position = formStart;
        writer.Write(formIdCount);
        writer.Write(0x00001234u);
        writer.Write(0x01005678u);
        return body.ToArray();
    }

    private static byte[] Wrap(byte[] body)
    {
        var blocks = body.Chunk(BlockSize).Select(block =>
        {
            using var compressed = new MemoryStream();
            using (var stream = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true)) stream.Write(block);
            return compressed.ToArray();
        }).ToArray();
        var payload = (72 + blocks.Length * 4 + 15) & ~15;
        return Encode(w =>
        {
            w.Write("BCPS"u8);
            w.Write(1u);
            foreach (var value in new ulong[] { 72, 0, (ulong)payload, (ulong)body.Length, 1073741824, BlockSize, 16 })
                w.Write(value);
            w.Write(0x103u);
            w.Write("ZIP "u8);
            foreach (var block in blocks) w.Write(block.Length);
            w.Write(new byte[payload - (int)w.BaseStream.Position]);
            foreach (var block in blocks)
            {
                w.Write(block);
                w.Write(new byte[(-block.Length) & 15]);
            }
        });
    }

    private static byte[] Encode(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        write(writer);
        return stream.ToArray();
    }

    private static void Text(BinaryWriter writer, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        writer.Write((ushort)bytes.Length);
        writer.Write(bytes);
    }
}
