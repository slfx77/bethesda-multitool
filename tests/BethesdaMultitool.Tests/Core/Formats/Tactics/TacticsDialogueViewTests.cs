using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;
using T = BethesdaMultitool.Tests.Core.Formats.Tactics.TacticsSpeechFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Tactics;

/// <summary>
///     Fallout Tactics' mission speech in the Dialogue tab (TAC-SPEECH, TacticsDialogueView) over the fixture install
///     of <see cref="TacticsSpeechFixtures" />: one quest node per mission with speech, its briefing, its nodes in
///     stored order and its fixed texts; each node's rows as the game picks among them, the event a row posts by the
///     slot j rule, Windowed against Floating, the ways a node is reached as data; and no choice anywhere. Every
///     expected value was worked by hand from the read and VERIFY's rules and the staged resw words.
/// </summary>
public sealed class TacticsDialogueViewTests
{
    private const string MissionPath = @"campaigns\missions\core\test.mis";

    private const string Folder = "locale/missions/test/";

    private static readonly string[] Titles =
        ["Briefing", "Halt!", "Welcome to the bunker.", "Empty_F", "World texts", "Debriefing"];

    private static readonly string?[] PickerDetails =
        ["MISSION_00_OLD_BRIEF", "Guard_A00_F · Floating", "Boss_A00_W · Windowed", "Floating", null, null];

    private static readonly int[] Orders = [1, 2, 3, 4, 5, 6];

    private static readonly string[] GuardLabels = ["1", "3", "4", "6"];

    private static readonly string[] SlotSixLabels =
        ["Mission", "Speech file", "Speech node", "Mode", "Row", "Key", "Line from", "Voice", "Event posted"];

    private static readonly string[] GuardReaches =
    [
        "Random Speech of Guard (entity slot 3): barked while it idles",
        "Set as the Click Speech of Guard by trigger 1 \"Boss answers\", when Speech Occured: Boss_A00_W"
    ];

    private static readonly string[] BossReaches =
    [
        "Click Speech of Boss (entity slot 2): played when the player talks to it",
        "Force Speech by trigger 2 \"Force boss\", unit Boss: played for the first of its units that speaks; its " +
        "stored blocking changes nothing, as Force Speech never waits"
    ];

    private static readonly string[] TalkReaches =
    [
        "Random Speech of Idler (entity slot 2): never played, as an idle unit barks Floating nodes only",
        "Click Speech of Talker (entity slot 3): played when the player talks to it",
        "Set as the Random Speech of Setter by trigger 1 \"Answer\", when Speech Occured: E1 (never played: an idle " +
        "unit barks Floating nodes only); the trigger also tests: Variable Check",
        "Force Speech by trigger 1 \"Answer\", unit Talker: played for the first of its units that speaks; its " +
        "stored blocking changes nothing, as Force Speech never waits"
    ];

    private static readonly string[] ShiftLabels = ["1", "2", "3"];

    /// <summary>
    ///     The mission with speech is one quest node "test", its editor id the mounted path; the quiet mission (no
    ///     node, no text, no briefing) is left out though it is mounted. Its topics: the briefing, the three nodes in
    ///     stored order, the world texts, the debrief texts; their picker details the briefing's key and each node's
    ///     mode; the ids in build order. Near misses: the quiet mission shown, the nodes by name (Boss first).
    /// </summary>
    [Fact]
    public void AMissionIsAQuestNodeOfItsSpeech()
    {
        var view = T.View();
        var node = Assert.Single(view.Tree.QuestTrees.Values);

        Assert.Equal(0xFF000001u, node.QuestFormId);
        Assert.Equal("test", node.QuestName);
        Assert.Equal(MissionPath, view.Names.GetEditorId(node.QuestFormId));
        Assert.Equal(Titles, node.Topics.Select(static topic => topic.TopicName));
        Assert.Equal(Titles, node.Topics.Select(static topic => topic.Topic!.FullName));
        Assert.Equal(PickerDetails, node.Topics.Select(static topic => PickerTopicKind.For(topic.Topic, false).Detail));
        Assert.Equal(PickerDetails, node.Topics.Select(static topic => PickerTopicKind.For(topic.Topic, true).Detail));
        var guard = node.Topics[1];
        Assert.Equal("Guard_A00_F", guard.Topic!.EditorId);
        Assert.Equal("Floating", PickerTopicKind.For(guard.Topic, false, showEditorIds: true).Detail);
        Assert.Equal(Orders, node.Topics.Select(static topic => topic.Topic!.Classic!.Order));
        Assert.Equal(0xFF000002u, node.Topics[0].TopicFormId);
        Assert.Equal(new TacticsDialogueCounts(1, 6, 9, 3), view.Counts);
        Assert.Equal(new TacticsSpeechCounts(2, 1, 3, 2, 1, 5, 4, 1, 1, 1, 1, 1, 1, 1), view.Install.Counts);
    }

