using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Localization;
using Xunit;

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
    ///     The screen-reader name says what the collapsed row shows, with the short line (P3-MINIMAL D.1), and the two
    ///     copies, exactly (2.4, 2.10): Copy response keeps the full When lines. Near miss: a name with the Form ID or
    ///     the full lines, a copy without the When lines, a line copy with the emotion words.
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

        Assert.Equal("2, Speaker 9, " + GotIt + " Take these, and my thanks., Not said at a new game, When: Stage of " +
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

    /// <summary>
    ///     The row's fixed column (S6): the number column fits the plan's longest number at the text scale (48 for
    ///     1,409 rows at 100 %, 60 at 125 %, 96 at 200 %); the words column and More are gone (P3-MINIMAL). Near miss:
    ///     the fixed 48, which clips at 200 %.
    /// </summary>
    [Fact]
    public void Column_widths_follow_the_digits_and_the_text_scale()
    {
        Assert.Equal(new ResponseRowColumns(48), ResponseRowPlan.ColumnWidths(1409, 1.0));
        Assert.Equal(new ResponseRowColumns(60), ResponseRowPlan.ColumnWidths(1409, 1.25));
        Assert.Equal(new ResponseRowColumns(96), ResponseRowPlan.ColumnWidths(1409, 2.0));
        Assert.Equal(new ResponseRowColumns(18), ResponseRowPlan.ColumnWidths(3, 1.0));
        Assert.Equal(new ResponseRowColumns(58), ResponseRowPlan.ColumnWidths(5300 * 10, 1.0));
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
