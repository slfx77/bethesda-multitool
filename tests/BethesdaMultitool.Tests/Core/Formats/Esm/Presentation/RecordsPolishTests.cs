using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.CLI.Show;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Tes3;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     RECORDS-POLISH-1: six things the Records panel showed wrongly or rawly on the Fallout 3, Morrowind and Oblivion
///     records cards of November 23, 2026, each through the route the app takes, with the old behavior as the near
///     miss. The values are the ones the package's bounded reader measured on the retail masters (measure/*.txt):
///     the Iron Dagger's WPDT flags and Yatur gro-Shak's services are 0; a_netch_m_boot_f stores FNAM "Argonian" and
///     BYDT 09 00 00 02; MS01's stage 10 stores QSDT 0; MS13RemoveCollarEffect stores -1 in Magic School, Resist Value
///     and Actor Value; AbandonedMineTrap02Script's SCHR is 00 00 00 00 02 00 00 00 64 00 00 00 01 00 00 00 00 00 00
///     00; MCDoubleBed02R's MNAM is 02 00 00 80.
/// </summary>
public sealed class RecordsPolishTests
{
    private const uint Script = 0x00033B09;
    private const uint ScriptTarget = 0x00033B00;
    private const uint Player = 0x00000014;

    private static readonly string[] StageFlagItems =
        ["Flags|None", "Flags|Complete Quest (0x01)", "Flags|Fail Quest (0x02)"];

    private static readonly string[] DumpStageFlagItems = ["Flags|0x00", "Flags|0x01", "Flags|0x02"];

    private static readonly string[] ScriptHeaderLabels = ["Type", "Variable Count", "Ref Count", "Compiled Size"];

    private static readonly string[] ScriptHeaderValues = ["Object", "1", "2", "100"];

    private static readonly string[] ScriptReferences = ["0x00033B00", "0x00000014"];

    // a_netch_m_boot_f's BYDT: part 9 (Foot), not a vampire part, flags 0, part type 2 (armor).
    private static readonly byte[] BootPartData = [9, 0, 0, 2];

    // A Morrowind SOUN's DATA: volume, minimum and maximum range.
    private static readonly byte[] SoundData = [100, 0, 0];

    // MCDoubleBed02R's MNAM.
    private static readonly byte[] BedMarkers = [0x02, 0x00, 0x00, 0x80];

    /// <summary>
    ///     Item 1, Morrowind: a flags value with no bit set reads "None" in the panel, as the Fallout 3 and New Vegas
    ///     flag rows read it, with "0x00000000" under Advanced (the Iron Dagger's Flags, Yatur gro-Shak's Services);
    ///     `show` keeps its text. Near miss (HEAD): no parts for 0, so the dagger's Flags went to Advanced alone and
    ///     the Services row read "0x00000000". A set value keeps its names (the control).
    /// </summary>
    [Fact]
    public async Task Morrowind_zero_flags_read_none_with_the_code_under_advanced()
    {
        var (records, resolver) = await Tes3PluginBytes.LoadAsync(
            Tes3PluginBytes.Record("WEAP", ("NAME", Z("iron dagger")), ("FNAM", Z("Iron Dagger")),
                ("WPDT", new byte[32])),
            Tes3PluginBytes.Record("WEAP", ("NAME", Z("silver dagger")), ("FNAM", Z("Silver Dagger")),
                ("WPDT", Join(new byte[28], U32(1)))),
            Tes3PluginBytes.Record("NPC_", ("NAME", Z("yatur gro-shak")), ("FNAM", Z("Yatur gro-Shak")),
                ("FLAG", U32(0)), ("AIDT", new byte[12])));

        var dagger = PanelRows(Tes3PluginBytes.Nth(records, "WEAP", 0), records, resolver);
        Assert.Equal("None", Value(dagger, "Data", "Flags", false));
        Assert.Equal("0x00000000", Value(dagger, "Data", "Flags", true));
        var silver = PanelRows(Tes3PluginBytes.Nth(records, "WEAP", 1), records, resolver);
        Assert.Equal("Silver Weapon", Value(silver, "Data", "Flags", false));
        Assert.Equal("0x00000001", Value(silver, "Data", "Flags", true));
        var yatur = PanelRows(Tes3PluginBytes.Nth(records, "NPC_", 0), records, resolver);
        Assert.Equal("None", Value(yatur, "AI", "Services", false));
        Assert.Equal("0x00000000", Value(yatur, "AI", "Services", true));

        // `show` prints the entry's value, unchanged.
        var model = Tes3RecordViews.Build(Tes3PluginBytes.Nth(records, "WEAP", 0), records);
        Assert.Equal("0x00000000", Entry(model!, "Data", "Flags")?.Value);
        Assert.Equal(("None", "0x00000000"), Tes3RecordLabels.FlagsParts(0, Tes3RecordLabels.ServiceFlags));
    }

