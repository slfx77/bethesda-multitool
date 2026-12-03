using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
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
///     Default-suite cases for the Oblivion branch of the DIAL, QUST and PACK profiles (OB-TOPIC-QUEST-SHOW,
///     2026-11-17; <see cref="OblivionTopicQuestPackageFields" />). Every case runs synthetic subrecords, most of them
///     the bytes of a record of the Steam master (TestOutput/matrix-plan-20261116/OB-TOPIC-QUEST-SHOW/measure), through
///     the real <see cref="SchemaRecordDecoder" /> with the generated Oblivion schema, builds the profile and writes
///     every expected row out literally. The near miss is the New Vegas reading of the same tree, which is what the
///     Records panel printed for these records before: each case asserts that the Oblivion row is not that reading
///     (without pinning New Vegas's own wording), so it fails if the Oblivion branch is not taken. Neighboring fields
///     hold different values, so a swapped pair of offsets fails. The Records panel's rows are checked through its own
///     adapter (RecordDetailPropertyAdapter.Convert, PanelRowRules).
/// </summary>
public sealed class OblivionTopicQuestPackageProfileTests
{
    private const uint AttackTopic = 0x000000DC;
    private const uint Crime = 0x00027F96;
    private const uint Charactergen = 0x0002466E;
    private const uint Mq00 = 0x0001E722;
    private const uint Flagon = 0x00002E60;
    private const uint FlagonScript = 0x000A78D5;
    private const uint TankardRef = 0x00047534;
    private const uint SecondTarget = 0x0000BC6D;
    private const uint Worship = 0x00097641;
    private const uint WorshipLocation = 0x00066D13;

    // The rows of New Vegas's DIAL view a field of Oblivion's DIAL does not back.
    private static readonly string[] FalloutOnlyTopicRows = ["Quest", "Speaker", "Flags", "Priority", "Journal Index"];

    // The rows of New Vegas's PACK view a field of Oblivion's PACK does not back.
    private static readonly string[] FalloutOnlyPackageRows =
        ["Repeatable", "Linked Start", "Summary", "Day", "Hour", "Primary", "Secondary", "Weapon", "Burst Count"];

    private static readonly string[] AttackQuestItems =
    [
        "0x00027F96|0x00027F96|00027F96", "0x0002466E|0x0002466E|0002466E", "0x0001E722|0x0001E722|0001E722"
    ];

    private static readonly string[] DeduplicatedInfoRows =
        ["0x00000101|Die!|00000101", "0x00000102|(no text)|00000102"];

    private static readonly string[] AttackInfoLabels = ["0x00000101", "0x00000102", "0x00000103", "0x00000104"];

    private static readonly string[] FlagonStageItems =
    [
        "[22]|1 log entry|", "[33]|2 log entries|", "[95]|1 log entry|", "[100]|(this stage has no log entry)|"
    ];

    private static readonly string[] FlagonTargetItems =
    [
        "0x00047534|0x00047534|00047534", "0x0000BC6D|0x0000BC6D (Compass Marker Ignores Locks)|0000BC6D"
    ];

    private static readonly string[] OblivionStageItems =
        ["Complete Quest|Yes", "Log Entry|Done.", "Result Script|None"];

