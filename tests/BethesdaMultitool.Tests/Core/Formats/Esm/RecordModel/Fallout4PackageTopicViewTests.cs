using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Profiles;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.RecordModel;

/// <summary>
///     Default-suite cases for the Fallout 4 and Fallout 76 PACK and DIAL views (VIEWS-FO4-REST,
///     <see cref="Fallout4PackageTopicFields" />). The subrecords are retail records as stored (measured with the
///     package's tools/measure_fo4.py over Fallout4.esm and SeventySix.esm), decoded by the real
///     <see cref="SchemaRecordDecoder" /> with the game's generated schema and built by the registered profile, the
///     route the Records panel and `show` take. Each case asserts the near miss on the same tree: the New Vegas
///     reading every Fallout 4 and Fallout 76 package and topic took before (still the New Vegas branch), so a build
///     without the new branch fails the new rows.
/// </summary>
public sealed class Fallout4PackageTopicViewTests
{
    private const uint PackageFormId = 0x00248D84;
    private const uint TopicFormId = 0x0001DAD7;

    // Fallout4.esm 00248D84 MS17JacobDaytimePackage: PKDT (flags 0, type 18, override 0, speed 2, interrupt flags
    // 0xFFFF), PSDT (month 0, day 255, date 0, hour 12, minute 255, duration 360), QNAM 00022A08, PKCU (15 inputs,
    // template 00002CB1, version 7), then its first data inputs: a Location PLDT, a Bool CNAM and a Float CNAM (50.0).
    private static readonly (string Signature, byte[] Data)[] Fallout4Package =
    [
        ("EDID", Z("MS17JacobDaytimePackage")),
        ("PKDT", Convert.FromHexString("000000001200028BFFFF0000")),
        ("PSDT", Convert.FromHexString("00FF000CFF00000068010000")),
        ("QNAM", Convert.FromHexString("082A0200")),
        ("PKCU", Convert.FromHexString("0F000000B12C000007000000")),
        ("ANAM", Z("Location")),
        ("PLDT", Convert.FromHexString("000000008E920E004006000000000000")),
        ("ANAM", Z("Bool")),
        ("CNAM", new byte[] { 0x00 }),
        ("ANAM", Z("Float")),
        ("CNAM", Convert.FromHexString("00004842"))
    ];

    // Fallout4.esm 0001DAD7 DialogueDiamondCitySharedQuestion as stored.
    private static readonly (string Signature, byte[] Data)[] Fallout4Topic =
    [
        ("EDID", Z("DialogueDiamondCitySharedQuestion")),
        ("FULL", Convert.FromHexString("525E0200")),
        ("PNAM", Convert.FromHexString("00004842")),
        ("BNAM", Convert.FromHexString("DADA0100")),
        ("QNAM", Convert.FromHexString("48360000")),
        ("DATA", Convert.FromHexString("00000200")),
        ("SNAM", Encoding.ASCII.GetBytes("RUMO")),
        ("TIFC", Convert.FromHexString("2B000000"))
    ];

    private const string AllInterruptBits =
        "Hellos to player, Random conversations, Observe combat behavior, Greet corpse behavior, "
        + "Reaction to player actions, Friendly fire comments, Aggro Radius Behavior, Allow Idle Chatter, 0x0100, "
        + "World Interactions, Off For Important Scene, 0x0800, 0x1000, 0x2000, 0x4000, 0x8000";

