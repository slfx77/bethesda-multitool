using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     VMAD-DECODE: the Papyrus sections' text. Every expected line is copied from the design's independent reading of
///     the retail masters (VMAD-PAPYRUS design/scripts/out/expected-*.txt, the panel's text without markup and indent),
///     on payloads with the same shape and values as the retail records.
/// </summary>
public sealed class PapyrusScriptSectionsTests
{
    /// <summary>QUST 0x0010FF8F DA15Return, out/expected-skyrim.txt.</summary>
    private static readonly string[] ExpectedDa15Return =
    [
        "Papyrus Scripts:",
        "Script Data: VMAD version 5, object format 2",
        "QF_DA15Return_0010FF8F:",
        @"Scripts\QF_DA15Return_0010FF8F.pex",
        "Alias_DA15BluePalaceReturnMarker: Object = alias 5 on DA15Return (0x0010FF8F)",
        "DA15Container: Object = DA15ContainerREF (0x0002AC73)",
        "RealWabbajack: Object = DA15Wabbajack (0x0002AC6F)",
        "Wabbajack: Object = dunBluePalaceWabbajack (0x0009B2B2)",
        "Papyrus Fragments:",
        "QF_DA15Return_0010FF8F:",
        @"Scripts\QF_DA15Return_0010FF8F.pex",
        "Stage 0, entry 0: Fragment_6",
        "Stage 10, entry 0: Fragment_5",
        "Stage 200, entry 0: Fragment_3"
    ];

    /// <summary>NPC_ 0x001A4E5C DN040LvlRaiderBoss, out/expected-fallout4.txt.</summary>
    private static readonly string[] ExpectedRaiderBoss =
    [
        "Papyrus Scripts:",
        "Script Data: VMAD version 6, object format 2",
        "raiderbossdeathscript:",
        @"Scripts\raiderbossdeathscript.pex",
        "EnemyBossInfos: Struct[1]",
        "EnemyBossInfos[0].BossLocation: Object = BeantownBreweryLocation (0x0003A508)",
        "EnemyBossInfos[0].EnemyBossEntryGlobal: Object = RBossTerm_Red_Beantown (0x001BEAE3)"
    ];

    /// <summary>NPC_ 0x001091EF DN116MilitaryBot, out/expected-fallout4.txt.</summary>
    private static readonly string[] ExpectedMilitaryBot =
    [
        "Papyrus Scripts:",
        "Script Data: VMAD version 6, object format 2",
        "DN116MilitaryBotScript:",
        @"Scripts\DN116MilitaryBotScript.pex",
        "(no properties)",
        "MasterAmbushActorScript:",
        @"Scripts\MasterAmbushActorScript.pex",
        "fAggression: Float = 1.0",
        "Aggression: Object = 0x000002BC",
        "ambushOnTrigger: Bool = True",
        "Suspicious: Object = 0x000002EC"
    ];

    /// <summary>NPC_ 0x00065C07, its third script, out/expected-skyrim.txt.</summary>
    private static readonly string[] ExpectedGhostAmbush =
    [
        "Papyrus Scripts:",
        "Script Data: VMAD version 5, object format 2",
        "dunHalldirGhostAmbushScript:",
        @"Scripts\dunHalldirGhostAmbushScript.pex",
        "ambushOnTrigger: Bool = True",
        "GhostShader: Object = GhostFXShader (0x0003B6CB)",
        "GhostAlpha: Float = 0.33"
    ];

    /// <summary>QUST 0x0010D9F4 JailQuest's alias section, out/expected-skyrim.txt.</summary>
    private static readonly string[] ExpectedJailQuestAliases =
    [
        "Papyrus Alias Scripts:",
        "Alias 15:",
        @"Scripts\JailQuestPlayerScript.pex",
        "EscapeHold: Object = alias 6 on JailQuest (0x0010D9F4)",
        "Alias 5:",
        @"Scripts\defaultsetstagealiasscript.pex",
        "stage: Int32 = 100"
    ];

    /// <summary>QUST 0x006B9671 Storm_SE01's fragment block, out/expected-fallout76.txt.</summary>
    private static readonly string[] ExpectedStormFragments =
    [
        "Papyrus Fragments:",
        "Fragments:Quests:QF_Storm_SE01_006B9671:",
        @"Scripts\Client\Fragments\Quests\QF_Storm_SE01_006B9671.pex",
        "StormRegion: Object = StormRegion (0x006923E9)",
        "AliasCol_StrikeMarkers: Object = alias 4 on Storm_SE01 (0x006B9671)",
        "Stage 0, entry 0: Fragment_Stage_0000_Item_00",
        "Stage 100, entry 0: Fragment_Stage_0100_Item_00"
    ];

