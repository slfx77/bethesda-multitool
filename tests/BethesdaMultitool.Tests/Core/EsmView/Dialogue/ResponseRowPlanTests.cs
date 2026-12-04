using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.StoryOrderFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     QUEST-DIALOGUE-UI P3-1 and P3-MINIMAL (design 2.9, M1, M5, M6, S3; D.5): the response rows the Dialogue tab's
///     list shows. The strings are the embedded English catalog, so a missing key fails (the catalog returns the key
///     itself). The rows of the owner's Oblivion example, Heirloom: three INFOs whose quest gate fails and is shared.
/// </summary>
public sealed class ResponseRowPlanTests
{
    private const string Thanks = "I can't thank you enough for returning it, friend.";
    private const string GotIt = "Ah, you've got it! Thank the gods!";
    private const string Flagon = "Took my flagon, they did!";

    [Fact]
    public void StarfieldSharedTextRetainsOwnerSpeakerConditionAndLink()
    {
        var owner = new DialogueRecord { FormId = 1, SharedInfoFormId = 2, SpeakerFormId = 99 };
        var source = Info(2, "Shared words") with { SpeakerFormId = 100 };
        var empty = new DialogueRecord { FormId = 3, SharedInfoFormId = 1 };
        var absent = new DialogueRecord { FormId = 4, SharedInfoFormId = 789 };
        var self = new DialogueRecord { FormId = 5, SharedInfoFormId = 5 };
        var direct = Info(6, "Own words") with { SharedInfoFormId = 2 };
        var records = new RecordCollection
        {
            Game = BethesdaGame.Starfield,
            Dialogues = [owner, source, empty, absent, self, direct]
        };

        var plan = ResponseRowPlan.Build([owner, empty, absent, self, direct], ResponseOrderSource.StoredPlugin,
            Name, _ => ResponseWhen.None, null, English(), game: records.Game,
            sharedTargets: StarfieldSharedResponses.Index(records, records.Dialogues));

        Assert.Equal(1u, plan.Rows[0].InfoFormId);
        Assert.Equal(99u, plan.Rows[0].SpeakerFormId);
        Assert.Equal(2u, plan.Rows[0].SharedInfoFormId);
        Assert.Equal("Shared words", Assert.Single(plan.Rows[0].Parts).Text);
        Assert.All(plan.Rows.Skip(1).Take(3), row => Assert.Empty(row.Parts));
        Assert.Equal("Own words", Assert.Single(plan.Rows[4].Parts).Text);
        Assert.Empty(owner.Responses);
    }

    private static readonly PhrasePart[] GateParts = [new("Newheim's Flagon", 0x2E60), new(" is running")];
    private static readonly PhrasePart[] StageParts =
        [new("Stage of "), new("Newheim's Flagon", 0x2E60), new(" is 33")];
    private static readonly PhrasePart[] CountParts = [new("Listener's count of Newheim's Heirloom is above 0")];

    /// <summary>
    ///     Every response is a row, numbered in the source's order, with no cap (M1): Hello's 3,260 rows. Near miss:
    ///     the 25-card cap of HEAD (DialogueConversationBuilder.cs:66-74).
    /// </summary>
    [Fact]
    public void Every_response_is_a_numbered_row_without_a_cap()
    {
        var shown = Enumerable.Range(0, 3260).Select(i => Info((uint)(0x1000 + i), $"Line {i}")).ToList();

        var plan = Build(shown, ResponseOrderSource.MergedLoadOrder);

        Assert.Equal(3260, plan.Rows.Count);
        Assert.Equal(1, plan.Rows[0].Number);
        Assert.Equal("3260", plan.Rows[^1].NumberText);
        Assert.Equal("3260 responses", plan.CountText);
    }

    /// <summary>
    ///     The count line is "{n} responses" for every source; the order is named where it is ours (M5's substance),
    ///     in the Info tooltip (the main session's ruling 3 of P3-MINIMAL); one plugin's stored order is not named.
    ///     Near miss: "in stored order" shown, or the merged order's note lost.
    /// </summary>
    [Theory]
    [InlineData(ResponseOrderSource.StoredPlugin, null)]
    [InlineData(ResponseOrderSource.MergedLoadOrder, "Dialogue_Order_MergedNote")]
    [InlineData(ResponseOrderSource.MemoryDump, "Dialogue_Order_DumpNote")]
    [InlineData(ResponseOrderSource.PluginChain, "Dialogue_Order_FileOrderNote")]
    internal void Count_line_and_the_orders_note(ResponseOrderSource order, string? noteKey)
    {
        var plan = Build([Info(1, Thanks), Info(2, GotIt), Info(3, Flagon)], order);
        var note = noteKey is null ? null : English().GetString(noteKey);

        Assert.Equal("3 responses", plan.CountText);
        Assert.Equal(note, plan.OrderNote);
        Assert.Equal(note, plan.InfoNote);
    }

