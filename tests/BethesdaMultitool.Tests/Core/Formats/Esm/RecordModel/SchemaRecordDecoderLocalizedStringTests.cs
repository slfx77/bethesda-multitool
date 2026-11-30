using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Nested localized strings in the schema decoder (NG-LSTRINGS): with the plugin's own tables, an lstring field
///     reads the table of its loader class (<see cref="LStringFieldKinds" />), keeps its id as the raw value and names
///     the table on the node. The records are the real generated Fallout 4, Fallout 76 and Skyrim layouts; the tables
///     are synthetic. Every case carries the rival rule's output as its near miss, so the fixture can tell the rules
///     apart. Since QUEST-LOG-NESTED the decoder walks a group's unsigned arrays in Skyrim, Fallout 4 and Fallout 76,
///     so the lstrings nested there resolve too: a quest log entry (QUST CNAM), a naming rule's name (INNR WNAM) and a
///     Fallout 76 public event reward (QUST PEWR). SchemaNestedGroupWalkTests pins the walk itself.
/// </summary>
public class SchemaRecordDecoderLocalizedStringTests
{
    private const uint SharedId = 0x00036CB7; // Fallout4.esm MESG 0024A41E FULL; its DLSTRINGS copy is Japanese.
    private const uint LoadingTextId = 0x100;
    private const uint DoorTextId = 0x200;
    private const uint BookBodyId = 0x300;
    private const uint LogEntryId = 0x400;
    private const uint MessageBodyId = 0x500;
    private const uint ResponseId = 0x600;
    private const uint MissingResponseId = 0x1F90; // DLCRobot INFO 01002C5B NAM1, in no table; here only in STRINGS.
    private const uint IronSwordId = 0x6E3;
    private const uint NameTextId = 0x34EDF; // Fallout4.esm INNR 0023C063's first WNAM, "Insulated" (STRINGS).
    private const uint RewardTextId = 0x41011E4D; // SeventySix.esm QUST 000364D0's first PEWR, "Nuclear Waste".
    private const uint TulliusLogId = 0x00011838; // Skyrim.esm CWObj 00029940 stage 1's first CNAM (Skyrim_English).

    private const string TulliusLog =
        "I will help General Tullius quell the Stormcloak rebellion and reunite Skyrim by restoring Imperial control.";

    private static readonly LocalizedStringTables Tables = MakeTables(false);

    private static LocalizedStringTables MakeTables(bool pluginIsBigEndian)
    {
        return LocalizedStringTables.Create(
            new Dictionary<uint, string>
            {
                [SharedId] = "Weapon Paint Job - Enclave",
                [LoadingTextId] = "Loading text",
                [DoorTextId] = "Door text",
                [MissingResponseId] = "A STRINGS entry",
                [IronSwordId] = "Iron Sword",
                [NameTextId] = "Insulated",
                [RewardTextId] = "Nuclear Waste"
            },
            new Dictionary<uint, string>
            {
                [SharedId] = "(Japanese)",
                [BookBodyId] = "Book body",
                [LogEntryId] = "Log entry",
                [MessageBodyId] = "Message body",
                [TulliusLogId] = TulliusLog
            },
            new Dictionary<uint, string> { [ResponseId] = "Response line" },
            pluginIsBigEndian);
    }

    private static RecordDef Fallout4(string signature)
    {
        return EsmSchemas.IndexForGame(BethesdaGame.Fallout4)![signature];
    }

    private static byte[] Le(uint value)
    {
        return [(byte)value, (byte)(value >> 8), (byte)(value >> 16), (byte)(value >> 24)];
    }

    private static IReadOnlyList<DecodedNode> DecodeFallout4(string record, params RawSubrecord[] subrecords)
    {
        return SchemaRecordDecoder.Decode(Fallout4(record), subrecords, game: BethesdaGame.Fallout4,
            localizedStrings: Tables);
    }

    private static DecodedNode Signed(IReadOnlyList<DecodedNode> nodes, string signature)
    {
        return FindSigned(nodes, signature) ?? throw new InvalidOperationException($"no {signature} node");
    }

