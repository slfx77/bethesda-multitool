using System.Text;
using BethesdaMultitool.Core.Actors;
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
///     Default-suite cases for Skyrim's NPC_ readings and its PACK and DIAL views (SK-VIEWS-2;
///     <see cref="SkyrimTopicPackageFields" />). The subrecords are retail records as the original PC and Xbox 360
///     masters store them (SK-VIEWS-2 measure/fixture-bytes.txt, measure/helo-topic.txt and measure/pkdt-e41.txt):
///     Lydia (HousecarlWhiterun 000A2C8E), MQ206AlduinOrbit (00017101), ShahveeAndSingsOfDreamsHangOutSS21x2
///     (00035E22), DA15StayAtCurrentLocationPelagiusFearful (00000E41), DialogueGenericPoisonCoughBranchTopic
///     (00021405) and CWAttackCityHello (00013A9E); the one synthetic variant (Lydia's ACBS without its multiplier
///     flag) is marked so. They go through the real <see cref="SchemaRecordDecoder" /> with the generated Skyrim
///     schema and the registered profile. The near miss of each case is the reading Skyrim took before: the New Vegas
///     branch, which the same tree still reaches when its game is unknown (a memory dump).
/// </summary>
public sealed class SkyrimActorPackageTopicProfileTests
{
    private const uint LydiaFormId = 0x000A2C8E;
    private const uint OrbitFormId = 0x00017101;
    private const uint HelloFormId = 0x00013A9E;

    /// <summary>The rows New Vegas's topic reading adds, none of which a Skyrim topic stores.</summary>
    private static readonly string[] NewVegasTopicLabels =
        ["Type", "Speaker", "Flags", "Journal Index", "Dummy Prompt", "Keyword", "Topic Flags"];

    private static readonly (string Signature, byte[] Data)[] PcLydia =
    [
        ("EDID", Z("HousecarlWhiterun")),
        ("ACBS", Convert.FromHexString("B108080000000000E8030600320064002300000032000000")),
        ("COCT", Convert.FromHexString("01000000")),
        ("CNTO", Convert.FromHexString("8939010001000000")),
        ("HCLF", Convert.FromHexString("34040A00"))
    ];

    private static readonly (string Signature, byte[] Data)[] Xbox360Lydia =
    [
        ("EDID", Z("HousecarlWhiterun")),
        ("ACBS", Convert.FromHexString("000808B10000000003E80006003200640023000000320000")),
        ("COCT", Convert.FromHexString("00000001")),
        ("CNTO", Convert.FromHexString("0001398900000001")),
        ("HCLF", Convert.FromHexString("000A0434"))
    ];

    // MQ206AlduinOrbit: a CNAM combat style before PKCU, three float data inputs (CNAM) after it.
    private static readonly (string Signature, byte[] Data)[] PcOrbit =
    [
        ("EDID", Z("MQ206AlduinOrbit")),
        ("PKDT", Convert.FromHexString("000000001204020000000000")),
        ("PSDT", Convert.FromHexString("FFFF00FFFF53205300000000")),
        ("CNAM", Convert.FromHexString("35FF1000")),
        ("PKCU", Convert.FromHexString("04000000845B010001000000")),
        ("CNAM", Convert.FromHexString("00803B45")),
        ("CNAM", Convert.FromHexString("0000FA45")),
        ("CNAM", Convert.FromHexString("00803B45"))
    ];

    private static readonly (string Signature, byte[] Data)[] Xbox360Orbit =
    [
        ("EDID", Z("MQ206AlduinOrbit")),
        ("PKDT", Convert.FromHexString("000000001204020000000000")),
        ("PSDT", Convert.FromHexString("FFFF00FFFF00000000000000")),
        ("CNAM", Convert.FromHexString("0010FF35")),
        ("PKCU", Convert.FromHexString("0000000400015B8400000001")),
        ("CNAM", Convert.FromHexString("453B8000")),
        ("CNAM", Convert.FromHexString("45FA0000")),
        ("CNAM", Convert.FromHexString("453B8000"))
    ];

    private static readonly (string Signature, byte[] Data)[] PcPoisonCough =
    [
        ("EDID", Z("DialogueGenericPoisonCoughBranchTopic")),
        ("PNAM", Convert.FromHexString("00004842")),
        ("BNAM", Convert.FromHexString("DD390200")),
        ("QNAM", Convert.FromHexString("B33E0100")),
        ("DATA", Convert.FromHexString("01000000")),
        ("SNAM", Convert.FromHexString("43555354")),
        ("TIFC", Convert.FromHexString("02000000"))
    ];

