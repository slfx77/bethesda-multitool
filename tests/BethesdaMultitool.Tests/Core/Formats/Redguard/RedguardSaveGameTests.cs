using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Synthetic Redguard saves laid out as RG.EXE's SaveGameINT (0x992A0) writes them: tagged sections with
///     big-endian lengths and little-endian values, closed by a bare <c>END </c>. The real saves are
///     <see cref="RedguardSaveGameRetailTests" />.
/// </summary>
public sealed class RedguardSaveGameTests
{
    private static readonly string[] ExpectedSections =
    [
        "SVGM:272@8", "THMB:6@288", "SVGF:19@302", "SMOB:2998@329", "SMRP:0@3335", "SVRG:8@3343", "SVIT:92@3359"
    ];

    /// <summary>The player: half a world unit east of its start, facing a quarter turn.</summary>
    private static readonly SavedObject Player = new(-2, (25728, -1280, 76800), (25600, -1280, 76800), 512);

    private static readonly string[] ExpectedSlotNames =
        ["SAVEGAME/SAVEGAME.001/SAVEGAME.SAV", "SAVEGAME/SAVEGAME.003/SAVEGAME.SAV"];

    private static readonly int[] ExpectedFlagValues = [1, 0, 7];

    private static readonly byte[] ExpectedFlagTypes = [3, 0, 1];

    private static readonly string[] ExpectedInstallFields =
    [
        "Save|Name|Third", "Save|Game version|1.31", "Save|Map version|1.0", "Location|World|1",
        @"Location|Map|MAPS\ISLAND.rgm", "Location|Player|x 100.5, y -5, z 300, facing 90\u00B0",
        "Inventory|?xcm|1", "Inventory|SABRE|2", "Inventory|GOLD|5", "Inventory|Item 3|4",
        "Inventory|Selected item|GOLD", "Global flags|timeofday|1", "Global flags|rock_down|7",
        "Objects|DOORLOCK (MPOB row 0)|x 10, y 0, z 20.25, facing 292.5\u00B0",
        "Objects|GREMLIN|x 100, y -5, z 300, facing 180\u00B0",
        "Objects|Object 41|x 0.13, y 0, z 0, facing 359.82\u00B0"
    ];

    private static readonly string[] ExpectedLooseFields =
    [
        "Save|Name|Loose", "Save|Game version|1.31", "Save|Map version|1.0", "Location|World|1",
        "Location|Player|x 100.5, y -5, z 300, facing 90\u00B0", "Inventory|Item 0|1", "Inventory|Item 1|2",
        "Inventory|Item 2|5", "Inventory|Item 3|4", "Inventory|Selected item|Item 2", "Global flags|Flag 0|1",
        "Global flags|Flag 2|7", "Objects|Object 40|x 10, y 0, z 20.25, facing 292.5\u00B0",
        "Objects|GREMLIN|x 100, y -5, z 300, facing 180\u00B0",
        "Objects|Object 41|x 0.13, y 0, z 0, facing 359.82\u00B0"
    ];

    private static readonly string[] ExpectedLabels =
    [
        "Save", "Name", "Game version", "Map version", "Location", "World", "Map", "Player", "Inventory",
        "Selected item", "Global flags", "Objects"
    ];

    [Fact]
    public void Parse_ReadsHeaderFlagsItemsAndSectionsAsRgExeWritesThem()
    {
        var save = RedguardSaveGame.Parse(SampleSave("Before the docks", 1), "SAVEGAME.SAV");

        Assert.Equal(ExpectedSections,
            save.Sections.Select(s => FormattableString.Invariant($"{s.Tag}:{s.Length}@{s.Offset}")));
        Assert.Equal("1.31", save.Version);
        Assert.Equal(1, save.MapVersionMajor);
        Assert.Equal(0, save.MapVersionMinor);
        Assert.Equal("Before the docks", save.Name);
        Assert.Equal(1, save.World);
        Assert.Equal(ExpectedFlagValues, save.FlagValues);
        Assert.Equal(ExpectedFlagTypes, save.FlagTypes);
        Assert.NotNull(save.Items);
        Assert.Equal(4, save.Items.Count);
        Assert.Equal(new RedguardSaveItem(1, 1, 11, 21, 2), save.Items[1]);
        Assert.Equal(new RedguardSaveItem(2, 0, 12, 22, 5), save.Items[2]);
        Assert.Equal(2, save.SelectedItem);
        Assert.Equal(2, save.MapLocals);

        // Each SMOB record by its little-endian length, the second ten bytes longer: id, then the object's fields.
        Assert.NotNull(save.Objects);
        Assert.Equal([-2, 40, -3, 41], save.Objects.Select(static item => item.Id));
        Assert.Equal(new RedguardSaveObject(40, new(2560, 0, 5184), new(512, -256, 768), new(5, 1664, 7),
            new(6, 1600, 8)), save.Objects[1]);
        Assert.Equal(new RedguardRgmVector(25728, -1280, 76800), save.Objects[0].Position);
        Assert.Equal(new RedguardRgmVector(25600, -1280, 76800), save.Objects[0].Start);
    }

