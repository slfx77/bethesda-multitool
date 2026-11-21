using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Semantic;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Presentation;

/// <summary>
///     QUEST-CONDITIONS-GUI: a Fallout 3 or New Vegas quest's own conditions and its objective targets' conditions
///     in the Records panel. The fixture is FalloutNV.esm's vDialogueEDE ("ED-E My Love", 0x001572E8) as the
///     package's own reader measured it (measure/fnv-pc.txt): its three own CTDA, each GetIsID with the OR flag
///     (ED-E, ED-E Upgrade Armor, ED-E Upgrade Weapons), its stage 20 and 100 log entries, and three of its objectives
///     with their targets (objective 1's two targets, each with one GetQuestVariable of VNPCFollowers variable 32;
///     objective 15's one target with QSTA flags 0x01; objective 60's two targets, each with GetDisabled == 0 on the
///     Reference). Every CTDA is the stored 28 bytes. The names are the master's EDID and FULL
///     (measure/fnv-pc-names.txt). Strings come from the embedded English catalog.
/// </summary>
public sealed class QuestConditionsViewTests
{
    private const uint Quest = 0x001572E8;
    private const uint EdE = 0x0010C769;
    private const uint EdEArmor = 0x001694E0;
    private const uint EdEWeapons = 0x001694E2;
    private const uint Followers = 0x000B16D0;
    private const uint OldLadyGibson = 0x00084207;
    private const uint EdEDisabled = 0x001572E6;
    private const uint Lorenzo = 0x000A41DB;
    private const uint Ede2 = 0x001732D0;
    private const uint Ede3 = 0x001732CF;

    // The three own CTDA as FalloutNV.esm stores them: type 0x01 (== with the OR flag), 1.0f, GetIsID (0x48).
    private const string OwnEdEHex = "010000000000803f4800000069c71000000000000000000000000000";
    private const string OwnEdEArmorHex = "010000000000803f48000000e0941600000000000000000000000000";
    private const string OwnEdEWeaponsHex = "010000000000803f48000000e2941600000000000000000000000000";

    // Objective 1's targets: GetQuestVariable (0x4F) VNPCFollowers variable 32, == 1 and == 0.
    private const string FollowerOneHex = "000000000000803f4f000000d0160b00200000000000000000000000";
    private const string FollowerZeroHex = "00000000000000004f000000d0160b00200000000000000000000000";

    // Objective 60's targets: GetDisabled (0x23) == 0, Run On Reference (2) on the target itself.
    private const string Ede2DisabledHex = "000000000000000023000000000000000000000002000000d0321700";
    private const string Ede3DisabledHex = "000000000000000023000000000000000000000002000000cf321700";

    private static readonly string[] RowNames =
    [
        "Conditions, 3",
        "Quest conditions, When: Speaker is ED-E or Speaker is ED-E or Speaker is ED-E",
        "Stages, 2",
        "Stage 20, Two EDE logs heard",
        "Stage 100, No log entry, Fail Quest",
        "Objectives, 3",
        "Objective 1, (Optional) Bring ED-E to the Gibson Scrapyard in Novac.",
        "Objective 1, target 1, OldLadyGibsonRef, When: Variable 32 of NV Followers quest is 1",
        "Objective 1, target 2, NVCompanionEDEDisabledREF, When: Variable 32 of NV Followers quest is 0",
        "Objective 15, Speak to Knight Lorenzo in Hidden Valley about ED-E.",
        "Objective 15, target 1, HVKnightEDERef, Compass Marker Ignores Locks"
    ];

    private static readonly QuestViewRowKind[] Kinds =
    [
        QuestViewRowKind.SectionHeader,
        QuestViewRowKind.Conditions,
        QuestViewRowKind.SectionHeader,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.StageEntry,
        QuestViewRowKind.SectionHeader,
        QuestViewRowKind.Objective,
        QuestViewRowKind.ObjectiveTarget,
        QuestViewRowKind.ObjectiveTarget,
        QuestViewRowKind.Objective,
        QuestViewRowKind.ObjectiveTarget,
        QuestViewRowKind.Objective,
        QuestViewRowKind.ObjectiveTarget,
        QuestViewRowKind.ObjectiveTarget
    ];

    private static readonly string?[] EntryLabels =
    [
        null, null, null, null, null, null, null, "Target 1", "Target 2", null, "Target 1", null, "Target 1",
        "Target 2"
    ];

    private static readonly string?[] Numbers =
        [null, null, null, "20", "100", null, "1", null, null, "15", null, "60", null, null];