    [Theory]
    [InlineData("NPC_", 0x00000200u, "Repair Items")]
    [InlineData("NPC_", 0x00020000u, "Repair")]
    [InlineData("CREA", 0x00000200u, "Repair Items")]
    [InlineData("CREA", 0x00020000u, "Repair")]
    public async Task Morrowind_distinguishes_repair_merchandise_from_the_repair_service(
        string signature, uint services, string expected)
    {
        var (records, resolver) = await Tes3PluginBytes.LoadAsync(Tes3PluginBytes.Record(signature,
            ("NAME", Z("merchant")), ("FLAG", U32(0)), ("AIDT", Join(new byte[8], U32(services)))));
        var rows = PanelRows(Tes3PluginBytes.Nth(records, signature, 0), records, resolver);
        Assert.Equal(expected, Value(rows, "AI", "Services", false));
        Assert.Equal($"0x{services:X8}", Value(rows, "AI", "Services", true));
    }

    /// <summary>
    ///     Item 2, Morrowind: a BODY is titled by its id, never by its FNAM (the skin race, xEdit's 'Skin Race'): no
    ///     FullName, no display name, no "Name" row; the race stays a labeled row ("Skin Race") and a field
    ///     ("FNAM.SkinRace"), and a link to the part reads its id. A SOUN likewise (fix pass: its FNAM is xEdit's
    ///     'Sound Filename'; "Stone Door Open 1" stores "Fx\Stone01.wav"): titled by its id, the file a
    ///     "Sound Filename" row. An NPC_'s FNAM is still its name (the control). Near miss (HEAD): FullName
    ///     "Argonian" and "Fx\Stone01.wav", so the tree row, the panel title and a "Name" row read the race or the
    ///     file.
    /// </summary>
    [Fact]
    public async Task A_body_part_is_titled_by_its_id_and_keeps_its_skin_race_as_a_row()
    {
        var (records, resolver) = await Tes3PluginBytes.LoadAsync(
            Tes3PluginBytes.Record("BODY", ("NAME", Z("a_netch_m_boot_f")), ("MODL", Z(@"a\A_Netch_M_Boot_F.nif")),
                ("FNAM", Z("Argonian")), ("BYDT", BootPartData)),
            Tes3PluginBytes.Record("SOUN", ("NAME", Z("Stone Door Open 1")), ("FNAM", Z(@"Fx\Stone01.wav")),
                ("DATA", SoundData)),
            Tes3PluginBytes.Record("NPC_", ("NAME", Z("fargoth")), ("FNAM", Z("Fargoth")), ("FLAG", U32(0))));
        var body = Tes3PluginBytes.Nth(records, "BODY", 0);

        Assert.Equal("a_netch_m_boot_f", body.EditorId);
        Assert.Null(body.FullName);
        Assert.False(records.FormIdToDisplayName.ContainsKey(body.FormId));
        Assert.Equal("Argonian", body.Fields["FNAM.SkinRace"]);
        Assert.Equal("Argonian", body.Tes3?.BodyPart?.SkinRace);
        Assert.Equal("Fargoth", Tes3PluginBytes.Nth(records, "NPC_", 0).FullName);

        var rows = PanelRows(body, records, resolver);
        Assert.DoesNotContain(rows, row => row.Name == "Name");
        Assert.Equal("Argonian", Assert.Single(rows, row => row.Name == "Skin Race").Value);
        var ids = Tes3IdIndex.For(records);
        Assert.Equal("a_netch_m_boot_f", ids.Display(ids.Resolve("a_netch_m_boot_f", Tes3ReferenceFields.BodyParts)));

        var sound = Tes3PluginBytes.Nth(records, "SOUN", 0);
        Assert.Equal("Stone Door Open 1", sound.EditorId);
        Assert.Null(sound.FullName);
        Assert.False(records.FormIdToDisplayName.ContainsKey(sound.FormId));
        Assert.Equal(@"Fx\Stone01.wav", sound.Fields["FNAM.SoundFilename"]);
        var soundRows = PanelRows(sound, records, resolver);
        Assert.DoesNotContain(soundRows, row => row.Name == "Name");
        Assert.Equal(@"Fx\Stone01.wav", Assert.Single(soundRows, row => row.Name == "Sound Filename").Value);
        Assert.Equal("Stone Door Open 1", ids.Display(ids.Resolve("Stone Door Open 1", Tes3ReferenceFields.Sounds)));
    }

