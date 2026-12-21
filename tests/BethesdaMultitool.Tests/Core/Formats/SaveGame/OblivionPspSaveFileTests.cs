using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.SaveGame.Psp;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

public sealed class OblivionPspSaveFileTests
{
    [Fact]
    public void PlainFileExposesProfilesAndKeepsAmbiguousBytes()
    {
        WithSlot(Plain(), null, (folder, payload) =>
        {
            var read = Assert.IsType<ClassicSaveDetails>(OblivionPspSaveFile.TryRead(payload));
            Assert.Equal(BethesdaGame.OblivionPsp, read.Game);
            Assert.Contains(read.Fields, field => field.Section == "Profile0 / Param" && field.Name == "Name" && field.Value == "AB");
            Assert.Contains(read.Fields, field => field.Name == "ZoneName" && field.Value == "0x2400B808 (unresolved bytes)");
            Assert.Contains(read.Fields, field => field.Name == "Profile count" && field.Value == "1");
            Assert.Equal(payload, OblivionPspSaveFile.FindPayload(folder));
            Assert.Equal(AnalysisFileType.ClassicGameData, FileTypeDetector.Detect(folder));
            var plan = ExploreSourcePlanner.Create(folder);
            Assert.Equal(payload, plan.AnalysisPath);
            Assert.Equal(GameSourceKind.Save, plan.Resolution?.Kind);
            Assert.Equal(BethesdaGame.OblivionPsp, plan.Resolution?.Game);
            Assert.Equal(GameSourcePlatform.Psp, plan.Resolution?.Platform);
            var slot = Assert.Single(ClassicSaveSlotRecord.Find(BethesdaGame.OblivionPsp, payload));
            Assert.Contains(slot.ReadRows(key => key)!, row => row.Name == "Name" && row.Value == "AB");
        });
    }

    [Fact]
    public void EncryptedPayloadRequiresMatchingCompanionMetadata()
    {
        var encrypted = new byte[65552];
        WithSlot(encrypted, null, (_, payload) => Assert.Null(OblivionPspSaveFile.TryRead(payload)));
        WithSlot(encrypted, Sfo("ULUS00000OtherGame"), (_, payload) => Assert.Null(OblivionPspSaveFile.TryRead(payload)));
        WithSlot(encrypted, Sfo("ULUS10210Oblivion"), (folder, payload) =>
        {
            var metadata = Path.Combine(folder, "PARAM.SFO");
            var read = Assert.IsType<ClassicSaveDetails>(ClassicSaveDetails.TryRead(metadata));
            Assert.Equal(payload, read.SourcePath);
            Assert.Equal(BethesdaGame.OblivionPsp, read.Game);
            Assert.Contains(read.Fields, field => field.Name == "Reader" && field.Value.Contains("Encrypted OB.SAV", StringComparison.Ordinal));
            Assert.DoesNotContain(read.Fields, field => field.Section.StartsWith("Profile", StringComparison.Ordinal));
        });
    }

    [Fact]
    public void RejectsMalformedChildCountWithinFixedSizeBuffer()
    {
        var data = Plain();
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(6), ushort.MaxValue);
        WithSlot(data, null, (_, payload) => Assert.Throws<InvalidDataException>(() => OblivionPspSaveFile.TryRead(payload)));
    }

    private static void WithSlot(byte[] payload, byte[]? metadata, Action<string, string> check)
    {
        var folder = Directory.CreateTempSubdirectory();
        var path = Path.Combine(folder.FullName, "OB.SAV");
        var sfo = Path.Combine(folder.FullName, "PARAM.SFO");
        try
        {
            File.WriteAllBytes(path, payload);
            if (metadata is not null) File.WriteAllBytes(sfo, metadata);
            check(folder.FullName, path);
        }
        finally
        {
            File.Delete(path);
            File.Delete(sfo);
            folder.Delete();
        }
    }

    private static byte[] Plain()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        Entry(writer, "SaveData", 0, [], 2, 0x5eb464e9);
        Entry(writer, "Unlockables", 0, [], 0);
        Entry(writer, "Profile0", 0, [], 1);
        Entry(writer, "Param", 0, [], 2);
        Entry(writer, "Name", 10, [0x41, 0x42, 0, 8], 0);
        Entry(writer, "ZoneName", 10, [0x24, 0, 0xb8, 8], 0);
        stream.SetLength(65536);
        return stream.ToArray();
    }

    private static void Entry(BinaryWriter writer, string name, ushort type, byte[] value, ushort childCount, uint hash = 0)
    {
        writer.Write((ushort)36);
        writer.Write(type);
        writer.Write((ushort)value.Length);
        writer.Write(childCount);
        writer.Write(hash);
        var bytes = Encoding.ASCII.GetBytes(name);
        writer.Write(bytes);
        writer.Write(new byte[32 - bytes.Length]);
        writer.Write(value);
    }

    private static byte[] Sfo(string directory)
    {
        static byte[] Text(string value) => Encoding.UTF8.GetBytes(value + '\0');
        var rows = new (string Key, ushort Format, byte[] Value)[]
        {
            ("CATEGORY", 0x204, Text("MS")),
            ("SAVEDATA_DIRECTORY", 0x204, Text(directory)),
            ("TITLE", 0x204, Text("Oblivion")),
            ("SAVEDATA_DETAIL", 0x204, Text("Oblivion Save Game")),
            ("SAVEDATA_FILE_LIST", 4, "OB.SAV\0"u8.ToArray())
        };
        var keyTable = rows.SelectMany(row => Text(row.Key)).ToArray();
        var keyStart = 20 + rows.Length * 16;
        var valueStart = keyStart + keyTable.Length;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("\0PSF"u8);
        writer.Write(0x101);
        writer.Write(keyStart);
        writer.Write(valueStart);
        writer.Write(rows.Length);
        var keyOffset = 0;
        var valueOffset = 0;
        foreach (var row in rows)
        {
            writer.Write((ushort)keyOffset);
            writer.Write(row.Format);
            writer.Write(row.Value.Length);
            writer.Write(row.Value.Length);
            writer.Write(valueOffset);
            keyOffset += Text(row.Key).Length;
            valueOffset += row.Value.Length;
        }
        writer.Write(keyTable);
        foreach (var row in rows) writer.Write(row.Value);
        return stream.ToArray();
    }
}