    [Fact]
    public void Topic_Attack_ReadsItsCombatType_AndEveryAssociatedQuest()
    {
        var tree = Decode("DIAL", AttackSubrecords());
        var records = TopicRecords(tree, BethesdaGame.Oblivion);

        var model = Topic(tree, BethesdaGame.Oblivion, records);

        Assert.Equal("Combat", Row(model, "Identity", "Type"));
        Assert.Equal("Combat", Entry(model, "Identity", "Type")?.CodeMeaning);
        Assert.Equal("2", Entry(model, "Identity", "Type")?.CodeText);
        Assert.Equal("Attack", Row(model, "Identity", "Name"));
        Assert.Equal("4", Row(model, "Identity", "Responses"));
        Assert.Equal(AttackQuestItems, Items(model, "Associated Quests"));
        Assert.Equal(AttackInfoLabels, Items(model, "INFO Records").Select(item => item.Split('|')[0]).ToArray());
        Assert.DoesNotContain(model.Sections, section => section.Title == "Removed Quests");
        Assert.All(FalloutOnlyTopicRows, label => Assert.Null(Entry(model, "Identity", label)));

        // The Records panel: the type's name up front, the stored number under Advanced.
        var panel = RecordDetailPropertyAdapter.Convert(model);
        Assert.Equal("Combat", PanelValue(panel, "Identity", "Type", advanced: false));
        Assert.Equal("2", PanelValue(panel, "Identity", "Type", advanced: true));

        // Near miss: the New Vegas reading of the same tree (what the panel showed) finds no "Type" child in
        // Oblivion's one-byte DATA and does not say Combat.
        var head = Topic(tree, BethesdaGame.FalloutNewVegas, records);
        Assert.NotEqual("Combat", Row(head, "Identity", "Type"));
    }

    [Theory]
    [InlineData(0, "Topic", true)]
    [InlineData(1, "Conversation", true)]
    [InlineData(3, "Persuasion", true)]
    [InlineData(4, "Detection", true)]
    [InlineData(5, "Service", true)]
    [InlineData(6, "Miscellaneous", true)]
    [InlineData(7, "Unknown (7)", false)]
    public void Topic_Type_NamesTheSevenTypes(int type, string expected, bool coded)
    {
        var model = Topic(Decode("DIAL", ("EDID", Text("T")), ("DATA", new[] { (byte)type })),
            BethesdaGame.Oblivion, null);

        Assert.Equal(expected, Row(model, "Identity", "Type"));
        Assert.Equal(coded ? expected : null, Entry(model, "Identity", "Type")?.CodeMeaning);
        // Without a record set there is no INFO count to state.
        Assert.Null(Entry(model, "Identity", "Responses"));
    }

    [Fact]
    public void Topic_TwoRecordsOfOneFormId_CountAndListOnce_WithTheText()
    {
        // The Xbox 360 master stores a second copy of an in-group INFO outside the groups, with the NAM1 text the
        // in-group copy lacks; both reach the record set with the same topic (OB-TOPIC-QUEST-SHOW fix list M1).
        var tree = Decode("DIAL", AttackSubrecords());
        var records = TopicRecords(tree, BethesdaGame.Oblivion) with
        {
            Dialogues =
            [
                new DialogueRecord { FormId = 0x101, TopicFormId = AttackTopic },
                new DialogueRecord { FormId = 0x102, TopicFormId = AttackTopic },
                new DialogueRecord
                {
                    FormId = 0x101, TopicFormId = AttackTopic, Responses = [new DialogueResponse { Text = "Die!" }]
                }
            ]
        };

        var model = Topic(tree, BethesdaGame.Oblivion, records);

        // Near misses: "3" and three rows (every record counted), the first row "(no text)" (the copy without text).
        Assert.Equal("2", Row(model, "Identity", "Responses"));
        Assert.Equal(DeduplicatedInfoRows, Items(model, "INFO Records"));
    }

    [Fact]
    public void Topic_ShowLookup_TakesTheOblivionView()
    {
        var tree = Decode("DIAL", AttackSubrecords());
        var records = TopicRecords(tree, BethesdaGame.Oblivion);

        // `show` reaches a topic through the typed record (SharedRecordDetailShowRenderer, TryBuildForLookup).
        Assert.True(RecordDetailPresenter.TryBuildForLookup(records, FormIdResolver.Empty, AttackTopic, null,
            out var shown));
        Assert.Equal("Combat", Row(shown!, "Identity", "Type"));
        Assert.Equal("4", Row(shown!, "Identity", "Responses"));
        Assert.Equal(AttackQuestItems, Items(shown!, "Associated Quests"));
        Assert.All(FalloutOnlyTopicRows, label => Assert.Null(Entry(shown!, "Identity", label)));

        // Near miss: without the decoded DIAL the typed builder stays; it has no Associated Quests list.
        var typedOnly = RecordDetailBuilders.BuildDialogTopic(records.DialogTopics[0],
            records with { GenericRecords = [] }, FormIdResolver.Empty);
        Assert.DoesNotContain(typedOnly.Sections, section => section.Title == "Associated Quests");
    }