    [Fact]
    public void Package_Fallout4_ReadsItsOwnLayout()
    {
        var tree = Decode(BethesdaGame.Fallout4, "PACK", Fallout4Package);
        var model = Package(tree, BethesdaGame.Fallout4);

        Assert.Equal("Package", Row(model, "Identity", "Type"));
        Assert.Equal("18", Entry(model, "Identity", "Type")?.CodeText);
        Assert.Equal("Package", model.DisplayName);
        Assert.Equal("0x00000000", Row(model, "Identity", "General Flags"));
        Assert.Equal("None", Row(model, "Identity", "Interrupt Override"));
        Assert.Equal("Run", Row(model, "Identity", "Preferred Speed"));
        Assert.Equal("0xFFFF (" + AllInterruptBits + ")", Row(model, "Identity", "Interrupt Flags"));
        Assert.Null(Row(model, "Identity", "Package Specific Flags"));

        Assert.Equal("0", Row(model, "Schedule", "Month"));
        Assert.Equal("255", Row(model, "Schedule", "Day of Week"));
        Assert.Equal("0", Row(model, "Schedule", "Date"));
        Assert.Equal("12", Row(model, "Schedule", "Hour"));
        Assert.Equal("255", Row(model, "Schedule", "Minute"));
        Assert.Equal("360", Row(model, "Schedule", "Duration (minutes)"));

        Assert.Equal(0x00022A08u, Entry(model, "References", "Owner Quest")?.LinkedFormId);
        Assert.Equal(0x00002CB1u, Entry(model, "References", "Package Template")?.LinkedFormId);
        Assert.Equal("15", Row(model, "References", "Data Input Count"));

        // The float data input after PKCU decodes as the schema's first CNAM member, a Combat Style FormID
        // (0x42480000, 50.0): the view must not show it as the package's combat style.
        Assert.Contains(tree, node => node.Signature == "CNAM" && node.RawValue is 0x42480000u);
        Assert.Null(Entry(model, "References", "Combat Style"));

        // No row of a field Fallout 4 does not store.
        Assert.DoesNotContain(model.Sections, section => section.Title is "Location" or "Target" or "Use Weapon");
        Assert.Null(Row(model, "Identity", "Repeatable"));
        Assert.Null(Row(model, "Identity", "Linked Start"));

        // Near miss: the New Vegas reading of the same tree (what every Fallout 4 package showed before): the type by
        // New Vegas's names, Sunday from a missing "Day of week", hour 0 from a missing "Time", the data input's PLDT
        // as the primary location, Repeatable and Linked Start rows.
        var newVegas = Package(tree, BethesdaGame.FalloutNewVegas);
        Assert.Equal("Unknown (18)", Row(newVegas, "Identity", "Type"));
        Assert.Equal("Sunday", Row(newVegas, "Schedule", "Day"));
        Assert.Equal("0", Row(newVegas, "Schedule", "Hour"));
        Assert.NotNull(Row(newVegas, "Location", "Primary"));
        Assert.Equal("No", Row(newVegas, "Identity", "Repeatable"));
    }

    [Fact]
    public void Fallout4GuardPageReadsItsOwnMasksAndKeepsUnknownBitsRaw()
    {
        var tree = Decode(BethesdaGame.Fallout4, "PACK", ("PKDT", Convert.FromHexString("0000001012000200C0F90E80")));
        var model = Package(tree, BethesdaGame.Fallout4);
        Assert.Equal("Warn/Attack Behaviour off (Guard page)", Entry(model, "Identity", "General Flags")?.CodeMeaning);
        Assert.Equal("0x10000000", Entry(model, "Identity", "General Flags")?.CodeText);
        Assert.Equal("Aggro Radius Behavior, Allow Idle Chatter, 0x0100, 0x0800, 0x1000, 0x2000, 0x4000, 0x8000",
            Entry(model, "Identity", "Interrupt Flags")?.CodeMeaning);
        Assert.Equal("Linked Ref, Remain Near Reference to Guard, 0x0008, 0x8000",
            Entry(model, "Identity", "Guard page flags")?.CodeMeaning);
        Assert.Equal("0x800E", Entry(model, "Identity", "Guard page flags")?.CodeText);

        var shortTree = Decode(BethesdaGame.Fallout4, "PACK", ("PKDT", Convert.FromHexString("0000000012000204FFFF04")));
        Assert.Null(Entry(Package(shortTree, BethesdaGame.Fallout4), "Identity", "Guard page flags"));
        var other = Package(tree, BethesdaGame.Fallout76);
        Assert.Null(Entry(other, "Identity", "Guard page flags"));
        Assert.Equal("0x10000000", Entry(other, "Identity", "General Flags")?.CodeMeaning);
    }