    /// <summary>
    ///     Item 3, Fallout 3 and New Vegas: a stage log entry's flags read by xEdit's names, "None" at 0, through the
    ///     Records panel's typed route and `show`'s lookup alike; the panel's list rows carry the same text. A quest
    ///     with no collection (game Unknown) keeps the stored hex; a memory dump's collection is New Vegas
    ///     (MinidumpAnalyzer pins GameProfiles.DefaultGame), so its entries read by name too. Near miss (without the
    ///     package): every Fallout entry read "0x00", "0x01", "0x02" (the typed routes pass the game through
    ///     QuestStageEntrySection.ForQuest since 4420f0a26, but the Stages rows named only Oblivion's QSDT).
    /// </summary>
    [Fact]
    public void Fallout_stage_flags_read_by_name()
    {
        foreach (var game in new[] { BethesdaGame.Fallout3, BethesdaGame.FalloutNewVegas })
        {
            var records = new RecordCollection { Game = game, Quests = [Quest()] };
            Assert.True(RecordDetailPresenter.TryBuildForRecord(records.Quests[0], records, FormIdResolver.Empty,
                out var panel));
            Assert.True(RecordDetailPresenter.TryBuildForLookup(records, FormIdResolver.Empty, 0x00014E94, null,
                out var shown));
            Assert.Equal(StageFlagItems, FlagItems(panel!));
            Assert.Equal(StageFlagItems, FlagItems(shown!));

            var stageTen = RecordDetailPropertyAdapter.Convert(panel!)
                .First(row => row.IsExpandable && row.Name == "[10]");
            Assert.Equal("None", stageTen.SubItems!.First(item => item.Name == "Flags").Value);
        }

        Assert.True(RecordDetailPresenter.TryBuildForRecord(Quest(), null, FormIdResolver.Empty, out var dump));
        Assert.Equal(DumpStageFlagItems, FlagItems(dump!));
        // The words are the Quest view's (QuestStageFlagNames.Words and its resource keys, fix pass): an unnamed bit
        // beside a named one is its "Flag n" word, never dropped; a byte with no named bit stays its hex alone.
        Assert.Equal("Complete Quest, Fail Quest (0x03)",
            QuestStageFlagNames.FalloutFlagsText(0x03, BethesdaGame.Fallout3));
        Assert.Equal("Complete Quest, Flag 4 (0x05)",
            QuestStageFlagNames.FalloutFlagsText(0x05, BethesdaGame.FalloutNewVegas));
        Assert.Equal("0x04", QuestStageFlagNames.FalloutFlagsText(0x04, BethesdaGame.Fallout3));
    }

