using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;
using B = BethesdaMultitool.Tests.Core.Formats.Battlespire.BattlespireDialogueFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     A Battlespire install's conversations in the Dialogue tab (BS-TALK-VIEW-2, BattlespireDialogueView) over the
///     fixture install of <see cref="BattlespireDialogueFixtures" />: one quest node per conversation named by its
///     table's title and its prefix, its start list first and its steps in walk order, one reply topic per reply line,
///     the view ids in build order, and every Dialogue pane answered through the classic seam, the game's defects shown
///     as the game behaves. Every expected value was worked by hand from the model's rules (the conversation tests' walk
///     of the same two files) and the words of the staged resw keys.
/// </summary>
public sealed class BattlespireDialogueViewTests
{
    private const string HangNote =
        "The game never finishes drawing this step: the line above it is empty, so its walk for replies returns to " +
        "this line forever.";

    private const string EndNote =
        "The conversation ends: the game shows \"Conversation is done. Click exit to continue.\"";

    private const string StepOrder =
        "As GAME.EXE draws a step: its NPC line, then as replies the lines around it whose Replycode has the code's " +
        "fourth and fifth characters (A1 for SK1A11), in table order. A reply is offered when its three checks are " +
        "true; its Details say what a click on it does.";

    private const string StartOrder =
        "In the game's order. The first talkcheck line whose condition is true chooses; else the talktable row of " +
        "the talker kind's counter (First, Second, Third, Fourth +; always First for a talker that is no monster), " +
        "counted per monster kind and reset when the level is left; a row reading GotoRandom takes the range row " +
        "that holds a random number from 1 to 100. A start whose line opens with [ shows a status message and opens " +
        "no conversation.";

    private const string RandomOrder =
        "The game picks a number from 1 to 100 and takes the first entry whose range holds it.";

    private const string WalkHang =
        "The line above this step is empty: the walk for its replies steps back onto this line forever, so the game " +
        "hangs on its first draw and offers nothing.";

    /// <summary>A talkcheck file of one line, its first two lines the fixture's: TRUE opens SK1A11.</summary>
    private const string OneLineCheck =
        "\tRandom Talk Tables\t\t\r\n\t\t\t\r\n\ttalkcheck\t\t\r\n\tTRUE\tSK1A11\t\r\n\t\t\t\r\n";

    /// <summary>A table whose SK1A11 offers SK1A1A, then a reply row with no Replycode (line 4).</summary>
    private const string NoCodeTable =
        "\t\tTester\t\r\n" +
        "\tSaycode\tNPC SAY\tReplycode\tCHECK1\tCHECK2\tCHECK3\tPC REPLY\tGoTo\tDO THIS ACTION\tSET1\tSET2\tSET3\r\n" +
        "\tSK1A11\tHello.\tSK1A1A\tTRUE\t\t\tYes.\tEND\tDROPREADYWEAPON\t\t\t\r\n" +
        "\t\t\t\tTRUE\t\t\tLost reply.\tEND\tDROPREADYWEAPON\t\t\t\r\n";

    /// <summary>A table whose SK1A11 offers SK1A1A when cogpage is set, which the level's object 450 sets.</summary>
    private const string CogpageTable =
        "\t\tTester\t\r\n" +
        "\tSaycode\tNPC SAY\tReplycode\tCHECK1\tCHECK2\tCHECK3\tPC REPLY\tGoTo\tDO THIS ACTION\tSET1\tSET2\tSET3\r\n" +
        "\tSK1A11\tHello.\tSK1A1A\t&cogpage\t\t\tYes.\tEND\tDROPREADYWEAPON\t\t\t\r\n";

    private static readonly Dictionary<uint, bool> SkelServeFixed =
        new() { [BattlespireTalkText.Hash("SkelServe")] = false };

    private static readonly Dictionary<uint, bool> JournalFixed = new()
    {
        [BattlespireTalkText.Hash("SkelServe")] = false,
        [BattlespireTalkText.Hash("Journal")] = false
    };

    private static readonly Dictionary<uint, bool> CalmFixed = new()
    {
        [BattlespireTalkText.Hash("SkelServe")] = false,
        [BattlespireTalkText.Hash("Calm")] = false
    };

    private static readonly string[] PickerTitles =
        ["Conversation starts", "Hang here.", "What?", "Drop it!", "Drop it now!"];