    private static readonly bool[] Bands =
        [false, false, false, false, true, false, false, false, false, true, true, false, false, false];

    private static readonly uint[] OwnLinks = [EdE, EdEArmor, EdEWeapons];
    private static readonly string[] ConditionLabels = ["1", "2", "3"];
    private static readonly uint?[] ConditionLinks = [EdE, EdEArmor, EdEWeapons];
    private static readonly uint[] TargetIds = [OldLadyGibson, EdEDisabled, Lorenzo, Ede2, Ede3];

    /// <summary>
    ///     The Quest view of vDialogueEDE, built as the Records panel builds it (QuestSummaryBuilder.TrySource of the
    ///     typed quest, Offers, then Build): a Conditions section first ("Conditions, 3": the stored conditions) whose
    ///     one row holds the OR group as one When line with the three creatures as links; then Stages; then each
    ///     objective followed by a row per target in stored order ("Target 1"), its name, its own When line and its
    ///     QSTA flag in xEdit's words; a target row bands with its objective; the Objectives header carries xEdit's
    ///     note. Near misses, each failing an assertion here: today's view (no Conditions section, no target rows:
    ///     11 rows instead of 14), the OR group split into three lines, the count of lines (1) for the stored three,
    ///     targets sorted by Form ID, the flag shown as "Flag 1", a target banded as a line of its own.
    /// </summary>
    [Fact]
    public void The_quest_view_shows_the_quests_own_and_its_targets_conditions()
    {
        var resolver = Resolver(withDisplayNames: true);
        var source = QuestSummaryBuilder.TrySource(EdeMyLove(), BethesdaGame.FalloutNewVegas, resolver);
        Assert.NotNull(source);
        Assert.True(QuestSummaryBuilder.Offers(source));

        var summary = QuestSummaryBuilder.Build(source, Context(BethesdaGame.FalloutNewVegas, resolver),
            QuestSummaryBuilder.SpeakersOf(source, null), null);

        Assert.Equal(Kinds, summary.Rows.Select(row => row.Kind).ToArray());
        Assert.Equal(RowNames, summary.Rows.Take(RowNames.Length).Select(row => row.ToString()).ToArray());
        Assert.Equal(EntryLabels, summary.Rows.Select(row => row.EntryLabel).ToArray());
        Assert.Equal(Numbers, summary.Rows.Select(row => row.Number).ToArray());
        Assert.Equal(Bands, QuestViewBands.For(summary.Rows));

        var own = Assert.Single(summary.Rows[1].When);
        Assert.Null(own.Truth);
        Assert.Equal(OwnLinks, own.Parts.Where(part => part.FormId is not null).Select(part => part.FormId!.Value)
            .ToArray());
        Assert.Equal(own, Assert.Single(summary.Conditions));

        // Objective 60's GetDisabled has no phrase: the compact text, marked raw, as the Dialogue tab shows it.
        foreach (var row in summary.Rows.Skip(12))
        {
            var line = Assert.Single(row.When);
            var part = Assert.Single(line.Parts);
            Assert.True(part.Raw);
            Assert.StartsWith("GetDisabled", part.Text, StringComparison.Ordinal);
        }

        var targets = summary.Objectives.SelectMany(objective => objective.Targets).ToList();
        Assert.Equal(TargetIds, targets.Select(target => target.FormId).ToArray());
        var flag = Assert.Single(summary.Rows[10].Flags);
        Assert.True(flag.IsXEditLabel);
        var notes = QuestSectionNotes.For(summary.Rows, English());
        Assert.Null(notes[0]);
        Assert.Equal(English().GetString("Quest_XEditLabelNote"), notes[5]);
    }