    /// <summary>
    ///     Item 4, Fallout 3 and New Vegas: a magic effect's Magic School, Resist Value and Actor Value of -1 read
    ///     "None" with "-1" under Advanced (MS13RemoveCollarEffect); an actor value the resolver names reads its name
    ///     (AV 32 is the fallback skill name), one it does not name and another Magic School stay numbers, and another
    ///     record type is left to the other rules. Near miss (HEAD): the reflection route's default text, "-1".
    /// </summary>
    [Fact]
    public void Magic_effect_minus_one_reads_none()
    {
        var resolver = FormIdResolver.Empty;
        foreach (var (property, label) in new[]
                 {
                     ("MagicSchool", "Magic School"), ("ResistValue", "Resist Value"), ("ActorValue", "Actor Value")
                 })
        {
            var row = MagicEffectValueRows.Row(typeof(BaseEffectRecord), property, -1, label, "General", resolver);
            Assert.NotNull(row);
            var panel = PanelRowRules.Apply([row]);
            Assert.Equal("None", Assert.Single(panel, entry => !entry.IsAdvanced).Value);
            Assert.Equal("-1", Assert.Single(panel, entry => entry.IsAdvanced).Value);
        }

        var named = MagicEffectValueRows.Row(typeof(BaseEffectRecord), "ActorValue", 32, "Actor Value", "General",
            resolver);
        Assert.Equal(FormIdResolver.FallbackSkillNames[0], named?.Value);
        Assert.Equal("32", named?.CodeText);
        var unnamed = MagicEffectValueRows.Row(typeof(BaseEffectRecord), "ActorValue", 16, "Actor Value", "General",
            resolver);
        Assert.Equal("16", unnamed?.Value);
        Assert.Null(unnamed?.CodeMeaning);
        Assert.Equal("3", MagicEffectValueRows.Row(typeof(BaseEffectRecord), "MagicSchool", 3, "Magic School",
            "General", resolver)?.Value);
        Assert.Null(MagicEffectValueRows.Row(typeof(BaseEffectRecord), "BaseCost", -1, "Base Cost", "General",
            resolver));
        Assert.Null(MagicEffectValueRows.Row(typeof(QuestRecord), "ActorValue", -1, "Actor Value", "General",
            resolver));
    }

