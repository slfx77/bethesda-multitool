using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.EsmView.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     P3-4 QUEST-VIEW: the Records tab's Quest view of a QUST record (DESIGN-P3 4.4). The first case is New Vegas's
///     Hard Luck Blues (VES34Vault) with its nine stages' log texts, scripts and flags as FalloutNV.esm stores them
///     (measured: logs/fnv-stage-commands.txt); its objectives' texts, priority and start flag are the design's
///     drawing's (the opt-in QuestSummaryRetailTests reads the real record). Strings come from the embedded English
///     catalog, so a missing key fails (the catalog returns the key itself). Every expected value is walked by hand.
/// </summary>
public sealed class QuestSummaryBuilderTests
{
    private const uint HardLuckBlues = 0x00122F2A;
    private const uint HardLuckBluesScript = 0x00122F2B;
    private const uint MorganBlake = 0x00100001;
    private const uint Horowitz = 0x00100002;
    private const uint Anne = 0x00100003;
    private const uint Tutorial = 0x00002B21;

    private static readonly string[] HardLuckBluesRowNames =
    [
        "Stages, 9",
        "Stage 10, Player has quest to check out the East Pump Station., What it does: shows objective 10",
        "Stage 20, Player found that the water is irradiated by an outside source., "
        + "What it does: shows objective 20, completes objective 10",
        "Stage 25, No log entry, What it does: completes objective 20, shows objective 30",
        "Stage 30, Player saved the crops., What it does: completes objective 30, sets stage 50",
        "Stage 40, Player saved the trapped vault residents., What it does: completes objective 40, sets stage 60",
        "Stage 50, No log entry, Complete Quest",
        "Stage 60, No log entry, Complete Quest",
        "Stage 70, No log entry, What it does: sets stage 80",
        "Stage 80, No log entry, Fail Quest",
        "Objectives, 4",
        "Objective 10, Investigate the East Pump Station.",
        "Objective 20, Find the source of the Radiation.",
        "Objective 30, Shut down Vault 34's Reactor to help the Sharecropper Farms",
        "Objective 40, (Optional) Save Vault 34's trapped dwellers by leaving its Reactor intact, dooming the "
        + "Sharecropper Farms.",
        "Speakers in its dialogue, Morgan Blake, Horowitz, Anne",
        "Dialogue, 9 topics"
    ];

    private static readonly QuestViewRowKind[] HardLuckBluesKinds =
    [
        QuestViewRowKind.SectionHeader,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.SectionHeader,
        QuestViewRowKind.Objective,
        QuestViewRowKind.Objective,
        QuestViewRowKind.Objective,
        QuestViewRowKind.Objective,
        QuestViewRowKind.Speakers,
        QuestViewRowKind.Dialogue
    ];

    private static readonly string?[] HardLuckBluesNumbers =
        [null, "10", "20", "25", "30", "40", "50", "60", "70", "80", null, "10", "20", "30", "40", null, null];

    private static readonly QuestFact[] HardLuckBluesFacts =
    [
        new("Start game enabled", null, null,
            "xEdit's label for the stored flag; the game's program was not read for it."),
        new("Priority", "55", null, null),
        new("Script", "VES34VaultQuestScript", HardLuckBluesScript, null)
    ];

    private static readonly string[] TutorialRowNames =
    [
        "Stages, 3",
        "Stage 10, entry 1, No log entry",
        "Stage 10, entry 2, Use the left stick to move around. The right stick turns you., "
        + "When: Stage of Tutorial is 5",
        "Stage 10, entry 3, To move forward, &sUActnForward;, &sUActnBack; to move back., When: Tutorial is running",
        "Stage 15, Pick a weapon., Complete Quest",
        "Stage 20, No log entry, Flag 2"
    ];

    private static readonly string?[] TutorialNumbers = [null, "10", null, null, "15", "20"];
    private static readonly string?[] TutorialEntryLabels = [null, "Entry 1", "Entry 2", "Entry 3", null, null];
    private static readonly int[] TutorialStageIndices = [10, 15, 20];
    private static readonly bool[] TutorialStageStarts = [false, true, false, false, true, true];
    private static readonly QuestFact[] TutorialFacts = [new("Priority", "60", null, null)];

    private static readonly string[] WhatItDoesWords =
    [
        "shows objective 10 (inside an if block)",
        "hides objective 5",
        "reopens objective 5",
        "completes every objective",
        "completes the quest"
    ];