    private static DecodedNode? FindSigned(IReadOnlyList<DecodedNode> nodes, string signature)
    {
        foreach (var node in nodes)
        {
            if (string.Equals(node.Signature, signature, StringComparison.Ordinal))
            {
                return node;
            }

            if (FindSigned(node.Children, signature) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }

    /// <summary>What a rival rule would show for the same id: its table's text, else the not-found display.</summary>
    private static string Rival(uint id, LStringKind kind)
    {
        return Tables.Resolve(id, kind) ?? LStringFieldKinds.NotFoundDisplay(id, kind);
    }

    [Fact]
    public void MesgFull_SharedId_ReadsStrings()
    {
        var full = Signed(DecodeFallout4("MESG", new RawSubrecord("FULL", Le(SharedId))), "FULL");

        Assert.Equal("Weapon Paint Job - Enclave", full.Value);
        Assert.Equal(LStringKind.Strings, full.StringTable);
        Assert.Equal(SharedId, full.RawValue);
        Assert.False(full.IsRaw);
        Assert.Equal("(Japanese)", Rival(SharedId, LStringKind.DlStrings)); // near miss: DL first (M2)
    }

    [Fact]
    public void LscrDesc_And_DoorCnam_ReadStrings()
    {
        var desc = Signed(DecodeFallout4("LSCR", new RawSubrecord("DESC", Le(LoadingTextId))), "DESC");
        var cnam = Signed(DecodeFallout4("DOOR", new RawSubrecord("CNAM", Le(DoorTextId))), "CNAM");

        Assert.Equal("Loading text", desc.Value);
        Assert.Equal(LStringKind.Strings, desc.StringTable);
        Assert.Equal("Door text", cnam.Value);
        Assert.Equal(LStringKind.Strings, cnam.StringTable);

        // Near miss: the kind by signature reads DESC and CNAM from .DLSTRINGS.
        Assert.Equal("LOOKUP FAILED! (.DLSTRINGS 0x00000100)", Rival(LoadingTextId, LStringKind.DlStrings));
        Assert.Equal("LOOKUP FAILED! (.DLSTRINGS 0x00000200)", Rival(DoorTextId, LStringKind.DlStrings));
    }

    [Fact]
    public void BookCnam_And_MesgDesc_ReadDlStrings()
    {
        var cnam = Signed(DecodeFallout4("BOOK", new RawSubrecord("CNAM", Le(BookBodyId))), "CNAM");
        var desc = Signed(DecodeFallout4("MESG", new RawSubrecord("DESC", Le(MessageBodyId))), "DESC");

        Assert.Equal("Book body", cnam.Value);
        Assert.Equal(LStringKind.DlStrings, cnam.StringTable);
        Assert.Equal("Message body", desc.Value);
        Assert.Equal(LStringKind.DlStrings, desc.StringTable);
        Assert.Equal("LOOKUP FAILED! (.STRINGS 0x00000300)", Rival(BookBodyId, LStringKind.Strings)); // near miss
    }

    /// <summary>
    ///     QUST CNAM (TESQuestStageItem::LogEntry) reads .DLSTRINGS wherever the decoder reaches it. The generated
    ///     layouts put it inside an unsigned array nested in a stage group, which the decoder does not walk (open item
    ///     O-9), so the reached position here is a hand-made record of the same signatures.
    /// </summary>
    [Fact]
    public void QustCnam_WhereTheDecoderReachesIt_ReadsDlStrings()
    {
        var schema = new RecordDef("QUST",
            [new FieldDef(PrimType.LString) { Signature = "CNAM", Name = "Log Entry", FixedSize = 0 }]);

        var cnam = Signed(SchemaRecordDecoder.Decode(schema, [new RawSubrecord("CNAM", Le(LogEntryId))],
            game: BethesdaGame.Fallout4, localizedStrings: Tables), "CNAM");

        Assert.Equal("Log entry", cnam.Value);
        Assert.Equal(LStringKind.DlStrings, cnam.StringTable);
        Assert.Equal("LOOKUP FAILED! (.STRINGS 0x00000400)", Rival(LogEntryId, LStringKind.Strings)); // near miss
    }

    /// <summary>
    ///     QUEST-LOG-NESTED (open item O-9 before it): in the generated Fallout 4 QUST layout a log entry's CNAM sits
    ///     in the stage's "Log Entries" array, which the decoder now walks, so it reads .DLSTRINGS there, inside its
    ///     stage. Near miss: read from .STRINGS, the table every other nested lstring here reads, the id is not found.
    /// </summary>
    [Fact]
    public void QustCnam_InItsStage_ReadsDlStrings()
    {
        var tree = DecodeFallout4("QUST",
            new RawSubrecord("INDX", [0x0A, 0x00, 0x00, 0x00]),
            new RawSubrecord("QSDT", [0x01]),
            new RawSubrecord("CNAM", Le(LogEntryId)));

        var cnam = Signed(tree, "CNAM");
        Assert.Equal("Log entry", cnam.Value);
        Assert.Equal(LStringKind.DlStrings, cnam.StringTable);
        Assert.Equal(LogEntryId, cnam.RawValue);
        Assert.False(cnam.IsRaw);
        Assert.Equal("Stages", Assert.Single(tree).Label); // the log entry is inside its stage, not top-level
        Assert.Equal("LOOKUP FAILED! (.STRINGS 0x00000400)", Rival(LogEntryId, LStringKind.Strings));
    }

    /// <summary>
    ///     A CNAM with no stage before it belongs to no group of the QUST layout (the record has no top-level CNAM), so
    ///     it stays a raw top-level node with no table: the walk nests only what a group declares.
    /// </summary>
    [Fact]
    public void QustCnam_OutsideAStage_StaysRaw()
    {
        var cnam = Signed(DecodeFallout4("QUST", new RawSubrecord("CNAM", Le(LogEntryId))), "CNAM");

        Assert.True(cnam.IsRaw);
        Assert.Null(cnam.StringTable);
    }

    /// <summary>
    ///     The Xbox 360 Skyrim master's log entry, as it stores CWObj's stage 1 (INDX <c>00 01 00 00</c>, QSDT 0, CNAM
    ///     <c>00 01 18 38</c>): the id is read big-endian, like every lstring of that master (771 of 771 log entries
    ///     resolve in its .DLSTRINGS so, and none read little-endian; QUEST-LOG-NESTED
    ///     measure/x360-cnam-byte-order.txt). Near miss: the same bytes read little-endian are 0x38180100, in no table.
    /// </summary>
    [Fact]
    public void Xbox360SkyrimLogEntry_ReadsThePluginsOrder()
    {
        var quest = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["QUST"];
        RawSubrecord[] stored =
        [
            new("INDX", [0x00, 0x01, 0x00, 0x00]),
            new("QSDT", [0x00]),
            new("CNAM", [0x00, 0x01, 0x18, 0x38])
        ];

        var bigEndian = Signed(SchemaRecordDecoder.Decode(quest, stored, bigEndian: true, game: BethesdaGame.Skyrim,
            formVersion: 40, localizedStrings: MakeTables(true)), "CNAM");
        var littleEndian = Signed(SchemaRecordDecoder.Decode(quest, stored, game: BethesdaGame.Skyrim,
            formVersion: 40, localizedStrings: MakeTables(false)), "CNAM");

        Assert.Equal(TulliusLog, bigEndian.Value);
        Assert.Equal(TulliusLogId, bigEndian.RawValue);
        Assert.Equal(LStringKind.DlStrings, bigEndian.StringTable);
        Assert.Equal("LOOKUP FAILED! (.DLSTRINGS 0x38180100)", littleEndian.Value);
    }

    /// <summary>
    ///     A Fallout 4 naming rule's name (INNR WNAM, nested in a ruleset's "Names" array) and a Fallout 76 public
    ///     event reward (QUST PEWR, nested in "Possible Rewards") read .STRINGS where the walk reaches them. Near miss:
    ///     the log entry's table, .DLSTRINGS, does not hold them.
    /// </summary>
    [Fact]
    public void InnrWnam_And_Fallout76Pewr_ReadStrings_InTheirGroups()
    {
        var rules = DecodeFallout4("INNR",
            new RawSubrecord("UNAM", Le(0x1D)),
            new RawSubrecord("VNAM", Le(1)),
            new RawSubrecord("WNAM", Le(NameTextId)),
            new RawSubrecord("YNAM", [0x10, 0x27]));
        var quest = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Fallout76)!["QUST"],
        [
            new RawSubrecord("PEDF", Le(2)),
            new RawSubrecord("PEWI", "IconCR_Components\0"u8.ToArray()),
            new RawSubrecord("PEWR", Le(RewardTextId))
        ], game: BethesdaGame.Fallout76, localizedStrings: Tables);

        var wnam = Signed(rules, "WNAM");
        var pewr = Signed(quest, "PEWR");
        Assert.Equal("Insulated", wnam.Value);
        Assert.Equal(LStringKind.Strings, wnam.StringTable);
        Assert.DoesNotContain(rules, node => ReferenceEquals(node, wnam));
        Assert.Equal("Nuclear Waste", pewr.Value);
        Assert.Equal(LStringKind.Strings, pewr.StringTable);
        Assert.DoesNotContain(quest, node => ReferenceEquals(node, pewr));
        Assert.Equal("LOOKUP FAILED! (.DLSTRINGS 0x00034EDF)", Rival(NameTextId, LStringKind.DlStrings));
        Assert.Equal("LOOKUP FAILED! (.DLSTRINGS 0x41011E4D)", Rival(RewardTextId, LStringKind.DlStrings));
    }

