using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Localization;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Schema;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     QUEST-LOG-NESTED: a Skyrim, Fallout 4 or Fallout 76 quest's Stages list shows each log entry's text under its
///     stage, read from the CNAM lstring the decoder now nests in the stage (.DLSTRINGS, the plugin's own table). Each
///     stage keeps its row "[index]" with its flags and its Papyrus fragments; a row per log entry with text follows
///     ("[index] Log Entry", numbered when the stage has several). The flags are the last log entry's, as before,
///     unless the stage's log entries store different flags: then each in stored order. The ids and texts are
///     Skyrim.esm's (Skyrim_English.DLSTRINGS: CWObj 00029940 stage 1's two log entries, DBDestroy 000934FB stage 200's
///     first; QUEST-LOG-NESTED measure/fixture-texts.txt) and Fallout4.esm's (ParkerQuinnQuest 00083C24 stage 10); the
///     records are laid out as the files hold them, the tables are synthetic.
/// </summary>
public sealed class QuestLogEntriesTests
{
    private const uint QuestFormId = 0x0010FF8F; // DA15Return: its VMAD names fragments for stages 0, 10 and 200.
    private const uint TulliusId = 0x00011838;
    private const uint UlfricId = 0x00011833;
    private const uint AstridId = 0x0000C29B;
    private const uint ParkerId = 0x00013C90; // Fallout4.esm ParkerQuinnQuest stage 10's CNAM (Fallout4_en.DLSTRINGS)
    private const uint MissingId = 0x00ABCDEF;

    private const string Tullius =
        "I will help General Tullius quell the Stormcloak rebellion and reunite Skyrim by restoring Imperial control.";

    private const string Ulfric = "I will help Ulfric Stormcloak liberate Skyrim from Imperial control.";

    private const string Astrid =
        "After killing Astrid, the leader of the Dark Brotherhood, I was commissioned by Commander Maro to wipe out " +
        "the assassins' Sanctuary. I did so, and was rewarded for my efforts. Of course, it will now be impossible " +
        "for me to join the shadowy organization...";

    private const string Parker = "Talked to Parker, didn't buy a card.";

    private static readonly string[] ExpectedSkyrimStages =
    [
        "[0]|Flags 0x00; Papyrus Fragment_6",
        "[10]|Flags 0x00; Papyrus Fragment_5",
        "[10] Log Entry 1|" + Tullius,
        "[10] Log Entry 2|" + Ulfric,
        "[200]|Flags 0x01, 0x00; Papyrus Fragment_3",
        "[200] Log Entry 1|" + Astrid
    ];

    // HEAD's reading of the same subrecords (the signed-children walk): no log text, and stage 200, whose first log
    // entry completes the quest, shows its last entry's 0x00.
    private static readonly string[] SignedChildrenWalkStages =
        ["[0]|Flags 0x00", "[10]|Flags 0x00", "[200]|Flags 0x00"];

    private static readonly string[] ExpectedFalloutStages =
    [
        "[10]|Flags 0x00",
        "[10] Log Entry|" + Parker,
        "[20]|Flags 0x00",
        "[30]|Flags 0x01",
        "[30] Log Entry|LOOKUP FAILED! (.DLSTRINGS 0x00ABCDEF)",
        "[40]|Flags 0x00"
    ];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Skyrim_stage_shows_its_log_entries_text_after_its_row(bool bigEndian)
    {
        var (record, records) = SkyrimQuest(bigEndian);

        var rows = SkyrimRecordViewsTests.WindowRows(record, records);

        Assert.Equal(ExpectedSkyrimStages, SkyrimRecordViewsTests.Items(rows, "Stages"));
    }

    [Fact]
    public void The_signed_children_walk_showed_no_log_text_and_the_last_flags()
    {
        var subrecords = SkyrimSubrecords(false).Select(sub => new RawSubrecord(sub.Signature, sub.Data)).ToList();
        var schema = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["QUST"];

        // The record decoded with New Vegas as its game takes HEAD's walk on Skyrim's schema; the profile reads it as
        // Skyrim. Near miss of the theory above.
        var flat = SchemaRecordDecoder.Decode(schema, subrecords, game: BethesdaGame.FalloutNewVegas,
            localizedStrings: SkyrimTables(false));
        var nested = SchemaRecordDecoder.Decode(schema, subrecords, game: BethesdaGame.Skyrim,
            localizedStrings: SkyrimTables(false));

        Assert.Equal(SignedChildrenWalkStages, ListItems(Profile(flat, BethesdaGame.Skyrim), "Stages"));
        Assert.Equal(ExpectedSkyrimStages.Select(StripPapyrus),
            ListItems(Profile(nested, BethesdaGame.Skyrim), "Stages"));
    }

    /// <summary>
    ///     Fallout 4 and Fallout 76 take the same rows through their own profile branch. A log entry whose CNAM is id 0
    ///     (the empty string) gives no row, never "(none)"; an id the plugin's table does not hold shows the engine's
    ///     literal with the table and id, never a blank; a stage with no log entry keeps its "Flags 0x00" row alone.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void Fallout_4_and_76_show_their_log_entries(BethesdaGame game)
    {
        var tables = LocalizedStringTables.Create(new Dictionary<uint, string>(),
            new Dictionary<uint, string> { [ParkerId] = Parker }, new Dictionary<uint, string>(), false);
        List<RawSubrecord> subrecords =
        [
            new("INDX", Indx(10, false)),
            new("QSDT", [0x00]),
            new("CNAM", U32(ParkerId, false)),
            new("INDX", Indx(20, false)),
            new("QSDT", [0x00]),
            new("CNAM", U32(0, false)),
            new("INDX", Indx(30, false)),
            new("QSDT", [0x01]),
            new("CNAM", U32(MissingId, false)),
            new("INDX", Indx(40, false))
        ];

        var tree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(game)!["QUST"], subrecords, game: game,
            formVersion: game == BethesdaGame.Fallout4 ? (ushort)131 : null, localizedStrings: tables);

