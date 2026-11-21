using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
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
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     SKYRIM-QUEST-DNAM: a Skyrim quest's Identity rows read its DNAM "General" struct (SkyrimSchema.g.cs QUST: Flags
///     u16, Priority u8, Form Version u8, 4 unknown bytes, Type u32), never New Vegas's DATA, which no Skyrim quest
///     stores. Taken through the window's route (<see cref="SkyrimRecordViewsTests.WindowRows" />: the profile, the
///     stage section, the panel's row rules, the Papyrus rows) on records laid out as the file holds them in either
///     byte order. Every expected DNAM is a measured one (SKYRIM-QUEST-DNAM measure/dnam-pc.txt, dnam-x360.txt): MS05
///     and DA15Return as the original master stores them, MS05 as the Xbox 360 master does.
/// </summary>
public sealed class SkyrimQuestGeneralTests
{
    private const uint Ms05FormId = 0x00053511;
    private const uint Da15ReturnFormId = 0x0010FF8F;

    // MS05: Flags 0x0111, Priority 60, Form Version 0 (PC) or 38 (Xbox 360), Type 8.
    private static readonly byte[] Ms05Pc = [0x11, 0x01, 0x3C, 0x00, 0, 0, 0, 0, 0x08, 0, 0, 0];
    private static readonly byte[] Ms05Xbox360 = [0x01, 0x11, 0x3C, 0x26, 0, 0, 0, 0, 0, 0, 0, 0x08];

    // DA15Return: Flags 0, Priority 70, Type 0 (PC).
    private static readonly byte[] Da15ReturnPc = [0x00, 0x00, 0x46, 0x00, 0, 0, 0, 0, 0x00, 0, 0, 0];

    // Not a retail quest: Flags 0x0201 (bit 9 is the schema's "Exclude from dialogue export", which 12 retail quests
    // set), Priority 5, Type 12 (past xEdit's list).
    private static readonly byte[] UnnamedType = [0x01, 0x02, 0x05, 0x00, 0, 0, 0, 0, 0x0C, 0, 0, 0];

    // A New Vegas or Fallout 3 DATA: Flags 0x01, Priority 55, 2 unused bytes, Quest Delay 2.5.
    private static readonly byte[] FalloutData = [0x01, 0x37, 0x00, 0x00, 0x00, 0x00, 0x20, 0x40];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_Skyrim_quest_shows_its_DNAM_priority_flags_and_type(bool bigEndian)
    {
        var record = Quest(Ms05FormId, "MS05", bigEndian, ("DNAM", bigEndian ? Ms05Xbox360 : Ms05Pc));
        var records = Skyrim(record);

        var rows = SkyrimRecordViewsTests.WindowRows(record, records);
        var model = Profile(record, BethesdaGame.Skyrim);

        Assert.Equal("60", Shown(rows, "Priority"));
        Assert.Equal("Start Game Enabled, Starts Enabled, Run Once", Shown(rows, "Flags"));
        Assert.Equal("0x0111", InAdvanced(rows, "Flags"));
        Assert.Equal("Side Quest", Shown(rows, "Type"));
        Assert.Equal("8", InAdvanced(rows, "Type"));
        Assert.Null(Shown(rows, "Quest Delay"));
        // `show` prints the model's values: the code and its meaning together.
        Assert.Equal("0x0111 (Start Game Enabled, Starts Enabled, Run Once)", Row(model, "Flags"));
        Assert.Equal("Side Quest (8)", Row(model, "Type"));

        // Near miss, the DATA read every Skyrim quest took before SKYRIM-QUEST-DNAM (the default branch's read, which
        // New Vegas keeps): Priority 0, Flags 0x00 and Quest Delay 0.00 for the same record. Read little-endian, the
        // Xbox 360 bytes would give Flags 0x1101 and Type 134217728 instead.
        var asData = Profile(record, BethesdaGame.FalloutNewVegas);
        Assert.Equal("0", Row(asData, "Priority"));
        Assert.Equal("0x00", Row(asData, "Flags"));
        Assert.Equal("0.00", Row(asData, "Quest Delay"));
    }

    [Fact]
    public void A_quest_without_flags_shows_its_priority_and_its_type()
    {
        var record = Quest(Da15ReturnFormId, "DA15Return", false, ("DNAM", Da15ReturnPc));

        var rows = SkyrimRecordViewsTests.WindowRows(record, Skyrim(record));

        Assert.Equal("70", Shown(rows, "Priority"));
        Assert.Equal("None", Shown(rows, "Type"));
        Assert.Equal("0", InAdvanced(rows, "Type"));
        // A hex-only Flags value is a developer fact: Advanced only (PanelRowRules), never the old "0x00".
        Assert.Null(Shown(rows, "Flags"));
        Assert.Equal("0x0000", InAdvanced(rows, "Flags"));
    }