    [Fact]
    public void InfoNam1_ReadsIlStrings_InsideItsResponseGroup()
    {
        var tree = DecodeFallout4("INFO",
            new RawSubrecord("TRDA", new byte[20]),
            new RawSubrecord("NAM1", Le(ResponseId)),
            new RawSubrecord("RNAM", Le(LoadingTextId)));

        var nam1 = Signed(tree, "NAM1");
        var rnam = Signed(tree, "RNAM");
        Assert.DoesNotContain(tree, node => ReferenceEquals(node, nam1)); // decoded inside the response group
        Assert.Equal("Response line", nam1.Value);
        Assert.Equal(LStringKind.IlStrings, nam1.StringTable);
        Assert.Equal("Loading text", rnam.Value);
        Assert.Equal(LStringKind.Strings, rnam.StringTable);
        Assert.Equal("LOOKUP FAILED! (.ILSTRINGS 0x00000100)", Rival(LoadingTextId, LStringKind.IlStrings));
    }

    [Fact]
    public void IdZero_IsEmpty_WithItsTable()
    {
        var desc = Signed(DecodeFallout4("MESG", new RawSubrecord("DESC", Le(0))), "DESC");

        Assert.Equal(string.Empty, desc.Value);
        Assert.Equal(LStringKind.DlStrings, desc.StringTable);
        Assert.Equal(0u, desc.RawValue);
    }