    private static readonly string[] StartLines =
    [
        "Hang here.", "What?", "Drop it!", "It hisses.",
        "No line of the table holds SK1A99: the game's search runs past the end of the table.", "Drop it now!",
        "What?"
    ];

    private static readonly string?[] StartShorts =
    [
        "When: never (the game reads no flag in \"SKNoTalk\")", "When: Mad is set",
        "When: first talk", "When: second talk", "When: third talk", "When: random 01-40 (40 in 100)",
        "When: random 41-00 (60 in 100)"
    ];

    private static readonly string[] SharedReplies = ["SK1A1A", "SK1A1B", "SK1A1C"];

    private static readonly string[] StepLabels =
        ["Talker", "Talk animation", "Talk table", "Saycode", "Voice", "Replies offered"];

    private static readonly string[] ReplyLabels =
    [
        "Talker", "Talk table", "Reply", "CHECK1", "How the game reads a condition", "Flag", "SET1", "DO THIS ACTION",
        "Verb", "GoTo", "Never read"
    ];

    private static readonly string[] MissingStartLabels =
        ["Talker", "Talk animation", "Talkcheck file", "Start", "Opens"];

    /// <summary>
    ///     One conversation, one quest node "Scamp Oathkin (SK1)" (the table's title; the prefix alone, as SK1B serves both
    ///     sexes) with one speaker of the title's name and the prefix as its second text; the talkcheck file is the
    ///     node's editor id. Its topics: the start list, then SK1A31, SK1A21, SK1A11, SK1A12 by the walk, each titled by
    ///     its NPC line; the picker keeps that order. Near misses: the steps by name ("Drop it!" first), the title read
    ///     to the next line, a node per sex.
    /// </summary>
    [Fact]
    public void ATalkerIsAQuestNodeOfItsStartsThenItsSteps()
    {
        var view = B.View();
        var talker = Assert.Single(view.Talkers);
        var node = B.Node(view);

        Assert.Equal("Scamp Oathkin (SK1)", node.QuestName);
        Assert.Equal("Scamp Oathkin (SK1)", view.Names.GetDisplayName(talker.QuestFormId));
        Assert.Equal("SK1B.TXT", view.Names.GetEditorId(talker.QuestFormId));
        Assert.Equal("Scamp Oathkin", view.Names.GetDisplayName(talker.SpeakerFormId));
        Assert.Equal("SK1", view.SpeakerDetail(talker.SpeakerFormId));
        Assert.Equal(PickerTitles, node.Topics.Select(static topic => topic.TopicName));
        Assert.Equal(PickerTitles,
            DialogueQuestTopicIndex.InPickerOrder(node.Topics.AsEnumerable().Reverse(), static topic => topic)
                .Select(static topic => topic.TopicName));
        Assert.Equal(new BattlespireDialogueCounts(1, 7, 4, 4, 15), view.Counts);
    }

    /// <summary>
    ///     The view ids run from 0xFF000001 in build order: the node and its speaker, the start list, the four steps,
    ///     their rows, the seven starts, then each reply in the order the steps first offer it with its own rows (SK1A2A
    ///     and its end, SK1A1A and its end, SK1A1B, SK1A1C and its two random entries); two builds give the same ids, and
    ///     the BTXT links are the files' places in TXT.BSA. Near miss: a reply per offer (SK1A12's three again).
    /// </summary>
    [Fact]
    public void IdsAreViewIdsInBuildOrderAndTheSameOnEveryBuild()
    {
        var view = B.View();
        var again = B.View();
        var talker = Assert.Single(view.Talkers);

        Assert.Equal((0xFF000001u, 0xFF000002u), (talker.QuestFormId, talker.SpeakerFormId));
        Assert.Equal(0xFF000003u, B.Node(view).Topics[0].TopicFormId);
        Assert.Equal(0xFF000004u, B.Step(view, "SK1A31").TopicFormId);
        Assert.Equal(0xFF000009u, B.Step(view, "SK1A21").InfoChain[0].Info.FormId);
        Assert.Equal(0xFF00000Cu, B.Node(view).Topics[0].InfoChain[0].Info.FormId);
        Assert.Equal(0xFF000013u, B.Reply(view, "SK1A2A").TopicFormId);
        Assert.Equal(0xFF000017u, B.Reply(view, "SK1A1B").TopicFormId);
        Assert.Equal(0xFF00001Au, B.Reply(view, "SK1A1C").InfoChain[1].Info.FormId);
        Assert.Equal((0x21000001u, 0x21000000u), (talker.TableRecordFormId, talker.CheckRecordFormId));
        Assert.Equal(B.Reply(view, "SK1A1C").InfoChain[1].Info.FormId,
            B.Reply(again, "SK1A1C").InfoChain[1].Info.FormId);
        Assert.Equal(4, view.ExtraTopics.Count);
    }