    /// <summary>One row has no order words: "1 response". Near miss: "1 responses, in stored order".</summary>
    [Fact]
    public void One_row_says_one_response()
    {
        var plan = Build([Info(1, Thanks)], ResponseOrderSource.StoredPlugin);

        Assert.Equal("1 response", plan.CountText);
        Assert.Null(plan.OrderNote);
    }

    /// <summary>
    ///     A mark every row shares is said once in the count line, rows show none (S3); marks that differ show on every
    ///     row. Near miss: the same mark on all three Heirloom rows, as the cards had it.
    /// </summary>
    [Fact]
    public void A_shared_mark_is_said_once_and_differing_marks_on_each_row()
    {
        var notSaid = When(NewGameMark.NotSaid, "Not said at a new game");
        var shared = ResponseRowPlan.Build([Info(1, Thanks), Info(2, GotIt), Info(3, Flagon)],
            ResponseOrderSource.StoredPlugin, Name, _ => notSaid, null, English());
        var depends = When(NewGameMark.DependsOnPlay, "Depends on play");
        var mixed = ResponseRowPlan.Build([Info(1, Thanks), Info(2, GotIt)], ResponseOrderSource.StoredPlugin, Name,
            info => info.FormId == 1 ? notSaid : depends, null, English());

        Assert.Equal("3 responses", shared.CountText);
        Assert.Equal("Not said at a new game", shared.SharedMark);
        Assert.Equal("reason meaning assumption", shared.SharedMarkDetail);
        Assert.Equal("Every response: not said at a new game", shared.SharedShort?.Text);
        Assert.Equal("reason meaning assumption", shared.InfoNote);
        Assert.All(shared.Rows, row => Assert.False(row.ShowMark));
        Assert.All(shared.Rows, row => Assert.Null(row.MarkText));
        Assert.All(mixed.Rows, row => Assert.True(row.ShowMark));
        Assert.Equal("Depends on play", mixed.Rows[1].MarkText);
        Assert.Null(mixed.SharedMark);

        // The same mark for two different reasons is not one mark (the review's M3): each row keeps its own reason.
        var otherReason = new ResponseWhen([], NewGameMark.NotSaid, "Not said at a new game", "another reason",
            "meaning", "assumption");
        var reasons = ResponseRowPlan.Build([Info(1, Thanks), Info(2, GotIt)], ResponseOrderSource.StoredPlugin,
            Name, info => info.FormId == 1 ? notSaid : otherReason, null, English());
        Assert.Null(reasons.SharedMark);
        Assert.All(reasons.Rows, row => Assert.True(row.ShowMark));
        Assert.Equal("2 responses", reasons.CountText);
    }

    /// <summary>
    ///     A line every row has is said once above the rows and leaves each row; with a header line, a shared line that
    ///     says the header's words is not said at all (the Morrowind step's Choice line, S3). Near miss: the shared
    ///     line repeated on every row, or drawn under a "You:" line that already says it.
    /// </summary>
    [Fact]
    public void Shared_lines_are_said_once_and_the_headers_line_not_again()
    {
        var gate = new ConditionLine(GateParts, ConditionTruth.False);
        var stage = new ConditionLine(StageParts, ConditionTruth.False);
        var count = new ConditionLine(CountParts, ConditionTruth.Unknown);
        var choice = new ConditionLine([new PhrasePart("Choice 1: \"Yes, I found 200 septims on his body.\"")], null)
        {
            IsChoice = true
        };
        var whens = new Dictionary<uint, ResponseWhen>
        {
            [1] = new([gate, stage], null, null, null, null, null, QuestLineCount: 1),
            [2] = new([gate, count], null, null, null, null, null, QuestLineCount: 1)
        };

        var plan = ResponseRowPlan.Build([Info(1, Thanks), Info(2, GotIt)], ResponseOrderSource.StoredPlugin, Name,
            info => whens[info.FormId], null, English());
        var step = ResponseRowPlan.Build([Info(1, Thanks), Info(2, GotIt)], ResponseOrderSource.MergedLoadOrder,
            Name, _ => new ResponseWhen([choice], null, null, null, null, null),
            new PlayerLine("Yes, I found 200 septims on his body.", true, true), English());

        Assert.Equal("Newheim's Flagon is running", Assert.Single(plan.SharedLines).Text);
        Assert.Equal("Stage of Newheim's Flagon is 33", Assert.Single(plan.Rows[0].When.Lines).Text);
        Assert.Equal(0, plan.Rows[0].When.QuestLineCount);
        Assert.True(plan.HasStates);
        Assert.Empty(step.SharedLines);
        Assert.All(step.Rows, row => Assert.Empty(row.When.Lines));
        Assert.False(step.HasStates);
    }