    private static readonly string[] ExpectedNotDecoded =
    [
        "Papyrus Scripts:",
        "Script Data: VMAD version 3, object format 2",
        "Not decoded: VMAD version 3 is not among the versions measured for Skyrim: 4, 5; shown: 0 of 6 bytes; " +
        "unread: 03 00 02 00 00 00"
    ];

    /// <summary>A 3-byte VMAD: no Script Data row, since no header was read.</summary>
    private static readonly string[] ExpectedShortHeader =
    [
        "Papyrus Scripts:",
        "Not decoded: truncated header: 3 of 4 bytes; shown: 0 of 3 bytes; unread: 05 00 02"
    ];

    /// <summary>A Fallout 4 quest block that stores no script name.</summary>
    private static readonly string[] ExpectedUnnamedBlock =
    [
        "Papyrus Fragments:",
        "(no script):",
        "Stage 10, entry 0: Fragment_Stage_0010_Item_00"
    ];

    private static readonly (string Label, string Value)[] ExpectedPartialInfoRows =
    [
        ("Papyrus Fragment (Not decoded)", "fragment flags 0x07 hold bits outside INFO's 0x03 at byte 26")
    ];

    private static readonly (string Label, string Value)[] ExpectedInfoRows =
    [
        ("Papyrus Fragment (Begin)", "Fragment_1 in TIF__0002C2FB"),
        ("Papyrus Fragment (End)", "Fragment_0 in TIF__0002C2FB")
    ];

    internal static IStringCatalog Strings { get; } = ApplicationStrings.Create(CultureInfo.InvariantCulture);

    [Fact]
    public void A_skyrim_quest_lists_its_properties_and_its_fragments_by_stage()
    {
        var data = VmadReader.Read(Da15ReturnPayload(new VmadTestBytes()).ToArray(), "QUST",
            VmadLayout.For(BethesdaGame.Skyrim)!, false);

        var sections = PapyrusScriptSections.Build(data, BethesdaGame.Skyrim, Da15ReturnResolver(), Strings);

        // Near miss: the stored order (stages 0, 200, 10) would list 200 before 10.
        Assert.Equal(ExpectedDa15Return, Lines(sections));
        var scriptItems = Assert.Single(sections[0].Entries, entry => entry.Kind == RecordDetailEntryKind.List).Items!;
        Assert.Equal(new PapyrusScriptLink("QF_DA15Return_0010FF8F", null), scriptItems[0].ScriptLink);
        Assert.Equal(0x0002AC73u, scriptItems[2].LinkedFormId);
        Assert.Null(scriptItems[2].ScriptLink);
        var fragmentItems = Assert.Single(sections[1].Entries).Items!;
        Assert.Equal(new PapyrusScriptLink("QF_DA15Return_0010FF8F", "Fragment_5"), fragmentItems[2].ScriptLink);
    }

    [Fact]
    public void A_fallout4_struct_array_lists_each_member()
    {
        var payload = new VmadTestBytes().Header(6, 2, 1).Script("raiderbossdeathscript", 0, 1)
            .Property("EnemyBossInfos", 17).UInt32(1).UInt32(2)
            .Property("BossLocation", 1).ObjectV2(0x0003A508)
            .Property("EnemyBossEntryGlobal", 1).ObjectV2(0x001BEAE3).ToArray();
        var resolver = Resolver((0x0003A508, "BeantownBreweryLocation"), (0x001BEAE3, "RBossTerm_Red_Beantown"));

        var data = VmadReader.Read(payload, "NPC_", VmadLayout.For(BethesdaGame.Fallout4)!, false);

        // Near miss: members printed without their "EnemyBossInfos[0]." prefix, which loses which struct holds them.
        Assert.Equal(ExpectedRaiderBoss, Lines(PapyrusScriptSections.Build(data, BethesdaGame.Fallout4, resolver,
            Strings)));
    }