    [Fact]
    public void Quest_ReadsFlagsPriorityScriptStagesAndTargets()
    {
        var tree = Decode("QUST",
            ("EDID", Text("FGC03Flagon")),
            ("SCRI", U32(FlagonScript)),
            ("FULL", Text("Newheim's Flagon")),
            ("ICON", Text(@"Quest\icon_fighters_guild.dds")),
            ("DATA", new byte[] { 0x05, 60 }),
            ("CTDA", Ctda(0x016D)),
            ("INDX", S16(22)),
            ("QSDT", new byte[] { 0x00 }),
            ("CNAM", Text("Newheim has mentioned a family heirloom.")),
            ("INDX", S16(33)),
            ("QSDT", new byte[] { 0x00 }),
            ("CNAM", Text("First entry.")),
            ("QSDT", new byte[] { 0x01 }),
            ("CNAM", Text("Second entry.")),
            ("INDX", S16(95)),
            ("QSDT", new byte[] { 0x01 }),
            ("CNAM", Text("I've returned Newheim's Flagon.")),
            ("INDX", S16(100)),
            ("QSTA", Qsta(TankardRef, 0)),
            ("CTDA", Ctda(0x003A)),
            ("QSTA", Qsta(SecondTarget, 1)));

        var model = Quest(tree, BethesdaGame.Oblivion);

        // Flags 5 and priority 60 differ, so a swapped pair fails.
        Assert.Equal("0x05 (Start game enabled, Allow repeated conversation topics)", Row(model, "Identity", "Flags"));
        Assert.Equal("Start game enabled, Allow repeated conversation topics",
            Entry(model, "Identity", "Flags")?.CodeMeaning);
        Assert.Equal("0x05", Entry(model, "Identity", "Flags")?.CodeText);
        Assert.Equal("60", Row(model, "Identity", "Priority"));
        Assert.Equal(FlagonScript, Entry(model, "References", "Script")?.LinkedFormId);
        Assert.Null(Entry(model, "Identity", "Script"));
        Assert.Equal(@"Quest\icon_fighters_guild.dds", Row(model, "Presentation", "Icon Filename"));
        Assert.Equal(FlagonStageItems, Items(model, "Stages"));
        Assert.Equal(FlagonTargetItems, Items(model, "Targets"));
        Assert.Null(Entry(model, "Identity", "Quest Delay"));
        Assert.DoesNotContain(model.Sections, section => section.Title == "Objectives");

        // Near miss: the New Vegas reading of the same tree does not name the flags.
        var head = Quest(tree, BethesdaGame.FalloutNewVegas);
        Assert.NotEqual(Row(model, "Identity", "Flags"), Row(head, "Identity", "Flags"));
    }

    [Theory]
    [InlineData(0x00, "0x00", null)]
    [InlineData(0x01, "0x01 (Start game enabled)", "Start game enabled")]
    [InlineData(0x0D, "0x0D (Start game enabled, Allow repeated conversation topics, Allow repeated stages)",
        "Start game enabled, Allow repeated conversation topics, Allow repeated stages")]
    [InlineData(0x02, "0x02 (0x02)", "0x02")]
    public void Quest_Flags_ByOblivionsNames(int flags, string expected, string? meaning)
    {
        var model = Quest(Decode("QUST", ("EDID", Text("Q")), ("DATA", new[] { (byte)flags, (byte)7 })),
            BethesdaGame.Oblivion);

        Assert.Equal(expected, Row(model, "Identity", "Flags"));
        Assert.Equal(meaning, Entry(model, "Identity", "Flags")?.CodeMeaning);
        Assert.Equal("7", Row(model, "Identity", "Priority"));
    }