    [Fact]
    public void Package_Fallout4_CombatStyleIsTheCnamBeforePkcu_AndFlagsTakeFallout4Names()
    {
        // Flags 0x20802001 (bits 0, 13, 23, 29), type 19, override 7, speed 3, interrupt flags 0x060F; month -1, hour
        // 8, 480 minutes; a combat style CNAM before PKCU (as 18 Fallout 4 packages store one); no template.
        var tree = Decode(BethesdaGame.Fallout4, "PACK",
            ("PKDT", Convert.FromHexString("01208020130703000F060000")),
            ("PSDT", Convert.FromHexString("FFFF000800000000E0010000")),
            ("CNAM", Convert.FromHexString("8F3C0100")),
            ("PKCU", Convert.FromHexString("000000000000000001000000")),
            ("ANAM", Z("Float")),
            ("CNAM", Convert.FromHexString("00004842")));
        var model = Package(tree, BethesdaGame.Fallout4);

        Assert.Equal(0x00013C8Fu, Entry(model, "References", "Combat Style")?.LinkedFormId);
        Assert.Equal("(none)", Row(model, "References", "Package Template"));
        Assert.Equal("0x20802001 (Offers Services, Preferred Speed, Weapon Drawn, Wear Sleep Outfit)",
            Row(model, "Identity", "General Flags"));
        Assert.Equal("Offers Services, Preferred Speed, Weapon Drawn, Wear Sleep Outfit",
            Entry(model, "Identity", "General Flags")?.CodeMeaning);
        Assert.Equal("Package Template", Row(model, "Identity", "Type"));
        Assert.Equal("Leave Workstation", Row(model, "Identity", "Interrupt Override"));
        Assert.Equal("Fast Walk", Row(model, "Identity", "Preferred Speed"));
        Assert.Equal("0x060F (Hellos to player, Random conversations, Observe combat behavior, "
                     + "Greet corpse behavior, World Interactions, Off For Important Scene)",
            Row(model, "Identity", "Interrupt Flags"));
        Assert.Equal("-1", Row(model, "Schedule", "Month"));
        Assert.Equal("480", Row(model, "Schedule", "Duration (minutes)"));

        // Near miss: Oblivion's names for the same bits (13 Always Run, 23 Use Horse) are not Fallout 4's.
        Assert.DoesNotContain("Always Run", Row(model, "Identity", "General Flags"), StringComparison.Ordinal);
        Assert.DoesNotContain("Use Horse", Row(model, "Identity", "General Flags"), StringComparison.Ordinal);
    }

    [Fact]
    public void Package_Fallout76_ReadsItsOwnLabels()
    {
        // SeventySix.esm 0061F709 SCORE_S5_COMP_MasterPackage_Inspector_DaphneTransform, as stored.
        var tree = Decode(BethesdaGame.Fallout76, "PACK",
            ("PKDT", Convert.FromHexString("0000000012000200FFFE0000")),
            ("PSDT", Convert.FromHexString("00FF001200000000D0020000")),
            ("QNAM", Convert.FromHexString("62E06100")),
            ("PKCU", Convert.FromHexString("05000000B02C000002000000")),
            ("ANAM", Z("Bool")),
            ("CNAM", new byte[] { 0x00 }));
        var model = Package(tree, BethesdaGame.Fallout76);

        Assert.Equal("Package", Row(model, "Identity", "Type"));
        Assert.Equal("Spectator: Threat Ref", Row(model, "Identity", "Interrupt Override"));
        Assert.Equal("Run", Row(model, "Identity", "Preferred Speed"));
        Assert.Equal("0xFEFF (Hellos to player, Random conversations, Observe combat behavior, Greet corpse behavior, "
                     + "Reaction to player actions, Friendly fire comments, Aggro Radius Behavior, Allow Idle Chatter, "
                     + "World Interactions, Off For Important Scene, 0x0800, 0x1000, 0x2000, 0x4000, 0x8000)",
            Row(model, "Identity", "Interrupt Flags"));
        Assert.Equal("0x0000", Row(model, "Identity", "Package Specific Flags"));
        Assert.Equal("0", Row(model, "Schedule", "Month"));
        Assert.Equal("-1", Row(model, "Schedule", "Day of Week"));
        Assert.Equal("18", Row(model, "Schedule", "Hour"));
        Assert.Equal("0", Row(model, "Schedule", "Minute"));
        Assert.Equal("720", Row(model, "Schedule", "Duration (minutes)"));
        Assert.Equal(0x0061E062u, Entry(model, "References", "Owner Quest")?.LinkedFormId);
        Assert.Equal(0x00002CB0u, Entry(model, "References", "Package Template")?.LinkedFormId);

        // Near miss: the New Vegas reading finds neither "Time" nor "Duration" in Fallout 76's schedule.
        var newVegas = Package(tree, BethesdaGame.FalloutNewVegas);
        Assert.Equal("0", Row(newVegas, "Schedule", "Hour"));
        Assert.Equal("0", Row(newVegas, "Schedule", "Duration"));
    }