    private static readonly (string Signature, byte[] Data)[] PcHello =
    [
        ("EDID", Z("CWAttackCityHello")),
        ("PNAM", Convert.FromHexString("00004842")),
        ("QNAM", Convert.FromHexString("BFF80400")),
        ("DATA", Convert.FromHexString("00074900")),
        ("SNAM", Convert.FromHexString("48454C4F")),
        ("TIFC", Convert.FromHexString("03000000"))
    ];

    private static readonly (string Signature, byte[] Data)[] Xbox360Hello =
    [
        ("EDID", Z("CWAttackCityHello")),
        ("PNAM", Convert.FromHexString("42480000")),
        ("QNAM", Convert.FromHexString("0004F8BF")),
        ("DATA", Convert.FromHexString("00070049")),
        ("SNAM", Convert.FromHexString("4F4C4548")),
        ("TIFC", Convert.FromHexString("00000003"))
    ];

    [Fact]
    public void Npc_SkyrimLevelMultiplier_ShowsTheEncodedLevelAndBounds_AndTheHairColorLink()
    {
        var tree = Decode("NPC_", PcLydia, bigEndian: false);
        var model = Npc(tree, BethesdaGame.Skyrim, null);

        // ACBS flags 0x000808B1: bit 7, PC Level Mult, so the Level union holds the encoded multiplier.
        Assert.Equal("1000", Row(model, "Level (encoded)"));
        Assert.Equal("6", Row(model, "Minimum Level"));
        Assert.Equal("50", Row(model, "Maximum Level"));
        Assert.Null(Entry(model, "Level"));
        Assert.Null(Entry(model, "Level Multiplier (stored)"));
        Assert.Equal("Yes", Row(model, "Female"));
        Assert.Equal(0x000A0434u, Entry(model, "Hair Color")?.LinkedFormId);
        var item = Assert.Single(Entry(model, "Inventory")!.Items!);
        Assert.Equal(0x00013989u, item.LinkedFormId);
        Assert.Equal("x1", item.Value);
        // Skyrim's actor and template flags stay unshown.
        Assert.Null(Entry(model, "Actor Flags"));
        Assert.Null(Entry(model, "Template Flags"));

        // Near miss: the reading Skyrim took before, the encoded multiplier as its level and no hair color.
        var head = Npc(tree, BethesdaGame.Unknown, null);
        Assert.Equal("1000", Row(head, "Level"));
        Assert.Null(Entry(head, "Hair Color"));
    }