    [Fact]
    public void Floats_bools_unnamed_objects_and_scripts_without_properties()
    {
        var payload = new VmadTestBytes().Header(6, 2, 2).Script("DN116MilitaryBotScript", 0, 0)
            .Script("MasterAmbushActorScript", 0, 4)
            .Property("fAggression", 4).Single(1f)
            .Property("Aggression", 1).ObjectV2(0x000002BC)
            .Property("ambushOnTrigger", 5).Byte(1)
            .Property("Suspicious", 1).ObjectV2(0x000002EC).ToArray();
        var ghost = new VmadTestBytes().Header(5, 2, 1).Script("dunHalldirGhostAmbushScript", 0, 3)
            .Property("ambushOnTrigger", 5).Byte(1)
            .Property("GhostShader", 1).ObjectV2(0x0003B6CB)
            .Property("GhostAlpha", 4).Single(0.33f).ToArray();

        var bot = VmadReader.Read(payload, "NPC_", VmadLayout.For(BethesdaGame.Fallout4)!, false);
        var shade = VmadReader.Read(ghost, "NPC_", VmadLayout.For(BethesdaGame.Skyrim)!, false);

        // Near misses: "1" for a whole float (Papyrus prints 1.0), "0.330000013" for the float's double, and an empty
        // name for an object no resolver knows.
        Assert.Equal(ExpectedMilitaryBot,
            Lines(PapyrusScriptSections.Build(bot, BethesdaGame.Fallout4, FormIdResolver.Empty, Strings)));
        Assert.Equal(ExpectedGhostAmbush, Lines(PapyrusScriptSections.Build(shade, BethesdaGame.Skyrim,
            Resolver((0x0003B6CB, "GhostFXShader")), Strings)));
    }

    [Fact]
    public void Quest_alias_scripts_are_their_own_section()
    {
        var data = VmadReader.Read(VmadReaderTests.JailQuestAliases(new VmadTestBytes()).ToArray(), "QUST",
            VmadLayout.For(BethesdaGame.Skyrim)!, false);

        var sections = PapyrusScriptSections.Build(data, BethesdaGame.Skyrim,
            Resolver((0x0010D9F4, "JailQuest")), Strings);

        // Near miss: the alias's scripts folded into the quest's own script list.
        Assert.Equal(3, sections.Count);
        Assert.Equal(ExpectedJailQuestAliases, Lines([sections[2]]));
    }

    [Fact]
    public void Fallout76_paths_are_under_client()
    {
        var payload = new VmadTestBytes().Header(6, 2, 0).SByte(2).UInt16(2)
            .Script("Fragments:Quests:QF_Storm_SE01_006B9671", 0, 2)
            .Property("StormRegion", 1).ObjectV2(0x006923E9)
            .Property("AliasCol_StrikeMarkers", 1).ObjectV2(0x006B9671, 4)
            .UInt32(100).Int32(0).SByte(1).Str("Fragments:Quests:QF_Storm_SE01_006B9671")
            .Str("Fragment_Stage_0100_Item_00")
            .UInt32(0).Int32(0).SByte(1).Str("Fragments:Quests:QF_Storm_SE01_006B9671")
            .Str("Fragment_Stage_0000_Item_00")
            .UInt16(0).ToArray();
        var resolver = Resolver((0x006923E9, "StormRegion"), (0x006B9671, "Storm_SE01"));

        var data = VmadReader.Read(payload, "QUST", VmadLayout.For(BethesdaGame.Fallout76)!, false);
        var sections = PapyrusScriptSections.Build(data, BethesdaGame.Fallout76, resolver, Strings);

        // Near miss: Fallout 4's path (no Client folder), which resolves none of Fallout 76's scripts.
        Assert.Equal(ExpectedStormFragments, Lines([sections[1]]));
    }

    [Fact]
    public void A_partial_read_says_why_and_where()
    {
        var data = VmadReader.Read(new VmadTestBytes().Header(3, 2, 0).ToArray(), "ACTI",
            VmadLayout.For(BethesdaGame.Skyrim)!, false);

        // Near miss: a refused VMAD shown as an empty, complete script list.
        Assert.Equal(ExpectedNotDecoded,
            Lines(PapyrusScriptSections.Build(data, BethesdaGame.Skyrim, null, Strings)));
    }

    [Fact]
    public void A_header_that_was_not_read_is_not_reported()
    {
        var data = VmadReader.Read(new VmadTestBytes().Header(5, 2, 0).ToArray().AsSpan(0, 3), "ACTI",
            VmadLayout.For(BethesdaGame.Skyrim)!, false);

        // Near miss: "Script Data: VMAD version 0, object format 0", values no byte held.
        Assert.Equal(ExpectedShortHeader,
            Lines(PapyrusScriptSections.Build(data, BethesdaGame.Skyrim, null, Strings)));
    }