    private static readonly int[] SubrecordObjectiveIndices = [10, 20];
    private static readonly string?[] SubrecordObjectiveTexts = ["A", "B"];
    private static readonly uint[] RecordSpeakers = [Horowitz, MorganBlake];
    private static readonly uint[] LineSpeakers = [Anne, MorganBlake];
    private static readonly uint[] HardLuckBluesSpeakersIn = [MorganBlake, Horowitz, Anne, Horowitz, 0];
    private static readonly uint[] HardLuckBluesSpeakers = [MorganBlake, Horowitz, Anne];
    private static readonly uint[] RecordSpeakersIn = [Horowitz, 0, MorganBlake, Horowitz];
    private static readonly uint[] OneSpeaker = [Anne];

    /// <summary>
    ///     Hard Luck Blues: the facts line, nine stages in index order with their log texts, "No log entry" for the
    ///     five that store none, what each script does to this quest, the flags in xEdit's words, the four objectives,
    ///     the speakers and the topic count; every row's name exactly. Near misses: an objective column under Stages
    ///     (the owner's redundancy), a comment line read as code (stage 50 would say "completes objective 30"), the
    ///     flags shown as hex, the speakers left unresolved.
    /// </summary>
    [Fact]
    public void Hard_luck_blues_reads_as_the_design_draws_it()
    {
        var summary = QuestSummaryBuilder.Build(HardLuckBluesSource(), Context(BethesdaGame.FalloutNewVegas),
            HardLuckBluesSpeakersIn, 9);

        Assert.Equal("Hard Luck Blues", summary.Title);
        Assert.True(summary.StartGameEnabled);
        Assert.Equal(55, summary.Priority);
        Assert.Equal(HardLuckBluesFacts, summary.Facts);
        Assert.Equal(9, summary.Stages.Count);
        Assert.Equal(HardLuckBluesKinds, summary.Rows.Select(row => row.Kind).ToArray());
        Assert.Equal(HardLuckBluesRowNames, summary.Rows.Select(row => row.ToString()).ToArray());
        Assert.Equal(HardLuckBluesNumbers, summary.Rows.Select(row => row.Number).ToArray());
        Assert.All(summary.Rows, row => Assert.Null(row.EntryLabel));

        var stage25 = summary.Rows[3];
        Assert.True(stage25.TextIsPlaceholder);
        Assert.Equal("No log entry", stage25.Text);
        Assert.False(summary.Rows[1].TextIsPlaceholder);
        Assert.True(Assert.Single(summary.Rows[6].Flags).IsXEditLabel);
        Assert.Equal("Fail Quest", Assert.Single(summary.Rows[9].Flags).Text);
        Assert.Equal("9", summary.Rows[0].CountText);

        var speakers = summary.Rows[15];
        Assert.Equal(HardLuckBluesSpeakers, speakers.Speakers.Select(speaker => speaker.FormId).ToArray());
        Assert.Equal(HardLuckBlues, summary.Rows[16].QuestFormId);
    }

    /// <summary>
    ///     Oblivion's Tutorial shape (Oblivion.esm MQ01 stage 10 holds three log entries, the first without text and
    ///     the next two told apart by their conditions; measured: logs/ob-stage-commands.txt). Entries stored out of
    ///     stage order come out in index order, a stage's entries in stored order, each labeled "Entry n" with its When
    ///     lines; Oblivion's QSDT value 1 is "Complete Quest" and any other value its decimal number; no Objectives
    ///     section; "setstage charactergen 6" names another quest, so it is not shown. Near misses: stages in stored
    ///     order (20 first), the entries of a stage sorted by text, the value 2 named "Fail Quest" (New Vegas's bit),
    ///     an empty Objectives header, another quest's SetStage shown as "sets stage 6".
    /// </summary>
    [Fact]
    public void Several_entries_per_stage_keep_their_order_and_conditions()
    {
        var context = Context(BethesdaGame.Oblivion);
        var source = new QuestSummarySource(Tutorial, "MQ01", "Tutorial", 0x00, 60, null,
        [
            new QuestStageEntry { StageIndex = 20, EntryOrdinal = 1, Flags = 0x02 },
            new QuestStageEntry
            {
                StageIndex = 10,
                EntryOrdinal = 1,
                ResultScripts = [new DialogueResultScript { SourceText = "setstage charactergen 6" }]
            },
            new QuestStageEntry
            {
                StageIndex = 10,
                EntryOrdinal = 2,
                LogText = "Use the left stick to move around. The right stick turns you.",
                Conditions = [Make(BethesdaGame.Oblivion, "GetStage", "==", 5, Tutorial)]
            },
            new QuestStageEntry
            {
                StageIndex = 10,
                EntryOrdinal = 3,
                LogText = "To move forward, &sUActnForward;, &sUActnBack; to move back.",
                Conditions = [Make(BethesdaGame.Oblivion, "GetQuestRunning", "==", 1, Tutorial)]
            },
            new QuestStageEntry { StageIndex = 15, EntryOrdinal = 1, Flags = 0x01, LogText = "Pick a weapon." }
        ], [], []);

        var summary = QuestSummaryBuilder.Build(source, context, [], null);

        Assert.False(summary.StartGameEnabled);
        Assert.Equal(TutorialFacts, summary.Facts);
        Assert.Equal(TutorialStageIndices, summary.Stages.Select(stage => stage.Index).ToArray());
        Assert.Empty(summary.Objectives);
        Assert.Equal(TutorialRowNames, summary.Rows.Select(row => row.ToString()).ToArray());
        Assert.Equal(TutorialNumbers, summary.Rows.Select(row => row.Number).ToArray());
        Assert.Equal(TutorialEntryLabels, summary.Rows.Select(row => row.EntryLabel).ToArray());
        Assert.Equal(TutorialStageStarts, summary.Rows.Select(row => row.StartsStage).ToArray());
        var when = Assert.Single(summary.Rows[2].When);
        Assert.Null(when.Truth);
        Assert.Equal(Tutorial, when.Parts.Single(part => part.FormId is not null).FormId);
        Assert.Null(summary.Rows[1].WhatItDoesText);
        Assert.False(Assert.Single(summary.Rows[5].Flags).IsXEditLabel);
    }