    [Fact]
    public void QuestStages_OblivionNamesItsCompleteQuestByte()
    {
        var entries = new List<QuestStageEntry>
        {
            new() { StageIndex = 10, EntryOrdinal = 1, Flags = 0x01, LogText = "Done." },
            new() { StageIndex = 20, EntryOrdinal = 1, Flags = 0x00, LogText = "Not yet." },
            new() { StageIndex = 30, EntryOrdinal = 1, Flags = 0x02, LogText = "Odd." }
        };

        var oblivion = QuestStageEntrySection.Build(entries, false, BethesdaGame.Oblivion);
        var fallout = QuestStageEntrySection.Build(entries, false, BethesdaGame.FalloutNewVegas);

        Assert.Equal(OblivionStageItems, StageItems(oblivion.Entries[0]));
        Assert.Equal("Complete Quest|No", StageItems(oblivion.Entries[1])[0]);
        Assert.Equal("Complete Quest|2", StageItems(oblivion.Entries[2])[0]);
        // New Vegas keeps its flags byte (its QSDT has a Fail Quest bit too), named by xEdit's flags since
        // RECORDS-POLISH-1, "None" when no bit is set.
        Assert.Equal("Flags|Complete Quest (0x01)", StageItems(fallout.Entries[0])[0]);
        Assert.Equal("Flags|None", StageItems(fallout.Entries[1])[0]);
        Assert.Equal("Flags|Fail Quest (0x02)", StageItems(fallout.Entries[2])[0]);
    }

    [Fact]
    public void Package_Worship_ReadsGeneralScheduleAndLocation()
    {
        // 0x00097641 SEBhishaWorship19x2 as the Steam master stores it.
        var tree = Decode("PACK",
            ("EDID", Text("SEBhishaWorship19x2")),
            ("PKDT", new byte[] { 0x00, 0x00, 0x00, 0x00, 0x06, 0xCD, 0xCD, 0xCD }),
            ("PLDT", Pldt(0, WorshipLocation, 0)),
            ("PSDT", new byte[] { 0xFF, 0xFF, 0x00, 0x13, 0x02, 0x00, 0x00, 0x00 }),
            ("CTDA", Ctda(0x0038)));

        var model = Package(tree, BethesdaGame.Oblivion);

        Assert.Equal("Travel", Row(model, "Identity", "Type"));
        Assert.Equal("6", Entry(model, "Identity", "Type")?.CodeText);
        Assert.Equal("Travel", model.DisplayName);
        Assert.Equal("0x00000000", Row(model, "Identity", "Flags"));
        Assert.Null(Entry(model, "Identity", "Flags")?.CodeMeaning);
        Assert.Equal("Any", Row(model, "Schedule", "Month"));
        Assert.Equal("255", Entry(model, "Schedule", "Month")?.CodeText);
        Assert.Equal("Any", Row(model, "Schedule", "Day of Week"));
        Assert.Equal("0", Row(model, "Schedule", "Date"));
        Assert.Equal("19", Row(model, "Schedule", "Time"));
        Assert.Equal("2", Row(model, "Schedule", "Duration"));
        Assert.Equal("Near Reference", Row(model, "Location", "Type"));
        Assert.Equal(WorshipLocation, Entry(model, "Location", "Reference")?.LinkedFormId);
        Assert.Equal("0", Row(model, "Location", "Radius"));
        Assert.DoesNotContain(model.Sections, section => section.Title == "Target");
        Assert.All(FalloutOnlyPackageRows, label => Assert.Null(AnyEntry(model, label)));

        var panel = RecordDetailPropertyAdapter.Convert(model);
        Assert.Equal("Travel", PanelValue(panel, "Identity", "Type", advanced: false));
        Assert.Equal("6", PanelValue(panel, "Identity", "Type", advanced: true));

        // Near miss: the New Vegas reading finds no "Type" in Oblivion's raw PKDT and does not say Travel.
        var head = Package(tree, BethesdaGame.FalloutNewVegas);
        Assert.NotEqual("Travel", Row(head, "Identity", "Type"));
    }