    /// <summary>
    ///     The start list's rows in the game's order, each the line its start opens by the talker, its condition in short
    ///     words: the bare-word talkcheck line never chosen, the second's Mad (Calm has no writer, so NOT &amp;Calm is
    ///     always true and drops out), the counter's First to Third, the
    ///     two random rows; the status start says its message with a note, the missing code a note in place of text, the
    ///     hang a note beside its line; "7 ways to start", the game's order note alone (each start holds one line, in
    ///     words: the short form's rule does not fit it). Near misses: the bare word read as a flag, the status start
    ///     shown as a conversation, the second "What?" not marked as the same words as row 2, the order note followed
    ///     by the short form's rule (Dialogue_Short_Note, look 119's T1).
    /// </summary>
    [Fact]
    public void TheStartListIsTheGamesOrderWithItsConditions()
    {
        var view = B.View();
        var talker = Assert.Single(view.Talkers);
        var starts = B.Node(view).Topics[0];

        var plan = Plan(starts, talker);

        Assert.Equal(StartLines, plan.Rows.Select(static row => row.LineText));
        Assert.Equal(StartShorts, plan.Rows.Select(static row => row.ShortText));
        Assert.All(plan.Rows, static row => Assert.Equal("Scamp Oathkin", row.Speaker));
        Assert.Equal("7", plan.Rows[6].NumberText);
        Assert.Equal(HangNote, plan.Rows[0].TextNote);
        Assert.Equal("A status message: the game shows it and opens no conversation.", plan.Rows[3].TextNote);
        Assert.Null(plan.Rows[1].TextNote);
        Assert.Equal("2", plan.Rows[6].SameWordsAsText);
        Assert.Equal("7 ways to start", plan.CountText);
        Assert.Equal(StartOrder, plan.InfoNote);
        Assert.Equal(SharedReplies, starts.InfoChain[2].ChoiceTopics.Select(static topic => topic.Topic!.EditorId));
        Assert.Empty(starts.InfoChain[3].ChoiceTopics);
    }

    /// <summary>
    ///     A step is its NPC line, "1 line", the step order note; SK1A11 and SK1A12 offer one set of reply topics (the
    ///     same three objects), SK1A21 its one, SK1A31 none (its drawing never ends: the note, no end line). Each reply's
    ///     button words: none needed for always shown replies but where the GoTo is no step ("ends the conversation"),
    ///     the flag a CHECK reads ("When: Mad is set"), never shown for a bare word, with its random GoTo. Near misses:
    ///     "When: always" drawn up front, the bare word read as a flag, the shared replies made twice.
    /// </summary>
    [Fact]
    public void AStepOffersItsRepliesWithTheirWords()
    {
        var view = B.View();
        var talker = Assert.Single(view.Talkers);
        var dropIt = B.Step(view, "SK1A11");
        var dropItNow = B.Step(view, "SK1A12");
        var row = dropIt.InfoChain[0];

        var plan = Plan(dropIt, talker);

        Assert.Equal(("1", "Drop it!"), (Assert.Single(plan.Rows).NumberText, plan.Rows[0].LineText));
        Assert.Equal("1 line", plan.CountText);
        Assert.Equal(StepOrder, plan.InfoNote);
        Assert.Equal(SharedReplies, row.ChoiceTopics.Select(static topic => topic.Topic!.EditorId));
        Assert.All(row.ChoiceTopics.Zip(dropItNow.InfoChain[0].ChoiceTopics),
            static pair => Assert.Same(pair.First, pair.Second));
        Assert.Equal("ends the conversation", Words(B.Reply(view, "SK1A1A"), row));
        Assert.Equal("When: Mad is set", Words(B.Reply(view, "SK1A1B"), row));
        Assert.Equal("Never shown (the game reads no flag in \"PCFemale\"), leads to one of 2 lines at random",
            Words(B.Reply(view, "SK1A1C"), row));
        var hang = B.Step(view, "SK1A31").InfoChain[0];
        Assert.Empty(hang.ChoiceTopics);
        Assert.Equal(HangNote, hang.Info.Classic!.Note(B.Strings));
        Assert.Null(hang.Info.Classic.EndLine(B.Strings));
    }