    /// <summary>
    ///     Row 2 with row 1's words says so (Morrowind's "murder of Processus Vitellius" rows 1 and 2; the opened row
    ///     draws it, so the line itself stays the words); emotion words for a non-neutral part only. Near miss: no
    ///     mention, "Same words as" inside the line, or "Neutral 0" on every part.
    /// </summary>
    [Fact]
    public void Same_words_and_emotion_words()
    {
        const string shame = "Quite a shame. He was a good man, and a loyal servant to the Emperor.";
        var angry = Info(3, "I can't thank you enough for returning it, friend.", emotionType: 1, emotionValue: 100);

        var plan = Build([Info(1, shame), Info(2, shame), angry], ResponseOrderSource.MergedLoadOrder);

        Assert.Null(plan.Rows[0].SameWordsAs);
        Assert.Equal(1, plan.Rows[1].SameWordsAs);
        Assert.Equal(shame, plan.Rows[1].LineText);
        Assert.Null(plan.Rows[0].Parts[0].EmotionWords);
        Assert.Equal("Anger 100", plan.Rows[2].Parts[0].EmotionWords);
        Assert.Equal(1, plan.Rows[2].Parts[0].EmotionType);
        Assert.Equal(100, plan.Rows[2].Parts[0].EmotionValue);
    }

    /// <summary>
    ///     A speaker the data does not name, a Skyrim shared-info response and a dump's missing text say so; the flags
    ///     are words. Near miss: "Unknown Speaker" or an empty line.
    /// </summary>
    [Fact]
    public void Missing_speaker_and_text_say_so_and_flags_are_words()
    {
        var shared = new DialogueRecord { FormId = 0x6AE3B, SharedInfoFormId = 0x6AE39, SpeakerFormId = 7 };
        var missing = new DialogueRecord { FormId = 5, InfoFlags = DialogueRecord.GoodbyeFlag };
        var unresolved = new DialogueRecord
        {
            FormId = 8,
            Responses = [new DialogueResponse { Text = "Hello." }],
            Tes3 = new Tes3InfoDetail { Speaker = "gindrala hleran" }
        };
        Assert.Equal("gindrala hleran",
            ResponseRowPlan.Row(unresolved, 1, Name, ResponseWhen.None, true, English()).Speaker);
        Assert.Null(ResponseRowPlan.CopyText(ResponseRowPlan.Row(missing, 1, Name, ResponseWhen.None, true,
            English()), English()));
        Assert.Null(ResponseRowPlan.LineCopyText(ResponseRowPlan.Row(missing, 1, Name, ResponseWhen.None, true,
            English())));
        var subtitled = new DialogueRecord { FormId = 6 };

        var plan = ResponseRowPlan.Build([shared, missing, subtitled], ResponseOrderSource.MemoryDump, Name,
            _ => ResponseWhen.None, null, English(), id => id == 6 ? "From the CSV." : null);

        Assert.Equal("Its lines are stored in another response (shared info)", plan.Rows[0].TextNote);
        Assert.Equal(0x6AE39u, plan.Rows[0].SharedInfoFormId);
        Assert.Equal("Speaker 7", plan.Rows[0].Speaker);
        Assert.Equal("Speaker not named", plan.Rows[1].Speaker);
        Assert.Equal("Response not present in file", plan.Rows[1].LineText);
        Assert.Equal("Goodbye", Assert.Single(plan.Rows[1].FlagWords));
        Assert.Equal("From the CSV.", Assert.Single(plan.Rows[2].Parts).Text);
        Assert.Equal("From the subtitles CSV", plan.Rows[2].TextNote);
    }