    /// <summary>
    ///     A node's rows are its slots with a key but the editor's None no file defines (slots 1, 3, 4, 6 of
    ///     Guard_A00_F; the None and the empty key are left out): the game picks one of the three with a line, so the
    ///     count line says so. T_Missing's row shows no line and says it is never chosen. T_Guard_A01 shows
    ///     generic_mission.txt's line, the first definition. Near misses: six rows, "4 lines", the mission's refused
    ///     copy, the raw \n.
    /// </summary>
    [Fact]
    public void TheGamePicksOneRowAmongTheRowsWithALine()
    {
        var guard = T.Topic(T.View(), "Guard_A00_F");
        var rows = guard.InfoChain.Select(static row => row.Info).ToList();
        var lines = rows.Select(static row => (TacticsLineDetail)row.Classic!).ToList();

        Assert.Equal(GuardLabels, lines.Select(static line => line.Label));
        Assert.Equal("Halt!", Assert.Single(rows[0].Responses).Text);
        Assert.Empty(rows[1].Responses);
        Assert.Equal("The speech files give T_Missing no line: the game never chooses this row.",
            lines[1].Note(T.Strings));
        Assert.Equal("Generic wins.", Assert.Single(rows[2].Responses).Text);
        Assert.Equal("Stop right\nthere.", Assert.Single(rows[3].Responses).Text);
        Assert.Null(lines[0].Note(T.Strings));
        Assert.Equal("3 lines, one chosen at random", ClassicDialogueLine.CountLineOf(rows, T.Strings));
        Assert.StartsWith("Floating, as BOS.exe plays it: one row chosen at random among the rows whose key has a line",
            lines[0].OrderNote(T.Strings), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The event a row posts is slot j's (VERIFY 2): T_Guard_A00 (j 0) posts E1, which trigger 3 answers;
    ///     T_Guard_A01 (j 1) posts the default (slot 1's event is empty), the same as its own slot would; T_Guard_A02
    ///     (j 2) posts E3, slot 3's, and its Details say so and name its own E6. A row never chosen has no end line.
    ///     Near misses: E6 for T_Guard_A02, no shift words, an end line on T_Missing.
    /// </summary>
    [Fact]
    public void TheEventARowPostsIsSlotJs()
    {
        var guard = T.Topic(T.View(), "Guard_A00_F");
        var lines = guard.InfoChain.Select(static row => (TacticsLineDetail)row.Info.Classic!).ToList();

        Assert.Equal("When chosen, it posts the event E1, which trigger 3 \"Win\" answers.",
            lines[0].EndLine(T.Strings));
        Assert.Null(lines[1].EndLine(T.Strings));
        Assert.Equal("When chosen, it posts the event E_Default; no trigger of this mission answers it.",
            lines[2].EndLine(T.Strings));
        Assert.Equal("When chosen, it posts the event E3; no trigger of this mission answers it.",
            lines[3].EndLine(T.Strings));
        Assert.Equal("E_Default", Value(lines[2].Details(), "Event posted"));
        var slotSix = lines[3].Details();
        Assert.Equal(SlotSixLabels, slotSix.Select(static row => row.Label));
        Assert.Equal("E3: the game reads the event of row 3 (this row's place among the rows with a line), not of " +
                     "row 6, which holds E6", Value(slotSix, "Event posted"));
        Assert.Equal("Random 6", Value(slotSix, "Row"));
        Assert.Equal("locale/game/generic_mission.txt", Value(lines[2].Details(), "Line from"));
        Assert.Equal("trigger 3 \"Win\": 3 other actions", Value(lines[0].Details(), "Answered by"));
    }

    /// <summary>
    ///     Windowed against Floating: the Windowed row names its voice file as the game builds it (the mount holds it
    ///     in another case) and the language filter's file; a Floating row is never voiced, and one with an mp3 beside
    ///     it says the game never plays it. Their order notes differ; the Windowed one names the key's voice file.
    ///     Near misses: a Floating row voiced, the stored case, "the unit's voice file".
    /// </summary>
    [Fact]
    public void WindowedRowsAreVoicedAndFloatingRowsNever()
    {
        var view = T.View();
        var boss = (TacticsLineDetail)T.Topic(view, "Boss_A00_W").InfoChain[0].Info.Classic!;
        var guard = T.Topic(view, "Guard_A00_F").InfoChain.Select(static row => (TacticsLineDetail)row.Info.Classic!)
            .ToList();

        Assert.Equal(Folder + "T_Boss_A00_W.mp3", Value(boss.Details(), "Voice"));
        Assert.Equal(Folder + "T_Boss_A00_Wclean.mp3", Value(boss.Details(), "With the language filter"));
        Assert.Equal("Windowed", Value(boss.Details(), "Mode"));
        Assert.StartsWith("Windowed, as BOS.exe plays it:", boss.OrderNote(T.Strings), StringComparison.Ordinal);
        Assert.Contains("with its key's voice file (the key and .mp3, in the speech file's folder)",
            boss.OrderNote(T.Strings), StringComparison.Ordinal);
        Assert.Equal("1 line", boss.CountLine([boss], T.Strings));
        Assert.Equal("When chosen, it posts the event Boss_A00_W, which trigger 1 \"Boss answers\" answers.",
            boss.EndLine(T.Strings));
        Assert.Equal("trigger 1 \"Boss answers\": Set Click Speech of Guard to Guard_A00_F; 1 other action",
            Value(boss.Details(), "Answered by"));
        Assert.Equal("none: a Floating line is never voiced (" + Folder + "T_Guard_A00.mp3 lies beside it, never " +
                     "played)", Value(guard[0].Details(), "Voice"));
        Assert.Equal("none: a Floating line is never voiced", Value(guard[2].Details(), "Voice"));
        Assert.DoesNotContain(guard[0].Details(), static row => row.Label == "With the language filter");
    }

    /// <summary>
    ///     How a node is reached is data in its Details, one row each: Guard's Random Speech and the Set Click Speech
    ///     trigger 1 makes after Speech Occured Boss_A00_W; Boss's Click Speech and trigger 2's Force Speech (Windowed:
    ///     the first unit that speaks; its stored blocking changes nothing); Empty_F reached by nothing, its speaker
    ///     its own name, its second text that the mission names no unit that plays it. The unit whose Click Speech is
    ///     the editor's None reaches nothing. Each speaker is the unit the mission names. Near misses: the None unit
    ///     (slot 4) listed, a speaker "CORE_guard", the second text "no unit is named for this node".
    /// </summary>
    [Fact]
    public void HowANodeIsReachedIsData()
    {
        var view = T.View();
        var guard = T.Topic(view, "Guard_A00_F");
        var boss = T.Topic(view, "Boss_A00_W");
        var empty = T.Topic(view, "Empty_F");

        var guardDetails = guard.Topic!.Classic!.StepDetails();
        Assert.Equal(GuardReaches, Values(guardDetails, "Reached by"));
        Assert.Equal(BossReaches, Values(boss.Topic!.Classic!.StepDetails(), "Reached by"));
        Assert.Equal("nothing in this mission names this node (a unit's template may; templates are not read here)",
            Value(empty.Topic!.Classic!.StepDetails(), "Reached by"));
        Assert.Equal("4 rows: 3 with a line, 1 without", Value(guardDetails, "Rows"));
        Assert.Equal("E_Default", Value(guardDetails, "Default event"));
        Assert.Equal("Guard", Speaker(view, guard));
        Assert.Equal("Boss", Speaker(view, boss));
        Assert.Equal("Empty_F", Speaker(view, empty));
        Assert.Equal("test", view.SpeakerDetail(guard.InfoChain[0].Info.SpeakerFormId!.Value));
        Assert.Equal("test; the mission names no unit that plays this node",
            view.SpeakerDetail(empty.InfoChain[0].Info.SpeakerFormId!.Value));
        var emptyRow = (TacticsLineDetail)Assert.Single(empty.InfoChain).Info.Classic!;
        Assert.Equal("No row of this node names a key: the game plays nothing.", emptyRow.Note(T.Strings));
        Assert.Equal("No row has a line: the game plays nothing", emptyRow.CountLine([emptyRow], T.Strings));
    }

    /// <summary>
    ///     The fixed texts: the briefing is the first key in key order holding MISSION_ and _BRIEF
    ///     (MISSION_00_OLD_BRIEF, though MISSION_01_BRIEF comes first in the file), its voice the speech file's stem
    ///     with _BRIEF.mp3; the world text its line, title, voice and trigger; the debrief text its position and no
    ///     voice. Their speaker words name the window. Their order notes say the voice file's stem, and that the lists
    ///     are in stored trigger and action order, the game's showing order not read. Near misses: "Your orders.", a
    ///     debrief voice, "the speech file's name with _BRIEF.mp3", the lists said to be in the game's order.
    /// </summary>
    [Fact]
    public void TheBriefingWorldTextsAndDebriefsAreFixedEntries()
    {
        var view = T.View();
        var briefing = T.Topic(view, "Briefing").InfoChain[0];
        var worldText = T.Topic(view, "World texts").InfoChain[0];
        var debrief = T.Topic(view, "Debriefing").InfoChain[0];
        var briefingLine = (TacticsLineDetail)briefing.Info.Classic!;
        var worldLine = (TacticsLineDetail)worldText.Info.Classic!;
        var debriefLine = (TacticsLineDetail)debrief.Info.Classic!;

        Assert.Equal("An older briefing.", Assert.Single(briefing.Info.Responses).Text);
        Assert.Equal(Folder + "Test Speech_BRIEF.mp3", Value(briefingLine.Details(), "Voice"));
        Assert.Equal("Mission briefing", briefingLine.SpeakerWords(null, static _ => "", T.Strings));
        Assert.Equal("Read after the mission loads", briefingLine.CountLine([briefingLine], T.Strings));
        Assert.Equal("You won.", Assert.Single(worldText.Info.Responses).Text);
        Assert.Equal("Victory", Value(worldLine.Details(), "Title"));
        Assert.Equal(Folder + "T_Win.mp3", Value(worldLine.Details(), "Voice"));
        Assert.Equal("trigger 3 \"Win\"", Value(worldLine.Details(), "Trigger"));
        Assert.Equal("1 world text, shown by its trigger", worldLine.CountLine([worldLine], T.Strings));
        Assert.Equal("Well done.", Assert.Single(debrief.Info.Responses).Text);
        Assert.Equal("1", Value(debriefLine.Details(), "Position"));
        Assert.Equal("none: the debriefing window plays no voice", Value(debriefLine.Details(), "Voice"));
        Assert.Equal("Debriefing window", debriefLine.SpeakerWords(null, static _ => "", T.Strings));
        Assert.EndsWith("its voice file is the speech file's stem followed by _BRIEF.mp3, in the same folder " +
                        "(MIS_01_Speech_BRIEF.mp3 for MIS_01_Speech.txt).", briefingLine.OrderNote(T.Strings),
            StringComparison.Ordinal);
        Assert.StartsWith("Each Display World Text action of the mission's triggers, listed in stored trigger and " +
                          "action order (the game shows each when its trigger fires, an order not read here):",
            worldLine.OrderNote(T.Strings), StringComparison.Ordinal);
        Assert.Contains("whether the debriefing window orders its lines by that firing order or by each action's " +
                        "stored Position is not read.", debriefLine.OrderNote(T.Strings), StringComparison.Ordinal);
        Assert.Null(debrief.Info.SpeakerFormId);
    }

    /// <summary>
    ///     The game offers no choice: no topic is the player's line (DialogueStepRules.PlayerSpeaks false for Fallout
    ///     Tactics, not "not read"), no row offers a reply, no row holds a condition, no topic draws choice words, and
    ///     the view adds nothing outside its lists. Near misses: null from PlayerSpeaks, a reply button.
    /// </summary>
    [Fact]
    public void TheGameOffersNoChoice()
    {
        var view = T.View();
        var topics = Assert.Single(view.Tree.QuestTrees.Values).Topics;
        var index = new Dictionary<uint, TopicDialogueNode>();
        view.AddTo(index);

        Assert.All(topics, static topic =>
            Assert.False(DialogueStepRules.PlayerSpeaks(topic, BethesdaGame.FalloutTactics)));
        Assert.All(topics.SelectMany(static topic => topic.InfoChain), static row =>
        {
            Assert.Empty(row.ChoiceTopics);
            Assert.Empty(row.Info.Classic!.Conditions().Lines);
        });
        Assert.All(topics, topic =>
            Assert.Null(topic.Topic!.Classic!.ChoiceWords(topic, topic.InfoChain[0], T.Strings)));
        Assert.Empty(index);
    }

    /// <summary>
    ///     A Random Speech or a Set Random Speech naming a node that is not Floating is a reach the game never plays
    ///     (an idle unit barks Floating nodes only): its row stays in the Details, saying so, and its unit is no
    ///     speaker. The Windowed Talk_W of the second install is said by Talker (its Click Speech, the Force Speech),
    ///     not by Idler (Random Speech) or Setter (Set Random Speech); all four reaches stay rows. Guard_A00_F,
    ///     Floating, keeps its Random Speech speaker (HowANodeIsReachedIsData). Near misses: the speaker "Idler,
    ///     Talker, Setter", Idler's or Setter's row dropped, Setter's row without "never played".
    /// </summary>
    [Fact]
    public void ARandomSpeechNamesASpeakerOnlyOnAFloatingNode()
    {
        var view = T.OddView();
        var talk = T.Topic(view, "Talk_W");

        Assert.Equal("Talker", Speaker(view, talk));
        Assert.Equal("odd", view.SpeakerDetail(talk.InfoChain[0].Info.SpeakerFormId!.Value));
        Assert.Equal(TalkReaches, Values(talk.Topic!.Classic!.StepDetails(), "Reached by"));
    }

    /// <summary>
    ///     A trigger's conditions other than Speech Occured are said where its event is read, so the event alone does
    ///     not read as firing it: trigger 1 of the second install answers E1 and also tests a Variable Check, in the
    ///     Answered-by row of S_A (which posts E1) as in the Set Random Speech reach row (TalkReaches). The end line
    ///     still names the trigger alone; a trigger with no other condition reads as before (the first install's
    ///     Answered-by rows). Near misses: the row without "the trigger also tests", Speech Occured listed there.
    /// </summary>
    [Fact]
    public void ATriggersOtherConditionsAreSaid()
    {
        var shifted = (TacticsLineDetail)T.Topic(T.OddView(), "Shift_F").InfoChain[1].Info.Classic!;

        Assert.Equal("trigger 1 \"Answer\": Set Random Speech of Setter to Talk_W; Force Speech of Talker: Talk_W; " +
                     "the trigger also tests: Variable Check", Value(shifted.Details(), "Answered by"));
        Assert.Equal("When chosen, it posts the event E1, which trigger 1 \"Answer\" answers.",
            shifted.EndLine(T.Strings));
    }

    /// <summary>
    ///     The slot j words name the row's own STORED event: S_A, in slot 2 and the first row with a line, posts E1
    ///     (slot 1's); its own slot holds no event, so the words say it holds none, not the default (E_Default) an
    ///     empty slot falls back to. Near miss: "which holds E_Default".
    /// </summary>
    [Fact]
    public void TheShiftWordsNameTheRowsStoredEvent()
    {
        var shifted = (TacticsLineDetail)T.Topic(T.OddView(), "Shift_F").InfoChain[1].Info.Classic!;

        Assert.Equal("E1: the game reads the event of row 1 (this row's place among the rows with a line), not of " +
                     "row 2, which holds none", Value(shifted.Details(), "Event posted"));
    }

    /// <summary>
    ///     A key a speech file defines with an EMPTY line is never chosen, and its note says the line is empty (its
    ///     "Line from" row names that file); a key no file defines has no line. Shift_F shows rows 1 to 3 and picks
    ///     among one. Near misses: "no line" for S_Empty, S_Empty's row dropped, "2 lines".
    /// </summary>
    [Fact]
    public void AKeyDefinedEmptyHasAnEmptyLine()
    {
        var topic = T.Topic(T.OddView(), "Shift_F");
        Assert.Equal("Shifted.", topic.TopicName);
        var rows = topic.InfoChain.Select(static row => (TacticsLineDetail)row.Info.Classic!)
            .ToList();

        Assert.Equal(ShiftLabels, rows.Select(static row => row.Label));
        Assert.Equal("The speech files give S_Missing no line: the game never chooses this row.",
            rows[0].Note(T.Strings));
        Assert.Equal("The speech files give S_Empty an empty line: the game never chooses this row.",
            rows[2].Note(T.Strings));
        Assert.Equal(T.OddSpeechFile, Value(rows[2].Details(), "Line from"));
        Assert.Equal("1 line", rows[1].CountLine(rows, T.Strings));
    }

    /// <summary>
    ///     A node as stored, though no retail node is one: Odd_X is version 1 (no default event is stored, so its row
    ///     posts none) and holds mode byte 2, which no play path is read for: the mode word "mode 2", the note saying
    ///     so, no voice row; nothing names it, so its speaker is its own name. Near misses: "Floating", a voice row,
    ///     an event read past the node's rows.
    /// </summary>
    [Fact]
    public void AnOddModeAndAVersionOneNodeShowAsStored()
    {
        var view = T.OddView();
        var odd = T.Topic(view, "Odd_X");
        var row = (TacticsLineDetail)Assert.Single(odd.InfoChain).Info.Classic!;

        var oddTopic = odd.Topic!.Classic!;
        Assert.Equal("mode 2", oddTopic.PickerDetail());
        Assert.Equal("mode 2", Value(row.Details(), "Mode"));
        Assert.Equal("This node's mode byte is neither 0 (Floating) nor 1 (Windowed): which way the game plays it " +
                     "is not read.", row.OrderNote(T.Strings));
        Assert.Equal("When chosen, it posts no event.", row.EndLine(T.Strings));
        Assert.Equal("none", Value(oddTopic.StepDetails(), "Default event"));
        Assert.DoesNotContain(row.Details(), static detail => detail.Label == "Voice");
        Assert.Equal("Odd_X", Speaker(view, odd));
        Assert.Equal("odd; the mission names no unit that plays this node",
            view.SpeakerDetail(odd.InfoChain[0].Info.SpeakerFormId!.Value));
    }

    /// <summary>
    ///     The Details link the records the Records tab holds: the mission row to the TMIS record TacticsRecordSource
    ///     makes over the same mount, an answering trigger to its TTRG record. Near miss: no link (0).
    /// </summary>
    [Fact]
    public void TheDetailsLinkTheMissionAndTriggerRecords()
    {
        var records = new RecordCollection { Game = BethesdaGame.FalloutTactics };
        using (var files = T.Files())
        {
            TacticsRecordSource.Populate(files, records, TestContext.Current.CancellationToken);
        }

        var mission = records.GenericRecords.Single(static record =>
            record.RecordType == TacticsRecordSource.MissionRecordType &&
            Equals(record.Fields["Path"], MissionPath));
        var trigger = records.GenericRecords.Single(static record =>
            record.RecordType == TacticsTriggerRecords.RecordType && Equals(record.Fields["Name"], "Boss answers"));
        var boss = (TacticsLineDetail)T.Topic(T.View(), "Boss_A00_W").InfoChain[0].Info.Classic!;
        var details = boss.Details();

        Assert.Equal(mission.FormId, details.Single(static row => row.Label == "Mission").LinkFormId);
        Assert.Equal(trigger.FormId, details.Single(static row => row.Label == "Answered by").LinkFormId);
    }

    private static string? Value(List<DialogueRecordDetailBuilder.DetailRow> rows, string label)
    {
        return rows.Single(row => row.Label == label).Value;
    }

    private static List<string> Values(List<DialogueRecordDetailBuilder.DetailRow> rows, string label)
    {
        return [.. rows.Where(row => row.Label == label).Select(static row => row.Value ?? string.Empty)];
    }

    private static string? Speaker(TacticsDialogueView view, TopicDialogueNode topic)
    {
        return view.Names.GetDisplayName(topic.InfoChain[0].Info.SpeakerFormId!.Value);
    }
}