    /// <summary>
    ///     What a reply leads to: SK1A1B's GoTo names SK1A21, so its topic holds SK1A21's own row list (one object);
    ///     SK1A1A's END a row of its own, the game's "Conversation is done" in its note, no count line; SK1A1C's random
    ///     GoTo one row per entry in try order, each the line its code names with its range, "2 lines, one chosen at
    ///     random" with the random order note alone. The reply is the player's line; a step and the start list are not.
    ///     Near misses: a copy of SK1A21's rows, the random entries as one row, the short form's rule after the order
    ///     note (each entry holds one line, its range).
    /// </summary>
    [Fact]
    public void AReplyLeadsWhereItsGoToSays()
    {
        var view = B.View();
        var talker = Assert.Single(view.Talkers);
        var no = B.Reply(view, "SK1A1B");
        var fine = B.Reply(view, "SK1A1A");
        var maybe = B.Reply(view, "SK1A1C");

        var end = Plan(fine, talker);
        var random = Plan(maybe, talker);

        Assert.Same(B.Step(view, "SK1A21").InfoChain, no.InfoChain);
        Assert.Equal(("1", EndNote), (Assert.Single(end.Rows).NumberText, end.Rows[0].LineText));
        Assert.StartsWith("The conversation ends: the game shows \"Conversation is done.", end.Rows[0].TextNote,
            StringComparison.Ordinal);
        Assert.Equal("", end.CountText);
        Assert.Equal(("What?", "Hang here."), (random.Rows[0].LineText, random.Rows[1].LineText));
        Assert.Equal(("When: random 01-50 (50 in 100)", "When: random 51-00 (50 in 100)"),
            (random.Rows[0].ShortText, random.Rows[1].ShortText));
        Assert.Equal("2 lines, one chosen at random", random.CountText);
        Assert.Equal(RandomOrder, random.InfoNote);
        Assert.Same(B.Step(view, "SK1A21").InfoChain[0].ChoiceTopics, maybe.InfoChain[0].ChoiceTopics);
        Assert.True(DialogueStepRules.PlayerSpeaks(no, BethesdaGame.Battlespire));
        Assert.False(DialogueStepRules.PlayerSpeaks(B.Step(view, "SK1A21"), BethesdaGame.Battlespire));
        Assert.False(DialogueStepRules.PlayerSpeaks(B.Node(view).Topics[0], BethesdaGame.Battlespire));
        Assert.Null(DialogueStepRules.PlayerSpeaks(no, BethesdaGame.Unknown));
        Assert.Null(DialogueStepRules.StepRecord(B.Step(view, "SK1A11").InfoChain[0].Info, B.Step(view, "SK1A11"), no,
            no.InfoChain));
    }