    /// <summary>
    ///     The Fields view and `show --full` of the same quest (RecordDetailPresenter.TryBuildForRecord, the route the
    ///     panel's Fields take for a typed quest): the shared Conditions section right after Identity, its three items
    ///     labeled 1 to 3 in stored order, each linked to its creature, and the Grouping note of the OR group. Near
    ///     misses: today's model (Objectives right after Identity, no Conditions section), the conditions sorted or
    ///     unlinked, the game said to be assumed while the collection names it.
    /// </summary>
    [Fact]
    public void The_fields_show_the_quests_own_conditions_after_identity()
    {
        var resolver = Resolver(withDisplayNames: false);
        var quest = EdeMyLove();
        var records = new RecordCollection { Game = BethesdaGame.FalloutNewVegas, Quests = [quest] };

        Assert.True(RecordDetailPresenter.TryBuildForRecord(quest, records, resolver, out var model));
        Assert.NotNull(model);

        Assert.Equal("Identity", model.Sections[0].Title);
        var conditions = model.Sections[1];
        Assert.Equal("Conditions", conditions.Title);
        Assert.Single(model.Sections, section => section.Title == "Conditions");
        var list = Assert.Single(conditions.Entries, entry => entry.Kind == RecordDetailEntryKind.List);
        var items = Assert.IsAssignableFrom<IReadOnlyList<RecordDetailListItem>>(list.Items);
        Assert.Equal(ConditionLabels, items.Select(item => item.Label).ToArray());
        Assert.Equal(ConditionLinks, items.Select(item => item.LinkedFormId).ToArray());
        Assert.All(items, item => Assert.StartsWith("GetIsID(NVCompanionEdE", item.Value, StringComparison.Ordinal));
        Assert.Contains("0x001694E2", items[2].Value, StringComparison.Ordinal);
        Assert.Contains(conditions.Entries, entry => entry.Label == "Grouping");
        Assert.DoesNotContain(conditions.Entries, entry => entry.Label == "Game");
    }

    /// <summary>
    ///     A quest without its own conditions keeps its views as before: no Conditions section in Fields, no Conditions
    ///     header in the Quest view, and an objective without targets has no target row. Near miss: an empty
    ///     Conditions section or header.
    /// </summary>
    [Fact]
    public void A_quest_without_conditions_keeps_its_views()
    {
        var resolver = Resolver(withDisplayNames: true);
        var quest = EdeMyLove() with
        {
            Conditions = [],
            Objectives = [new QuestObjective { Index = 5, DisplayText = "No target." }]
        };

        var model = RecordDetailBuilders.BuildQuest(quest, resolver);
        Assert.DoesNotContain(model.Sections, section => section.Title == "Conditions");

        var source = QuestSummaryBuilder.TrySource(quest, BethesdaGame.FalloutNewVegas, resolver);
        Assert.NotNull(source);
        var summary = QuestSummaryBuilder.Build(source, Context(BethesdaGame.FalloutNewVegas, resolver), [], null);
        Assert.Empty(summary.Conditions);
        Assert.Equal("Stages, 2", summary.Rows[0].ToString());
        Assert.DoesNotContain(summary.Rows, row => row.Kind is QuestViewRowKind.Conditions
            or QuestViewRowKind.ObjectiveTarget);
    }

    /// <summary>
    ///     A target's QSTA flag byte in xEdit's words: New Vegas bit 0x01 and Fallout 3's boolean 1 are "Compass Marker
    ///     Ignores Locks"; any other New Vegas bit, any other Fallout 3 value and every Oblivion value are numbers.
    ///     Near misses: Fallout 3's value 3 read as flags (the label and "Flag 2"), the label for Oblivion, whose
    ///     stored subrecords the view does not read for targets.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, 0x01, "Compass Marker Ignores Locks", true)]
    [InlineData(BethesdaGame.FalloutNewVegas, 0x03, "Compass Marker Ignores Locks, Flag 2", true)]
    [InlineData(BethesdaGame.FalloutNewVegas, 0x02, "Flag 2", false)]
    [InlineData(BethesdaGame.Fallout3, 0x01, "Compass Marker Ignores Locks", true)]
    [InlineData(BethesdaGame.Fallout3, 0x03, "Flag 3", false)]
    [InlineData(BethesdaGame.Oblivion, 0x01, "Flag 1", false)]
    public void A_targets_flag_byte_reads_in_xedits_words(BethesdaGame game, int flags, string expected,
        bool firstIsXEditLabel)
    {
        var resolver = Resolver(withDisplayNames: true);
        var source = new QuestSummarySource(Quest, "vDialogueEDE", "ED-E My Love", 0x19, 75, null,
            [new QuestStageEntry { StageIndex = 20, EntryOrdinal = 1 }],
            [
                new QuestObjective
                {
                    Index = 15,
                    Targets = [new QuestObjectiveTarget { TargetFormId = Lorenzo, Flags = (byte)flags }]
                }
            ], []);

        var summary = QuestSummaryBuilder.Build(source, Context(game, resolver), [], null);

        var target = Assert.Single(summary.Rows, row => row.Kind == QuestViewRowKind.ObjectiveTarget);
        Assert.Equal(expected, target.FlagText);
        Assert.Equal(firstIsXEditLabel, target.Flags[0].IsXEditLabel);
    }