    [Fact]
    public void Topic_Fallout4_ReadsItsOwnLayout()
    {
        var tree = Decode(BethesdaGame.Fallout4, "DIAL", Fallout4Topic);
        var records = WithInfos(BethesdaGame.Fallout4);
        var model = Topic(tree, BethesdaGame.Fallout4, records);

        Assert.Equal("Player", Row(model, "Identity", "Category"));
        Assert.Equal("0", Entry(model, "Identity", "Category")?.CodeText);
        Assert.Equal("2", Row(model, "Identity", "Subtype"));
        Assert.Equal("RUMO", Row(model, "Identity", "Subtype Name"));
        Assert.Equal("0x00", Row(model, "Identity", "Topic Flags"));
        Assert.Equal("50.00", Row(model, "Identity", "Priority"));
        Assert.Equal("43", Row(model, "Identity", "Info Count"));
        Assert.Equal("2", Row(model, "Identity", "Responses"));
        Assert.Equal(0x00003648u, Entry(model, "References", "Quest")?.LinkedFormId);
        Assert.Equal(0x0001DADAu, Entry(model, "References", "Branch")?.LinkedFormId);
        Assert.Null(Entry(model, "References", "Keyword"));
        Assert.Equal(2, Assert.Single(Assert.Single(model.Sections, s => s.Title == "INFO Records").Entries)
            .Items!.Count);

        // No row of a field Fallout 4's DIAL does not store.
        foreach (var label in new[] { "Type", "Speaker", "Flags", "Journal Index", "Dummy Prompt" })
        {
            Assert.Null(Row(model, "Identity", label));
        }

        // Near miss: the New Vegas reading names the topic "Topic" (no DATA "Type"), shows no quest (no QSTI) and
        // prints a Journal Index this record does not store.
        var newVegas = Topic(tree, BethesdaGame.FalloutNewVegas, records);
        Assert.Equal("Topic", Row(newVegas, "Identity", "Type"));
        Assert.Null(Entry(newVegas, "Identity", "Quest"));
        Assert.Equal("0", Row(newVegas, "Identity", "Journal Index"));
    }

    [Fact]
    public void Topic_CategoryNamesAreEachGamesOwn_AndFallout76ReadsItsU32Snam()
    {
        // Category 5 is Detection in Fallout 4's schema and Miscellaneous in Fallout 76's (measured: Fallout 76's
        // category 5 holds its GREE, HELO and IDLE topics); bit 0 of Topic Flags set; subtype 88.
        (string, byte[])[] subrecords =
        [
            ("DATA", Convert.FromHexString("01055800")),
            ("SNAM", Encoding.ASCII.GetBytes("HELO"))
        ];

        var fallout76 = Topic(Decode(BethesdaGame.Fallout76, "DIAL", subrecords), BethesdaGame.Fallout76, null);
        Assert.Equal("Miscellaneous", Row(fallout76, "Identity", "Category"));
        Assert.Equal("88", Row(fallout76, "Identity", "Subtype"));
        Assert.Equal("HELO", Row(fallout76, "Identity", "Subtype Name"));
        Assert.Equal("0x01 (Do All Before Repeating)", Row(fallout76, "Identity", "Topic Flags"));
        Assert.Null(Row(fallout76, "Identity", "Responses"));

        // Near miss: Fallout 4's schema names the same byte Detection.
        var fallout4 = Topic(Decode(BethesdaGame.Fallout4, "DIAL", subrecords), BethesdaGame.Fallout4, null);
        Assert.Equal("Detection", Row(fallout4, "Identity", "Category"));
        Assert.Equal("HELO", Row(fallout4, "Identity", "Subtype Name"));
    }