    [Fact]
    public void Package_FourBytePkdt_ReadsItsU16Flags_AndNamesOnlyXEditsBits()
    {
        // 0x000292A7 XXXMeryaranExplore3: PKDT 82 FC 06 00, flags u16 0xFC82 and type 6 (the 4-byte arm).
        var tree = Decode("PACK",
            ("EDID", Text("XXXMeryaranExplore3")),
            ("PKDT", new byte[] { 0x82, 0xFC, 0x06, 0x00 }),
            ("PLDT", Pldt(3, 0, 0)),
            ("PSDT", new byte[] { 0xFF, 0xFF, 0x00, 0x08, 0x00, 0x00, 0x00, 0x00 }));

        var model = Package(tree, BethesdaGame.Oblivion);

        Assert.Equal("0xFC82 (Must Reach Location, Unlock Doors At Package End, Once Per Day, 0x0800, "
                     + "Skip Fallout Behavior, Always Run, 0x4000, 0x8000)", Row(model, "Identity", "Flags"));
        Assert.Equal("0xFC82", Entry(model, "Identity", "Flags")?.CodeText);
        // Near miss: the 8-byte arm's offsets would read type 0 at +4 (past the end) and flags 0x0006FC82.
        Assert.Equal("Travel", Row(model, "Identity", "Type"));
        Assert.Equal("Near Editor Location", Row(model, "Location", "Type"));
        Assert.Equal("0x00000000", Row(model, "Location", "Operand (ignored on load)"));
        Assert.Equal("8", Row(model, "Schedule", "Time"));
        Assert.Equal("0", Row(model, "Schedule", "Duration"));
    }

    [Theory]
    [InlineData(0, 0x00000014u, 580, "Reference", null)]
    [InlineData(1, 0x00025101u, 7, "Object ID", null)]
    [InlineData(2, 4u, 3, "Object Type", "Books")]
    [InlineData(2, 38u, 1, "Object Type", "Unknown (38)")]
    public void Package_Target_ReadsTheUnionByItsType(int type, uint union, int count, string label, string? text)
    {
        var tree = Decode("PACK",
            ("EDID", Text("P")),
            ("PKDT", new byte[] { 0x00, 0x00, 0x40, 0x00, 0x08, 0x00, 0x00, 0x00 }),
            ("PSDT", new byte[] { 0x0C, 0x07, 0x0F, 0xFF, 0x30, 0x00, 0x00, 0x00 }),
            ("PTDT", Ptdt(type, union, count)));

        var model = Package(tree, BethesdaGame.Oblivion);

        Assert.Equal(OblivionTopicQuestPackageFields.TargetTypeNames[type], Row(model, "Target", "Type"));
        if (text is null)
        {
            Assert.Equal(union, Entry(model, "Target", label)?.LinkedFormId);
        }
        else
        {
            Assert.Equal(text, Row(model, "Target", label));
            Assert.Equal(text == "Books" ? "4" : null, Entry(model, "Target", label)?.CodeText);
        }

        // Count follows the union; Oblivion's PTDT has no acquire radius.
        Assert.Equal(count.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Row(model, "Target", "Count"));
        Assert.Equal("Use Item At", Row(model, "Identity", "Type"));
        Assert.Equal("0x00400000 (Defensive Combat)", Row(model, "Identity", "Flags"));
        Assert.Equal("Spring (MAM)", Row(model, "Schedule", "Month"));
        Assert.Equal("Weekdays", Row(model, "Schedule", "Day of Week"));
        Assert.Equal("15", Row(model, "Schedule", "Date"));
        Assert.Equal("255", Row(model, "Schedule", "Time"));
        Assert.Equal("48", Row(model, "Schedule", "Duration"));
    }