    /// <summary>
    ///     A reply's Details as a click reads it (SK1A1B): its line, CHECK1 as stored and read, how a condition reads,
    ///     its flag with its writer and the local rule, SET1 with the name never set, the action verb by verb, the GoTo,
    ///     SET2 never read; the table row links its BTXT. SK1A2A's action is read from line 8 (the SET1 cell's line) and
    ///     is no verb; SK1A1C's TELEPORT runs alone (its one-word argument swallows the AND, so "Summon VM_2" is never
    ///     run, and a row says so) and its GoTo lists the two entries. Near misses: SET1's second name set, the action
    ///     read from the reply's own cell (KILL), SUMMON run, the unrun rest left unsaid or said to follow no AND (look
    ///     119's T2: the cell shows one).
    /// </summary>
    [Fact]
    public void AReplysDetailsAreWhatAClickRuns()
    {
        var view = B.View();
        var row = B.Step(view, "SK1A11").InfoChain[0];

        var no = DialogueRecordDetailBuilder.BuildTopicDetailRows(B.Reply(view, "SK1A1B"), row, _ => "");
        var verse = DialogueRecordDetailBuilder.BuildTopicDetailRows(B.Reply(view, "SK1A2A"), row, _ => "");
        var maybe = DialogueRecordDetailBuilder.BuildTopicDetailRows(B.Reply(view, "SK1A1C"), row, _ => "");

        Assert.Equal(ReplyLabels, no.Select(static detail => detail.Label));
        Assert.Equal("SK1A1B, line 4", Value(no, "Reply"));
        Assert.Equal("&Mad: Mad is set", Value(no, "CHECK1"));
        Assert.Equal("Mad: set by SK1A1B (SK1T.TXT); local to this talker when not yet a global flag at its first " +
                     "conversation", Value(no, "Flag"));
        Assert.Equal("sets Mad, never set: Rude", Value(no, "SET1"));
        Assert.Equal("COMMAND: the talker's AI state becomes 4", Value(no, "Verb"));
        Assert.Equal("SK1A21", Value(no, "GoTo"));
        Assert.Equal("&Extra (the game never reads SET2 or SET3)", Value(no, "Never read"));
        Assert.Equal(0x21000001u, Assert.Single(no, static detail => detail.Label == "Talk table").LinkFormId);
        Assert.StartsWith("\"TRUE\", line 8, the game reads it from line 8", Value(verse, "DO THIS ACTION"),
            StringComparison.Ordinal);
        Assert.Equal("TRUE: no verb the game knows, so nothing happens", Value(verse, "Verb"));
        Assert.Equal("END: the conversation ends", Value(verse, "GoTo"));
        Assert.Equal("TELEPORT: the talker is hidden", Value(maybe, "Verb"));
        Assert.Equal("\"Summon VM_2\": the game's chain stops before it, so it never runs: no AND is left in front " +
                     "of it (the verb before it reads the word after its argument as its second number, even when " +
                     "that word is AND)",
            Value(maybe, "Never run"));
        Assert.Equal("PCFemale: never (the game reads no flag in \"PCFemale\")", Value(maybe, "CHECK1"));
        Assert.Equal("01-50: SK1A21 (50 in 100); 51-00: SK1A31 (50 in 100)", Value(maybe, "GoTo"));
    }

    /// <summary>
    ///     A step's Details: its talker's talk animation (SK, by the flat's prefix: BS-DIALOGUE-SPRITE), its table,
    ///     Saycode and line, voice and replies (SK1A11); SK1A21's line break losing
    ///     SK1A2B, which the table's rows hold under it; SK1A31's walk that never ends; the start list's files, local
    ///     flags and placed talker, the flat by its IDNB as Records names it ("flat 579", BS-TALK-WORDS); a missing
    ///     start's line in the talkcheck file and what it opens. Near misses: SK1A2B offered, a lost reply for SK1A11,
    ///     the missing start given a step, the level file's chunk tag ("L1.BS6 FLAD 579 (scamp)").
    /// </summary>
    [Fact]
    public void AStepsDetailsSayWhatTheGameReadsAndWhatItLoses()
    {
        var view = B.View();
        var starts = B.Node(view).Topics[0];

        var dropIt = DialogueRecordDetailBuilder.BuildRecordDetailRows(B.Step(view, "SK1A11").InfoChain[0].Info, null,
            _ => "", _ => "");
        var what = DialogueRecordDetailBuilder.BuildRecordDetailRows(B.Step(view, "SK1A21").InfoChain[0].Info, null,
            _ => "", _ => "");
        var hang = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(B.Step(view, "SK1A31").Topic!, _ => "");
        var list = DialogueRecordDetailBuilder.BuildDialTopicDetailRows(starts.Topic!, _ => "");
        var missing = DialogueRecordDetailBuilder.BuildRecordDetailRows(starts.InfoChain[4].Info, null, _ => "",
            _ => "");

        Assert.Equal(StepLabels, dropIt.Select(static detail => detail.Label));
        Assert.Equal("SK", Value(dropIt, "Talk animation"));
        Assert.Equal(("SK1A11, line 3", "SK1A11.WAV", "3"),
            (Value(dropIt, "Saycode"), Value(dropIt, "Voice"), Value(dropIt, "Replies offered")));
        Assert.Equal("SK1A2B: the table's rows hold them here, but a cell above them holds a line break and the " +
                     "game's walk for replies stops there", Value(what, "Never offered"));
        Assert.Equal(WalkHang, Value(hang, "As the game reads it"));
        Assert.Equal("SK1B.TXT", Value(list, "Talkcheck file"));
        Assert.StartsWith("SKNoTalk, Mad, NOT, Calm: each is local", Value(list, "Local flags"), StringComparison.Ordinal);
        Assert.Equal("L1.BS6 flat 579 (scamp)", Value(list, "Placed talkers"));
        Assert.Equal(MissingStartLabels, missing.Select(static detail => detail.Label));
        Assert.Equal("talktable row Third, line 10 of SK1B.TXT", Value(missing, "Start"));
        Assert.Equal("SK1A99: no line of the table holds it", Value(missing, "Opens"));
    }