    /// <summary>
    ///     `show` finds a Fallout 4 topic among the typed topics (RecordDetailPresenter, the lookup
    ///     SharedRecordDetailShowRenderer runs first) and builds it through BuildDialogTopic, which now sends it to the
    ///     view the Records panel shows when the record set holds the decoded DIAL.
    /// </summary>
    [Fact]
    public void Show_Fallout4TypedTopic_TakesTheRecordsPanelView()
    {
        var tree = Decode(BethesdaGame.Fallout4, "DIAL", Fallout4Topic);

        var fallout4 = ShowLookup(tree, BethesdaGame.Fallout4);
        Assert.Equal("Player", Row(fallout4, "Identity", "Category"));
        Assert.Equal("RUMO", Row(fallout4, "Identity", "Subtype Name"));
        Assert.Equal(0x00003648u, Entry(fallout4, "References", "Quest")?.LinkedFormId);
        Assert.Null(Row(fallout4, "Identity", "Journal Index"));

        // Near miss: without the route (here New Vegas, which keeps it) the typed builder prints its own rows.
        var newVegas = ShowLookup(tree, BethesdaGame.FalloutNewVegas);
        Assert.Equal("0", Row(newVegas, "Identity", "Journal Index"));
        Assert.Null(Row(newVegas, "Identity", "Category"));
    }

    [Fact]
    public void Fallout4And76Schemas_DeclareNoCreatureRecord()
    {
        // No Fallout 4 or Fallout 76 record has a CREA tree, so none reaches CreatureProfile (measured: no CREA record
        // in Fallout4.esm or SeventySix.esm). The control: New Vegas's schema declares one.
        Assert.False(EsmSchemas.IndexForGame(BethesdaGame.Fallout4)!.ContainsKey("CREA"));
        Assert.False(EsmSchemas.IndexForGame(BethesdaGame.Fallout76)!.ContainsKey("CREA"));
        Assert.True(EsmSchemas.IndexForGame(BethesdaGame.FalloutNewVegas)!.ContainsKey("CREA"));
    }

    private static RecordDetailModel ShowLookup(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        var records = WithInfos(game) with
        {
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = TopicFormId, RecordType = "DIAL", EditorId = "DialogueDiamondCitySharedQuestion",
                    DecodedTree = tree
                }
            ],
            DialogTopics =
            [
                new DialogTopicRecord
                {
                    FormId = TopicFormId, EditorId = "DialogueDiamondCitySharedQuestion", QuestFormId = 0x00003648,
                    Priority = 50f
                }
            ]
        };

        Assert.True(RecordDetailPresenter.TryBuildForLookup(records, FormIdResolver.Empty, TopicFormId, null,
            out var model));
        return model!;
    }

    private static RecordCollection WithInfos(BethesdaGame game)
    {
        return new RecordCollection
        {
            Game = game,
            Dialogues =
            [
                new DialogueRecord { FormId = 0x0001DAD8, TopicFormId = TopicFormId },
                new DialogueRecord { FormId = 0x0001DAD9, TopicFormId = TopicFormId }
            ]
        };
    }

    private static byte[] Z(string text)
    {
        return [.. Encoding.ASCII.GetBytes(text), 0];
    }

    private static IReadOnlyList<DecodedNode> Decode(
        BethesdaGame game, string recordType, params (string Signature, byte[] Data)[] subrecords)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(game)![recordType],
            subrecords.Select(s => new RawSubrecord(s.Signature, s.Data)).ToList(), game: game);
    }

    private static RecordDetailModel Package(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return RecordProfiles.Get("PACK")!.Build(PackageFormId, "Package", null, tree, game, FormIdResolver.Empty,
            null);
    }

    private static RecordDetailModel Topic(
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, RecordCollection? records)
    {
        return RecordProfiles.Get("DIAL")!.Build(TopicFormId, "DialogueDiamondCitySharedQuestion", null, tree, game,
            FormIdResolver.Empty, records);
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string section, string label)
    {
        return model.Sections.Where(candidate => candidate.Title == section)
            .SelectMany(candidate => candidate.Entries)
            .SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string section, string label)
    {
        return Entry(model, section, label)?.Value;
    }
}