    /// <summary>
    ///     A QUST read from its stored subrecords (Oblivion's route) shows no quest condition and no target row: only
    ///     the typed parse carries them. Near miss: the CTDA before the first INDX taken as the first entry's.
    /// </summary>
    [Fact]
    public void A_stored_quest_shows_no_own_conditions()
    {
        RawSubrecord[] subrecords =
        [
            new("EDID", [.. Encoding.ASCII.GetBytes("vDialogueEDE"), 0]),
            new("CTDA", Convert.FromHexString(OwnEdEHex)),
            new("INDX", [0x14, 0x00]),
            new("QSDT", [0x00]),
            new("QOBJ", [0x0F, 0x00, 0x00, 0x00]),
            new("QSTA", [0xDB, 0x41, 0x0A, 0x00, 0x01, 0x00, 0x00, 0x00])
        ];

        var source = QuestSummaryBuilder.FromSubrecords(Quest, "vDialogueEDE", null, subrecords, false,
            BethesdaGame.FalloutNewVegas, _ => null, false);
        var summary = QuestSummaryBuilder.Build(source, Context(BethesdaGame.FalloutNewVegas,
            Resolver(withDisplayNames: true)), [], null);

        Assert.Null(source.QuestConditions);
        Assert.Empty(Assert.Single(source.Entries).Conditions);
        Assert.Empty(summary.Conditions);
        Assert.DoesNotContain(summary.Rows, row => row.Kind == QuestViewRowKind.ObjectiveTarget);
    }

    /// <summary>
    ///     A Starfield quest is a typed QuestRecord too, but its typed parse would give it event and alias conditions
    ///     as its own (review: 5,595 CTDA in 1,150 of Starfield.esm's 2,077 quests), so neither its Fields nor a Quest
    ///     view show a Conditions section. Near miss: the section gated on the conditions alone (Starfield's Fields
    ///     would open with them).
    /// </summary>
    [Fact]
    public void A_starfield_quest_shows_no_conditions_section()
    {
        var resolver = Resolver(withDisplayNames: false);
        var quest = EdeMyLove();
        var records = new RecordCollection { Game = BethesdaGame.Starfield, Quests = [quest] };

        Assert.True(RecordDetailPresenter.TryBuildForRecord(quest, records, resolver, out var model));
        Assert.NotNull(model);
        Assert.DoesNotContain(model.Sections, section => section.Title == "Conditions");
        Assert.Null(QuestSummaryBuilder.TrySource(quest, BethesdaGame.Starfield, resolver));

        var newVegas = RecordDetailBuilders.BuildQuest(quest, resolver,
            new RecordCollection { Game = BethesdaGame.FalloutNewVegas, Quests = [quest] });
        Assert.Contains(newVegas.Sections, section => section.Title == "Conditions");
    }