    [Theory]
    [InlineData(1, 0x00035FC3u, 0, "Cell", "In Cell", null)]
    [InlineData(4, 0x00059B6Fu, 32, "Object ID", "Object ID", null)]
    [InlineData(5, 15u, 500, "Object Type", "Object Type", "15")]
    [InlineData(2, 7u, 0, "Operand (ignored on load)", "Near Current Location", "0x00000007")]
    [InlineData(3, 0u, 256, "Operand (ignored on load)", "Near Editor Location", "0x00000000")]
    public void Package_Location_ReadsTheUnionByItsType(
        int type, uint union, int radius, string label, string typeName, string? text)
    {
        var tree = Decode("PACK",
            ("EDID", Text("P")),
            ("PKDT", new byte[] { 0x01, 0x00, 0x00, 0x00, 0x05, 0x00, 0x00, 0x00 }),
            ("PLDT", Pldt(type, union, radius)),
            ("PSDT", new byte[] { 0xFF, 0xFF, 0x00, 0x06, 0x01, 0x00, 0x00, 0x00 }));

        var model = Package(tree, BethesdaGame.Oblivion);

        Assert.Equal(typeName, Row(model, "Location", "Type"));
        if (text is null)
        {
            Assert.Equal(union, Entry(model, "Location", label)?.LinkedFormId);
        }
        else
        {
            Assert.Equal(text, Row(model, "Location", label));
        }

        Assert.Equal(radius.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Row(model, "Location", "Radius"));
        Assert.Equal("Wander", Row(model, "Identity", "Type"));
        Assert.Equal("0x00000001 (Offers Services)", Row(model, "Identity", "Flags"));
    }

    [Fact]
    public void Fallout_TopicQuestAndPackage_KeepTheirRows()
    {
        // New Vegas's own layouts keep New Vegas's views (the Oblivion gate takes Oblivion only).
        var topic = new DialogTopicProfile().Build(AttackTopic, "Attack", "Attack",
            DecodeFor(BethesdaGame.FalloutNewVegas, "DIAL", ("EDID", Text("Attack")),
                ("DATA", new byte[] { 0x02, 0x01 })),
            BethesdaGame.FalloutNewVegas, FormIdResolver.Empty, null);
        Assert.Equal("Combat", Row(topic, "Identity", "Type"));
        Assert.Equal("0x01", Row(topic, "Identity", "Flags"));

        var questData = new byte[8];
        questData[0] = 0x01;
        questData[1] = 55;
        BinaryPrimitives.WriteSingleLittleEndian(questData.AsSpan(4), 2.5f);
        var quest = new QuestProfile().Build(Flagon, "Q", null,
            DecodeFor(BethesdaGame.FalloutNewVegas, "QUST", ("EDID", Text("Q")), ("DATA", questData)),
            BethesdaGame.FalloutNewVegas, FormIdResolver.Empty, null);
        Assert.Equal("2.50", Row(quest, "Identity", "Quest Delay"));
        Assert.Equal("55", Row(quest, "Identity", "Priority"));

        var pkdt = new byte[12];
        pkdt[4] = 13;
        var package = new PackageProfile().Build(Worship, "P", null,
            DecodeFor(BethesdaGame.FalloutNewVegas, "PACK", ("EDID", Text("P")), ("PKDT", pkdt)),
            BethesdaGame.FalloutNewVegas, FormIdResolver.Empty, null);
        Assert.Equal("Patrol", Row(package, "Identity", "Type"));
        Assert.Equal("No", Row(package, "Identity", "Repeatable"));
    }

    private static (string Signature, byte[] Data)[] AttackSubrecords()
    {
        return
        [
            ("EDID", Text("Attack")),
            ("QSTI", U32(Crime)),
            ("QSTI", U32(Charactergen)),
            ("QSTI", U32(Mq00)),
            ("FULL", Text("Attack")),
            ("DATA", new byte[] { 0x02 })
        ];
    }