    /// <summary>
    ///     The picker's words, the dialogue index and a step's end line: the start list shows its talkcheck file and a
    ///     step its Saycode; AddTo registers each reply and the rows only a reply holds; a step the game draws with no
    ///     reply says so, one whose walk reads past the table says that. Near misses: a reply's shared rows registered
    ///     under the reply, "No reply is offered here." for a walk that read past the file.
    /// </summary>
    [Fact]
    public void ThePickerTheIndexAndTheEndLine()
    {
        var view = B.View();
        var talker = Assert.Single(view.Talkers);
        var index = DialogueMetadataBuilder.BuildDialogueFormIdIndex(view.Tree);

        view.AddTo(index);

        Assert.Equal(new PickerTopicKind("SK1B.TXT", null), PickerTopicKind.For(B.Node(view).Topics[0].Topic, false));
        Assert.Equal(new PickerTopicKind("SK1A21", null), PickerTopicKind.For(B.Step(view, "SK1A21").Topic, true));
        Assert.Same(B.Reply(view, "SK1A1C"), index[0xFF00001Au]);
        Assert.Same(B.Reply(view, "SK1A2A"), index[0xFF000014u]);
        Assert.Same(B.Step(view, "SK1A21"), index[0xFF000009u]);
        Assert.Equal("No reply is offered here.", Line(talker, BattlespireTalkStepEnd.Normal).EndLine(B.Strings));
        Assert.Equal("The game reads past the end of the table here, so whether a reply follows is not known.",
            Line(talker, BattlespireTalkStepEnd.PastFile).EndLine(B.Strings));
    }

    /// <summary>
    ///     Where the player's sex opens another talkcheck file, each is a node of its own, the male player's first:
    ///     "Scamp Oathkin (SK1, male player)" and "... female player", their files' BTXT records by place. Near miss: one
    ///     node, or the second's name without its sex.
    /// </summary>
    [Fact]
    public void EachSexsConversationIsANodeOfItsOwn()
    {
        var view = B.View(bySex: true);

        Assert.Equal(2, view.Talkers.Count);
        Assert.Equal(("Scamp Oathkin (SK1, male player)", "Scamp Oathkin (SK1, female player)"),
            (view.Talkers[0].DisplayName, view.Talkers[1].DisplayName));
        Assert.Equal(("SK1M.TXT", "SK1F.TXT"),
            (view.Talkers[0].Conversation.CheckName, view.Talkers[1].Conversation.CheckName));
        Assert.Equal((0x21000000u, 0x21000001u, 0x21000002u),
            (view.Talkers[0].CheckRecordFormId, view.Talkers[1].CheckRecordFormId, view.Talkers[1].TableRecordFormId));
        Assert.Equal(0xFF00001Bu, view.Talkers[1].QuestFormId);
        Assert.Equal("SK1, female player", view.SpeakerDetail(view.Talkers[1].SpeakerFormId));
    }

    /// <summary>
    ///     A flag nothing sets reads 0, as the game reads it (doc 7.3, "so they are always false"): "&amp;Journal AND
    ///     PCFemale" is never true with Journal fixed and says why; "&amp;Mad AND NOT &amp;Calm" reads "Mad is set" with
    ///     Calm fixed. SkelServe keeps its own reason, and a negated unwritten flag is never named as the cause. The
    ///     fixture install fixes SkelServe and Calm (tested, no writer), never Mad (SK1A1B's SET1) or cogpage (the level
    ///     object). Near misses: "Journal is set" for a reply the game never offers, "Calm is not set" up front,
    ///     "nothing sets Calm" for the SkelServe cell.
    /// </summary>
    [Fact]
    public void AFlagNothingSetsReadsZero()
    {
        var journal = BattlespireTalkCheck.Parse("&Journal AND PCFemale");
        var madCalm = BattlespireTalkCheck.Parse("&Mad AND NOT &Calm");
        var skelServe = BattlespireTalkCheck.Parse("&SkelServe AND NOT &Calm");
        var fixedFlags = BattlespireDialoguePane.FixedFlagsOf(B.View().Install);

        Assert.Equal(new BattlespireCheckReading(BattlespireCheckKind.Never, "nothing sets Journal"),
            BattlespireDialoguePane.ReadCheck(journal, JournalFixed, B.Strings));
        Assert.Equal(new BattlespireCheckReading(BattlespireCheckKind.DependsOnFlags, "Journal is set"),
            BattlespireDialoguePane.ReadCheck(journal, SkelServeFixed, B.Strings));
        Assert.Equal(new BattlespireCheckReading(BattlespireCheckKind.DependsOnFlags, "Mad is set"),
            BattlespireDialoguePane.ReadCheck(madCalm, CalmFixed, B.Strings));
        Assert.Equal(new BattlespireCheckReading(BattlespireCheckKind.DependsOnFlags, "Mad is set and Calm is not set"),
            BattlespireDialoguePane.ReadCheck(madCalm, SkelServeFixed, B.Strings));
        Assert.Equal(new BattlespireCheckReading(BattlespireCheckKind.Never, "the game keeps SkelServe at 0"),
            BattlespireDialoguePane.ReadCheck(skelServe, CalmFixed, B.Strings));
        Assert.True(fixedFlags.ContainsKey(BattlespireTalkText.Hash("SkelServe")));
        Assert.True(fixedFlags.ContainsKey(BattlespireTalkText.Hash("Calm")));
        Assert.False(fixedFlags.ContainsKey(BattlespireTalkText.Hash("Mad")));
        Assert.False(fixedFlags.ContainsKey(BattlespireTalkText.Hash("cogpage")));
    }