    /// <summary>
    ///     The screen-reader name says what the collapsed row shows, with the short line (P3-MINIMAL D.1) and no mark
    ///     (R2-4: the row draws none), and the two copies, exactly (2.4, 2.10): Copy response keeps the full When
    ///     lines and the mark. Near miss: a name with the Form ID, the full lines or the mark, a copy without the When
    ///     lines, a line copy with the emotion words.
    /// </summary>
    [Fact]
    public void Name_and_copies_exactly()
    {
        var stage = new ConditionLine(StageParts, ConditionTruth.False);
        var count = new ConditionLine(CountParts, ConditionTruth.Unknown);
        var when = new ResponseWhen([stage, count], NewGameMark.NotSaid, "Not said at a new game", "reason",
            "meaning", "assumption");
        var info = new DialogueRecord
        {
            FormId = 0x2E57,
            SpeakerFormId = 9,
            Responses =
            [
                new DialogueResponse { Text = GotIt, EmotionType = 5, EmotionValue = 100 },
                new DialogueResponse { Text = "Take these, and my thanks." }
            ]
        };

        var row = ResponseRowPlan.Row(info, 2, Name, when, true, English(),
            counts: ConditionShortForm.Counts([when]));

        Assert.Equal("Speaker 9, 2, " + GotIt + " Take these, and my thanks., When: Stage of " +
                     "Newheim's Flagon is 33 and 1 more", row.ToString());
        Assert.Equal(GotIt + " Take these, and my thanks.", ResponseRowPlan.LineCopyText(row));
        Assert.Equal(string.Join(Environment.NewLine,
                "2. Speaker 9: " + GotIt + " Take these, and my thanks.",
                "When: Stage of Newheim's Flagon is 33; Listener's count of Newheim's Heirloom is above 0",
                "Not said at a new game"),
            ResponseRowPlan.CopyText(row, English()));

        // Copy response copies what the opened Details lists: the lines every row shares, then the row's own (the
        // fix pass's note). Near miss: the shared gate left out of the copy.
        Assert.Equal(string.Join(Environment.NewLine,
                "2. Speaker 9: " + GotIt + " Take these, and my thanks.",
                "When: Newheim's Flagon is running; Stage of Newheim's Flagon is 33; Listener's count of Newheim's " +
                "Heirloom is above 0",
                "Not said at a new game"),
            ResponseRowPlan.CopyText(row, English(), [new ConditionLine(GateParts, ConditionTruth.False)]));
    }

    /// <summary>A linked INFO's row is found (E2 scrolls to it). Near miss: the FormID taken as an index.</summary>
    [Fact]
    public void Index_of_a_linked_row_and_what_is_selected_after_a_plan()
    {
        var plan = Build([Info(0x2E56, Thanks), Info(0x2E57, GotIt), Info(0x2E58, Flagon)],
            ResponseOrderSource.StoredPlugin);

        Assert.Equal(1, ResponseRowPlan.IndexOf(plan, 0x2E57));
        Assert.Null(ResponseRowPlan.IndexOf(plan, 0x1234));

        // The P3-1 review's M1 case: Heirloom with row 2 selected, a reply, Back: row 2 is selected again and the list
        // scrolls to it; a selection the plan no longer holds selects nothing and the anchor row is kept, clamped.
        Assert.Equal(((int?)1, (int?)1), ResponseRowPlan.AfterShown(plan, 0x2E57, anchorRow: 0));
        Assert.Equal(((int?)1, (int?)0), ResponseRowPlan.AfterShown(plan, 0x2E57, anchorRow: 0, restoreAnchor: true));
        Assert.Equal(((int?)1, (int?)2), ResponseRowPlan.AfterShown(plan, 0x2E57, anchorRow: 9, restoreAnchor: true));
        Assert.Equal(((int?)null, (int?)2), ResponseRowPlan.AfterShown(plan, 0x1234, anchorRow: 9));
        Assert.Equal(((int?)null, (int?)null), ResponseRowPlan.AfterShown(plan, null, anchorRow: null));
    }

    /// <summary>
    ///     The Morrowind Choice line (marked by kind) leaves the rows only under a drawn player's line, one row too;
    ///     a shared line that merely contains the header's words stays (the review's M2 near miss, "Mages Guild"); a
    ///     hidden header (none drawn) drops nothing. Near miss: matching the header's text.
    /// </summary>
    [Fact]
    public void Only_a_choice_line_leaves_the_rows_under_a_drawn_players_line()
    {
        var choice = new ConditionLine([new PhrasePart("Choice 1: \"Join\"")], null) { IsChoice = true };
        var guild = new ConditionLine([new PhrasePart("Faction: Mages Guild")], null);
        var header = new PlayerLine("Mages Guild", true, true);
        ResponseWhen Both(DialogueRecord _) => new([choice, guild], null, null, null, null, null);

        var two = ResponseRowPlan.Build([Info(1, Thanks), Info(2, GotIt)], ResponseOrderSource.MergedLoadOrder, Name,
            Both, header, English());
        var one = ResponseRowPlan.Build([Info(1, Thanks)], ResponseOrderSource.MergedLoadOrder, Name, Both,
            new PlayerLine("Join", true, true), English());
        var hidden = ResponseRowPlan.Build([Info(1, Thanks)], ResponseOrderSource.MergedLoadOrder, Name, Both, null,
            English());

        Assert.Equal("Faction: Mages Guild", Assert.Single(two.SharedLines).Text);
        Assert.All(two.Rows, row => Assert.Empty(row.When.Lines));
        Assert.Equal("Faction: Mages Guild", Assert.Single(one.Rows[0].When.Lines).Text);
        Assert.Equal(2, hidden.Rows[0].When.Lines.Count);
    }

