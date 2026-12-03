using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Synthetic checks of the three catalog families of the Shadowkey record source (<c>SDEF</c> entity definitions,
///     <c>SPRD</c> shop products, <c>SSND</c> sound slots), the zone record's sound fields and the script record's
///     <c>Sounds</c> field: a hand-built application directory read through <see cref="ShadowkeyRecordSource.Populate" />
///     over a <see cref="LooseFileSystem" />. The binary files are LITTLE-endian (the N-Gage's ARM). Every expected
///     FormID, name and text below is written out by hand from the fixture, never computed by the source.
/// </summary>
public sealed class ShadowkeyCatalogRecordsTests : IDisposable
{
    /// <summary>Each record type's one FormID domain, written out here and not read from the source.</summary>
    private static readonly Dictionary<string, byte> ExpectedDomains = new(StringComparer.Ordinal)
    {
        ["SZON"] = 0x48,
        ["SENT"] = 0x49,
        ["STRG"] = 0x4A,
        ["SSUR"] = 0x4A,
        ["SMSH"] = 0x4B,
        ["SSPR"] = 0x4B,
        ["STXT"] = 0x78,
        ["SSIM"] = 0x76,
        ["SMNU"] = 0x77,
        ["SDEF"] = 0x79,
        ["SPRD"] = 0x7A,
        ["SSND"] = 0x7B
    };

    /// <summary>The fields of bread.s's script record, in order: Sounds stands right before Source.</summary>
    private static readonly string[] BreadScriptFields =
        ["File", "Folder", "Bytes", "LineEndings", "Reader", "Members", "PlacementsLoading", "Sounds", "Source"];

    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "shadowkey-catalog-" + Guid.NewGuid().ToString("N"));

    public ShadowkeyCatalogRecordsTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // A leftover temp directory is not a test failure.
        }
    }

    /// <summary>
    ///     Every entities.txt row is one SDEF keyed by its id, with its model file, kind name, script presence, the .ent
    ///     rows naming it and whether a product lists it; placed or not. Catches: an index from enumeration order (ids
    ///     are written out), placements counted per zone file instead of per id, a script test that does not fold case
    ///     (the row names <c>Items\Bread.s</c>, the file is <c>items\bread.s</c>) or ignores the placeholder rule, a FULL
    ///     name that ignores the product.
    /// </summary>
    [Fact]
    public void EveryEntitiesRowBecomesADefinitionKeyedByItsId()
    {
        WriteInstall();

        var records = Populate();
        var definitions = records.Where(static r => r.RecordType == "SDEF").ToList();

        Assert.Equal(7, definitions.Count);
        Assert.Equal(
            ["Entity0010", "Entity0020", "Entity0700", "Entity0085", "Entity0041", "Entity0030", "Entity0060"],
            definitions.Select(static r => r.EditorId));

        var bread = Single(records, "Entity0700");
        Assert.Equal(0x790002BCu, bread.FormId);
        Assert.Equal(700u, bread.Fields["Id"]);
        Assert.Equal(2, bread.Fields["ModelIndex"]);
        Assert.Equal("bag_dropped.bin", bread.Fields["ModelFile"]);
        Assert.Equal(9, bread.Fields["Kind"]);
        Assert.Equal("consumable", bread.Fields["KindName"]);
        Assert.Equal(@"Items\Bread.s", bread.Fields["Name"]);
        Assert.False(Assert.IsType<bool>(bread.Fields["IsPlaceholder"]));

        // The row's letter case differs from the shipped file's: only a case-folded lookup finds it.
        Assert.True(Assert.IsType<bool>(bread.Fields["ScriptFound"]));
        Assert.Equal(0, bread.Fields["PlacementCount"]);
        Assert.False(bread.Fields.ContainsKey("ZonesPlacing"));
        Assert.True(Assert.IsType<bool>(bread.Fields["ProductListed"]));
        Assert.Equal("Bread", bread.FullName);

        var door = Single(records, "Entity0010");
        Assert.Equal(0x7900000Au, door.FormId);
        Assert.Equal("door", door.Fields["KindName"]);
        Assert.Equal("door.bin", door.Fields["ModelFile"]);
        Assert.Equal(2, door.Fields["PlacementCount"]);
        Assert.Equal("alpha 2", door.Fields["ZonesPlacing"]);
        Assert.Equal("Club", door.FullName);

        var gryphon = Single(records, "Entity0085");
        Assert.True(Assert.IsType<bool>(gryphon.Fields["IsPlaceholder"]));
        Assert.False(gryphon.Fields.ContainsKey("ScriptFound"));
        Assert.Equal(1, gryphon.Fields["PlacementCount"]);
        Assert.Equal("static prop", gryphon.Fields["KindName"]);
        Assert.False(Assert.IsType<bool>(gryphon.Fields["ProductListed"]));
        Assert.Equal("!gryphon", gryphon.FullName);

        // teleporter.s and monsters\ghost.s are named but not shipped.
        Assert.False(Assert.IsType<bool>(Single(records, "Entity0041").Fields["ScriptFound"]));
        Assert.Equal("monster or NPC", Single(records, "Entity0020").Fields["KindName"]);
        Assert.False(Assert.IsType<bool>(Single(records, "Entity0020").Fields["ScriptFound"]));

        Assert.All(records, r => Assert.Equal(ExpectedDomains[r.RecordType], ClassicFormIdScheme.DomainOf(r.FormId)));
        Assert.Equal(records.Count, records.Select(static r => r.FormId).Distinct().Count());
    }

    /// <summary>
    ///     A products.dat record is one SPRD keyed by its id, named through stringtable.eng and joined to its entities.txt
    ///     row; a type whose row has another kind says so. Catches: the old "1 -> weapon" join (KindsOf(Weapon) = {1}
    ///     would leave the kind-4 mace unmatched and match the kind-1 idol; the club's kind-11 row matches neither join),
    ///     name and description ids swapped, class flags read in reverse (the club's flags are the first two bytes,
    ///     Assassin and Barbarian; read in reverse they would name Sorcerer and Thief).
    /// </summary>
    [Fact]
    public void AProductIsNamedThroughTheStringTableAndJoinedToItsEntity()
    {
        WriteInstall();

        var records = Populate();
        Assert.Equal(4, records.Count(static r => r.RecordType == "SPRD"));

        var bread = Single(records, "Product0700");
        Assert.Equal(0x7A0002BCu, bread.FormId);
        Assert.Equal(700, bread.Fields["Id"]);
        Assert.Equal(4, bread.Fields["Type"]);
        Assert.Equal("consumable", bread.Fields["TypeName"]);
        Assert.Equal(4L, bread.Fields["Cost"]);
        Assert.Equal(0, bread.Fields["Rating"]);
        Assert.Equal(0, bread.Fields["ArmorSlot"]);
        Assert.Equal(1, bread.Fields["NameStringId"]);
        Assert.Equal("Bread", bread.Fields["Name"]);
        Assert.Equal(2, bread.Fields["DescriptionStringId"]);
        Assert.Equal("Restores fatigue", bread.Fields["Description"]);
        Assert.Equal("all classes", bread.Fields["UsableBy"]);
        Assert.True(Assert.IsType<bool>(bread.Fields["EntityFound"]));
        Assert.Equal(@"Items\Bread.s", bread.Fields["EntityName"]);
        Assert.Equal(9, bread.Fields["EntityKind"]);
        Assert.Equal("consumable", bread.Fields["EntityKindName"]);
        Assert.True(Assert.IsType<bool>(bread.Fields["KindMatchesType"]));
        Assert.Equal("Bread", bread.FullName);

        var club = Single(records, "Product0010");
        Assert.Equal("weapon", club.Fields["TypeName"]);
        Assert.Equal(55L, club.Fields["Cost"]);
        Assert.Equal(10, club.Fields["Rating"]);
        Assert.Equal("Assassin, Barbarian", club.Fields["UsableBy"]);
        Assert.Equal(11, club.Fields["EntityKind"]);
        Assert.False(Assert.IsType<bool>(club.Fields["KindMatchesType"]));

        // A weapon sold on a kind-4 row matches; one sold on a kind-1 row (the static props) does not.
        var mace = Single(records, "Product0030");
        Assert.Equal(0x7A00001Eu, mace.FormId);
        Assert.Equal("weapon", mace.Fields["TypeName"]);
        Assert.Equal(4, mace.Fields["EntityKind"]);
        Assert.Equal("weapon", mace.Fields["EntityKindName"]);
        Assert.True(Assert.IsType<bool>(mace.Fields["KindMatchesType"]));
        Assert.Equal("Mace", mace.FullName);

        var idol = Single(records, "Product0060");
        Assert.Equal("weapon", idol.Fields["TypeName"]);
        Assert.Equal(1, idol.Fields["EntityKind"]);
        Assert.Equal("static prop", idol.Fields["EntityKindName"]);
        Assert.False(Assert.IsType<bool>(idol.Fields["KindMatchesType"]));
    }

    /// <summary>
    ///     A zone's sound list adds its named rows, its music and its absent files to the zone record; each slot some list
    ///     names is one SSND keyed by the slot, with the lists naming it, whether its file ships and, for a folder path
    ///     that does not, whether the file name sits at the root. Lists that name a slot differently are both kept.
    ///     Catches: NULL.wav counted as a sound, a record for a slot every list leaves empty (slot 1), a folder path
    ///     looked up by its file name only (slot 2 would be found), a battle4.ogg-style file named by no list given a
    ///     record.
    /// </summary>
    [Fact]
    public void TheSoundListsBindSlotsPerZoneAndNameTheAbsentFiles()
    {
        WriteInstall();

        var records = Populate();

        var zone = Single(records, "alpha");
        Assert.Equal(4, zone.Fields["SoundSlotsNamed"]);
        Assert.Equal(@"0 a.wav, 2 Sounds\Creature\b.wav, 3 missing.wav, 4 explore2.ogg", zone.Fields["SoundList"]);
        Assert.Equal("explore2.ogg", zone.Fields["Music"]);
        Assert.Equal(@"2 Sounds\Creature\b.wav, 3 missing.wav", zone.Fields["SoundsAbsent"]);

        var sounds = records.Where(static r => r.RecordType == "SSND").ToList();
        Assert.Equal(["Sound000", "Sound002", "Sound003", "Sound004", "Sound005"],
            sounds.Select(static r => r.EditorId));
        Assert.Equal(0x7B000002u, Single(records, "Sound002").FormId);

        var first = Single(records, "Sound000");
        Assert.Equal(0, first.Fields["Slot"]);
        Assert.Equal("a.wav", first.Fields["File"]);
        Assert.False(Assert.IsType<bool>(first.Fields["Music"]));
        Assert.True(Assert.IsType<bool>(first.Fields["FileFound"]));
        Assert.False(first.Fields.ContainsKey("LeafAtRoot"));
        Assert.Equal(1, first.Fields["ListsNaming"]);
        Assert.Equal("alpha", first.Fields["Lists"]);
        Assert.Equal(1, first.Fields["PlaySoundCalls"]);
        Assert.Equal(@"items\bread.s line 4", first.Fields["PlaySoundScripts"]);

        var folder = Single(records, "Sound002");
        Assert.Equal(@"Sounds\Creature\b.wav", folder.FullName);
        Assert.False(Assert.IsType<bool>(folder.Fields["FileFound"]));
        Assert.True(Assert.IsType<bool>(folder.Fields["LeafAtRoot"]));
        Assert.Equal(0, folder.Fields["PlaySoundCalls"]);
        Assert.False(folder.Fields.ContainsKey("PlaySoundScripts"));

        var missing = Single(records, "Sound003");
        Assert.False(Assert.IsType<bool>(missing.Fields["FileFound"]));
        Assert.False(missing.Fields.ContainsKey("LeafAtRoot"));
        Assert.Equal("mixed.s line 8", missing.Fields["PlaySoundScripts"]);

        var music = Single(records, "Sound004");
        Assert.Equal("explore2.ogg", music.Fields["File"]);
        Assert.Equal("battle3.ogg (menu)", music.Fields["OtherNames"]);
        Assert.True(Assert.IsType<bool>(music.Fields["Music"]));
        Assert.Equal(2, music.Fields["ListsNaming"]);
        Assert.Equal("alpha, menu", music.Fields["Lists"]);

        Assert.Equal("menu", Single(records, "Sound005").Fields["Lists"]);
        Assert.DoesNotContain(sounds, static r => (string?)r.Fields["File"] == "battle4.ogg");
    }

    /// <summary>
    ///     A script that calls PlaySound gets a Sounds field right before Source, one line per call at the line by the
    ///     record rule, naming what the lists hold for the slot; a commented call is no call. Catches: the reader's
    ///     LF-only line (mixed.s's first line ends in a lone CR, so the reader puts the first call on line 3), a field
    ///     appended after Source, a non-literal slot read as 0, a slot past every list called empty.
    /// </summary>
    [Fact]
    public void APlaySoundCallNamesWhatTheListsHoldForItsSlot()
    {
        WriteInstall();

        var records = Populate();

        var bread = records.Single(static r => r.RecordType == "SSIM" && (string?)r.Fields["File"] == @"items\bread.s");
        Assert.Equal(BreadScriptFields, bread.Fields.Keys);
        Assert.Equal("line 4: GetOwner().PlaySound(0): slot 0, a.wav", bread.Fields["Sounds"]);

        var mixed = records.Single(static r => r.RecordType == "SSIM" && (string?)r.Fields["File"] == "mixed.s");
        Assert.Equal(
            "line 4: PlaySound(1, 75): slot 1, NULL.wav in every list\n" +
            "line 5: PlaySound(9): slot 9, past every list\n" +
            "line 6: PlaySound(x): no integer slot\n" +
            "line 8: GetPlayer().PlaySound(3): slot 3, missing.wav (no such file in the install)",
            mixed.Fields["Sounds"]);

        // A script without a call is unchanged.
        var quiet = records.Single(static r => r.RecordType == "SSIM" && (string?)r.Fields["File"] == "quiet.s");
        Assert.False(quiet.Fields.ContainsKey("Sounds"));
    }

    /// <summary>
    ///     A zone with none of the tables yields none of the new records and no sound field. Control for the three
    ///     families: they come from their files, not from the zone.
    /// </summary>
    [Fact]
    public void AnInstallWithoutTheTablesYieldsNoneOfTheNewRecords()
    {
        File.WriteAllBytes(Path.Combine(_root, "alpha.zon"), Zon(("gate", 0, 0, 1, 1)));

        var records = Populate();

        Assert.DoesNotContain(records, static r => r.RecordType is "SDEF" or "SPRD" or "SSND");
        Assert.False(Single(records, "alpha").Fields.ContainsKey("SoundSlotsNamed"));
    }

    /// <summary>
    ///     An id past the 24-bit FormID index is refused rather than renumbered; the largest index passes. Control:
    ///     16,777,215 reads, so the refusal is the one id past it.
    /// </summary>
    [Fact]
    public void AnEntityIdPastTheFormIdIndexIsRefusedRatherThanRenumbered()
    {
        File.WriteAllBytes(Path.Combine(_root, "alpha.zon"), Zon(("gate", 0, 0, 1, 1)));
        File.WriteAllText(Path.Combine(_root, "entities.txt"), "16777215 0 1 !edge\r\n");

        Assert.Equal(0x79FFFFFFu, Single(Populate(), "Entity16777215").FormId);

        File.WriteAllText(Path.Combine(_root, "entities.txt"), "16777216 0 1 !past\r\n");
        var error = Assert.Throws<InvalidDataException>(() => { Populate(); });
        Assert.Contains("renumbered", error.Message, StringComparison.Ordinal);
    }

    /// <summary>A present sound list with a malformed row stops the load, naming the file. Catches: a list silently skipped.</summary>
    [Fact]
    public void AMalformedSoundListStopsTheLoad()
    {
        File.WriteAllBytes(Path.Combine(_root, "alpha.zon"), Zon(("gate", 0, 0, 1, 1)));
        File.WriteAllText(Path.Combine(_root, "alpha_sounds.txt"), "0 a.wav\r\n2 b.wav\r\n");

        var error = Assert.Throws<InvalidDataException>(() => { Populate(); });
        Assert.Contains("alpha_sounds.txt", error.Message, StringComparison.Ordinal);
    }

    private List<GenericEsmRecord> Populate()
    {
        var records = new RecordCollection();
        using var install = new LooseFileSystem(_root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static GenericEsmRecord Single(IEnumerable<GenericEsmRecord> records, string editorId)
    {
        return records.Single(r => r.EditorId == editorId);
    }

    /// <summary>
    ///     One zone (one trigger, three placements: two of id 10 and one of id 85), entities.txt (7 rows; bread's row in
    ///     another letter case than its file), models.txt, a six-entry stringtable.eng, products.dat (4 records: bread,
    ///     and three weapons sold on a kind-11, a kind-4 and a kind-1 row), the zone's and the menu's sound lists, the
    ///     sound files that ship, and three scripts.
    /// </summary>
    private void WriteInstall()
    {
        File.WriteAllBytes(Path.Combine(_root, "alpha.zon"), Zon(("gate", 0, 0, 1, 1)));
        File.WriteAllBytes(Path.Combine(_root, "alpha.ent"), Ent(
            Placement(10, "door1", "door.s"),
            Placement(10, "door2", "door.s"),
            Placement(85, "griff", "gryphon")));

        File.WriteAllText(Path.Combine(_root, "entities.txt"),
            "10 1 11 door.s\r\n20 0 2 monsters\\ghost.s\r\n700 2 9 Items\\Bread.s\r\n85 0 1 !gryphon\r\n" +
            "41 0 1 teleporter.s\r\n30 0 4 weapons\\mace.s\r\n60 0 1 !idol\r\n");
        File.WriteAllText(Path.Combine(_root, "models.txt"),
            "0 0 0 0 tri.bin\r\n1 2 64 256 door.bin\r\n2 0 0 0 bag_dropped.bin\r\n");
        File.WriteAllBytes(Path.Combine(_root, "stringtable.eng"),
            StringTable("zero", "Bread", "Restores fatigue", "Club", "Mace", "Idol"));
        File.WriteAllBytes(Path.Combine(_root, "products.dat"), Products(
            (700, 4, 4, 0, 2, 0, 1, [1, 1, 1, 1, 1, 1, 1, 1, 1]),
            (10, 1, 55, 10, 2, 0, 3, [1, 1, 0, 0, 0, 0, 0, 0, 0]),
            (30, 1, 120, 12, 2, 0, 4, [1, 1, 1, 1, 1, 1, 1, 1, 1]),
            (60, 1, 5, 1, 2, 0, 5, [1, 1, 1, 1, 1, 1, 1, 1, 1])));

        File.WriteAllText(Path.Combine(_root, "alpha_sounds.txt"),
            "0 a.wav\r\n1 NULL.wav\r\n2 Sounds\\Creature\\b.wav\r\n3 missing.wav\r\n4 explore2.ogg\r\n");
        File.WriteAllText(Path.Combine(_root, "menu_sounds.txt"),
            "0 NULL.wav\r\n1 NULL.wav\r\n2 NULL.wav\r\n3 NULL.wav\r\n4 battle3.ogg\r\n5 menu1.wav\r\n");
        foreach (var sound in new[] { "a.wav", "b.wav", "explore2.ogg", "battle3.ogg", "battle4.ogg", "menu1.wav" })
        {
            File.WriteAllBytes(Path.Combine(_root, sound), [0x52, 0x49, 0x46, 0x46]);
        }

        Directory.CreateDirectory(Path.Combine(_root, "items"));
        File.WriteAllText(Path.Combine(_root, "items", "bread.s"),
            "{\r\n\tOnUse[ (s)\r\n\t{\r\n\t\tGetOwner().PlaySound(0);\r\n\t} ]\r\n}");

        // The first line ends in a lone CR: the record rule counts it, the reader's LF-only line does not.
        File.WriteAllText(Path.Combine(_root, "mixed.s"),
            "{\r\tInit[()\r\n\t{\r\n\t\tPlaySound(1, 75);\r\n\t\tPlaySound(9);\r\n\t\tPlaySound(x);\r\n" +
            "\t\t// PlaySound(0);\r\n\t\tGetPlayer().PlaySound(3);\r\n\t}]\r\n}");
        File.WriteAllText(Path.Combine(_root, "quiet.s"), "{\r\n\tInit[()\r\n\t{\r\n\t\tSetName(1);\r\n\t}]\r\n}");
    }

    private static byte[] Zon(params (string Name, ushort X0, ushort Y0, ushort X1, ushort Y1)[] rectangles)
    {
        var bytes = new byte[2 + 72 * rectangles.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)rectangles.Length);
        for (var i = 0; i < rectangles.Length; i++)
        {
            var record = bytes.AsSpan(2 + i * 72);
            BinaryPrimitives.WriteUInt16LittleEndian(record, rectangles[i].X0);
            BinaryPrimitives.WriteUInt16LittleEndian(record[2..], rectangles[i].Y0);
            BinaryPrimitives.WriteUInt16LittleEndian(record[4..], rectangles[i].X1);
            BinaryPrimitives.WriteUInt16LittleEndian(record[6..], rectangles[i].Y1);
            WriteFixedText(record.Slice(8, 64), rectangles[i].Name);
        }

        return bytes;
    }

    private static byte[] Ent(params byte[][] placements)
    {
        var bytes = new byte[4 + 72 * placements.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)placements.Length);
        for (var i = 0; i < placements.Length; i++)
        {
            placements[i].CopyTo(bytes.AsSpan(4 + i * 72));
        }

        return bytes;
    }

    /// <summary>A 72-byte .ent row at the origin with scale 1 (256), naming <paramref name="entityId" />.</summary>
    private static byte[] Placement(uint entityId, string name, string script)
    {
        var record = new byte[72];
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(24), 256);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(26), 0xCCCC);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(28), entityId);
        WriteFixedText(record.AsSpan(32, 8), name);
        WriteFixedText(record.AsSpan(40, 32), script);
        return record;
    }

    /// <summary>A stringtable: u32 count, then per entry a u32 count of UTF-16 units with the terminator and the units.</summary>
    private static byte[] StringTable(params string[] texts)
    {
        var buffer = new List<byte>();
        AppendUInt32(buffer, (uint)texts.Length);
        foreach (var text in texts)
        {
            AppendUInt32(buffer, (uint)(text.Length + 1));
            buffer.AddRange(Encoding.Unicode.GetBytes(text));
            buffer.Add(0);
            buffer.Add(0);
        }

        return [.. buffer];
    }

    /// <summary>A products.dat: u16 tag 36, u16 count, then packed 26-byte records (the name id at the odd offset 13).</summary>
    private static byte[] Products(
        params (ushort Id, ushort Type, uint Cost, ushort Rating, ushort DescriptionId, byte Slot, ushort NameId,
            byte[] Flags)[] products)
    {
        var bytes = new byte[4 + 26 * products.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, 36);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)products.Length);
        for (var i = 0; i < products.Length; i++)
        {
            var record = bytes.AsSpan(4 + i * 26, 26);
            BinaryPrimitives.WriteUInt16LittleEndian(record, products[i].Id);
            BinaryPrimitives.WriteUInt16LittleEndian(record[2..], products[i].Type);
            BinaryPrimitives.WriteUInt32LittleEndian(record[4..], products[i].Cost);
            BinaryPrimitives.WriteUInt16LittleEndian(record[8..], products[i].Rating);
            BinaryPrimitives.WriteUInt16LittleEndian(record[10..], products[i].DescriptionId);
            record[12] = products[i].Slot;
            BinaryPrimitives.WriteUInt16LittleEndian(record[13..], products[i].NameId);
            BinaryPrimitives.WriteUInt16LittleEndian(record[15..], 9);
            products[i].Flags.CopyTo(record[17..]);
        }

        return bytes;
    }

    private static void AppendUInt32(List<byte> buffer, uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        buffer.AddRange(bytes.ToArray());
    }

    /// <summary>A fixed-width text field: the text, a NUL, then 0xCC fill, as the game's editor wrote them.</summary>
    private static void WriteFixedText(Span<byte> field, string text)
    {
        field.Fill(0xCC);
        var bytes = Encoding.Latin1.GetBytes(text);
        bytes.AsSpan(0, Math.Min(bytes.Length, field.Length)).CopyTo(field);
        if (bytes.Length < field.Length)
        {
            field[bytes.Length] = 0;
        }
    }
}