    /// <summary>
    ///     A reply row with no Replycode right after a step's group is never offered and ends the game's walk (doc 6.4:
    ///     four retail rows): SK1A11 offers SK1A1A alone, and its Details name line 4 under "Never offered". Near
    ///     misses: the row offered as a reply, the row left unsaid, the row named for a step whose group it does not
    ///     follow (the fixture's SK1A11, whose next row holds SK1A2A).
    /// </summary>
    [Fact]
    public void AReplyWithNoReplycodeIsNeverOffered()
    {
        List<(string Name, byte[] Bytes)> texts =
        [
            ("SK1B.TXT", BattlespireTalkText.Bytes(OneLineCheck)),
            ("SK1T.TXT", BattlespireTalkText.Bytes(NoCodeTable))
        ];
        var view = BattlespireDialogueView.Build(texts, [B.Level()], B.Strings, TestContext.Current.CancellationToken);
        var step = B.Step(view, "SK1A11").InfoChain[0];
        var fixtureStep = B.Step(B.View(), "SK1A11").InfoChain[0];

        var rows = DialogueRecordDetailBuilder.BuildRecordDetailRows(step.Info, null, _ => "", _ => "");
        var fixtureRows =
            DialogueRecordDetailBuilder.BuildRecordDetailRows(fixtureStep.Info, null, _ => "", _ => "");

        Assert.Equal("SK1A1A", Assert.Single(step.ChoiceTopics).Topic!.EditorId);
        Assert.Equal("line 4, \"Lost reply.\": a reply with no Replycode; the game never offers it, and its walk for " +
                     "replies stops there", Value(rows, "Never offered"));
        Assert.DoesNotContain(fixtureRows, static row => row.Label == "Never offered");
    }

    /// <summary>
    ///     A flag a level object sets names the object by its IDNB, as Records names it (BS-TALK-WORDS): SK1A1A's
    ///     CHECK1 reads cogpage, which the fixture level's object 450 sets when used. Near miss: the level file's
    ///     chunk tag ("set by using OBJD 450 on L1.BS6").
    /// </summary>
    [Fact]
    public void AFlagALevelObjectSetsNamesTheObjectByItsNumber()
    {
        List<(string Name, byte[] Bytes)> texts =
        [
            ("SK1B.TXT", BattlespireTalkText.Bytes(OneLineCheck)),
            ("SK1T.TXT", BattlespireTalkText.Bytes(CogpageTable))
        ];
        var view = BattlespireDialogueView.Build(texts, [B.Level()], B.Strings, TestContext.Current.CancellationToken);
        var row = B.Step(view, "SK1A11").InfoChain[0];

        var rows = DialogueRecordDetailBuilder.BuildTopicDetailRows(B.Reply(view, "SK1A1A"), row, _ => "");

        Assert.Equal("cogpage: set by using object 450 on L1.BS6", Value(rows, "Flag"));
    }