    /// <summary>
    ///     No rows: no count line and no order words (M6); one Morrowind plugin: "in the file's order" with its note,
    ///     several: "in merged order". Near miss: "0 responses, in stored order".
    /// </summary>
    [Fact]
    public void No_rows_say_no_count_and_one_plugin_says_the_files_order()
    {
        var none = Build([], ResponseOrderSource.StoredPlugin);
        var chain = Build([Info(1, Thanks), Info(2, GotIt)], ResponseOrderSource.PluginChain);

        Assert.Equal("", none.CountText);
        Assert.Null(none.OrderNote);
        Assert.Equal("2 responses", chain.CountText);
        Assert.Equal(English().GetString("Dialogue_Order_FileOrderNote"), chain.OrderNote);
    }

    /// <summary>
    ///     5,300 rows (New Vegas GREETING's count), every tenth with the words of the first ten: the same-words pass
    ///     finds the first row of each text (a dictionary, not a search of every earlier row). Near miss: a later row
    ///     named as the first.
    /// </summary>
    [Fact]
    public void Same_words_over_five_thousand_rows()
    {
        var shown = Enumerable.Range(0, 5300).Select(i => Info((uint)(0x1000 + i), $"Line {i % 10}")).ToList();

        var plan = Build(shown, ResponseOrderSource.StoredPlugin);

        Assert.Null(plan.Rows[9].SameWordsAs);
        Assert.Equal(1, plan.Rows[10].SameWordsAs);
        Assert.Equal(10, plan.Rows[5299].SameWordsAs);
    }

    [Fact]
    public void TheGutterMeasuresEveryDistinctDisplayedLabel()
    {
        var row = Build([Info(1, Thanks)], ResponseOrderSource.StoredPlugin).Rows[0];
        string[] labels = ["1", "10", "1b", "1.27", "1409", "1", ""];
        var rows = labels.Select(label => row with { NumberText = label }).ToArray();
        Assert.Equal(["1", "10", "1b", "1.27", "1409"], ResponseRowPlan.NumberLabels(rows));
        Assert.Empty(ResponseRowPlan.NumberLabels([row with { NumberText = "" }]));
    }

    [Theory]
    [InlineData("  Terminal B", false, "Terminal B")]
    [InlineData(" Your %ra token\r\n  belongs here.\n\n  Next _giver_. ", true,
        "Your %ra token belongs here.\n\nNext _giver_.")]
    [InlineData("Separate lines\r\n  stay apart.", false, "Separate lines\nstay apart.")]
    [InlineData("", true, "")]
    public void ReadablePartsRetainTheirStoredWords(string stored, bool reflow, string expected)
    {
        var part = new ResponsePart(stored, null, 0, 0, reflow);
        Assert.Equal(expected, part.DisplayText);
        Assert.Equal(stored, part.Text);
    }

    /// <summary>
    ///     Every row with own lines has a short line and its "When: " text, a row without has neither, and the plan's
    ///     Info note ends with the short form's rule only when a short line is shown. Near miss: a short line on a row
    ///     without lines, or the rule repeated per row.
    /// </summary>
    [Fact]
    public void Short_lines_only_on_rows_with_lines()
    {
        var stage = new ConditionLine(StageParts, ConditionTruth.False);
        var plan = ResponseRowPlan.Build([Info(1, Thanks), Info(2, GotIt)], ResponseOrderSource.StoredPlugin, Name,
            info => info.FormId == 1 ? new ResponseWhen([stage], null, null, null, null, null) : ResponseWhen.None,
            null, English());

        Assert.Equal("Stage of Newheim's Flagon is 33", plan.Rows[0].Short?.Text);
        Assert.Equal("When: Stage of Newheim's Flagon is 33", plan.Rows[0].ShortText);
        Assert.Null(plan.Rows[1].Short);
        Assert.Null(plan.Rows[1].ShortText);
        Assert.Equal(English().GetString("Dialogue_Short_Note"), plan.InfoNote);
    }