    /// <summary>
    ///     An id the field's own table does not hold shows the engine's literal with the table and id, never a blank
    ///     or a placeholder, even when another table holds it (near miss: trying every table finds the STRINGS entry).
    /// </summary>
    [Fact]
    public void UnknownId_ShowsTheEngineLiteral_TableAndId()
    {
        var tree = DecodeFallout4("INFO",
            new RawSubrecord("TRDA", new byte[20]),
            new RawSubrecord("NAM1", Le(MissingResponseId)));

        var nam1 = Signed(tree, "NAM1");
        Assert.Equal("LOOKUP FAILED! (.ILSTRINGS 0x00001F90)", nam1.Value);
        Assert.Equal(LStringKind.IlStrings, nam1.StringTable);
        Assert.Equal(MissingResponseId, nam1.RawValue);
        Assert.Equal("A STRINGS entry", Tables.Resolve(MissingResponseId, LStringKind.Strings));
    }

    [Fact]
    public void WithoutTables_KeepsThePlaceholder()
    {
        var full = Signed(SchemaRecordDecoder.Decode(Fallout4("MESG"), [new RawSubrecord("FULL", Le(SharedId))],
            game: BethesdaGame.Fallout4), "FULL");

        Assert.Equal("<lstring #224439>", full.Value);
        Assert.Equal(SharedId, full.RawValue);
        Assert.Null(full.StringTable);
    }