        Assert.Equal(ExpectedFalloutStages, ListItems(Profile(tree, game), "Stages"));
    }

    /// <summary>
    ///     A New Vegas stage keeps the flat read: its QSDTs stay top-level and the last one is shown, even when the
    ///     stage's two log entries store different flags (near miss: the nested stage's list "Flags 0x01, 0x00", which
    ///     would break New Vegas's parity with its typed builder), and its inline log text gives no row here (New
    ///     Vegas's log entries are the Quest view's and QuestStageEntrySection's).
    /// </summary>
    [Fact]
    public void A_New_Vegas_stage_keeps_its_last_flags_and_no_text_row()
    {
        List<RawSubrecord> subrecords =
        [
            new("EDID", Encoding.ASCII.GetBytes("VMS01\0")),
            new("INDX", [0x0A, 0x00]),
            new("QSDT", [0x01]),
            new("CNAM", Encoding.ASCII.GetBytes("First\0")),
            new("QSDT", [0x00]),
            new("CNAM", Encoding.ASCII.GetBytes("Second\0"))
        ];

        var tree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.FalloutNewVegas)!["QUST"],
            subrecords, game: BethesdaGame.FalloutNewVegas);

        Assert.Equal(["[10]|Flags 0x00"], ListItems(Profile(tree, BethesdaGame.FalloutNewVegas), "Stages"));
    }

    private static RecordDetailModel Profile(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new QuestProfile().Build(QuestFormId, "Quest", null, tree, game, FormIdResolver.Empty, null);
    }

    private static string StripPapyrus(string row)
    {
        var at = row.IndexOf("; Papyrus ", StringComparison.Ordinal);
        return at < 0 ? row : row[..at];
    }

    /// <summary>
    ///     DA15Return's VMAD (fragments for stages 0, 10 and 200) over three stages: 0 with one log entry and no text,
    ///     10 with CWObj stage 1's two log entries, 200 with DBDestroy stage 200's two (flags 1 and 0, the first with
    ///     text), in the given byte order.
    /// </summary>
    private static (string Signature, byte[] Data)[] SkyrimSubrecords(bool bigEndian)
    {
        return
        [
            ("EDID", Encoding.ASCII.GetBytes("DA15Return\0")),
            ("VMAD", PapyrusScriptSectionsTests.Da15ReturnPayload(new VmadTestBytes(bigEndian)).ToArray()),
            ("INDX", Indx(0, bigEndian)),
            ("QSDT", OneByte(0x00)),
            ("INDX", Indx(10, bigEndian)),
            ("QSDT", OneByte(0x00)),
            ("CNAM", U32(TulliusId, bigEndian)),
            ("QSDT", OneByte(0x00)),
            ("CNAM", U32(UlfricId, bigEndian)),
            ("INDX", Indx(200, bigEndian)),
            ("QSDT", OneByte(0x01)),
            ("CNAM", U32(AstridId, bigEndian)),
            ("QSDT", OneByte(0x00))
        ];
    }

    private static LocalizedStringTables SkyrimTables(bool bigEndian)
    {
        return LocalizedStringTables.Create(new Dictionary<uint, string>(),
            new Dictionary<uint, string>
            {
                [TulliusId] = Tullius,
                [UlfricId] = Ulfric,
                [AstridId] = Astrid
            },
            new Dictionary<uint, string>(), bigEndian);
    }

    /// <summary>
    ///     The quest served by a <see cref="DecodedTreeSource" /> over a Skyrim context, as the window reads it.
    /// </summary>
    private static (GenericEsmRecord Record, RecordCollection Records) SkyrimQuest(bool bigEndian)
    {
        var file = EsmTestRecordBuilder.BuildRecordBytes(QuestFormId, "QUST", bigEndian, SkyrimSubrecords(bigEndian));
        var context = new RecordParserContext(new EsmRecordScanResult { Game = BethesdaGame.Skyrim }, null,
            new ByteArrayMemoryAccessor(file), file.Length, null, SkyrimTables(bigEndian));
        var definitions = new Dictionary<string, RecordDef>(StringComparer.Ordinal)
        {
            ["QUST"] = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["QUST"]
        };
        var record = new GenericEsmRecord
        {
            FormId = QuestFormId,
            RecordType = "QUST",
            EditorId = "DA15Return",
            TreeSource = new DecodedTreeSource(context, definitions),
            Descriptor = new DetectedMainRecord("QUST", (uint)(file.Length - 24), 0, QuestFormId, 0, bigEndian)
            {
                HeaderSize = 24
            },
            IsBigEndian = bigEndian
        };
        return (record, new RecordCollection
        {
            Game = BethesdaGame.Skyrim,
            GenericRecords = [record]
        });
    }

    private static string[] ListItems(RecordDetailModel model, string title)
    {
        var section = Assert.Single(model.Sections, candidate => candidate.Title == title);
        return [.. Assert.Single(section.Entries).Items!.Select(item => item.Label + "|" + item.Value)];
    }

    // The INDX struct: the stage index (u16 in the file's byte order), the Flags byte (0 here), one unused byte.
    private static byte[] Indx(ushort stage, bool bigEndian)
    {
        var data = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data, stage);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(data, stage);
        }

        return data;
    }

    private static byte[] OneByte(byte value) => [value];

    private static byte[] U32(uint value, bool bigEndian)
    {
        var data = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(data, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        }

        return data;
    }
}
