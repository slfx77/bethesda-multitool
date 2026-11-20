using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Export.Scripts;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Morrowind stores its text in Windows-1252 (measured November 17, 2026 on the five masters:
///     TestOutput/matrix-plan-20261116/MW-TEXT-ENCODING/measure/out-census2.txt), and every TES3 string a person
///     reads, ids included, decodes through the app's game-text decode (EsmStringUtils.DecodeGameText): the cursor,
///     the script source, the Records tab's tree. Every byte above 0x7F is written here by hand, never through an
///     encoder, so the expected characters are independent of the code under test. Before the change each high
///     byte read as '?', so every non-ASCII assertion below fails on the old decode; the ASCII pins pass on both
///     and are the controls.
/// </summary>
public sealed class Tes3TextEncodingTests
{
    // "Wulfharth" 0x92 "s Cups": the spell's stored name (Morrowind.esm record 3593).
    private static readonly byte[] WulfharthName = [.. "Wulfharth"u8, 0x92, .. "s Cups"u8, 0];

    // "wulfharth" 0x92 "s cups": the same spell's id (its NAME).
    private static readonly byte[] WulfharthId = [.. "wulfharth"u8, 0x92, .. "s cups"u8, 0];

    // "Yat" 0xFA "r gro-Shak": the NPC's stored name (Morrowind.esm record 13674); the id is the lower-case form.
    private static readonly byte[] YaturName = [.. "Yat"u8, 0xFA, .. "r gro-Shak"u8, 0];
    private static readonly byte[] YaturId = [.. "yat"u8, 0xFA, .. "r gro-shak"u8, 0];

    /// <summary>
    ///     A name with 0x92, 0xE9 and 0xFA reads as the game shows it. Near miss: the old ASCII decode
    ///     ("Wulfharth?s Cups", "prot?g?", "Yat?r gro-Shak").
    /// </summary>
    [Fact]
    public void TheCursorDecodesNamesAsWindows1252()
    {
        Assert.Equal("Wulfharth\x2019s Cups", new Tes3Cursor(WulfharthName).ReadRemainingString());
        Assert.Equal("prot\x00E9g\x00E9",
            new Tes3Cursor([.. "prot"u8, 0xE9, (byte)'g', 0xE9, 0]).ReadRemainingString());
        byte[] fixedWidth = [.. YaturId, .. new byte[32 - YaturId.Length]];
        Assert.Equal("yat\x00FAr gro-shak", new Tes3Cursor(fixedWidth).ReadFixedString(32));
    }

    /// <summary>
    ///     A book's text keeps its curly quotes (0x93, 0x94) in the field table `show` prints. Near miss: "?It was,?".
    /// </summary>
    [Fact]
    public void BookTextKeepsItsQuotes()
    {
        byte[] text = [.. "<BR>"u8, 0x93, .. "It was,"u8, 0x94, .. " he said."u8, 0];

        var fields = Tes3SubrecordDecoder.Decode("BOOK", "TEXT", text);

        Assert.Equal("Text", fields[0].Name);
        Assert.Equal("<BR>\x201CIt was,\x201D he said.", fields[0].Value);
    }

    /// <summary>
    ///     An INFO's response (NAME) reads as text: with 0xE9 (shown as hex before), with a line break (hex before)
    ///     and of 4 bytes (shown as an int and a float before). An empty one stays "(empty)". Near misses: the
    ///     generic fallback's "6E 6F 20 70 ..." and "int=...".
    /// </summary>
    [Fact]
    public void AnInfoResponseReadsAsText()
    {
        Assert.Equal("my prot\x00E9g\x00E9",
            Tes3SubrecordDecoder.Decode("INFO", "NAME", [.. "my prot"u8, 0xE9, (byte)'g', 0xE9, 0])[0].Value);
        Assert.Equal("Yes.\r\nNo.", Tes3SubrecordDecoder.Decode("INFO", "NAME", [.. "Yes.\r\nNo."u8, 0])[0].Value);
        Assert.Equal("Yes", Tes3SubrecordDecoder.Decode("INFO", "NAME", [.. "Yes"u8, 0])[0].Value);
        Assert.Equal("(empty)", Tes3SubrecordDecoder.Decode("INFO", "NAME", [])[0].Value);
    }

    /// <summary>
    ///     Script source keeps its 0x92 and its authored trailing line break (no trim, unchanged). Near miss:
    ///     "parents?".
    /// </summary>
    [Fact]
    public void ScriptSourceDecodesAsWindows1252AndKeepsItsLineBreaks()
    {
        byte[] source = [.. "Begin x\r\n; your parents"u8, 0x92, .. " barn\r\nEnd\r\n"u8, 0, 0];

        var fields = Tes3SubrecordDecoder.Decode("SCPT", "SCTX", source);

        Assert.Equal("Begin x\r\n; your parents\x2019 barn\r\nEnd\r\n", fields[0].Value);
    }

    /// <summary>
    ///     The five bytes Windows-1252 leaves undefined (0x81, 0x8D, 0x8F, 0x90, 0x9D) decode to the C1 control of the
    ///     same value and nothing throws (none occurs in a string of the five masters: out-census2.txt). Near miss:
    ///     '?' for each.
    /// </summary>
    [Theory]
    [InlineData(0x81)]
    [InlineData(0x8D)]
    [InlineData(0x8F)]
    [InlineData(0x90)]
    [InlineData(0x9D)]
    public void UndefinedBytesDecodeToTheirC1Control(int value)
    {
        byte[] stored = [(byte)'a', (byte)value, (byte)'b', 0];
        var expected = "a" + (char)value + "b";

        Assert.Equal(expected, new Tes3Cursor(stored).ReadRemainingString());
        Assert.Equal(expected, Tes3SubrecordDecoder.Decode("SCPT", "SCTX", stored)[0].Value);
    }

    /// <summary>
    ///     ASCII reads byte for byte as before, one pin of each kind (a fixed-width id, a remaining string, a book
    ///     text, script source, a schema string): the control every assertion above is measured against.
    /// </summary>
    [Fact]
    public void AsciiStringsAreUnchanged()
    {
        byte[] spellId = [.. "fireball"u8, .. new byte[24]];
        Assert.Equal("fireball", new Tes3Cursor(spellId).ReadFixedString(32));
        Assert.Equal(@"m\Text_Octavo_08.nif", new Tes3Cursor([.. @"m\Text_Octavo_08.nif"u8, 0]).ReadRemainingString());
        Assert.Equal("<DIV ALIGN=\"CENTER\">Feyfolken",
            Tes3SubrecordDecoder.Decode("BOOK", "TEXT", [.. "<DIV ALIGN=\"CENTER\">Feyfolken"u8, 0])[0].Value);
        Assert.Equal("Begin a\r\nEnd",
            Tes3SubrecordDecoder.Decode("SCPT", "SCTX", [.. "Begin a\r\nEnd"u8, 0])[0].Value);

        var spell = SpellSchema();
        var tree = SchemaRecordDecoder.Decode(spell, [Sub("NAME", Z("fireball")), Sub("FNAM", Z("Fireball"))],
            tes3Text: true);
        Assert.Equal("Fireball", tree.Single(node => node.Signature == "FNAM").Value);
    }

    /// <summary>
    ///     The cursor trims trailing whitespace as before: spaces and a line break go, an inner space stays. NEW
    ///     behavior: 0xA0 (a no-break space once decoded) is whitespace to .NET and is trimmed too (no string of the
    ///     five masters ends in it: out-census2.txt D). Near miss: the old decode kept "abc?".
    /// </summary>
    [Fact]
    public void TrailingWhitespaceIsTrimmed_ANoBreakSpaceToo()
    {
        Assert.Equal("a b", new Tes3Cursor([.. "a b  \r\n"u8, 0, (byte)'x']).ReadRemainingString());
        Assert.Equal("abc", new Tes3Cursor([.. "abc"u8, 0xA0, 0]).ReadRemainingString());
    }

    /// <summary>
    ///     The schema tree decodes a string field as Windows-1252 only when Tes3RecordParser asks (tes3Text); every
    ///     other caller keeps ASCII. Near miss: a decode for every game (the first assertion would read the quote).
    /// </summary>
    [Fact]
    public void TheSchemaTreeDecodesMorrowindTextOnlyWhenAsked()
    {
        var spell = SpellSchema();
        IReadOnlyList<RawSubrecord> subrecords = [Sub("NAME", WulfharthId), Sub("FNAM", WulfharthName)];

        Assert.Equal("Wulfharth?s Cups",
            SchemaRecordDecoder.Decode(spell, subrecords).Single(node => node.Signature == "FNAM").Value);
        Assert.Equal("Wulfharth\x2019s Cups",
            SchemaRecordDecoder.Decode(spell, subrecords, tes3Text: true)
                .Single(node => node.Signature == "FNAM").Value);
    }

    /// <summary>
    ///     A loaded plugin: the spell's id and name, the NPC's name, the book's text in the field table and in the
    ///     Records tab's tree (the schema declares BOOK TEXT a localized string: it read "&lt;lstring #n&gt;").
    /// </summary>
    [Fact]
    public async Task ALoadedPluginReadsItsNamesAndText()
    {
        byte[] bookText = [.. "<BR>"u8, 0x93, .. "It was,"u8, 0x94, 0];
        var (records, _) = await LoadAsync(
            Record("SPEL", ("NAME", WulfharthId), ("FNAM", WulfharthName), ("SPDT", new byte[12])),
            Record("NPC_", ("NAME", YaturId), ("FNAM", YaturName)),
            Record("BOOK", ("NAME", Z("BookSkill_Test")), ("FNAM", Z("Test")), ("BKDT", new byte[20]),
                ("TEXT", bookText)));

        var spell = Nth(records, "SPEL", 0);
        Assert.Equal("wulfharth\x2019s cups", spell.EditorId);
        Assert.Equal("Wulfharth\x2019s Cups", spell.FullName);
        Assert.Equal("Yat\x00FAr gro-Shak", Nth(records, "NPC_", 0).FullName);

        var book = Nth(records, "BOOK", 0);
        Assert.Equal("<BR>\x201CIt was,\x201D", book.Fields["TEXT.Text"]);
        Assert.Equal("<BR>\x201CIt was,\x201D", book.DecodedTree!.Single(node => node.Signature == "TEXT").Value);
    }

    /// <summary>
    ///     An id with a high byte, and a reference to it that resolves. The NPC's spell list (read by
    ///     Tes3RecordDataReader as Windows-1252) finds the spell whose id the cursor read, also in other ASCII case;
    ///     an INFO's speaker (Tes3InfoDetailReader, Windows-1252) finds its NPC. Near miss: the old ASCII id
    ///     ("wulfharth?s cups") against the Windows-1252 reference: no FormID.
    /// </summary>
    [Fact]
    public async Task AnIdWithAHighByteResolvesFromItsReferences()
    {
        byte[] spellSlot = [.. WulfharthId[..^1], .. new byte[32 - (WulfharthId.Length - 1)]];
        byte[] upperCase = [.. "WULFHARTH"u8, 0x92, .. "S CUPS"u8, 0];
        byte[] speaker = YaturName;
        var (records, _) = await LoadAsync(
            Record("SPEL", ("NAME", WulfharthId), ("FNAM", WulfharthName), ("SPDT", new byte[12])),
            Record("NPC_", ("NAME", YaturId), ("FNAM", YaturName), ("NPCS", spellSlot), ("NPCS", upperCase)),
            Record("DIAL", ("NAME", Z("Greeting 0")), ("DATA", new byte[] { 2 })),
            Record("INFO", ("INAM", Z("1")), ("PNAM", Z("")), ("NNAM", Z("")), ("DATA", new byte[12]),
                ("ONAM", speaker), ("NAME", Z("Hello."))));

        var spell = Nth(records, "SPEL", 0);
        var npc = Nth(records, "NPC_", 0);
        var spells = npc.Tes3?.Actor?.Spells;
        Assert.NotNull(spells);
        Assert.Equal(2, spells.Count);
        var ids = Tes3IdIndex.For(records);
        Assert.All(spells, id => Assert.Equal(spell.FormId, ids.Resolve(id, Tes3ReferenceFields.Spells).FormId));

        var info = Assert.Single(records.Dialogues);
        Assert.Equal(npc.FormId, info.SpeakerFormId);
    }

    /// <summary>
    ///     A fixed-width string of the Records tab's tree ends at its first NUL, as the cursor reads it: a REGN sound
    ///     whose 32-byte name holds stale bytes after its terminator (196 such fields in Morrowind.esm,
    ///     measure/out-s1_fixed_cut.txt) reads as the bare id. Near miss: the stale bytes shown after the id.
    /// </summary>
    [Fact]
    public void AFixedWidthTreeStringEndsAtItsFirstNul()
    {
        byte[] sound = [.. "wind calm1"u8, 0, 0xF0, (byte)'$', 0xB4, .. new byte[32 - 14], 50];
        var schema = EsmSchemas.IndexForGame(BethesdaGame.Morrowind);
        Assert.NotNull(schema);

        var tree = SchemaRecordDecoder.Decode(schema["REGN"], [Sub("NAME", Z("AscadianIsles")), Sub("SNAM", sound)],
            tes3Text: true);

        Assert.Equal("wind calm1", Flatten(tree).Single(node => node.Label == "Sound").Value);
    }

    /// <summary>
    ///     `export scripts` reads a SCPT whose SCHD name holds 0x92 (MW-SCRIPTS-EXPORT's Tes3ScriptSource compares the
    ///     name it reads with the loader's id). Near miss: the name read as ASCII ("Hrothmund?sScript") against the
    ///     loader's Windows-1252 id: the record is refused as not this file's, and the plugin's export fails.
    /// </summary>
    [Fact]
    public async Task AScriptNameWithAHighByteExports()
    {
        byte[] name = [.. "Hrothmund"u8, 0x92, .. "sScript"u8];
        byte[] schd = [.. name, .. new byte[32 - name.Length], .. new byte[20]];
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = Path.Combine(directory.Path, "Script.esp");
        await File.WriteAllBytesAsync(path,
            Plugin(Record("SCPT", ("SCHD", schd), ("SCTX", Z("Begin HrothmundsScript")))),
            TestContext.Current.CancellationToken);
        using var loaded = await SemanticFileLoader.LoadAsync(path,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(Tes3ScriptSource.TryReadScripts(loaded.Records, path, out var scripts, out var problem), problem);
        Assert.Equal("Hrothmund\x2019sScript", Assert.Single(scripts).EditorId);
    }

    /// <summary>
    ///     A Morrowind archive's entry name with 0xE9 is the path a record's MODL names, read through the cursor
    ///     (MorrowindBsaParser.ReadCString decodes as Windows-1252). Near miss: the entry listed as "caf?.nif".
    /// </summary>
    [Fact]
    public void AnArchiveEntryNameMatchesTheModelPath()
    {
        byte[] stored = [.. @"meshes\caf"u8, 0xE9, .. ".nif"u8, 0];
        using var directory = CliExeRunner.CreateTempDirectory();
        var path = Path.Combine(directory.Path, "Test.bsa");
        File.WriteAllBytes(path, NamedArchive(stored, "NIF"u8.ToArray()));

        var entry = Assert.Single(MorrowindBsaParser.Parse(path).AllFiles);

        Assert.Equal(new Tes3Cursor(stored).ReadRemainingString(), entry.FullPath, ignoreCase: true);
        Assert.Equal(@"meshes\caf" + "\x00E9" + ".nif", entry.FullPath);
    }

    /// <summary>
    ///     A TES3 header's master named with 0xE9 finds its file: the folder orders the master first by dependency
    ///     although its dependent is older. Near miss: the master read as "Caf?.esm", which names no file of the
    ///     folder.
    /// </summary>
    [Fact]
    public async Task AMasterNameWithAHighByteFindsItsFile()
    {
        byte[] masterName = [.. "Caf"u8, 0xE9, .. ".esm"u8, 0];
        using var directory = CliExeRunner.CreateTempDirectory();
        var master = Path.Combine(directory.Path, "Caf\x00E9.esm");
        var addon = Path.Combine(directory.Path, "Addon.esm");
        await File.WriteAllBytesAsync(master, Header(), TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(addon,
            Header(("MAST", masterName), ("DATA", new byte[8])),
            TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(addon, new DateTime(2003, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(master, new DateTime(2003, 6, 2, 0, 0, 0, DateTimeKind.Utc));

        var ordered = await EsmLoadOrderResolver.ResolveDirectoryAsync(directory.Path,
            TestContext.Current.CancellationToken);

        Assert.Equal(["Caf\x00E9.esm"], ordered.Single(file => file.FilePath == addon).Header.Masters);
        Assert.Equal([master, addon], ordered.Select(file => file.FilePath));
    }

    /// <summary>A TES3 header record (a 300-byte HEDR, version 1.3) with the given master subrecords.</summary>
    private static byte[] Header(params (string Signature, byte[] Bytes)[] masters)
    {
        var hedr = new byte[300];
        Array.Copy(F32(1.3f), 0, hedr, 0, 4);
        return Record("TES3", [("HEDR", hedr), .. masters]);
    }

    /// <summary>
    ///     A PC Morrowind archive of one entry: version 0x100, the hash table's offset (12 bytes a file plus the
    ///     names), the file count; the (size, offset) record, the name offset, the name, a zero hash, the data.
    /// </summary>
    private static byte[] NamedArchive(byte[] name, byte[] data)
    {
        var hashOffset = (uint)(12 + name.Length);
        return Join(U32(0x100), U32(hashOffset), U32(1), U32((uint)data.Length), U32(0), U32(0), name, new byte[8],
            data);
    }

    private static IEnumerable<DecodedNode> Flatten(IEnumerable<DecodedNode> nodes)
    {
        return nodes.SelectMany(node => Flatten(node.Children).Prepend(node));
    }

    private static RecordDef SpellSchema()
    {
        var schema = EsmSchemas.IndexForGame(BethesdaGame.Morrowind);
        Assert.NotNull(schema);
        return schema["SPEL"];
    }
}