    /// <summary>
    ///     The Xbox 360 Skyrim master stores its ids big-endian over little-endian tables (WEAP 00012EB7 FULL holds
    ///     <c>00 00 06 E3</c>, "Iron Sword"). Near miss: the same bytes read little-endian are 0xE3060000, in no table.
    /// </summary>
    [Fact]
    public void BigEndianSkyrimRecord_ReadsThePluginsOrder()
    {
        var weapon = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["WEAP"];
        byte[] stored = [0x00, 0x00, 0x06, 0xE3];

        var bigEndian = Signed(SchemaRecordDecoder.Decode(weapon, [new RawSubrecord("FULL", stored)], bigEndian: true,
            game: BethesdaGame.Skyrim, localizedStrings: MakeTables(true)), "FULL");
        var littleEndian = Signed(SchemaRecordDecoder.Decode(weapon, [new RawSubrecord("FULL", stored)],
            game: BethesdaGame.Skyrim, localizedStrings: MakeTables(false)), "FULL");

        Assert.Equal("Iron Sword", bigEndian.Value);
        Assert.Equal(IronSwordId, bigEndian.RawValue);
        Assert.Equal("LOOKUP FAILED! (.STRINGS 0xE3060000)", littleEndian.Value);
    }

    // Starfield has Fallout 4's rule since SF-SCHEMA (R-D7): StarfieldSchemaDecoderTests covers its resolution.
    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Unknown)]
    public void GameWithoutARule_WithTables_KeepsThePlaceholder(BethesdaGame game)
    {
        var schema = new RecordDef("WEAP",
            [new FieldDef(PrimType.LString) { Signature = "FULL", Name = "Name", FixedSize = 0 }]);

        var full = Signed(SchemaRecordDecoder.Decode(schema, [new RawSubrecord("FULL", Le(IronSwordId))], game: game,
            localizedStrings: Tables), "FULL");

        Assert.Equal("<lstring #1763>", full.Value);
        Assert.Null(full.StringTable);
    }

    /// <summary>
    ///     A subrecord too short for an id decodes to no value, and its node names no table, so every node that carries
    ///     a table holds a <see cref="uint" /> id (review F4). Near miss: the field type alone would say STRINGS.
    /// </summary>
    [Fact]
    public void ShortLString_NamesNoTable()
    {
        var full = Signed(DecodeFallout4("MESG", new RawSubrecord("FULL", [0xB7, 0x6C])), "FULL");

        Assert.Null(full.Value);
        Assert.Null(full.RawValue);
        Assert.Null(full.StringTable);
        Assert.Equal(LStringKind.Strings, LStringFieldKinds.For(BethesdaGame.Fallout4, "MESG", "FULL"));
    }

    /// <summary>
    ///     The three inline paths: an lstring struct field, an inline array element and a union's representative
    ///     variant, each keyed by the subrecord that frames it (BOOK CNAM, so .DLSTRINGS).
    /// </summary>
    [Fact]
    public void InlineLStrings_ReadTheirSubrecordsTable()
    {
        var schema = new RecordDef("BOOK",
        [
            new StructDef(
            [
                new FieldDef(PrimType.LString) { Name = "Text" },
                new ArrayDef(new FieldDef(PrimType.LString) { Name = "Page" }) { Name = "Pages", Count = 2 },
                new UnionDef("unusedTestDecider", [new FieldDef(PrimType.LString) { Name = "Either" }])
                    { Name = "Choice" }
            ]) { Signature = "CNAM", Name = "Body" }
        ]);
        byte[] data = [.. Le(BookBodyId), .. Le(LogEntryId), .. Le(MessageBodyId), .. Le(0)];

        var body = Signed(SchemaRecordDecoder.Decode(schema, [new RawSubrecord("CNAM", data)],
            game: BethesdaGame.Fallout4, localizedStrings: Tables), "CNAM");

        var text = body.Children.Single(node => node.Label == "Text");
        var pages = body.Children.Single(node => node.Label == "Pages").Children;
        var choice = body.Children.Single(node => node.Label == "Choice");
        Assert.Equal("Book body", text.Value);
        Assert.Equal(LStringKind.DlStrings, text.StringTable);
        Assert.Equal(new string?[] { "Log entry", "Message body" }, pages.Select(page => page.Value).ToArray());
        Assert.All(pages, page => Assert.Equal(LStringKind.DlStrings, page.StringTable));
        Assert.Equal(string.Empty, choice.Value);
        Assert.Equal(LStringKind.DlStrings, choice.StringTable);
        Assert.Equal(0u, choice.RawValue);
    }
}