    [Fact]
    public void A_block_without_a_script_name_has_a_stated_label()
    {
        var payload = new VmadTestBytes().Header(6, 2, 0).SByte(2).UInt16(1).Str("")
            .UInt32(10).Int32(0).SByte(1).Str("Fragments:Quests:QF_X").Str("Fragment_Stage_0010_Item_00")
            .UInt16(0).ToArray();
        var data = VmadReader.Read(payload, "QUST", VmadLayout.For(BethesdaGame.Fallout4)!, false);

        var sections = PapyrusScriptSections.Build(data, BethesdaGame.Fallout4, null, Strings);

        // Near misses: an empty label (show prints a lone ':', the expander has no accessible name) and
        // " in Fragments:Quests:QF_X" on each fragment of a block that names no script.
        Assert.Equal(ExpectedUnnamedBlock, Lines([sections[1]]));
    }

    [Fact]
    public void A_partial_info_says_its_fragments_were_not_decoded()
    {
        // INFO allows flag bits 0x03 only. Header 6, script "TIF__0002C2FB" 15 + status 1 + count 2 (to byte 24),
        // extra 1, flags 1: the refusal is made with the cursor at byte 26.
        var payload = new VmadTestBytes().Header(5, 2, 1).Script("TIF__0002C2FB", 0, 0)
            .SByte(2).Byte(0x07).Str("TIF__0002C2FB").ToArray();
        var data = VmadReader.Read(payload, "INFO", VmadLayout.For(BethesdaGame.Skyrim)!, false);

        // Near miss: no row at all, which shows the line as one without script fragments.
        Assert.Equal(ExpectedPartialInfoRows, PapyrusScriptSections.InfoRows(data, Strings));
    }

    [Fact]
    public void Info_rows_name_each_fragment_and_its_script()
    {
        var data = VmadReader.Read(VmadReaderTests.InfoPayload(new VmadTestBytes()).ToArray(), "INFO",
            VmadLayout.For(BethesdaGame.Skyrim)!, false);

        // Near miss: Begin and End named by the function's number (Fragment_0 as Begin).
        Assert.Equal(ExpectedInfoRows, PapyrusScriptSections.InfoRows(data, Strings));
    }

    /// <summary>
    ///     DA15Return's shape: one script with four object properties (one an alias), and three stage fragments stored
    ///     in the order 0, 200, 10, as the retail record stores them.
    /// </summary>
    internal static VmadTestBytes Da15ReturnPayload(VmadTestBytes bytes)
    {
        const string script = "QF_DA15Return_0010FF8F";
        return bytes.Header(5, 2, 1).Script(script, 0, 4)
            .Property("Alias_DA15BluePalaceReturnMarker", 1).ObjectV2(0x0010FF8F, 5)
            .Property("DA15Container", 1).ObjectV2(0x0002AC73)
            .Property("RealWabbajack", 1).ObjectV2(0x0002AC6F)
            .Property("Wabbajack", 1).ObjectV2(0x0009B2B2)
            .SByte(2).UInt16(3).Str(script)
            .UInt32(0).Int32(0).SByte(1).Str(script).Str("Fragment_6")
            .UInt32(200).Int32(0).SByte(1).Str(script).Str("Fragment_3")
            .UInt32(10).Int32(0).SByte(1).Str(script).Str("Fragment_5")
            .UInt16(0);
    }

    /// <summary>The four EditorIDs DA15Return's properties name, as Skyrim.esm holds them.</summary>
    internal static FormIdResolver Da15ReturnResolver() => Resolver(
        (0x0010FF8F, "DA15Return"),
        (0x0002AC73, "DA15ContainerREF"),
        (0x0002AC6F, "DA15Wabbajack"),
        (0x0009B2B2, "dunBluePalaceWabbajack"));

    /// <summary>The panel's text without markup or indent, as <c>show</c> prints it.</summary>
    internal static List<string> Lines(IEnumerable<RecordDetailSection> sections)
    {
        var lines = new List<string>();
        foreach (var section in sections)
        {
            lines.Add($"{section.Title}:");
            foreach (var entry in section.Entries)
            {
                if (entry.Kind != RecordDetailEntryKind.List)
                {
                    lines.Add($"{entry.Label}: {entry.Value}");
                    continue;
                }

                if (entry.Label != section.Title)
                {
                    lines.Add($"{entry.Label}:");
                }

                lines.AddRange((entry.Items ?? []).Select(item =>
                    string.IsNullOrEmpty(item.Value) ? item.Label : $"{item.Label}: {item.Value}"));
            }
        }

        return lines;
    }

    private static FormIdResolver Resolver(params (uint FormId, string EditorId)[] editorIds)
    {
        return new FormIdResolver(editorIds.ToDictionary(pair => pair.FormId, pair => pair.EditorId), []);
    }
}