    /// <summary>
    ///     STORY-OB: Heirloom in story order. The rows are numbered 1, 2, 3 in story order (0x2E91, 0x2E5A, 0x2E56),
    ///     each keeps its stored place (3, 2, 1) and its Details line says it ("3rd of 3 in the file.", the tooltip
    ///     naming the order's provenance); the plan names the file's order and the (i) note is Oblivion's sentence.
    ///     Near miss: today's numbering, 0x2E56 as row 1, and no Details line.
    /// </summary>
    [Fact]
    public void Story_order_numbers_the_rows_and_each_keeps_its_place_in_the_file()
    {
        var (story, plan) = Heirloom(BethesdaGame.Oblivion);

        Assert.Equal(HeirloomStory, plan.Rows.Select(row => row.InfoFormId));
        Assert.Equal(OneTwoThree, plan.Rows.Select(row => row.Number));
        Assert.Equal(ThreeTwoOne, plan.Rows.Select(row => row.StoredPosition));
        Assert.Equal(HeirloomDetails, plan.Rows.Select(row => row.TestOrderText));
        Assert.All(plan.Rows, row => Assert.Equal(
            "The order the file stores them in. How Oblivion orders them is not read.", row.TestOrderTip));
        Assert.Equal(TestOrderKind.File, plan.TestOrder);
        Assert.Equal(English().GetString("Dialogue_Story_Note_Oblivion"), plan.OrderNote);
        Assert.Equal(plan.OrderNote, plan.InfoNote);
        Assert.Equal("In story order (ours): each person's lines by the quest stage they need, earliest first. A " +
                     "line that needs no stage of its own quest goes first if the file has it after the staged " +
                     "lines, last if before them, and otherwise stays after the line before it.", plan.OrderNote);
        Assert.True(story.Arranged);
    }

    /// <summary>
    ///     "Same words as n" names the earlier SHOWN row: stored 1 and 2 say the same words and story order shows
    ///     stored 2 as row 2, stored 1 as row 3, so row 3 is "Same words as 2". Near miss: row 2 "Same words as 1"
    ///     (the stored order's reading).
    /// </summary>
    [Fact]
    public void Same_words_names_the_earlier_shown_row()
    {
        var nodes = F.Heirloom();
        nodes[1] = nodes[1] with
        {
            Info = nodes[1].Info with { Responses = [new DialogueResponse { Text = F.Thanks }] }
        };
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(nodes), F.FlagonScales(),
            BethesdaGame.Oblivion);

        var plan = Build(story, BethesdaGame.Oblivion, English());