    [Fact]
    public void Every_schema_flag_has_its_name_and_an_unnamed_type_its_number()
    {
        var record = Quest(0x00000801, "Sample", false, ("DNAM", UnnamedType));

        var model = Profile(record, BethesdaGame.Skyrim);

        Assert.Equal("0x0201 (Start Game Enabled, Exclude from dialogue export)", Row(model, "Flags"));
        Assert.Equal("12", Row(model, "Type"));
        Assert.Equal("5", Row(model, "Priority"));
        // Near miss: Fallout 4's flag names (the Fallout 4 branch's) have no bit 9.
        Assert.Equal("0x0201 (Start Game Enabled, bit 9)",
            Fallout4ProfileFields.FormatFlags(0x0201, 4, Fallout4ProfileFields.QuestFlagNames));
        Assert.Null(Entry(model, "Type")!.CodeMeaning);
    }

    [Fact]
    public void A_Skyrim_quest_without_a_DNAM_shows_no_general_rows()
    {
        var record = Quest(0x00000802, "NoGeneral", false);

        var model = Profile(record, BethesdaGame.Skyrim);

        // Near miss: the DATA read's invented zeros (Priority 0, Flags 0x00, Quest Delay 0.00).
        Assert.Null(Row(model, "Priority"));
        Assert.Null(Row(model, "Flags"));
        Assert.Null(Row(model, "Type"));
        Assert.Null(Row(model, "Quest Delay"));
        Assert.Equal("NoGeneral", Row(model, "Editor ID"));
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void Fallout_3_and_New_Vegas_keep_their_DATA(BethesdaGame game)
    {
        var tree = SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(game)!["QUST"],
            [new RawSubrecord("EDID", Zstring("VMS01")), new RawSubrecord("DATA", FalloutData)], game: game);

        var model = new QuestProfile().Build(0x00104C1C, "VMS01", null, tree, game, FormIdResolver.Empty, null);
        var asSkyrim = new QuestProfile().Build(0x00104C1C, "VMS01", null, tree, BethesdaGame.Skyrim,
            FormIdResolver.Empty, null);

        Assert.Equal("55", Row(model, "Priority"));
        Assert.Equal("0x01", Row(model, "Flags"));
        Assert.Equal("2.50", Row(model, "Quest Delay"));
        // Near miss: Skyrim's read of this tree (no DNAM) finds none of them: the gate is the game's.
        Assert.Null(Row(asSkyrim, "Priority"));
        Assert.Null(Row(asSkyrim, "Quest Delay"));
    }

    /// <summary>
    ///     A Skyrim QUST laid out as the file holds it in the given byte order, served by a
    ///     <see cref="DecodedTreeSource" /> over a Skyrim context, as SkyrimRecordViewsTests builds its quest.
    /// </summary>
    private static GenericEsmRecord Quest(uint formId, string editorId, bool bigEndian,
        params (string Signature, byte[] Data)[] subrecords)
    {
        (string, byte[])[] all = [("EDID", Zstring(editorId)), .. subrecords];
        var file = EsmTestRecordBuilder.BuildRecordBytes(formId, "QUST", bigEndian, all);
        var context = new RecordParserContext(new EsmRecordScanResult { Game = BethesdaGame.Skyrim }, null,
            new ByteArrayMemoryAccessor(file), file.Length, null);
        var definitions = new Dictionary<string, RecordDef>(StringComparer.Ordinal)
        {
            ["QUST"] = EsmSchemas.IndexForGame(BethesdaGame.Skyrim)!["QUST"]
        };
        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = "QUST",
            EditorId = editorId,
            TreeSource = new DecodedTreeSource(context, definitions),
            Descriptor = new DetectedMainRecord("QUST", (uint)(file.Length - 24), 0, formId, 0, bigEndian)
            {
                HeaderSize = 24
            },
            IsBigEndian = bigEndian
        };
    }

    private static RecordCollection Skyrim(GenericEsmRecord record)
    {
        return new RecordCollection { Game = BethesdaGame.Skyrim, GenericRecords = [record] };
    }

    private static RecordDetailModel Profile(GenericEsmRecord record, BethesdaGame game)
    {
        var tree = record.DecodedTree;
        Assert.NotNull(tree);
        return new QuestProfile().Build(record.FormId, record.EditorId, null, tree, game, FormIdResolver.Empty, null);
    }

    // The Identity row the panel shows (not under Advanced), or null.
    internal static string? Shown(List<EsmPropertyEntry> rows, string name)
    {
        return rows.SingleOrDefault(row => row.Category == "Identity" && row.Name == name && !row.IsAdvanced)?.Value;
    }

    // The Identity row's code the panel keeps under Advanced, or null.
    internal static string? InAdvanced(List<EsmPropertyEntry> rows, string name)
    {
        return rows.SingleOrDefault(row => row.Category == "Identity" && row.Name == name && row.IsAdvanced)?.Value;
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries).SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string label)
    {
        return Entry(model, label)?.Value;
    }

    private static byte[] Zstring(string value) => Encoding.ASCII.GetBytes(value + "\0");
}