    /// <summary>
    ///     A target's condition whose dialogue phrase would name the Speaker or the Listener keeps its compact text,
    ///     marked raw (the review's ruling: nothing read from a program says what the Subject is on a QSTA target),
    ///     while the same condition as the quest's own reads "Speaker is ED-E". The fixture puts the quest's first
    ///     GetIsID on a target too (FalloutNV.esm holds two such target conditions: VMS21 objective 75's GetIsID on the
    ///     Subject, VMQHouse objective 20's GetItemCount on the Target). Near miss: "Speaker is ED-E" on the target
    ///     row.
    /// </summary>
    [Fact]
    public void A_targets_role_condition_keeps_its_compact_text()
    {
        var resolver = Resolver(withDisplayNames: true);
        var quest = EdeMyLove() with
        {
            Conditions = [Ctda(OwnEdEHex) with { Type = 0x00 }],
            Objectives =
            [
                new QuestObjective
                {
                    Index = 75,
                    Targets =
                    [
                        new QuestObjectiveTarget
                        {
                            TargetFormId = Lorenzo,
                            Conditions = [Ctda(OwnEdEHex) with { Type = 0x00 }]
                        }
                    ]
                }
            ]
        };
        var source = QuestSummaryBuilder.TrySource(quest, BethesdaGame.FalloutNewVegas, resolver);
        Assert.NotNull(source);

        var summary = QuestSummaryBuilder.Build(source, Context(BethesdaGame.FalloutNewVegas, resolver), [], null);

        Assert.Equal("Speaker is ED-E", Assert.Single(summary.Conditions).Text);
        var target = Assert.Single(summary.Rows, row => row.Kind == QuestViewRowKind.ObjectiveTarget);
        var part = Assert.Single(Assert.Single(target.When).Parts);
        Assert.True(part.Raw);
        Assert.Null(part.FormId);
        Assert.StartsWith("GetIsID(", part.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("Speaker", target.WhenText, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A load-order view rebases every record's FormIDs (RecordCollectionFormIdRebaser, through
    ///     EsmFormIdPropertyRegistry): a target's FormID is mapped like any other reference, so the target row names
    ///     the load order's record. Near miss: TargetFormId left out of the registry (the clone keeps 0x000A41DB, a
    ///     file-local FormID naming another record in the load order).
    /// </summary>
    [Fact]
    public void A_rebased_quest_maps_its_target_form_ids()
    {
        var source = new RecordCollection { Game = BethesdaGame.FalloutNewVegas, Quests = [EdeMyLove()] };

        var rebased = RecordCollectionFormIdRebaser.Rebase(source, id => (id & 0x00FFFFFF) | 0x02000000);

        var target = Assert.Single(Assert.Single(rebased.Quests).Objectives, objective => objective.Index == 15)
            .Targets.Single();
        Assert.Equal(0x020A41DBu, target.TargetFormId);
        Assert.Equal(Lorenzo, source.Quests[0].Objectives[1].Targets[0].TargetFormId);
    }

    private static QuestRecord EdeMyLove() => new()
    {
        FormId = Quest,
        EditorId = "vDialogueEDE",
        FullName = "ED-E My Love",
        Flags = 0x19,
        Priority = 75,
        Conditions = [Ctda(OwnEdEHex), Ctda(OwnEdEArmorHex), Ctda(OwnEdEWeaponsHex)],
        StageEntries =
        [
            new QuestStageEntry { StageIndex = 20, EntryOrdinal = 1, LogText = "Two EDE logs heard" },
            new QuestStageEntry { StageIndex = 100, EntryOrdinal = 1, Flags = 0x02 }
        ],
        Objectives =
        [
            new QuestObjective
            {
                Index = 1,
                DisplayText = "(Optional) Bring ED-E to the Gibson Scrapyard in Novac.",
                Targets =
                [
                    new QuestObjectiveTarget { TargetFormId = OldLadyGibson, Conditions = [Ctda(FollowerOneHex)] },
                    new QuestObjectiveTarget { TargetFormId = EdEDisabled, Conditions = [Ctda(FollowerZeroHex)] }
                ]
            },
            new QuestObjective
            {
                Index = 15,
                DisplayText = "Speak to Knight Lorenzo in Hidden Valley about ED-E.",
                Targets = [new QuestObjectiveTarget { TargetFormId = Lorenzo, Flags = 0x01 }]
            },
            new QuestObjective
            {
                Index = 60,
                DisplayText = "ED-E's upgrades are complete.",
                Targets =
                [
                    new QuestObjectiveTarget { TargetFormId = Ede2, Conditions = [Ctda(Ede2DisabledHex)] },
                    new QuestObjectiveTarget { TargetFormId = Ede3, Conditions = [Ctda(Ede3DisabledHex)] }
                ]
            }
        ]
    };

    private static DialogueCondition Ctda(string hex) => CtdaParser.Decode(Convert.FromHexString(hex), false);

    private static ResponseWhenContext Context(BethesdaGame game, FormIdResolver resolver) =>
        new(game, resolver, ConditionDisplayContext.ForResolver(resolver, game), English(), null, null);

    private static FormIdResolver Resolver(bool withDisplayNames) => new(
        new Dictionary<uint, string>
        {
            [Quest] = "vDialogueEDE",
            [EdE] = "NVCompanionEdE",
            [EdEArmor] = "NVCompanionEdEUpgradeArmor",
            [EdEWeapons] = "NVCompanionEdEUpgradeWeapons",
            [Followers] = "VNPCFollowers",
            [OldLadyGibson] = "OldLadyGibsonRef",
            [EdEDisabled] = "NVCompanionEDEDisabledREF",
            [Lorenzo] = "HVKnightEDERef",
            [Ede2] = "EDE2Ref",
            [Ede3] = "EDE3Ref"
        },
        withDisplayNames
            ? new Dictionary<uint, string>
            {
                [Quest] = "ED-E My Love",
                [EdE] = "ED-E",
                [EdEArmor] = "ED-E",
                [EdEWeapons] = "ED-E",
                [Followers] = "NV Followers quest"
            }
            : new Dictionary<uint, string>());

    private static IStringCatalog English() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