        Assert.Equal(0x2E5Au, plan.Rows[1].InfoFormId);
        Assert.Null(plan.Rows[1].SameWordsAs);
        Assert.Equal(0x2E56u, plan.Rows[2].InfoFormId);
        Assert.Equal(2, plan.Rows[2].SameWordsAs);
    }

    /// <summary>
    ///     A step that selected 0x2E56 (stored row 1) opens it again after the permutation: row index 2. Near miss:
    ///     index 0, the stored place.
    /// </summary>
    [Fact]
    public void The_selected_response_is_found_by_form_id_after_the_permutation()
    {
        var (_, plan) = Heirloom(BethesdaGame.Oblivion);

        Assert.Equal(((int?)2, (int?)2), ResponseRowPlan.AfterShown(plan, 0x2E56, anchorRow: 0));
    }

    /// <summary>
    ///     NV-ANSWER (DESIGN-WALK-R3 2.5, M6): ENTERING a step whose answer names a row scrolls to that row and selects
    ///     nothing; a restore keeps the step's own selection (it wins over the named row) and its anchor; a re-show
    ///     scrolls nowhere; a named row the plan does not hold is ignored. Near miss: the named row selected ((1, 1)),
    ///     the long opened row the owner rejected.
    /// </summary>
    [Fact]
    public void Entering_brings_the_named_row_into_view_and_selects_nothing()
    {
        var (_, plan) = Heirloom(BethesdaGame.Oblivion);

        Assert.Equal(((int?)null, (int?)1), ResponseRowPlan.AfterShown(plan, null, anchorRow: null, bringIntoView: 1));
        Assert.Equal(((int?)2, (int?)2), ResponseRowPlan.AfterShown(plan, 0x2E56, anchorRow: 0, bringIntoView: 1));
        Assert.Equal(((int?)null, (int?)0), ResponseRowPlan.AfterShown(plan, null, anchorRow: 0));
        Assert.Equal(((int?)null, (int?)null), ResponseRowPlan.AfterShown(plan, null, anchorRow: null));
        Assert.Equal(((int?)null, (int?)null), ResponseRowPlan.AfterShown(plan, null, anchorRow: null,
            bringIntoView: 7));
    }

    /// <summary>
    ///     Copy response copies a conversation row's verdict where a reading list's row copies its mark (NV-ANSWER:
    ///     the verdict stands for the mark), so after the When line and BEFORE the Details line of its place; nothing
    ///     for a row without one. Near miss: the verdict left out, put after the Details line, or added to the row's
    ///     accessible name.
    /// </summary>
    [Fact]
    public void Copy_response_copies_the_verdict_in_place_of_the_mark()
    {
        var (_, plan) = Heirloom(BethesdaGame.Oblivion);
        var row = plan.Rows[0] with { Verdict = "May be said. Play decides: the test." };
        Assert.NotNull(row.TestOrderText);

        var copied = ResponseRowPlan.CopyText(row, English());

        Assert.NotNull(copied);
        Assert.EndsWith(Environment.NewLine + "May be said. Play decides: the test." + Environment.NewLine +
            row.TestOrderText, copied, StringComparison.Ordinal);
        Assert.DoesNotContain("May be said", ResponseRowPlan.CopyText(plan.Rows[0], English()),
            StringComparison.Ordinal);
        Assert.Equal(plan.Rows[0].ToString(), row.ToString());
    }

    /// <summary>
    ///     Copy response ends with the Details line. Near miss: the copy without it, or with the stored number as the
    ///     row's number ("3. Newheim ...").
    /// </summary>
    [Fact]
    public void Copy_response_appends_the_details_line()
    {
        var (_, plan) = Heirloom(BethesdaGame.Oblivion);

        Assert.Equal(string.Join(Environment.NewLine,
                "3. Speaker 218944: " + F.Thanks,
                "1st of 3 in the file."),
            ResponseRowPlan.CopyText(plan.Rows[2], English()));
    }

    /// <summary>
    ///     A culture without an ordinal rule here gets the plain number ("3 of 3 in the file.", the English catalog's
    ///     fallback words). Near miss: "3rd" in a German display.
    /// </summary>
    [Fact]
    public void A_culture_without_an_ordinal_rule_gets_the_plain_number()
    {
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(F.Heirloom()), F.FlagonScales(),
            BethesdaGame.Oblivion);

        var plan = Build(story, BethesdaGame.Oblivion, ApplicationStrings.Create(CultureInfo.GetCultureInfo("de-DE")));

        Assert.Equal("3 of 3 in the file.", plan.Rows[0].TestOrderText);
    }

    /// <summary>
    ///     Oblivion with no shown line keyed (three lines that test no stage: the sentence is true by its words) keeps
    ///     the stored order, says so in the (i) note, and draws NO Details line (each fact once, PRINCIPLES Q15: the
    ///     row number already says the file's place). Near miss: Oblivion's story sentence, or "1st of 3 in the
    ///     file." under row 1.
    /// </summary>
    [Fact]
    public void No_keyed_line_says_the_file_order()
    {
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(F.NoStageTests()), F.FlagonScales(),
            BethesdaGame.Oblivion);

        var plan = Build(story, BethesdaGame.Oblivion, English());

        Assert.Equal(NoStageStored, plan.Rows.Select(row => row.InfoFormId));
        Assert.Equal("In the order the file stores them: no line here can be ordered by its own quest's stages.",
            plan.OrderNote);
        Assert.Equal(TestOrderKind.None, plan.TestOrder);
        Assert.All(plan.Rows, row => Assert.Null(row.TestOrderText));
    }

    /// <summary>
    ///     The 3-cycle (StoryOrderFixtures.Cycle: stored A 33, B none, C 22; shown C, A, B): the Details lines read
    ///     "3rd", "1st", "2nd" of 3. Near miss: the inverse permutation's "2nd", "3rd", "1st".
    /// </summary>
    [Fact]
    public void A_three_cycle_names_each_rows_place_in_the_file()
    {
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(F.Cycle()), F.FlagonScales(),
            BethesdaGame.Oblivion);

        var plan = Build(story, BethesdaGame.Oblivion, English());

        Assert.Equal(CycleDetails, plan.Rows.Select(row => row.TestOrderText));
        Assert.NotEqual(CycleInverseDetails, plan.Rows.Select(row => row.TestOrderText));
    }

    /// <summary>
    ///     A keyed slice whose speaker is not named orders only its keyed lines (a keyless line keeps its place), so
    ///     the (i) note is its first sentence alone (fix list S1). Near miss: the two sentences, whose second would not
    ///     be true here.
    /// </summary>
    [Fact]
    public void A_keyed_not_named_slice_gets_the_first_sentence_alone()
    {
        var nodes = F.Cycle()
            .Select(node => node with { Info = node.Info with { SpeakerFormId = null } })
            .ToArray();
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(nodes), F.FlagonScales(),
            BethesdaGame.Oblivion);

        var plan = Build(story, BethesdaGame.Oblivion, English());

        Assert.True(story.NotNamedKeyed);
        Assert.Equal("In story order (ours): each person's lines by the quest stage they need, earliest first.",
            plan.OrderNote);
        Assert.Equal(0x3002u, plan.Rows[1].InfoFormId);
    }

    /// <summary>
    ///     Every other game keeps its rows and its note: New Vegas in stored order with no order note and no (i) note
    ///     at all (HEAD's: the Info button stays collapsed; fix list S3), no Details line; a plan without a story chain
    ///     is today's (each stored place its number). Skyrim and Fallout 3 have a rule since STORY-SK and STORY-FO3
    ///     (SkyrimStoryOrderTests, Fallout3StoryOrderTests). Near miss: Heirloom's 3, 2, 1, a New Vegas sentence, or a
    ///     Details line.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    internal void Another_game_keeps_its_rows_and_draws_no_details_line(BethesdaGame game)
    {
        var (_, plan) = Heirloom(game);
        var today = ResponseRowPlan.Build(F.Heirloom().Select(node => node.Info).ToList(),
            ResponseOrderSource.StoredPlugin, Name, _ => ResponseWhen.None, null, English(), game: game);

        Assert.Equal(HeirloomStored, plan.Rows.Select(row => row.InfoFormId));
        Assert.Null(plan.OrderNote);
        Assert.Null(plan.InfoNote);
        Assert.Equal(TestOrderKind.None, plan.TestOrder);
        Assert.All(plan.Rows, row => Assert.Null(row.TestOrderText));
        Assert.All(plan.Rows, row => Assert.Equal(row.Number, row.StoredPosition));
        Assert.Equal(HeirloomStored, today.Rows.Select(row => row.InfoFormId));
        Assert.All(today.Rows, row => Assert.Equal(row.Number, row.StoredPosition));
        Assert.All(today.Rows, row => Assert.Null(row.TestOrderText));
    }

    private static readonly uint[] HeirloomStored = [0x2E56, 0x2E5A, 0x2E91];
    private static readonly uint[] HeirloomStory = [0x2E91, 0x2E5A, 0x2E56];
    private static readonly uint[] NoStageStored = [0x4001, 0x4002, 0x4003];
    private static readonly int[] OneTwoThree = [1, 2, 3];
    private static readonly int[] ThreeTwoOne = [3, 2, 1];

    private static readonly string[] HeirloomDetails =
        ["3rd of 3 in the file.", "2nd of 3 in the file.", "1st of 3 in the file."];

    private static readonly string[] CycleDetails =
        ["3rd of 3 in the file.", "1st of 3 in the file.", "2nd of 3 in the file."];

    private static readonly string[] CycleInverseDetails =
        ["2nd of 3 in the file.", "3rd of 3 in the file.", "1st of 3 in the file."];

    private static (DialogueStoryChain Story, ResponseListPlan Plan) Heirloom(BethesdaGame game)
    {
        var story = DialogueStoryChain.Arrange(new DialogueStoredChain(F.Heirloom()), F.FlagonScales(), game);
        return (story, Build(story, game, English()));
    }

    private static ResponseListPlan Build(DialogueStoryChain story, BethesdaGame game, IStringCatalog strings) =>
        ResponseRowPlan.Build(story.Nodes.Select(node => node.Info).ToList(), ResponseOrderSource.StoredPlugin, Name,
            _ => ResponseWhen.None, null, strings, game: game, story: story);

    private static ResponseListPlan Build(IReadOnlyList<DialogueRecord> shown, ResponseOrderSource order) =>
        ResponseRowPlan.Build(shown, order, Name, _ => ResponseWhen.None, null, English());

    private static string Name(uint? formId) =>
        string.Create(CultureInfo.InvariantCulture, $"Speaker {formId}");

    private static ResponseWhen When(NewGameMark mark, string words) =>
        new([], mark, words, "reason", "meaning", "assumption");

    private static DialogueRecord Info(uint formId, string text, uint emotionType = 0, int emotionValue = 0) =>
        new()
        {
            FormId = formId,
            SpeakerFormId = 9,
            Responses = [new DialogueResponse { Text = text, EmotionType = emotionType, EmotionValue = emotionValue }]
        };

    private static IStringCatalog English() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