    /// <summary>
    ///     The words of each recognized command, a command inside an if block marked, another quest's lines and an
    ///     unrecognized line left out, letter case of the quest's Editor ID ignored. Near misses: every command
    ///     regardless of its quest (VMS46's CompleteQuest would show), the if block not said.
    /// </summary>
    [Fact]
    public void What_it_does_names_only_this_quests_commands()
    {
        DialogueResultScript[] scripts =
        [
            new()
            {
                SourceText = "if GetStage VES34Vault >= 5\n  SetObjectiveDisplayed ves34vault 10 1\nendif\n"
                             + "SetObjectiveDisplayed VES34Vault 5 0\nSetObjectiveCompleted VES34Vault 5 0\n"
                             + "StopQuest VES34Vault\nCompleteQuest VMS46"
            },
            new() { SourceText = "CompleteAllObjectives VES34Vault\nCompleteQuest VES34Vault" },
            new() { SourceText = null }
        ];

        Assert.Equal(WhatItDoesWords, QuestSummaryBuilder.WhatItDoes(scripts, "VES34Vault",
            BethesdaGame.FalloutNewVegas, English()));
        Assert.Empty(QuestSummaryBuilder.WhatItDoes(scripts, null, BethesdaGame.FalloutNewVegas, English()));
    }

    /// <summary>
    ///     A QUST read from its stored subrecords as the typed parse reads it: DATA's flags and priority, SCRI, the
    ///     objectives (QOBJ in the record's byte order) in index order, the stage entries; the stage index stays
    ///     little-endian. Near misses: QOBJ read little-endian in a big-endian record (index 167772160), objectives in
    ///     stored order (20 first), the first DATA byte read as the priority.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_stored_quest_reads_as_the_typed_parse_reads_it(bool bigEndian)
    {
        RawSubrecord[] subrecords =
        [
            new("EDID", Z("TestQuest")),
            new("SCRI", UInt32(0x00001234, bigEndian)),
            new("DATA", [0x01, 0x37, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]),
            new("INDX", [0x0A, 0x00]),
            new("QSDT", [0x00]),
            new("CNAM", Z("Log")),
            new("SCTX", Z("SetObjectiveDisplayed TestQuest 10 1")),
            new("QOBJ", UInt32(20, bigEndian)),
            new("NNAM", Z("B")),
            new("QOBJ", UInt32(10, bigEndian)),
            new("NNAM", Z("A"))
        ];

        var source = QuestSummaryBuilder.FromSubrecords(0x800, "TestQuest", null, subrecords, bigEndian,
            BethesdaGame.FalloutNewVegas, _ => null, false);

        Assert.Equal((byte)0x01, source.Flags);
        Assert.Equal((byte)0x37, source.Priority);
        Assert.Equal(0x00001234u, source.ScriptFormId);
        Assert.Equal(SubrecordObjectiveIndices, source.Objectives.Select(objective => objective.Index).ToArray());
        Assert.Equal(SubrecordObjectiveTexts, source.Objectives.Select(objective => objective.DisplayText).ToArray());
        var entry = Assert.Single(source.Entries);
        Assert.Equal(10, entry.StageIndex);
        Assert.Equal("Log", entry.LogText);
        Assert.Empty(source.RecordSpeakers);

        var summary = QuestSummaryBuilder.Build(source, Context(BethesdaGame.FalloutNewVegas), [], null);
        Assert.Equal("TestQuest", summary.Title);
        Assert.Equal("What it does: shows objective 10", summary.Rows[1].WhatItDoesText);
        Assert.Equal("0x00001234", summary.Script);
    }