    /// <summary>
    ///     A verb whose letters a longer verb left in the game's unterminated buffer would read as that verb: DROP after
    ///     DROPREADYWEAPON says DROPREADYWEAPON runs instead (doc 9.3; no retail chain does). Near miss: the stale verb
    ///     left unsaid.
    /// </summary>
    [Fact]
    public void AStaleVerbSaysWhichVerbRunsInstead()
    {
        var call = new BattlespireTalkVerbCall("Drop", BattlespireTalkVerb.Drop,
            new BattlespireTalkArgument(BattlespireTalkArgumentKind.Number, 30, 3, false),
            new BattlespireTalkArgument(BattlespireTalkArgumentKind.Number, 9013, 3, false), 3, true,
            BattlespireTalkVerb.DropReadyWeapon);

        Assert.Equal("DROP: an item is created and dropped at the talker's place (type 30, id 9013) (if the game's " +
                     "verb buffer still holds DROPREADYWEAPON from an earlier call, DROPREADYWEAPON runs instead)",
            BattlespireDialogueDetails.VerbWords(call, B.Strings));
    }

    /// <summary>
    ///     The Details say a stale verb only when the install's offered replies run it (RunVerbsOf): the fixture's
    ///     SK1A1A runs DROPREADYWEAPON and no reply runs COMMANDALL, so a DROP keeps its note and a COMMAND (SK1A1B's)
    ///     says none. Near misses: the note kept for a verb no reply runs, or dropped for one a reply runs.
    /// </summary>
    [Fact]
    public void AStaleVerbIsSaidOnlyWhenTheInstallRunsIt()
    {
        var runVerbs = BattlespireDialoguePane.RunVerbsOf(B.View().Install);
        var none = new BattlespireTalkArgument(BattlespireTalkArgumentKind.Number, 0, 0, false);
        var drop = new BattlespireTalkVerbCall("Drop", BattlespireTalkVerb.Drop, none, none, 3, true,
            BattlespireTalkVerb.DropReadyWeapon);
        var command = new BattlespireTalkVerbCall("Command", BattlespireTalkVerb.Command, none, none, 3, true,
            BattlespireTalkVerb.CommandAll);

        Assert.Contains(BattlespireTalkVerb.DropReadyWeapon, runVerbs);
        Assert.DoesNotContain(BattlespireTalkVerb.CommandAll, runVerbs);
        Assert.Equal(BattlespireTalkVerb.DropReadyWeapon, BattlespireDialogueDetails.Shown(drop, runVerbs).StaleVerb);
        Assert.Null(BattlespireDialogueDetails.Shown(command, runVerbs).StaleVerb);
        var commandAllRuns = new HashSet<BattlespireTalkVerb> { BattlespireTalkVerb.CommandAll };
        var nothingRuns = new HashSet<BattlespireTalkVerb>();
        Assert.Equal(BattlespireTalkVerb.CommandAll,
            BattlespireDialogueDetails.Shown(command, commandAllRuns).StaleVerb);
        Assert.Null(BattlespireDialogueDetails.Shown(drop, nothingRuns).StaleVerb);
    }

    private static ResponseListPlan Plan(TopicDialogueNode topic, BattlespireDialogueTalker talker)
    {
        var context = DialogueResponseWhen.CreateContext(new RecordCollection { Game = BethesdaGame.Battlespire },
            FormIdResolver.Empty, B.Strings);
        List<DialogueRecord> rows = [.. topic.InfoChain.Select(static node => node.Info)];
        return ResponseRowPlan.Build(rows, ResponseOrderSource.ScriptWalk,
            id => id == talker.SpeakerFormId ? "Scamp Oathkin" : "?",
            info => DialogueResponseWhen.Describe(info, context), null, B.Strings, game: BethesdaGame.Battlespire);
    }

    private static string? Words(TopicDialogueNode reply, InfoDialogueNode row) =>
        ClassicDialogueTopic.ChoiceWordsOf(reply, row, B.Strings);

    private static string? Value(IEnumerable<DialogueRecordDetailBuilder.DetailRow> rows, string label) =>
        Assert.Single(rows, row => row.Label == label).Value;

    /// <summary>A step row with no reply, its walk ended as given.</summary>
    private static BattlespireLineDetail Line(BattlespireDialogueTalker talker, BattlespireTalkStepEnd end) =>
        new()
        {
            Kind = BattlespireLineKind.Step,
            Talker = talker,
            Step = new BattlespireTalkStep
            {
                Key = "SK1A51|65|53",
                Code = "SK1A51",
                End = end,
                Line = 12
            }
        };
}