    /// <summary>
    ///     Item 5, Oblivion: the typed script row an Oblivion load lists shows Oblivion's SCHR (a 32-bit Type, no Is
    ///     Compiled), its source as code, its locals and references, in the panel and in `show` (the same model, and
    ///     the show chain runs it before the typed script renderer). A Type the New Vegas 16-bit read would call Object
    ///     (0x10000) is its own number. Near misses: New Vegas, a schema row (Other Records) and an unreadable record
    ///     keep their routes; HEAD's typed rows had "Is Compiled" (False on every Oblivion script).
    /// </summary>
    [Fact]
    public void Oblivion_script_shows_oblivions_own_layout()
    {
        var records = ScriptRecords(BethesdaGame.Oblivion);
        Assert.True(OblivionScriptFields.TryBuildForRecord(records.Scripts[0], records, FormIdResolver.Empty,
            out var model, ReadScript));
        Assert.Equal(ScriptHeaderLabels, Labels(model!, "Basic Script Data"));
        Assert.Equal(ScriptHeaderValues, Values(model!, "Basic Script Data"));
        Assert.Equal("0", Entry(model!, "Basic Script Data", "Type")?.CodeText);
        Assert.DoesNotContain(model!.Sections.SelectMany(section => section.Entries),
            entry => entry.Label.Contains("Compiled", StringComparison.Ordinal) && entry.Label != "Compiled Size" &&
                     entry.Label != "Compiled Script");
        Assert.Equal(RecordDetailEntryKind.CodeBlock, Entry(model!, "Script", "Script Source")?.Kind);
        Assert.Equal("100 bytes", Entry(model!, "Script", "Compiled Script")?.Value);
        var local = Assert.Single(Items(model!, "Local Variables"));
        Assert.Equal(("triggered", "Index 1, Is Long Or Short: Yes"), (local.Label, local.Value));
        Assert.Equal(ScriptReferences, Items(model!, "References").Select(item => $"0x{item.LinkedFormId:X8}"));

        var panel = RecordDetailPropertyAdapter.Convert(model!);
        Assert.Equal("Object", Value(panel, "Basic Script Data", "Type", false));
        Assert.Equal("0", Value(panel, "Basic Script Data", "Type", true));

        Assert.True(OblivionScriptFields.TryBuildForLookup(records, FormIdResolver.Empty, null,
            "abandonedminetrap02script", out var looked, ReadScript));
        Assert.Equal(Values(model!, "Basic Script Data"), Values(looked!, "Basic Script Data"));
        var effect = OblivionScriptFields.Build(Script, "E", [Sub("SCHR", Header(0x100))], FormIdResolver.Empty);
        Assert.Equal("Magic Effect", Entry(effect, "Basic Script Data", "Type")?.Value);
        var wide = OblivionScriptFields.Build(Script, "W", [Sub("SCHR", Header(0x10000))], FormIdResolver.Empty);
        Assert.Equal("65536", Entry(wide, "Basic Script Data", "Type")?.Value);
        Assert.Null(Entry(wide, "Basic Script Data", "Type")?.CodeMeaning);

        var newVegas = ScriptRecords(BethesdaGame.FalloutNewVegas);
        Assert.False(OblivionScriptFields.TryBuildForRecord(newVegas.Scripts[0], newVegas, FormIdResolver.Empty,
            out _, ReadScript));
        Assert.False(OblivionScriptFields.TryBuildForLookup(newVegas, FormIdResolver.Empty, Script, null, out _,
            ReadScript));
        Assert.False(OblivionScriptFields.TryBuildForRecord(records.GenericRecords[0], records, FormIdResolver.Empty,
            out _, ReadScript));
        Assert.False(OblivionScriptFields.TryBuildForRecord(records.Scripts[0], records, FormIdResolver.Empty, out _,
            _ => null));

        var shown = false;
        var output = CliHelpers.CaptureSpectreOutput(console =>
        {
            console.Profile.Width = 200;
            shown = new OblivionScriptShowRenderer(ReadScript).TryShow(records, FormIdResolver.Empty, Script, null,
                new ShowRenderContext(console));
        });
        Assert.True(shown);
        Assert.Contains("Type: Object", output, StringComparison.Ordinal);
        Assert.DoesNotContain("Compiled flag", output, StringComparison.Ordinal);
        var chain = (IRecordDisplayRenderer[])typeof(ShowCommand)
            .GetField("Renderers", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .GetValue(null)!;
        var oblivion = Array.FindIndex(chain, renderer => renderer is OblivionScriptShowRenderer);
        Assert.True(oblivion >= 0 && oblivion < Array.FindIndex(chain, renderer => renderer is ScriptShowRenderer));
    }

    /// <summary>
    ///     Item 6, Oblivion: a furniture's marker flags read as the markers and bits they set, "Marker 1, Sleeping" for
    ///     MCDoubleBed02R, the hex under Advanced. Near miss (HEAD): the stored bytes "02 00 00 80", no meaning.
    /// </summary>
    [Fact]
    public void Oblivion_furniture_marker_flags_read_by_number()
    {
        var model = OblivionWorldObjectFields.Build("FURN", 0x00086E66, "MCDoubleBed02R", "Bed",
            [Sub("EDID", Z("MCDoubleBed02R")), Sub("MNAM", BedMarkers)], FormIdResolver.Empty);

        Assert.Equal("0x80000002 (Marker 1, Sleeping)", Entry(model!, "Furniture", "Marker Flags")?.Value);
        var panel = RecordDetailPropertyAdapter.Convert(model!);
        Assert.Equal("Marker 1, Sleeping", Value(panel, "Furniture", "Marker Flags", false));
        Assert.Equal("0x80000002", Value(panel, "Furniture", "Marker Flags", true));
    }

    private static List<EsmPropertyEntry> PanelRows(GenericEsmRecord record, RecordCollection records,
        FormIdResolver resolver)
    {
        // As EsmBrowserTreeBuilder.BuildProperties shows a Morrowind record.
        return PanelRowRules.Apply(Tes3RecordPropertyAdapter.Convert(record, records, resolver));
    }

    private static string? Value(List<EsmPropertyEntry> rows, string category, string name, bool advanced)
    {
        return rows.SingleOrDefault(row =>
            row.Category == category && row.Name == name && row.IsAdvanced == advanced && !row.IsExpandable)?.Value;
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string section, string label)
    {
        return model.Sections.Where(candidate => candidate.Title == section)
            .SelectMany(candidate => candidate.Entries)
            .SingleOrDefault(entry => entry.Label == label);
    }

    private static string[] Labels(RecordDetailModel model, string section)
    {
        return model.Sections.Single(candidate => candidate.Title == section).Entries.Select(e => e.Label).ToArray();
    }

    private static string?[] Values(RecordDetailModel model, string section)
    {
        return model.Sections.Single(candidate => candidate.Title == section).Entries.Select(e => e.Value).ToArray();
    }

    private static List<RecordDetailListItem> Items(RecordDetailModel model, string section)
    {
        return model.Sections.Single(candidate => candidate.Title == section).Entries
            .SelectMany(entry => entry.Items ?? []).ToList();
    }

    private static string[] FlagItems(RecordDetailModel model)
    {
        return model.Sections.Single(section => section.Title == "Stages").Entries
            .SelectMany(entry => entry.Items ?? [])
            .Where(item => item.Label == "Flags")
            .Select(item => $"{item.Label}|{item.Value}")
            .ToArray();
    }

    // MS01's FormID with three log entries: stage 10's stored 0, then 0x01 and 0x02.
    private static QuestRecord Quest()
    {
        return new QuestRecord
        {
            FormId = 0x00014E94,
            EditorId = "MS01",
            StageEntries =
            [
                new QuestStageEntry { StageIndex = 10, EntryOrdinal = 1, Flags = 0x00, LogText = "start" },
                new QuestStageEntry { StageIndex = 20, EntryOrdinal = 1, Flags = 0x01, LogText = "done" },
                new QuestStageEntry { StageIndex = 30, EntryOrdinal = 1, Flags = 0x02, LogText = "failed" }
            ]
        };
    }

    // A load of one script, as an Oblivion load holds it: the typed record and the schema record of one FormID.
    private static RecordCollection ScriptRecords(BethesdaGame game)
    {
        return new RecordCollection
        {
            Game = game,
            Scripts = [new ScriptRecord { FormId = Script, EditorId = "AbandonedMineTrap02Script" }],
            GenericRecords =
            [
                new GenericEsmRecord { FormId = Script, RecordType = "SCPT", EditorId = "AbandonedMineTrap02Script" }
            ]
        };
    }

    // AbandonedMineTrap02Script's stored subrecords (measure/oblivion.txt), its SCDA as 100 zero bytes.
    private static List<RawSubrecord> ReadScript(GenericEsmRecord record)
    {
        if (record.FormId != Script)
        {
            return [];
        }

        var slsd = new byte[24];
        slsd[0] = 1;
        slsd[16] = 1;
        return
        [
            Sub("EDID", Z("AbandonedMineTrap02Script")),
            Sub("SCHR", Convert.FromHexString("00000000020000006400000001000000" + "00000000")),
            Sub("SCDA", new byte[100]),
            Sub("SCTX", Encoding.ASCII.GetBytes("scriptName AbandonedMineTrap02Script\r\nshort triggered\0")),
            Sub("SLSD", slsd),
            Sub("SCVR", Z("triggered")),
            Sub("SCRO", U32(ScriptTarget)),
            Sub("SCRO", U32(Player))
        ];
    }

    // A 20-byte SCHR with the given Type at +16.
    private static byte[] Header(uint type)
    {
        var header = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(16), type);
        return header;
    }
}