    [Fact]
    public void Parse_RefusesAFileWhoseSectionsOrShapesBreak()
    {
        var good = SampleSave("Good", 0);
        var header = Header("Good", 0);
        var overrun = Save(("SVGM", header));
        BinaryPrimitives.WriteUInt32BigEndian(overrun.AsSpan(4), 0x1000);
        byte[][] broken =
        [
            good[..^4], // no END tag
            [.. good, 0], // a byte after END
            overrun,
            Save(("THMB", new byte[4]), ("SVGM", header)), // the header is not first
            Save(("SVGM", new byte[RedguardSaveGame.HeaderLength - 1])),
            Save(("SVGM", header), ("SVGF", Flags((1, 3))[..^1])),
            Save(("SVGM", header), ("SVIT", Items(-1, 0)[..^1])),
            Save(("SVGM", header), ("SVRG", new byte[6])),
            Save(("SVGM", header), ("SMOB", Objects(Player)[..^1])), // the record runs past the section
            Save(("SVGM", header), ("SMOB", [9, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9])), // too short for an object
            Save(("SVGM", header), ("S\u0001IT", new byte[4]))
        ];

        Assert.Equal("Good", RedguardSaveGame.Parse(good, "good").Name);
        Assert.All(broken, bytes => Assert.Throws<InvalidDataException>(() => RedguardSaveGame.Parse(bytes, "broken")));
    }

    [Fact]
    public void Fields_NameMapItemsAndFlagsFromTheInstallTheSaveSitsIn()
    {
        var install = Directory.CreateTempSubdirectory();
        try
        {
            var save = WriteInstall(install.FullName);

            var details = ClassicSaveDetails.TryRead(save, install.FullName);

            Assert.NotNull(details);
            Assert.Equal(BethesdaGame.Redguard, details.Game);
            Assert.Equal(ExpectedInstallFields, details.Fields.Select(f => $"{f.Section}|{f.Name}|{f.Value}"));
            // Names read from the game's files are not labels to translate; the fixed labels are.
            Assert.All(details.Fields, field => Assert.Equal(
                field.Section is "Inventory" or "Global flags" or "Objects" && field.Name != "Selected item",
                field.IsSourceName));
            // The slot folder reads the same save.
            Assert.Equal(details.Fields, ClassicSaveDetails.TryRead(Path.GetDirectoryName(save)!)!.Fields);
        }
        finally
        {
            install.Delete(recursive: true);
        }
    }

    [Fact]
    public void Fields_SayWhenTheMapCannotNameTheObjects()
    {
        var install = Directory.CreateTempSubdirectory();
        try
        {
            var save = WriteInstall(install.FullName);
            // MPOB declares two rows and holds one, which the map reader refuses.
            var placements = Placements(((512, -256, 768), "DOORLOCK"));
            BinaryPrimitives.WriteUInt32LittleEndian(placements, 2);
            File.WriteAllBytes(Path.Combine(install.FullName, "MAPS", "ISLAND.rgm"), Rgm(placements));

            var details = ClassicSaveDetails.TryRead(save, install.FullName);

            Assert.NotNull(details);
            Assert.Contains(@"Reader|Objects|MAPS\ISLAND.rgm cannot be read, so the saved objects are not named.",
                details.Fields.Select(f => $"{f.Section}|{f.Name}|{f.Value}"));
            Assert.Contains("Objects|Object 40|x 10, y 0, z 20.25, facing 292.5\u00B0",
                details.Fields.Select(f => $"{f.Section}|{f.Name}|{f.Value}"));
        }
        finally
        {
            install.Delete(recursive: true);
        }
    }