    /// <summary>
    ///     Actor details (ActorInspector, `esm actor-details` and the GUI's Actor details panel) build their Schema
    ///     rows from this profile but already state the level union and its bounds unevaluated as their own
    ///     statistics (SkyrimStoredLevelMultEncoding, SkyrimCalcMin, SkyrimCalcMax), so the profile's three level rows
    ///     stay out of the Schema rows and each value shows once. The hair color link has no such statistic and is
    ///     kept.
    /// </summary>
    [Fact]
    public void Npc_SkyrimLevelMultiplier_ActorDetailsShowEachLevelValueOnce()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.Skyrim,
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = LydiaFormId,
                    RecordType = "NPC_",
                    EditorId = "HousecarlWhiterun",
                    FullName = "Lydia",
                    DecodedTree = Decode("NPC_", PcLydia, bigEndian: false)
                }
            ]
        };

        var detail = new ActorInspector(records).Inspect(LydiaFormId, false,
            cancellationToken: TestContext.Current.CancellationToken)!;

        Assert.Equal("1000", Assert.Single(detail.Statistics, s => s.Key == "SkyrimStoredLevelMultEncoding").Value);
        Assert.Equal("6", Assert.Single(detail.Statistics, s => s.Key == "SkyrimCalcMin").Value);
        Assert.Equal("50", Assert.Single(detail.Statistics, s => s.Key == "SkyrimCalcMax").Value);
        Assert.Equal(0x000A0434u,
            Assert.Single(detail.Statistics, s => s.Key == "Schema.Appearance.Hair Color").Reference);

        // Near miss: the profile's rows (the Records panel's "Level (encoded)" 1000, "Minimum Level" 6 and "Maximum
        // Level" 50) copied into the Schema rows beside the statistics above.
        Assert.DoesNotContain(detail.Statistics, s => s.Key is "Schema.Identity.Level (encoded)"
            or "Schema.Identity.Minimum Level" or "Schema.Identity.Maximum Level" or "Schema.Identity.Level");
        Assert.DoesNotContain(detail.SchemaDetails!.Sections.SelectMany(section => section.Entries),
            entry => entry.Label is "Level (encoded)" or "Minimum Level" or "Maximum Level" or "Level");
    }

    [Fact]
    public void Npc_SkyrimWithoutTheMultiplierFlag_KeepsItsLevel()
    {
        // Synthetic: Lydia's retail ACBS with bit 7 cleared (flags 0x00080831), so the same union is a plain level.
        var acbs = Convert.FromHexString("B108080000000000E8030600320064002300000032000000");
        acbs[0] = 0x31;
        var model = Npc(Decode("NPC_", [("ACBS", acbs)], bigEndian: false), BethesdaGame.Skyrim, null);

        Assert.Equal("1000", Row(model, "Level"));
        Assert.Null(Entry(model, "Level (encoded)"));
        Assert.Null(Entry(model, "Minimum Level"));
    }

    [Fact]
    public void Npc_Xbox360_ReadsItsInventoryInItsByteOrder()
    {
        var pc = Npc(Decode("NPC_", PcLydia, bigEndian: false), BethesdaGame.Skyrim, null);
        var tree = Decode("NPC_", Xbox360Lydia, bigEndian: true);
        var console = Npc(tree, BethesdaGame.Skyrim, BigEndianSet("NPC_", LydiaFormId));

        Assert.Equal(Rows(pc), Rows(console));

        // Near miss: the raw CNTO read little-endian.
        var littleEndian = Npc(tree, BethesdaGame.Skyrim, null);
        var item = Assert.Single(Entry(littleEndian, "Inventory")!.Items!);
        Assert.Equal(0x89390100u, item.LinkedFormId);
        Assert.Equal("x16777216", item.Value);
    }

    [Fact]
    public void Package_Skyrim_ReadsItsOwnLayout()
    {
        var tree = Decode("PACK", PcOrbit, bigEndian: false);
        var model = Package(tree, BethesdaGame.Skyrim);

        Assert.Equal("Package", Row(model, "Type"));
        Assert.Equal("18", Entry(model, "Type")?.CodeText);
        Assert.Equal("0x00000000", Row(model, "General Flags"));
        Assert.Equal("Combat", Row(model, "Interrupt Override"));
        Assert.Equal("Run", Row(model, "Preferred Speed"));
        Assert.Equal("0x0000", Row(model, "Interrupt Flags"));
        Assert.Equal("Any", Row(model, "Month"));
        Assert.Equal("255", Entry(model, "Month")?.CodeText);
        Assert.Equal("Any", Row(model, "Day of Week"));
        Assert.Equal("0", Row(model, "Date"));
        Assert.Equal("Any", Row(model, "Hour"));
        Assert.Equal("-1", Entry(model, "Hour")?.CodeText);
        Assert.Equal("Any", Row(model, "Minute"));
        Assert.Equal("0", Row(model, "Duration (minutes)"));
        // The combat style is the CNAM before PKCU; the three after it are data inputs (float 3000, 8000, 3000).
        Assert.Equal(0x0010FF35u, Entry(model, "Combat Style")?.LinkedFormId);
        Assert.Equal(0x00015B84u, Entry(model, "Package Template")?.LinkedFormId);
        Assert.Equal("4", Row(model, "Data Input Count"));
        Assert.Null(Entry(model, "Owner Quest"));
        Assert.Null(Entry(model, "Repeatable"));
        Assert.Null(Entry(model, "Linked Start"));

        // Near miss: New Vegas's reading, which named Skyrim's type 18 "Unknown (18)".
        var head = Package(tree, BethesdaGame.Unknown);
        Assert.Equal("Unknown (18)", Row(head, "Type"));
        Assert.Equal("No", Row(head, "Linked Start"));
    }

    [Fact]
    public void Package_SkyrimSchedule_TakesXEditsNames()
    {
        // ShahveeAndSingsOfDreamsHangOutSS21x2 00035E22: interrupt flags 0xFFFF; Weekends at 21:05 for 120 minutes.
        var model = Package(Decode("PACK",
        [
            ("PKDT", Convert.FromHexString("0000000012000245FFFF0000")),
            ("PSDT", Convert.FromHexString("FF0800150500000078000000")),
            ("PKCU", Convert.FromHexString("0C00000054C201000A000000"))
        ], bigEndian: false), BethesdaGame.Skyrim);

        Assert.Equal("Weekends", Row(model, "Day of Week"));
        Assert.Equal("8", Entry(model, "Day of Week")?.CodeText);
        Assert.Equal("21", Row(model, "Hour"));
        Assert.Null(Entry(model, "Hour")?.CodeText);
        Assert.Equal("5", Row(model, "Minute"));
        Assert.Equal("120", Row(model, "Duration (minutes)"));
        Assert.Equal("None", Row(model, "Interrupt Override"));
        // Bit 8 and bits 10 to 15 have no Skyrim name (Fallout 4's view names bit 10 "Off For Important Scene").
        Assert.Equal("0xFFFF (Hellos to player, Random conversations, Observe combat behavior, Greet corpse behavior, "
                     + "Reaction to player actions, Friendly fire comments, Aggro Radius Behavior, Allow Idle Chatter, "
                     + "0x0100, World Interactions, 0x0400, 0x0800, 0x1000, 0x2000, 0x4000, 0x8000)",
            Row(model, "Interrupt Flags"));
        Assert.Equal("12", Row(model, "Data Input Count"));
    }

    [Fact]
    public void Package_SkyrimGeneralFlags_LeaveFallout4OnlyNamesUnnamed()
    {
        // DA15StayAtCurrentLocationPelagiusFearful (00000E41), its retail PKDT (SK-VIEWS-2 measure/pkdt-e41.txt):
        // general flags 0x08101010, interrupt flags 0xFC00. Bits 4 and 12 have no name when xEdit reads Skyrim;
        // Fallout 4's view names them Treat As Player Follower and Skip Load Into Furniture.
        var model = Package(Decode("PACK", [("PKDT", Convert.FromHexString("101010081200020000FC0000"))],
            bigEndian: false), BethesdaGame.Skyrim);

        Assert.Equal("0x08101010 (0x00000010, 0x00001000, Ignore Combat, No Combat Alert)",
            Row(model, "General Flags"));
        Assert.Equal("0x00000010, 0x00001000, Ignore Combat, No Combat Alert",
            Entry(model, "General Flags")?.CodeMeaning);
    }

    [Fact]
    public void Package_Xbox360_ReadsTheSameRows()
    {
        var pc = Package(Decode("PACK", PcOrbit, bigEndian: false), BethesdaGame.Skyrim);
        var console = Package(Decode("PACK", Xbox360Orbit, bigEndian: true), BethesdaGame.Skyrim);

        Assert.Equal(Rows(pc), Rows(console));
    }

    [Fact]
    public void Topic_Skyrim_ReadsItsOwnLayout()
    {
        var tree = Decode("DIAL", PcPoisonCough, bigEndian: false);
        var model = Topic(tree, BethesdaGame.Skyrim);

        Assert.Equal("Topic", Row(model, "Category"));
        Assert.Equal("0", Entry(model, "Category")?.CodeText);
        Assert.Equal("0", Row(model, "Subtype"));
        Assert.Equal("CUST", Row(model, "Subtype Name"));
        Assert.Equal("Yes", Row(model, "Do All Before Repeating"));
        Assert.Equal("50.00", Row(model, "Priority"));
        Assert.Equal("2", Row(model, "Info Count"));
        Assert.Equal(0x00013EB3u, Entry(model, "Quest")?.LinkedFormId);
        Assert.Equal(0x000239DDu, Entry(model, "Branch")?.LinkedFormId);
        Assert.All(NewVegasTopicLabels, label => Assert.Null(Entry(model, label)));

        // Near miss: New Vegas's reading, the type "Topic" from a DATA "Type" Skyrim does not store, and no quest.
        var head = Topic(tree, BethesdaGame.Unknown);
        Assert.Equal("Topic", Row(head, "Type"));
        Assert.Equal("0", Row(head, "Journal Index"));
        Assert.Null(Entry(head, "Quest"));
    }

    [Fact]
    public void Topic_SkyrimSubtype_IsTheStoredNumber_NotXEditsName()
    {
        var tree = Decode("DIAL", PcHello, bigEndian: false);
        var model = Topic(tree, BethesdaGame.Skyrim);

        Assert.Equal("Miscellaneous", Row(model, "Category"));
        Assert.Equal("73", Row(model, "Subtype"));
        Assert.Equal("HELO", Row(model, "Subtype Name"));
        Assert.Equal("No", Row(model, "Do All Before Repeating"));
        Assert.Null(Entry(model, "Branch"));

        // Near miss: the schema's name for 73 (xEdit's numbering, six off from 20 on in the original master).
        var subtype = Assert.Single(Assert.Single(tree, node => node.Signature == "DATA").Children,
            node => node.Label == "Subtype");
        Assert.Equal("RechargeExit", subtype.CodeMeaning);
    }

    [Fact]
    public void Topic_Xbox360_ReadsTheSubtypeCodeStoredReversed()
    {
        var pc = Topic(Decode("DIAL", PcHello, bigEndian: false), BethesdaGame.Skyrim);
        var console = Topic(Decode("DIAL", Xbox360Hello, bigEndian: true), BethesdaGame.Skyrim);

        Assert.Equal(Rows(pc), Rows(console));
        Assert.Equal("HELO", Row(console, "Subtype Name"));

        // Near miss: the console's bytes read little-endian spell the code backwards.
        var littleEndian = Topic(Decode("DIAL", Xbox360Hello, bigEndian: false), BethesdaGame.Skyrim);
        Assert.Equal("OLEH", Row(littleEndian, "Subtype Name"));
    }

    /// <summary>
    ///     `show` and the Dialogue view find a Skyrim topic among the typed topics and build it through
    ///     BuildDialogTopic, which sends it to the Records panel's view when the record set holds the decoded DIAL.
    /// </summary>
    [Fact]
    public void Show_SkyrimTypedTopic_TakesTheRecordsPanelView()
    {
        var tree = Decode("DIAL", PcHello, bigEndian: false);

        var skyrim = ShowLookup(tree, BethesdaGame.Skyrim);
        Assert.Equal("HELO", Row(skyrim, "Subtype Name"));
        Assert.Equal("1", Row(skyrim, "Responses"));
        Assert.Null(Entry(skyrim, "Journal Index"));

        // Near miss: without the route (New Vegas keeps it) the typed builder prints its own rows.
        var newVegas = ShowLookup(tree, BethesdaGame.FalloutNewVegas);
        Assert.Equal("0", Row(newVegas, "Journal Index"));
        Assert.Null(Entry(newVegas, "Subtype Name"));
    }

    private static RecordDetailModel ShowLookup(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        var records = new RecordCollection
        {
            Game = game,
            Dialogues = [new DialogueRecord { FormId = 0x00013A9F, TopicFormId = HelloFormId }],
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = HelloFormId,
                    RecordType = "DIAL",
                    EditorId = "CWAttackCityHello",
                    DecodedTree = tree
                }
            ],
            DialogTopics =
            [
                new DialogTopicRecord { FormId = HelloFormId, EditorId = "CWAttackCityHello", Priority = 50f }
            ]
        };

        Assert.True(RecordDetailPresenter.TryBuildForLookup(records, FormIdResolver.Empty, HelloFormId, null,
            out var model));
        return model!;
    }

    private static RecordCollection BigEndianSet(string recordType, uint formId)
    {
        return new RecordCollection
        {
            Game = BethesdaGame.Skyrim,
            GenericRecords = [new GenericEsmRecord { FormId = formId, RecordType = recordType, IsBigEndian = true }]
        };
    }

    private static IReadOnlyList<DecodedNode> Decode(
        string recordType, (string Signature, byte[] Data)[] subrecords, bool bigEndian)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(BethesdaGame.Skyrim)![recordType],
            subrecords.Select(s => new RawSubrecord(s.Signature, s.Data)).ToList(), bigEndian,
            game: BethesdaGame.Skyrim);
    }

    private static RecordDetailModel Npc(IReadOnlyList<DecodedNode> tree, BethesdaGame game, RecordCollection? records)
    {
        return new NpcProfile().Build(LydiaFormId, "HousecarlWhiterun", "Lydia", tree, game, FormIdResolver.Empty,
            records);
    }

    private static RecordDetailModel Package(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return RecordProfiles.Get("PACK")!.Build(OrbitFormId, "MQ206AlduinOrbit", null, tree, game,
            FormIdResolver.Empty, null);
    }

    private static RecordDetailModel Topic(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return RecordProfiles.Get("DIAL")!.Build(HelloFormId, "CWAttackCityHello", null, tree, game,
            FormIdResolver.Empty, null);
    }

    // Every row as "section|label|value|link|code|items", in order, to compare two models whole.
    private static List<string> Rows(RecordDetailModel model)
    {
        return model.Sections.SelectMany(section => section.Entries.Select(entry =>
                $"{section.Title}|{entry.Label}|{entry.Value}|{entry.LinkedFormId}|{entry.CodeText}|"
                + string.Join(",", entry.Items?.Select(item => $"{item.LinkedFormId}{item.Value}") ?? [])))
            .ToList();
    }

    private static RecordDetailEntry? Entry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries).SingleOrDefault(entry => entry.Label == label);
    }

    private static string? Row(RecordDetailModel model, string label)
    {
        return Entry(model, label)?.Value;
    }

    private static byte[] Z(string text)
    {
        return [.. Encoding.ASCII.GetBytes(text), 0];
    }
}