    // The record set `show` loads for Oblivion: the typed topic (DATA byte, first QSTI), its decoded DIAL, and four
    // INFO records of this topic beside one of another.
    private static RecordCollection TopicRecords(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new RecordCollection
        {
            Game = game,
            DialogTopics =
            [
                new DialogTopicRecord
                {
                    FormId = AttackTopic, EditorId = "Attack", FullName = "Attack", TopicType = 2, QuestFormId = Crime
                }
            ],
            GenericRecords =
            [
                new GenericEsmRecord
                {
                    FormId = AttackTopic, RecordType = "DIAL", EditorId = "Attack", FullName = "Attack",
                    DecodedTree = tree
                }
            ],
            Dialogues =
            [
                .. Enumerable.Range(0x101, 4)
                    .Select(i => new DialogueRecord { FormId = (uint)i, TopicFormId = AttackTopic }),
                new DialogueRecord { FormId = 0x200, TopicFormId = 0x000000C8 }
            ]
        };
    }

    private static byte[] Ctda(ushort function)
    {
        var data = new byte[24];
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), function);
        return data;
    }

    private static byte[] Qsta(uint target, byte compass)
    {
        var data = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(data, target);
        data[4] = compass;
        return data;
    }

    private static byte[] Pldt(int type, uint union, int radius)
    {
        var data = new byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(data, type);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), union);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), radius);
        return data;
    }

    private static byte[] Ptdt(int type, uint union, int count)
    {
        var data = new byte[12];
        BinaryPrimitives.WriteInt32LittleEndian(data, type);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), union);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), count);
        return data;
    }

    private static byte[] S16(short value)
    {
        var data = new byte[2];
        BinaryPrimitives.WriteInt16LittleEndian(data, value);
        return data;
    }

    private static byte[] U32(uint value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        return data;
    }

    private static byte[] Text(string value)
    {
        return Encoding.ASCII.GetBytes(value + "\0");
    }

    private static IReadOnlyList<DecodedNode> Decode(
        string recordType, params (string Signature, byte[] Data)[] subrecords)
    {
        return DecodeFor(BethesdaGame.Oblivion, recordType, subrecords);
    }

    private static IReadOnlyList<DecodedNode> DecodeFor(
        BethesdaGame game, string recordType, params (string Signature, byte[] Data)[] subrecords)
    {
        return SchemaRecordDecoder.Decode(EsmSchemas.IndexForGame(game)![recordType],
            subrecords.Select(s => new RawSubrecord(s.Signature, s.Data)).ToList(), game: game);
    }

    private static RecordDetailModel Topic(
        IReadOnlyList<DecodedNode> tree, BethesdaGame game, RecordCollection? records)
    {
        return new DialogTopicProfile().Build(AttackTopic, "Attack", "Attack", tree, game, FormIdResolver.Empty,
            records);
    }

    private static RecordDetailModel Quest(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new QuestProfile().Build(Flagon, "FGC03Flagon", "Newheim's Flagon", tree, game, FormIdResolver.Empty,
            null);
    }

    private static RecordDetailModel Package(IReadOnlyList<DecodedNode> tree, BethesdaGame game)
    {
        return new PackageProfile().Build(Worship, "Package", null, tree, game, FormIdResolver.Empty, null);
    }

    private static string? PanelValue(List<EsmPropertyEntry> rows, string category, string name, bool advanced)
    {
        return rows.SingleOrDefault(row =>
            row.Category == category && row.Name == name && row.IsAdvanced == advanced)?.Value;
    }

    private static string[] Items(RecordDetailModel model, string section)
    {
        return model.Sections.Single(candidate => candidate.Title == section).Entries
            .SelectMany(entry => entry.Items ?? [])
            .Select(item => $"{item.Label}|{item.Value}|{item.LinkedFormId:X8}")
            .ToArray();
    }

    private static string[] StageItems(RecordDetailEntry entry)
    {
        return (entry.Items ?? []).Select(item => $"{item.Label}|{item.Value}").ToArray();
    }

    private static RecordDetailEntry? AnyEntry(RecordDetailModel model, string label)
    {
        return model.Sections.SelectMany(section => section.Entries).FirstOrDefault(entry => entry.Label == label);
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