    [Fact]
    public void Fields_OutsideAnInstallShowNumbers()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(folder.FullName, RedguardSaveGame.FileName);
            File.WriteAllBytes(path, SampleSave("Loose", 1));

            var details = ClassicRedguardSaveFields.TryRead(path);

            Assert.NotNull(details);
            Assert.Null(ClassicRedguardSaveFields.DataRootOf(path));
            Assert.Equal(ExpectedLooseFields, details.Fields.Select(f => $"{f.Section}|{f.Name}|{f.Value}"));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void TryRead_ClaimsOnlyTheSvgmTag()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var other = Path.Combine(folder.FullName, "other", RedguardSaveGame.FileName);
            Directory.CreateDirectory(Path.GetDirectoryName(other)!);
            File.WriteAllBytes(other, [.. "SVGN"u8, .. SampleSave("Not a save", 0)[4..]]);
            var broken = Path.Combine(folder.FullName, RedguardSaveGame.FileName);
            File.WriteAllBytes(broken, SampleSave("Broken", 0)[..^4]);

            Assert.Null(ClassicRedguardSaveFields.TryRead(other));
            Assert.Null(ClassicRedguardSaveFields.TryRead(Path.Combine(folder.FullName, "missing.sav")));
            Assert.Throws<InvalidDataException>(() => ClassicRedguardSaveFields.TryRead(broken));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Slots_ListEveryNumberedSlotFolderHoldingASave()
    {
        var install = Directory.CreateTempSubdirectory();
        try
        {
            WriteInstall(install.FullName);
            var saves = Path.Combine(install.FullName, ClassicRedguardSaveFields.SaveFolderName);
            WriteSlot(saves, "SAVEGAME.001", "First");
            WriteSlot(saves, "SAVEGAME.ABC", "Lettered"); // RG.EXE names slots by number only
            WriteSlot(saves, "SAVEGAME.0004", "Four digits");
            Directory.CreateDirectory(Path.Combine(saves, "SAVEGAME.002")); // no SAVEGAME.SAV inside
            File.WriteAllText(Path.Combine(saves, "temp.txt"), "x");

            var found = ClassicSaveSlotRecord.Find(BethesdaGame.Redguard, install.FullName);

            Assert.Equal(ExpectedSlotNames, found.Select(slot => slot.FullName));
            var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
            var rows = found[1].ReadRows(catalog.GetString);
            Assert.NotNull(rows);
            Assert.Contains(rows, row => row is { Category: "Inventory", Name: "SABRE", Value: "2" });
            Assert.Contains(rows, row => row is { Category: "Global flags", Name: "timeofday", Value: "1" });
            Assert.Empty(ClassicSaveSlotRecord.Find(BethesdaGame.Daggerfall, install.FullName));
        }
        finally
        {
            install.Delete(recursive: true);
        }
    }

    [Fact]
    public void EveryLabel_HasItsEnglishResource()
    {
        // DisplayLabel falls back to the label itself, so a missing resource would pass a row-name check unseen.
        var install = Directory.CreateTempSubdirectory();
        try
        {
            var details = ClassicSaveDetails.TryRead(WriteInstall(install.FullName));
            Assert.NotNull(details);
            var labels = details.Fields.Select(f => f.Section)
                .Concat(details.Fields.Where(f => !f.IsSourceName).Select(f => f.Name))
                .Distinct(StringComparer.Ordinal).ToArray();
            Assert.Equal(ExpectedLabels.Order(StringComparer.Ordinal), labels.Order(StringComparer.Ordinal));

            var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
            Assert.All(labels, label =>
            {
                var key = "ClassicSave_Field_" + string.Concat(label.Where(char.IsAsciiLetterOrDigit));
                Assert.Equal(label, catalog.GetString(key));
            });
        }
        finally
        {
            install.Delete(recursive: true);
        }
    }

    /// <summary>A save as RG.EXE writes one: the sections in its order, each a tag and a big-endian length.</summary>
    internal static byte[] Save(params (string Tag, byte[] Payload)[] sections)
    {
        var file = new List<byte>();
        foreach (var (tag, payload) in sections)
        {
            file.AddRange(Encoding.ASCII.GetBytes(tag));
            var length = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(length, (uint)payload.Length);
            file.AddRange(length);
            file.AddRange(payload);
        }

        file.AddRange("END "u8.ToArray());
        return [.. file];
    }