    /// <summary>
    ///     The view applies to Oblivion, Fallout 3 and New Vegas only, and only to a QUST: a typed quest of another
    ///     game, another object, or a schema QUST whose bytes cannot be re-read give no source. Near misses: a family
    ///     switch that gives Skyrim the view (its QUST stores no stage entries), an Unknown game read as New Vegas.
    /// </summary>
    [Fact]
    public void Only_three_games_and_a_quest_get_a_source()
    {
        Assert.True(QuestSummaryBuilder.Applies(BethesdaGame.Oblivion));
        Assert.True(QuestSummaryBuilder.Applies(BethesdaGame.Fallout3));
        Assert.True(QuestSummaryBuilder.Applies(BethesdaGame.FalloutNewVegas));
        Assert.False(QuestSummaryBuilder.Applies(BethesdaGame.Skyrim));
        Assert.False(QuestSummaryBuilder.Applies(BethesdaGame.Fallout4));
        Assert.False(QuestSummaryBuilder.Applies(BethesdaGame.Fallout76));
        Assert.False(QuestSummaryBuilder.Applies(BethesdaGame.Starfield));
        Assert.False(QuestSummaryBuilder.Applies(BethesdaGame.Morrowind));
        Assert.False(QuestSummaryBuilder.Applies(BethesdaGame.Unknown));

        var quest = new QuestRecord { FormId = 0x10, EditorId = "Q", Priority = 7, RelatedNpcFormIds = [Anne] };
        var resolver = Resolver();
        var source = QuestSummaryBuilder.TrySource(quest, BethesdaGame.Fallout3, resolver);
        Assert.NotNull(source);
        Assert.Equal((byte)7, source.Priority);
        Assert.Equal(OneSpeaker, source.RecordSpeakers);
        Assert.Null(QuestSummaryBuilder.TrySource(quest, BethesdaGame.Skyrim, resolver));
        Assert.Null(QuestSummaryBuilder.TrySource("QUST", BethesdaGame.Fallout3, resolver));
        Assert.Null(QuestSummaryBuilder.TrySource(new GenericEsmRecord { RecordType = "QUST" },
            BethesdaGame.Oblivion, resolver));
    }

    /// <summary>
    ///     The view is offered only for a quest whose record holds stage log entries (fix list M1): a memory dump's
    ///     runtime quest has stages and objectives and no stage entries, so it keeps Fields only. Near miss: the gate
    ///     "an entry or an objective" (the runtime quest would get a Quest view with no Stages section).
    /// </summary>
    [Fact]
    public void Only_a_quest_with_stage_entries_is_offered_the_view()
    {
        var resolver = Resolver();
        var runtime = new QuestRecord
        {
            FormId = 0x20,
            EditorId = "VMS01",
            Stages = [new QuestStage { Index = 10, LogEntry = "Stage ten." }],
            Objectives = [new QuestObjective { Index = 10, DisplayText = "Do it." }]
        };
        var runtimeSource = QuestSummaryBuilder.TrySource(runtime, BethesdaGame.FalloutNewVegas, resolver);
        Assert.NotNull(runtimeSource);
        Assert.False(QuestSummaryBuilder.Offers(runtimeSource));
        Assert.True(QuestSummaryBuilder.Offers(HardLuckBluesSource()));
    }

    /// <summary>
    ///     The speakers: the record model's own list when it has one, else the speakers of the lines the Quest picker
    ///     lists under the quest, in its order, each once, none for 0. Near misses: the lines used when the record has
    ///     its list, duplicates kept, an unnamed line's 0 kept.
    /// </summary>
    [Fact]
    public void Speakers_come_from_the_record_else_from_the_quests_lines()
    {
        var group = new DialogueQuestTopicGroup(HardLuckBlues, "Hard Luck Blues",
        [
            new DialogueQuestTopic(new TopicDialogueNode(), [Line(Anne), Line(null), Line(MorganBlake)]),
            new DialogueQuestTopic(new TopicDialogueNode(), [Line(Anne)])
        ]);
        var withList = Source(RecordSpeakersIn);
        var withoutList = Source([]);

        Assert.Equal(RecordSpeakers, QuestSummaryBuilder.SpeakersOf(withList, group));
        Assert.Equal(LineSpeakers, QuestSummaryBuilder.SpeakersOf(withoutList, group));
        Assert.Empty(QuestSummaryBuilder.SpeakersOf(withoutList, null));
    }

