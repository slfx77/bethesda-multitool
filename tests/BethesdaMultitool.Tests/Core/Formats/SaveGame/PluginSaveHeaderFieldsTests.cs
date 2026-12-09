using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     Synthetic saves in the layouts measured on 218 real Skyrim, Special Edition and Fallout 4 saves (December 9,
///     2026; see <see cref="PluginSaveHeaderFields" />).
/// </summary>
public sealed class PluginSaveHeaderFieldsTests
{
    private static readonly long SavedTicks =
        new DateTime(2026, 12, 5, 6, 53, 33).Ticks - new DateTime(1601, 1, 1).Ticks;
    private static readonly string[] SkyrimOnly = ["Skyrim.esm"];
    private static readonly string[] OriginalPlugins = ["Skyrim.esm", "Update.esm"];
    private static readonly string[] PluginIndexes = ["00", "01"];
    private static readonly string[] SurvivalLight = ["ccQDRSSE001-SurvivalMode.esl"];
    private static readonly string[] Fallout4Plugins = ["Fallout4.esm", "DLCRobot.esm"];
    private static readonly string[] Fallout4Light = ["ccBGSFO4001-PipBoy(Black).esl"];
    private static readonly string[] ListedSaves = ["quicksave.ess", "Save1.ess"];
    private static readonly byte[] BjornName = [0x42, 0x6A, 0xF6, 0x72, 0x6E];
    private static readonly byte[] UnreadBody = [1, 2, 3, 4];
    private static readonly byte[] Trailer = [0xEE, 0xEE, 0xEE];

    [Fact]
    public void OriginalSkyrimSave_ReadsHeaderScreenshotAndPlugins()
    {
        var tail = PluginInfo(74, null, OriginalPlugins, null);
        using var file = new TempFile(Save("TESV_SAVEGAME", 9, 2, 1, 3, null, tail, name: BjornName));

        var save = PluginSaveHeaderFields.TryRead(file.Path);

        Assert.NotNull(save);
        Assert.Equal(BethesdaGame.Skyrim, save.Game);
        Assert.Equal("TESV_SAVEGAME version 9", Value(save, "Save", "Format"));
        Assert.Equal("32", Value(save, "Save", "Number"));
        Assert.Equal("2026-12-05 06:53:33 UTC", Value(save, "Save", "Saved"));
        Assert.Equal("Björn", Value(save, "Character", "Name"));
        Assert.Equal("43", Value(save, "Character", "Level"));
        Assert.Equal("ImperialRace", Value(save, "Character", "Race"));
        Assert.Equal("Female", Value(save, "Character", "Sex"));
        Assert.Equal("499 / 1150", Value(save, "Character", "Experience"));
        Assert.Equal("Skyrim", Value(save, "Location", "Location"));
        Assert.Equal("082.51.52", Value(save, "Save", "Played time"));
        Assert.Equal("2 × 1", Value(save, "Screenshot", "Size"));
        Assert.Equal("RGB", Value(save, "Screenshot", "Pixels"));
        Assert.Equal("74", Value(save, "Save", "Form version"));
        Assert.Equal(OriginalPlugins, save.Fields.Where(f => f.Section == "Plugins").Select(f => f.Value));
        Assert.Equal(PluginIndexes, save.Fields.Where(f => f.Section == "Plugins").Select(f => f.Name));
        Assert.All(save.Fields.Where(f => f.Section == "Plugins"), f => Assert.True(f.IsSourceName));
        Assert.DoesNotContain(save.Fields, f => f.Section == "Light plugins" || f.Name == "Compression");
    }

    [Fact]
    public void SpecialEditionSave_DecodesItsLz4BodyForThePluginLists()
    {
        var body = PluginInfo(78, null, SkyrimOnly, SurvivalLight);
        var tail = Lz4Body(body, body.Length);
        using var file = new TempFile(Save("TESV_SAVEGAME", 12, 1, 1, 4, 2, tail));

        var save = PluginSaveHeaderFields.TryRead(file.Path);

        Assert.NotNull(save);
        Assert.Equal("LZ4", Value(save, "Save", "Compression"));
        Assert.Equal("RGBA", Value(save, "Screenshot", "Pixels"));
        // The literal run's token would be read as the form version if the body were not decoded.
        Assert.Equal("78", Value(save, "Save", "Form version"));
        Assert.Equal("Skyrim.esm", Value(save, "Plugins", "00"));
        Assert.Equal("ccQDRSSE001-SurvivalMode.esl", Value(save, "Light plugins", "FE 000"));
    }

    [Fact]
    public void SpecialEditionSave_WithAnUnmeasuredCompressionTypeNamesItAndReadsNoBody()
    {
        using var file = new TempFile(Save("TESV_SAVEGAME", 12, 1, 1, 4, 1, UnreadBody));

        var save = PluginSaveHeaderFields.TryRead(file.Path);

        Assert.NotNull(save);
        Assert.Equal("1 (not read)", Value(save, "Save", "Compression"));
        Assert.Equal("Michael", Value(save, "Character", "Name"));
        Assert.DoesNotContain(save.Fields, f => f.Section == "Plugins" || f.Name == "Form version");
    }

    [Fact]
    public void Fallout4Save_ReadsGameVersionAndLightPlugins()
    {
        var tail = PluginInfo(68, "1.10.163.0", Fallout4Plugins, Fallout4Light);
        using var file = new TempFile(Save("FO4_SAVEGAME", 15, 1, 1, 4, null, tail));

        var save = PluginSaveHeaderFields.TryRead(file.Path);

        Assert.NotNull(save);
        Assert.Equal(BethesdaGame.Fallout4, save.Game);
        Assert.Equal("FO4_SAVEGAME version 15", Value(save, "Save", "Format"));
        Assert.Equal("68", Value(save, "Save", "Form version"));
        Assert.Equal("1.10.163.0", Value(save, "Save", "Game version"));
        Assert.Equal("RGBA", Value(save, "Screenshot", "Pixels"));
        Assert.Equal("DLCRobot.esm", Value(save, "Plugins", "01"));
        Assert.Equal("ccBGSFO4001-PipBoy(Black).esl", Value(save, "Light plugins", "FE 000"));
    }

    [Fact]
    public void DamagedSaves_AreRefusedNotMisread()
    {
        var tail = PluginInfo(74, null, SkyrimOnly, null);
        var good = Save("TESV_SAVEGAME", 9, 1, 1, 3, null, tail);

        // A header that declares one byte more than its fields take.
        var badHeader = (byte[])good.Clone();
        var declared = BinaryPrimitives.ReadUInt32LittleEndian(good.AsSpan(13));
        BinaryPrimitives.WriteUInt32LittleEndian(badHeader.AsSpan(13), declared + 1);
        using (var file = new TempFile(badHeader))
        {
            Assert.Throws<InvalidDataException>(() => PluginSaveHeaderFields.TryRead(file.Path));
        }

        // Cut inside the plugin list.
        using (var file = new TempFile(good[..^4]))
        {
            Assert.Throws<InvalidDataException>(() => PluginSaveHeaderFields.TryRead(file.Path));
        }

        // A Special Edition body whose declared uncompressed length is longer than what the block decodes to.
        var body = PluginInfo(78, null, SkyrimOnly, null);
        using (var file = new TempFile(Save("TESV_SAVEGAME", 12, 1, 1, 4, 2, Lz4Body(body, body.Length + 8))))
        {
            Assert.Throws<InvalidDataException>(() => PluginSaveHeaderFields.TryRead(file.Path));
        }

        using (var file = new TempFile(good))
        {
            Assert.NotNull(PluginSaveHeaderFields.TryRead(file.Path));
        }
    }

    [Fact]
    public void OtherSignatures_AreLeftToTheirOwnReaders()
    {
        var fallout3Bytes = new byte[15];
        "FO3SAVEGAME"u8.CopyTo(fallout3Bytes);
        using var fallout3 = new TempFile(fallout3Bytes);
        Assert.Null(PluginSaveHeaderFields.TryRead(fallout3.Path));
        Assert.Null(ClassicSaveDetails.TryRead(fallout3.Path));

        using var skyrim =
            new TempFile(Save("TESV_SAVEGAME", 9, 1, 1, 3, null, PluginInfo(74, null, SkyrimOnly, null)));
        var routed = ClassicSaveDetails.TryRead(skyrim.Path);
        Assert.NotNull(routed);
        Assert.Equal(BethesdaGame.Skyrim, routed.Game);
    }

    [Fact]
    public void SaveFolder_IsChosenByTheInstallsProgram()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var documents = Directory.CreateDirectory(Path.Combine(root.FullName, "Documents")).FullName;
            string Install(string name, string exe)
            {
                var data = Directory.CreateDirectory(Path.Combine(root.FullName, name, "Data")).FullName;
                File.WriteAllBytes(Path.Combine(root.FullName, name, exe), Array.Empty<byte>());
                return Path.Combine(data, "Master.esm");
            }

            string Saves(string folder) =>
                Directory.CreateDirectory(Path.Combine(documents, "My Games", folder, "Saves")).FullName;

            var special = Install("SE", "SkyrimSE.exe");
            var original = Install("LE", "TESV.exe");
            var fallout4 = Install("F4", "Fallout4.exe");
            Assert.Null(PluginSaveHeaderFields.FindSaveFolder(BethesdaGame.Skyrim, special, documents));

            var seSaves = Saves("Skyrim Special Edition");
            var leSaves = Saves("Skyrim");
            var f4Saves = Saves("Fallout4");
            Assert.Equal(seSaves, PluginSaveHeaderFields.FindSaveFolder(BethesdaGame.Skyrim, special, documents));
            var seData = Path.GetDirectoryName(special)!;
            Assert.Equal(seSaves, PluginSaveHeaderFields.FindSaveFolder(BethesdaGame.Skyrim, seData, documents));
            Assert.Equal(leSaves, PluginSaveHeaderFields.FindSaveFolder(BethesdaGame.Skyrim, original, documents));
            Assert.Equal(f4Saves, PluginSaveHeaderFields.FindSaveFolder(BethesdaGame.Fallout4, fallout4, documents));
            Assert.Null(PluginSaveHeaderFields.FindSaveFolder(BethesdaGame.Fallout4, special, documents));
            Assert.Null(PluginSaveHeaderFields.FindSaveFolder(BethesdaGame.FalloutNewVegas, special, documents));

            // A master outside a Data folder names no install.
            var loose = Path.Combine(root.FullName, "SE", "Master.esm");
            Assert.Null(PluginSaveHeaderFields.FindSaveFolder(BethesdaGame.Skyrim, loose, documents));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void SavesFolder_ListsTheGamesSavesInTheRecordsTree()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var tail = PluginInfo(74, null, SkyrimOnly, null);
            var bytes = Save("TESV_SAVEGAME", 9, 1, 1, 3, null, tail);
            File.WriteAllBytes(Path.Combine(folder.FullName, "quicksave.ess"), bytes);
            File.WriteAllBytes(Path.Combine(folder.FullName, "Save1.ess"), bytes);
            File.WriteAllBytes(Path.Combine(folder.FullName, "Save1.skse"), new byte[3]);
            File.WriteAllBytes(Path.Combine(folder.FullName, "steam_autocloud.vdf"), new byte[1]);

            var found = ClassicSaveSlotRecord.Find(BethesdaGame.Skyrim, folder.FullName);
            Assert.Equal(ListedSaves, found.Select(slot => slot.FullName));
            Assert.Empty(ClassicSaveSlotRecord.Find(BethesdaGame.Fallout4, folder.FullName));

            var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
            var rows = found[1].ReadRows(catalog.GetString);
            Assert.NotNull(rows);
            Assert.Contains(rows,
                row => row.Category == "Save" && row.Name == "Played time" && row.Value == "082.51.52");
            Assert.Contains(rows, row => row.Category == "Plugins" && row.Name == "00" && row.Value == "Skyrim.esm");
            var otherGame = new ClassicSaveSlotRecord(BethesdaGame.Fallout4, found[1].SavePath);
            Assert.Null(otherGame.ReadRows(catalog.GetString));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void EveryLabel_HasItsEnglishResource()
    {
        // DisplayLabel falls back to the label itself, so a missing resource would pass a row-name check unseen.
        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var special = PluginInfo(78, null, SkyrimOnly, SurvivalLight);
        byte[][] saves =
        [
            Save("TESV_SAVEGAME", 12, 1, 1, 4, 2, Lz4Body(special, special.Length)),
            Save("FO4_SAVEGAME", 15, 1, 1, 4, null, PluginInfo(68, "1.10.163.0", Fallout4Plugins, Fallout4Light))
        ];
        var labels = new HashSet<string>(StringComparer.Ordinal);
        foreach (var bytes in saves)
        {
            using var file = new TempFile(bytes);
            var save = PluginSaveHeaderFields.TryRead(file.Path);
            Assert.NotNull(save);
            foreach (var field in save.Fields)
            {
                labels.Add(field.Section);
                if (!field.IsSourceName)
                {
                    labels.Add(field.Name);
                }
            }
        }

        Assert.Equal(20, labels.Count);
        Assert.All(labels, label =>
        {
            var key = "ClassicSave_Field_" + string.Concat(label.Where(char.IsAsciiLetterOrDigit));
            Assert.NotEqual(key, catalog.GetString(key));
        });

        // Through the app's own lookup: a pseudo-localized catalog changes every label that has a resource, and a
        // missing one would come back as the label itself or as its decorated key.
        var pseudo = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"), pseudoLocalize: true);
        Assert.All(labels, label =>
        {
            var shown = ClassicSaveDetails.DisplayLabel(label, pseudo.GetString);
            Assert.NotEqual(label, shown);
            Assert.DoesNotContain("ClassicSave_Field_", shown, StringComparison.Ordinal);
        });
    }

    private static string? Value(ClassicSaveDetails save, string section, string name) =>
        save.Fields.SingleOrDefault(f => f.Section == section && f.Name == name)?.Value;

    private static byte[] Save(string magic, uint version, uint width, uint height, int bytesPerPixel,
        ushort? compression, byte[] tail, byte[]? name = null)
    {
        var header = new List<byte>();
        UInt32(header, version);
        UInt32(header, 32);
        Text(header, name ?? "Michael"u8.ToArray());
        UInt32(header, 43);
        Text(header, "Skyrim"u8.ToArray());
        Text(header, "082.51.52"u8.ToArray());
        Text(header, "ImperialRace"u8.ToArray());
        header.Add(1);
        header.Add(0);
        Single(header, 499f);
        Single(header, 1150f);
        var fileTime = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(fileTime, SavedTicks);
        header.AddRange(fileTime);
        UInt32(header, width);
        UInt32(header, height);
        if (compression is { } type)
        {
            header.AddRange([(byte)type, (byte)(type >> 8)]);
        }

        var save = new List<byte>(System.Text.Encoding.ASCII.GetBytes(magic));
        UInt32(save, (uint)header.Count);
        save.AddRange(header);
        save.AddRange(new byte[width * height * bytesPerPixel]);
        save.AddRange(tail);
        return [.. save];
    }

    private static byte[] PluginInfo(byte formVersion, string? gameVersion, string[] plugins, string[]? light)
    {
        var info = new List<byte> { (byte)plugins.Length };
        foreach (var plugin in plugins)
        {
            Text(info, System.Text.Encoding.ASCII.GetBytes(plugin));
        }

        if (light is not null)
        {
            info.AddRange([(byte)light.Length, 0]);
            foreach (var plugin in light)
            {
                Text(info, System.Text.Encoding.ASCII.GetBytes(plugin));
            }
        }

        var block = new List<byte> { formVersion };
        if (gameVersion is not null)
        {
            Text(block, System.Text.Encoding.ASCII.GetBytes(gameVersion));
        }

        UInt32(block, (uint)info.Count);
        block.AddRange(info);
        // Bytes after the plugin lists (the rest of a real save) are never read by the header reader.
        block.AddRange(Trailer);
        return [.. block];
    }

    /// <summary>The two lengths and a raw LZ4 block that holds <paramref name="body" /> as one literal run.</summary>
    private static byte[] Lz4Body(byte[] body, int declaredLength)
    {
        var block = new List<byte>();
        if (body.Length < 15)
        {
            block.Add((byte)(body.Length << 4));
        }
        else
        {
            block.Add(0xF0);
            var rest = body.Length - 15;
            for (; rest >= 255; rest -= 255)
            {
                block.Add(255);
            }

            block.Add((byte)rest);
        }

        block.AddRange(body);
        var output = new List<byte>();
        UInt32(output, (uint)declaredLength);
        UInt32(output, (uint)block.Count);
        output.AddRange(block);
        return [.. output];
    }

    private static void UInt32(List<byte> output, uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        output.AddRange(bytes);
    }

    private static void Single(List<byte> output, float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        output.AddRange(bytes);
    }

    private static void Text(List<byte> output, byte[] text)
    {
        output.AddRange([(byte)text.Length, (byte)(text.Length >> 8)]);
        output.AddRange(text);
    }

    private sealed class TempFile : IDisposable
    {
        public TempFile(byte[] bytes)
        {
            Path = System.IO.Path.GetTempFileName();
            File.WriteAllBytes(Path, bytes);
        }

        public string Path { get; }

        public void Dispose() => File.Delete(Path);
    }
}