    /// <summary>The 272-byte SVGM header: version, map version major and minor, name, world, a path.</summary>
    internal static byte[] Header(string name, int world, int major = 1, int minor = 0)
    {
        var header = new byte[RedguardSaveGame.HeaderLength];
        "1.31"u8.CopyTo(header);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), major);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(8), minor);
        Encoding.Latin1.GetBytes(name).CopyTo(header, 12);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(140), world);
        "system\\powerup.gxa"u8.CopyTo(header.AsSpan(144));
        return header;
    }

    /// <summary>The SVGF section: a count n, n little-endian values, n type bytes.</summary>
    internal static byte[] Flags(params (int Value, byte Type)[] flags)
    {
        var payload = new byte[4 + (5 * flags.Length)];
        BinaryPrimitives.WriteInt32LittleEndian(payload, flags.Length);
        for (var i = 0; i < flags.Length; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(4 + (4 * i)), flags[i].Value);
            payload[4 + (4 * flags.Length) + i] = flags[i].Type;
        }

        return payload;
    }

    /// <summary>
    ///     The SVIT section: per item k the hide byte (k odd), a byte, total 10 + k, player_max 20 + k, the held
    ///     count and two more words; then the selected item.
    /// </summary>
    internal static byte[] Items(int selected, params int[] held)
    {
        var payload = new byte[(RedguardSaveGame.ItemRecordLength * held.Length) + 4];
        for (var k = 0; k < held.Length; k++)
        {
            var record = payload.AsSpan(k * RedguardSaveGame.ItemRecordLength, RedguardSaveGame.ItemRecordLength);
            record[0] = (byte)(k % 2);
            record[1] = 0x55;
            BinaryPrimitives.WriteInt32LittleEndian(record[2..], 10 + k);
            BinaryPrimitives.WriteInt32LittleEndian(record[6..], 20 + k);
            BinaryPrimitives.WriteInt32LittleEndian(record[10..], held[k]);
            BinaryPrimitives.WriteInt32LittleEndian(record[14..], -7);
            BinaryPrimitives.WriteInt32LittleEndian(record[18..], -9);
        }

        var end = RedguardSaveGame.ItemRecordLength * held.Length;
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(end), selected);
        return payload;
    }

    /// <summary>
    ///     The SMOB section: per object a little-endian length, the id, a word and a byte, the object (position
    ///     +0x9A, start +0xBE, angles +0xEF, start angles +0x113) and the extra bytes the object owns.
    /// </summary>
    internal static byte[] Objects(params SavedObject[] objects)
    {
        var file = new List<byte>();
        foreach (var item in objects)
        {
            var record = new byte[4 + 9 + RedguardSaveGame.ObjectLength + item.Extra];
            BinaryPrimitives.WriteInt32LittleEndian(record, record.Length - 4);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(4), item.Id);
            BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(8), 77);
            record[12] = 0x33;
            var body = record.AsSpan(13);
            Triple(body[0x9A..], item.Position);
            Triple(body[0xBE..], item.Start);
            Triple(body[0xEF..], (item.Heading - 1659, item.Heading, item.Heading - 1657));
            Triple(body[0x113..], (item.Heading - 1658, item.Heading - 64, item.Heading - 1656));
            record.AsSpan(13 + RedguardSaveGame.ObjectLength).Fill(0x5A);
            file.AddRange(record);
        }

        return [.. file];
    }

    /// <summary>A map of an empty script table, the given MPOB payload and the bare terminator.</summary>
    internal static byte[] Rgm(byte[] placements)
    {
        var file = new List<byte>();
        foreach (var (tag, payload) in new[] { ("RAHD", new byte[8]), ("MPOB", placements) })
        {
            file.AddRange(Encoding.ASCII.GetBytes(tag));
            var length = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(length, (uint)payload.Length);
            file.AddRange(length);
            file.AddRange(payload);
        }

        file.AddRange("END "u8.ToArray());
        return [.. file];
    }

    /// <summary>MPOB rows of type 1: the object's name at +6 and its position at +26.</summary>
    internal static byte[] Placements(params ((int X, int Y, int Z) Position, string Name)[] rows)
    {
        var payload = new byte[4 + (66 * rows.Length)];
        BinaryPrimitives.WriteInt32LittleEndian(payload, rows.Length);
        for (var i = 0; i < rows.Length; i++)
        {
            var row = payload.AsSpan(4 + (66 * i), 66);
            BinaryPrimitives.WriteUInt16LittleEndian(row[4..], 1);
            Encoding.ASCII.GetBytes(rows[i].Name).CopyTo(row[6..]);
            Triple(row[26..], rows[i].Position);
        }

        return payload;
    }

    private static void Triple(Span<byte> target, (int X, int Y, int Z) value)
    {
        BinaryPrimitives.WriteInt32LittleEndian(target, value.X);
        BinaryPrimitives.WriteInt32LittleEndian(target[4..], value.Y);
        BinaryPrimitives.WriteInt32LittleEndian(target[8..], value.Z);
    }

    /// <summary>
    ///     The player; object 40, which started where the install's DOORLOCK placement stands; the second player
    ///     object; and object 41, which started where two placements stand, 0.125 units east (a tie) and 1/256 below
    ///     zero (which rounds to 0, not -0).
    /// </summary>
    private static byte[] SampleObjects() => Objects(Player,
        new SavedObject(40, (2560, 0, 5184), (512, -256, 768), 1664, 10),
        new SavedObject(-3, (25600, -1280, 76800), (25600, -1280, 76800), 1024),
        new SavedObject(41, (32, -1, 0), (999, 0, 0), 2047));

    private static byte[] SampleSave(string name, int world) =>
        Save(("SVGM", Header(name, world)), ("THMB", new byte[6]), ("SVGF", Flags((1, 3), (0, 0), (7, 1))),
            ("SMOB", SampleObjects()), ("SMRP", []), ("SVRG", new byte[8]), ("SVIT", Items(2, 1, 2, 5, 4)));

    private static void WriteSlot(string saves, string slot, string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(saves, slot)).FullName;
        File.WriteAllBytes(Path.Combine(folder, RedguardSaveGame.FileName), SampleSave(name, 0));
    }

    /// <summary>
    ///     A data root with the files the names come from: WORLD.INI, ITEM.INI (item 3 has no label, item 0's label no
    ///     text record), SOUP386.DEF's [flags] and the text database; returns slot 3's save.
    /// </summary>
    private static string WriteInstall(string root)
    {
        File.WriteAllText(Path.Combine(root, RedguardWorldIni.FileName),
            "[world]\r\nstart_world=0\r\nworld_map[0]=MAPS\\start.rgm\r\nworld_map[1]=MAPS\\ISLAND.rgm\r\n",
            Encoding.Latin1);
        File.WriteAllText(Path.Combine(root, "ITEM.INI"),
            "[items]\r\n;\tname[x]\t\t\tshort name RTX label\r\n" +
            "name[0] = ?xcm\r\nname[1] = ?xsw\r\nname[2] = ?xgd\r\n" +
            "[other]\r\nname[3] = ?xzz\r\n", Encoding.Latin1);
        var soup = Directory.CreateDirectory(Path.Combine(root, "soup386")).FullName;
        File.WriteAllText(Path.Combine(soup, "SOUP386.DEF"),
            "[functions]\r\nvoid Wait 1\r\n[flags]\r\n\r\n;\"Overall gamestate\" flags\r\n" +
            "number\t\ttimeofday\t\t1\r\n" +
            "bool\tat_shoals\tfalse\r\nflipflop\trock_down\tfalse\r\n[equates]\r\n", Encoding.Latin1);
        var maps = Directory.CreateDirectory(Path.Combine(root, "MAPS")).FullName;
        File.WriteAllBytes(Path.Combine(maps, "ISLAND.rgm"), Rgm(Placements(((512, -256, 768), "DOORLOCK"),
            ((999, 0, 0), "SHARK"), ((999, 0, 0), "SHARK"))));
        File.WriteAllBytes(Path.Combine(root, "ENGLISH.RTX"), RedguardRtxFileTests.Build(
            ("?xsw", RedguardRtxFileTests.Payload("SABRE")), ("?xgd", RedguardRtxFileTests.Payload("GOLD"))));
        var slot = Directory.CreateDirectory(
            Path.Combine(root, ClassicRedguardSaveFields.SaveFolderName, "SAVEGAME.003")).FullName;
        var save = Path.Combine(slot, RedguardSaveGame.FileName);
        File.WriteAllBytes(save, SampleSave("Third", 1));
        return save;
    }

    /// <summary>One saved object: its id, position, start, heading and the bytes it owns after the object.</summary>
    internal sealed record SavedObject(
        int Id,
        (int X, int Y, int Z) Position,
        (int X, int Y, int Z) Start,
        int Heading,
        int Extra = 0);
}