    /// <summary>
    ///     One topic reads "1 topic"; no count, no speakers and no stages leave their rows out. Near misses: "1
    ///     topics"; an empty Stages header; a dialogue row without a count.
    /// </summary>
    [Fact]
    public void One_topic_and_missing_parts()
    {
        var context = Context(BethesdaGame.FalloutNewVegas);
        var one = QuestSummaryBuilder.Build(Source([]), context, [], 1);
        var row = Assert.Single(one.Rows);
        Assert.Equal(QuestViewRowKind.Dialogue, row.Kind);
        Assert.Equal("Dialogue, 1 topic", row.ToString());
        Assert.Empty(QuestSummaryBuilder.Build(Source([]), context, [], null).Rows);
    }

    private static QuestSummarySource HardLuckBluesSource() => new(HardLuckBlues, "VES34Vault", "Hard Luck Blues",
        0x01, 55, HardLuckBluesScript,
        [
            Stage(10, "Player has quest to check out the East Pump Station.", 0,
                "SetObjectiveDisplayed VES34Vault 10 1"),
            Stage(20, "Player found that the water is irradiated by an outside source.", 0,
                "SetObjectiveDisplayed VES34Vault 20 1\r\nSetObjectiveCompleted VES34Vault 10 1"),
            Stage(25, "", 0, "SetObjectiveCompleted VES34Vault 20 1\r\nSetObjectiveDisplayed VES34Vault 30 1"),
            Stage(30, "Player saved the crops.", 0, "SetObjectiveCompleted VES34Vault 30 1\r\nSetStage VES34Vault 50"),
            Stage(40, "Player saved the trapped vault residents.", 0,
                "SetObjectiveCompleted VES34Vault 40 1\r\nSetStage VES34Vault 60"),
            Stage(50, "", 0x01, ";SetObjectiveCompleted VES34Vault 30 1"),
            Stage(60, "", 0x01, null),
            Stage(70, "", 0, "SetStage VES34Vault 80"),
            Stage(80, "", 0x02, null)
        ],
        [
            new QuestObjective { Index = 10, DisplayText = "Investigate the East Pump Station." },
            new QuestObjective { Index = 20, DisplayText = "Find the source of the Radiation." },
            new QuestObjective
            {
                Index = 30,
                DisplayText = "Shut down Vault 34's Reactor to help the Sharecropper Farms"
            },
            new QuestObjective
            {
                Index = 40,
                DisplayText = "(Optional) Save Vault 34's trapped dwellers by leaving its Reactor intact, dooming "
                              + "the Sharecropper Farms."
            }
        ], []);

    private static QuestStageEntry Stage(int index, string logText, byte flags, string? script) => new()
    {
        StageIndex = index,
        EntryOrdinal = 1,
        Flags = flags,
        LogText = logText,
        ResultScripts = script is null ? [] : [new DialogueResultScript { SourceText = script }]
    };

    private static QuestSummarySource Source(uint[] speakers) =>
        new(HardLuckBlues, "VES34Vault", null, null, null, null, [], [], speakers);

    private static InfoDialogueNode Line(uint? speaker) =>
        new() { Info = new DialogueRecord { SpeakerFormId = speaker } };

    private static DialogueCondition Make(BethesdaGame game, string function, string comparisonOperator, float value,
        uint parameter1) =>
        NewGameConditionRulesTests.Make(game, function, comparisonOperator, value, parameter1);

    private static ResponseWhenContext Context(BethesdaGame game)
    {
        var resolver = Resolver();
        return new ResponseWhenContext(game, resolver, ConditionDisplayContext.ForResolver(resolver, game), English(),
            null, null);
    }

    private static FormIdResolver Resolver() => new(
        new Dictionary<uint, string> { [HardLuckBluesScript] = "VES34VaultQuestScript", [Tutorial] = "MQ01" },
        new Dictionary<uint, string>
        {
            [MorganBlake] = "Morgan Blake",
            [Horowitz] = "Horowitz",
            [Anne] = "Anne",
            [Tutorial] = "Tutorial"
        });

    private static byte[] Z(string text) => [.. Encoding.ASCII.GetBytes(text), 0];

    private static byte[] UInt32(uint value, bool bigEndian)
    {
        var bytes = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        }

        return bytes;
    }

    private static Slfx77.Multitool.Core.Localization.IStringCatalog English() =>
        ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
