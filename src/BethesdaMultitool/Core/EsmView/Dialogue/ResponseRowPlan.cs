using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Where a response list's order comes from (M5): one plugin's stored order, OUR merge of a Morrowind load order,
///     the order a memory dump held, or a classic install's view (a Fallout script's walk, a Battlespire talk table as
///     GAME.EXE draws it). The App chooses: Morrowind's merged dialogue, else a classic install's conversations, else a
///     dump, else a plugin.
/// </summary>
internal enum ResponseOrderSource
{
    StoredPlugin,
    MergedLoadOrder,
    MemoryDump,

    /// <summary>One Morrowind plugin: the order its responses' PNAM chain gives ("in the file's order").</summary>
    PluginChain,

    /// <summary>
    ///     A classic install's view (its rows carry ClassicDialogueLine): its rows in the view's order, numbered by the
    ///     view (a Fallout row by moment, "1b"); the count line and its note are the view's (ClassicDialogueLine's
    ///     CountLine and OrderNote; FalloutDialoguePane's for Fallout and Fallout 2).
    /// </summary>
    ScriptWalk
}

/// <summary>
///     Which order a row's Details line names (DIALOGUE-STORY-ORDER B.2): none (a game without story order, one row,
///     or a list story order left as stored), the order the file stores them in ("1st of 3 in the file.": Oblivion),
///     or the order the game tests them in, where that order is read ("The game tests this response 1st of 3.":
///     Morrowind with every master of the opened file loaded, by Morrowind rules 1, 3 and 4).
/// </summary>
internal enum TestOrderKind
{
    None,
    File,
    Read
}

/// <summary>One stored response part (TRDT and NAM1): its text and its emotion, in words when not neutral.</summary>
internal sealed record ResponsePart(string Text, string? EmotionWords, int EmotionType, int EmotionValue);

/// <summary>
///     One row of the Dialogue tab's response list (QUEST-DIALOGUE-UI P3-1): its number in the list's order (story
///     order where the game has one, DIALOGUE-STORY-ORDER; else the source's order), the
///     INFO, the speaker as resolved, the stored parts, when it is said, the number of an earlier row with the same
///     words, the flag words, whether the row shows its own mark, and the INFO it shares its lines with (Skyrim DNAM).
///     The computed texts are set by <see cref="ResponseRowPlan" />; the row's accessible name is made from them.
/// </summary>
internal sealed record ResponseRow(
    int Number,
    uint InfoFormId,
    string Speaker,
    IReadOnlyList<ResponsePart> Parts,
    ResponseWhen When,
    int? SameWordsAs,
    IReadOnlyList<string> FlagWords,
    bool ShowMark,
    uint? SharedInfoFormId)
{
    /// <summary>The speaker's FormID as stored, for More (null when the data names none).</summary>
    internal uint? SpeakerFormId { get; init; }

    /// <summary>
    ///     The row's place in the source's order, 1 for the first (equal to <see cref="Number" /> where the list keeps
    ///     the source's order; 0 for a follow-up response, which has no place in the list).
    /// </summary>
    internal int StoredPosition { get; init; }

    /// <summary>
    ///     The opened row's Details line naming its place in its topic's whole chain, in the order the file stores
    ///     them in ("1st of 3 in the file.") or in the order the game tests them in where that is read ("The game
    ///     tests this response 1st of 3."), or null where none is drawn (a game without story order, one row, a list
    ///     left as stored, or a chain whose whole places are not known).
    /// </summary>
    internal string? TestOrderText { get; init; }

    /// <summary>The Details line's tooltip ("The order the file stores them in. How Oblivion ..."), or null.</summary>
    internal string? TestOrderTip { get; init; }

    /// <summary>The number in the display culture; a classic view row's own label (a Fallout moment, "1b").</summary>
    internal string NumberText { get; init; } = "";

    /// <summary>
    ///     The <see cref="NumberText" /> of the earlier row with the same words ("Same words as 1p"), or null: the
    ///     number of <see cref="SameWordsAs" /> for every game but the classic views (Fallout, Fallout 2, Battlespire).
    /// </summary>
    internal string? SameWordsAsText { get; init; }

    /// <summary>
    ///     The parts' text joined by a space, else the note that stands for it: the whole line, also when the
    ///     collapsed row cuts it at three lines (the name says what is said, never a cut).
    /// </summary>
    internal string LineText { get; init; } = "";

    /// <summary>
    ///     The note drawn in place of missing text (shared info, not in the file, from the subtitles CSV).
    /// </summary>
    internal string? TextNote { get; init; }

    /// <summary>
    ///     The mark's words, only when the rows' marks differ: what Copy response copies. The collapsed row draws no
    ///     mark (R2-4), so its name does not say it; the opened row's When does.
    /// </summary>
    internal string? MarkText { get; init; }

    /// <summary>
    ///     In a conversation (NV-ANSWER), the row's verdict line of "How the game picks" ("May be said. Play decides:
    ///     ..."), what Copy response copies in place of a mark; null in a reading list. The row's name does not say it.
    /// </summary>
    internal string? Verdict { get; init; }

    /// <summary>The row's conditions in one short line (ConditionShortForm), or null when it has none.</summary>
    internal ShortWhen? Short { get; init; }

    /// <summary>"When: " and the short line, as the collapsed row shows it, or null.</summary>
    internal string? ShortText { get; init; }

    /// <summary>Whether the row has text a person can copy (a row of a note only has none).</summary>
    internal bool HasText => Parts.Count > 0;

    /// <summary>
    ///     The screen-reader name, through RowAccessibleName.Columns (M6): what the collapsed row shows (P3-MINIMAL
    ///     D.1), the whole line included, no mark (R2-4); the full When lines and the mark are read inside the opened
    ///     row.
    /// </summary>
    public override string ToString() => RowAccessibleName.Columns(NumberText, Speaker, LineText, ShortText);
}

/// <summary>The fixed column of a response row, in pixels: the number (the text takes the rest).</summary>
internal readonly record struct ResponseRowColumns(double Number);

/// <summary>
///     The planned list: its rows, the count line, the order's note when the order is ours to name (merged, dump, the
///     file's chain; none for one plugin's stored order), the lines every row shares (said once), the mark every row
///     shares (said once, with its explanation) and whether any shown line has a state (the legend is drawn only
///     then).
/// </summary>
internal sealed record ResponseListPlan(
    IReadOnlyList<ResponseRow> Rows,
    string CountText,
    string? OrderNote,
    IReadOnlyList<ConditionLine> SharedLines,
    string? SharedMark,
    bool HasStates)
{
    /// <summary>The shared mark's reason, meaning and assumption, or null.</summary>
    internal string? SharedMarkDetail { get; init; }

    /// <summary>The header's short line of what every row shares (ConditionShortForm.ForShared), or null.</summary>
    internal ShortWhen? SharedShort { get; init; }

    /// <summary>
    ///     The count line's Info tooltip, every note of ours once: the order's note, the shared mark's detail and the
    ///     short form's rule (Dialogue_Short_Note, when a shown row has a condition line, unless the rows are a classic
    ///     view's that the rule does not fit: ClassicDialogueLine.ShortFormRuleApplies); null when there is none.
    /// </summary>
    internal string? InfoNote { get; init; }

    /// <summary>Which order the rows' Details line names (None: no line).</summary>
    internal TestOrderKind TestOrder { get; init; }
}

/// <summary>
///     Plans a topic's response rows up front, by arithmetic: every row's mark is needed for the shared mark and the
///     legend. No row is dropped and no order is applied but the source's or, where the game has one, the story order
///     the step's DialogueStoryChain gives (design 2.9, M1, M5, S3; DIALOGUE-STORY-ORDER B.1).
/// </summary>
internal static class ResponseRowPlan
{
    /// <summary>Plans the shown responses, in their order.</summary>
    /// <param name="shown">The responses under the step's filters, in the source's order.</param>
    /// <param name="order">Where the order comes from.</param>
    /// <param name="speakerName">The resolved name of a stored speaker FormID.</param>
    /// <param name="when">When a response is said (DialogueResponseWhen.Describe).</param>
    /// <param name="header">
    ///     The header's player line as drawn, or null when the header draws none (hidden because it says the title
    ///     again counts as none): when it is the player's, a Morrowind Choice line is not said again on the rows.
    /// </param>
    /// <param name="strings">The display strings.</param>
    /// <param name="subtitle">The subtitles CSV's text of an INFO without stored text, or null.</param>
    /// <param name="game">
    ///     The game of the records: each row's flag words are the flags the response stores, read for it
    ///     (StoredInfoFlags). Unknown (left out) reads the model's flags only.
    /// </param>
    /// <param name="story">
    ///     The step's story chain, whose rows <paramref name="shown" /> are, in its order (DialogueStoryChain.Arrange),
    ///     or null: then every row's stored place is its number and no Details line is drawn. Where the story order was
    ///     applied (a rule, two or more rows, a keyed line) each row gets the Details line and the count's note begins
    ///     with the story sentence; with a rule and no keyed line, the no-key sentence and no Details line.
    /// </param>
    internal static ResponseListPlan Build(IReadOnlyList<DialogueRecord> shown, ResponseOrderSource order,
        Func<uint?, string> speakerName, Func<DialogueRecord, ResponseWhen> when, PlayerLine? header,
        IStringCatalog strings, Func<uint, string?>? subtitle = null, BethesdaGame game = BethesdaGame.Unknown,
        DialogueStoryChain? story = null, IReadOnlyDictionary<uint, DialogueRecord>? sharedTargets = null)
    {
        ArgumentNullException.ThrowIfNull(shown);
        if (story is not null && story.Nodes.Count != shown.Count)
        {
            throw new ArgumentException("The story chain holds another number of rows than the shown list.",
                nameof(story));
        }
        ArgumentNullException.ThrowIfNull(speakerName);
        ArgumentNullException.ThrowIfNull(when);
        ArgumentNullException.ThrowIfNull(strings);
        var whens = shown.Select(when).ToList();

        // A Morrowind Choice line (marked by Tes3ResponseWhen, never matched by text) says what the header's player
        // line says: when that line is drawn and is the player's, the Choice line leaves every row, one row too.
        if (header is { SaidByPlayer: true })
        {
            whens = whens.Select(WithoutChoiceLines).ToList();
        }

        // Lines every row shares are said once above the rows.
        var shared = ResponseListLayout.SharedLines(whens, include: true);

        // A mark is said once only when every row has the same mark for the same reason.
        var sharedMark = SharedMark(whens);

        // The rows' own lines, and how many rows hold each (the short form names the rarest: ConditionShortForm).
        var own = whens.Select(entry => entry.WithoutLines(shared)).ToList();
        var counts = ConditionShortForm.Counts(own);

        // The Details line (B.2): the row's place in its topic's WHOLE chain (counted before any filter or Choice
        // split: second fix list A1), only where the order was arranged (each fact once: Q15) and the places are
        // known.
        var testOrder = story is { Rule: not null, Arranged: true, Source.WholeCount: not null } && shown.Count >= 2
            ? story.TestOrder
            : TestOrderKind.None;
        var testOrderTip = TestOrderTooltip(testOrder, story?.Rule, strings);
        var wholeCount = story?.Source.WholeCount ?? shown.Count;
        var rows = new List<ResponseRow>(shown.Count);
        var firstWithWords = new Dictionary<string, ResponseRow>(StringComparer.Ordinal);
        for (var i = 0; i < shown.Count; i++)
        {
            var storedIndex = story?.StoredPositions[i] ?? i;
            var storedPosition = storedIndex + 1;
            var wholePlace = story?.Source.WholePlaceOf(storedIndex) ?? storedPosition;
            var plain = Row(shown[i], i + 1, speakerName, own[i], sharedMark is null, strings, subtitle, counts, game,
                sharedTargets);
            var row = plain with
            {
                StoredPosition = storedPosition,
                TestOrderText = TestOrderLine(testOrder, wholePlace, wholeCount, strings),
                TestOrderTip = testOrderTip
            };
            if (row.Parts.Count > 0 && row.TextNote is null)
            {
                var words = Joined(row);
                if (firstWithWords.TryGetValue(words, out var same))
                {
                    row = row with
                    {
                        SameWordsAs = same.Number,
                        SameWordsAsText = same.NumberText
                    };
                }
                else
                {
                    firstWithWords.Add(words, row);
                }
            }

            rows.Add(row);
        }

        var sharedShort = ConditionShortForm.ForShared(shared, sharedMark, strings);
        var classic = ClassicDialogueLine.FirstOf(shown);
        var orderNote = OrderNoteFor(shown.Count, order, story, strings, classic);
        // The short form's rule is said once when any shown row has a condition (R1: a row whose conditions are all in
        // script terms has no short line, and this note says so once), unless the rows are a classic view's that the
        // rule does not fit (ClassicDialogueLine.ShortFormRuleApplies: a Battlespire row holds one line, in words).
        var ruleApplies = classic?.ShortFormRuleApplies ?? true;
        var shortNote = ruleApplies && (shared.Count > 0 || rows.Exists(row => row.When.Lines.Count > 0))
            ? strings.GetString("Dialogue_Short_Note")
            : null;
        var infoNote = string.Join(" ", new[] { orderNote, sharedMark?.Detail, shortNote }.OfType<string>());
        var hasStates = shared.Any(line => line.Truth is not null) ||
                        rows.Exists(row => row.When.Lines.Any(line => line.Truth is not null));
        var countText = order == ResponseOrderSource.ScriptWalk
            ? ClassicDialogueLine.CountLineOf(shown, strings)
            : CountText(shown.Count, strings);
        return new ResponseListPlan(rows, countText, orderNote, shared, sharedMark?.MarkText, hasStates)
        {
            SharedMarkDetail = sharedMark?.Detail,
            SharedShort = sharedShort,
            InfoNote = infoNote.Length == 0 ? null : infoNote,
            TestOrder = testOrder
        };
    }

    /// <summary>
    ///     One response as a row (a follow-up response too): the speaker ("Speaker not named" when the data names
    ///     none), its parts, its flag words and its texts; with <paramref name="counts" /> (the list's
    ///     ConditionShortForm.Counts) also its short line, which a follow-up does not draw. Its flag words are the
    ///     flags the response stores, read for <paramref name="game" /> (StoredInfoFlags; Unknown: the model's).
    /// </summary>
    internal static ResponseRow Row(DialogueRecord info, int number, Func<uint?, string> speakerName,
        ResponseWhen when, bool showMark, IStringCatalog strings, Func<uint, string?>? subtitle = null,
        IReadOnlyDictionary<string, int>? counts = null, BethesdaGame game = BethesdaGame.Unknown,
        IReadOnlyDictionary<uint, DialogueRecord>? sharedTargets = null)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(speakerName);
        ArgumentNullException.ThrowIfNull(when);
        ArgumentNullException.ThrowIfNull(strings);
        var culture = strings.Culture;
        string speaker;
        if (info.Classic is { } classic)
        {
            // A classic view row says its speaker (a Fallout float over the player: "The player").
            speaker = classic.SpeakerWords(info.SpeakerFormId, speakerName, strings);
        }
        else if (info.SpeakerFormId is > 0)
        {
            speaker = speakerName(info.SpeakerFormId);
        }
        else if (info.Tes3?.Speaker is { Length: > 0 } storedId)
        {
            // A Morrowind ONAM that resolves to no actor: the INFO names a speaker, so its stored id is shown.
            speaker = storedId;
        }
        else
        {
            speaker = strings.GetString("Dialogue_Speaker_Unnamed");
        }

        var parts = StarfieldSharedResponses.For(info, sharedTargets)
            .Where(response => !string.IsNullOrEmpty(response.Text))
            .Select(response => new ResponsePart(response.Text!,
                response.EmotionType == 0
                    ? null
                    : strings.Format("Dialogue_Emotion", response.EmotionName, response.EmotionValue.ToString(culture)),
                (int)response.EmotionType, response.EmotionValue))
            .ToList();

        string? note = null;
        if (info.Classic is { } classicRow)
        {
            // A classic view row's note: a Fallout float's object, or the reader's words in place of a text that is no
            // constant; a Battlespire narration, status line, missing line or the game's hang.
            note = classicRow.Note(strings);
        }
        else if (parts.Count == 0)
        {
            // A Fallout 4 INFO keeps the order it had before F4-SCENE-READ read its DNAM: the subtitles CSV's text
            // first (its fix list item 8), then the shared note. Every other game (Skyrim) keeps the shared note first.
            if (info.SharedInfoFormId is > 0 &&
                (info.Fallout4 is null || subtitle?.Invoke(info.FormId) is not { Length: > 0 }))
            {
                note = strings.GetString("Dialogue_TextShared");
            }
            else if (subtitle?.Invoke(info.FormId) is { Length: > 0 } fromSubtitles)
            {
                parts.Add(new ResponsePart(fromSubtitles, null, 0, 0));
                note = strings.GetString("Dialogue_TextFromSubtitles");
            }
            else
            {
                note = strings.GetString("Dialogue_TextMissing");
            }
        }

        var stored = StoredInfoFlags.For(info, game);
        var flags = new List<string>();
        if (stored.IsGoodbye)
        {
            flags.Add(strings.GetString("Dialogue_Flag_Goodbye"));
        }

        if (stored.IsSayOnce)
        {
            flags.Add(strings.GetString("Dialogue_Flag_SayOnce"));
        }

        // The speech challenge's difficulty is said once, in the header (the owner: "Some labels are redundant").
        var showsMark = showMark && when.Mark is not null;
        var line = parts.Count > 0 ? string.Join(" ", parts.Select(part => part.Text)) : note ?? "";
        var shortWhen = counts is null ? null : ConditionShortForm.For(when, counts, strings);
        return new ResponseRow(number, info.FormId, speaker, parts, when, null, flags, showsMark,
            info.SharedInfoFormId is > 0 ? info.SharedInfoFormId : null)
        {
            // A classic view's speaker is a view id, no record: nothing to link.
            SpeakerFormId = info.Classic is null && info.SpeakerFormId is > 0 ? info.SpeakerFormId : null,
            NumberText = info.Classic?.Label ?? number.ToString(culture),
            LineText = line,
            TextNote = note,
            MarkText = showsMark ? when.MarkText : null,
            Short = shortWhen,
            ShortText = shortWhen is null
                ? null
                : strings.Format("Dialogue_LineName", strings.GetString("Dialogue_When"), shortWhen.Text)
        };
    }

    /// <summary>
    ///     "Copy response": "2. Newheim the Portly: line", then "When: " and the lines every row shares and the row's
    ///     own, joined by '; ' (what the opened row's Details lists), then the mark when the row shows one (inside a
    ///     conversation the row's verdict, which stands for the mark: NV-ANSWER), then the Details line of its place
    ///     ("1st of 3 in the file.") where one is drawn, one per line; null for a row without text (nothing is copied).
    /// </summary>
    internal static string? CopyText(ResponseRow row, IStringCatalog strings,
        IReadOnlyList<ConditionLine>? shared = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(strings);
        if (!row.HasText)
        {
            return null;
        }

        var lines = new List<string>
        {
            strings.Format("Dialogue_Copy_Numbered", row.NumberText,
                strings.Format("Dialogue_LineName", row.Speaker, Joined(row)))
        };
        var when = (shared ?? Array.Empty<ConditionLine>()).Concat(row.When.Lines).ToList();
        if (when.Count > 0)
        {
            lines.Add(strings.Format("Dialogue_LineName", strings.GetString("Dialogue_When"),
                string.Join("; ", when.Select(line => line.Text))));
        }

        if (row.MarkText is not null)
        {
            lines.Add(row.MarkText);
        }

        if (row.Verdict is not null)
        {
            lines.Add(row.Verdict);
        }

        if (row.TestOrderText is not null)
        {
            lines.Add(row.TestOrderText);
        }

        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    ///     "Copy line": the parts' text joined by a space, exactly as stored (%PCName included); null for a row
    ///     without text.
    /// </summary>
    internal static string? LineCopyText(ResponseRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.HasText ? Joined(row) : null;
    }

    /// <summary>
    ///     Which row is selected and which row the list scrolls to once a plan is shown (M1): the step's selected
    ///     response when the plan holds it, and the list scrolls to it; else, when the step is ENTERED with a row the
    ///     answer names (<paramref name="bringIntoView" />, NV-ANSWER: the first named row), no selection and the list
    ///     scrolls to that row (never selected: DESIGN-WALK-R3 M6); else no selection, and the list scrolls to the
    ///     anchor row clamped to the plan (a restore's first visible row), or nowhere. A restore and a re-show pass no
    ///     <paramref name="bringIntoView" />.
    /// </summary>
    internal static (int? Selected, int? ScrollTo) AfterShown(ResponseListPlan plan, uint? selectedInfo,
        int? anchorRow, int? bringIntoView = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (selectedInfo is { } info && IndexOf(plan, info) is { } index)
        {
            return (index, index);
        }

        if (bringIntoView is { } named && named >= 0 && named < plan.Rows.Count)
        {
            return (null, named);
        }

        if (anchorRow is { } anchor && plan.Rows.Count > 0)
        {
            return (null, Math.Clamp(anchor, 0, plan.Rows.Count - 1));
        }

        return (null, null);
    }

    /// <summary>
    ///     The row's fixed column (S6): the number column fits the plan's longest number at the text scale (its digit
    ///     count, 10 px a digit and 8 px of space at 100 %: "1409" in 48), scaled. The words column and More are gone
    ///     (P3-MINIMAL: their words are in the opened row, the stored rows in Record details).
    /// </summary>
    internal static ResponseRowColumns ColumnWidths(int rowCount, double textScale)
    {
        return Columns(Math.Max(1, rowCount).ToString(CultureInfo.InvariantCulture).Length, textScale);
    }

    /// <summary>
    ///     The row's fixed column fitting the plan's longest <see cref="ResponseRow.NumberText" /> (a classic view's
    ///     label: a Fallout "1.27" is four characters); for every other game the digits of the row count, as
    ///     <see cref="ColumnWidths(int, double)" /> gives.
    /// </summary>
    internal static ResponseRowColumns ColumnWidths(IReadOnlyList<ResponseRow> rows, double textScale)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var longest = 1;
        foreach (var row in rows)
        {
            longest = Math.Max(longest, row.NumberText.Length);
        }

        return Columns(longest, textScale);
    }

    /// <summary>The index of the row of an INFO (a linked response), or null.</summary>
    internal static int? IndexOf(ResponseListPlan plan, uint infoFormId)
    {
        ArgumentNullException.ThrowIfNull(plan);
        for (var i = 0; i < plan.Rows.Count; i++)
        {
            if (plan.Rows[i].InfoFormId == infoFormId)
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>
    ///     "3 responses" for every source (the order is named in the Info tooltip, OrderNote: the main session's
    ///     ruling 3 of P3-MINIMAL); "1 response"; nothing for no rows.
    /// </summary>
    internal static string CountText(int count, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        if (count == 0)
        {
            // No count line and no order words for no rows (M6): the footer says why there is nothing.
            return "";
        }

        if (count == 1)
        {
            return strings.GetString("Dialogue_ResponseCount_One");
        }

        return strings.Format("Dialogue_ResponseCount_Many", count.ToString(strings.Culture));
    }

    /// <summary>
    ///     The order's note where its words are ours or need saying (merged, dump); null for one plugin. A classic
    ///     view's note (how its rows were read: the OrderNote of <paramref name="classic" />, the first view row shown)
    ///     is said for one row too; null without a view row.
    /// </summary>
    internal static string? OrderNote(int count, ResponseOrderSource order, IStringCatalog strings,
        ClassicDialogueLine? classic = null)
    {
        ArgumentNullException.ThrowIfNull(strings);
        if (count == 0 || (count < 2 && order != ResponseOrderSource.ScriptWalk))
        {
            return null;
        }

        return order switch
        {
            ResponseOrderSource.MergedLoadOrder => strings.GetString("Dialogue_Order_MergedNote"),
            ResponseOrderSource.MemoryDump => strings.GetString("Dialogue_Order_DumpNote"),
            ResponseOrderSource.PluginChain => strings.GetString("Dialogue_Order_FileOrderNote"),
            ResponseOrderSource.ScriptWalk => classic?.OrderNote(strings),
            _ => null
        };
    }

    /// <summary>
    ///     The count's (i) note on the order (DIALOGUE-STORY-ORDER A.1, B.3; STORY-OB fix list S1, S2): none for fewer
    ///     than two rows; a game with story order where it was applied: its two sentences, or the first alone where a
    ///     slice whose speaker is not named holds a key; with a rule and no keyed line: the rule's no-key note ("In the
    ///     order the file stores them: no line here can be ordered by its own quest's stages."), or today's note where
    ///     the rule has none (Morrowind: STORY-MW); every other game today's note (<see cref="OrderNote" />), New Vegas
    ///     included.
    /// </summary>
    private static string? OrderNoteFor(int count, ResponseOrderSource order, DialogueStoryChain? story,
        IStringCatalog strings, ClassicDialogueLine? classic)
    {
        if (count < 2 && order != ResponseOrderSource.ScriptWalk)
        {
            return null;
        }

        if (story is not { Rule: { } rule })
        {
            return OrderNote(count, order, strings, classic);
        }

        if (!story.Arranged)
        {
            return rule.NoKeyNoteKey is { } noKey
                ? strings.GetString(noKey)
                : OrderNote(count, order, strings, classic);
        }

        return strings.GetString(story.NotNamedKeyed ? rule.StagesOnlyNoteKey : rule.NoteKey);
    }

    /// <summary>
    ///     A row's Details line: File "{1st} of {n} in the file.", Read "The game tests this response {1st} of {n}." in
    ///     English (Ordinals.En); where the culture has no ordinal rule here, the plain number (File through
    ///     Dialogue_TestOrder_Plain, Read through the same key); null for None.
    /// </summary>
    private static string? TestOrderLine(TestOrderKind kind, int position, int count, IStringCatalog strings)
    {
        if (kind == TestOrderKind.None)
        {
            return null;
        }

        var culture = strings.Culture;
        var total = count.ToString(culture);
        var ordinal = Ordinals.HasRule(culture) ? Ordinals.En(position) : position.ToString(culture);
        if (kind == TestOrderKind.Read)
        {
            return strings.Format("Dialogue_TestOrder_Read", ordinal, total);
        }

        return strings.Format(Ordinals.HasRule(culture) ? "Dialogue_TestOrder_File" : "Dialogue_TestOrder_Plain",
            ordinal, total);
    }

    /// <summary>
    ///     The Details line's tooltip: File "The order the file stores them in. How {game} orders them is not read.";
    ///     Read the rule's provenance (its ReadTipKey); null for None or without a rule.
    /// </summary>
    private static string? TestOrderTooltip(TestOrderKind kind, StoryOrderRule? rule, IStringCatalog strings)
    {
        if (rule is null)
        {
            return null;
        }

        return kind switch
        {
            TestOrderKind.File => strings.Format("Dialogue_TestOrder_FileTip", rule.GameName),
            TestOrderKind.Read when rule.ReadTipKey is { } tip => strings.GetString(tip),
            _ => null
        };
    }

    private static string Joined(ResponseRow row) => string.Join(" ", row.Parts.Select(part => part.Text));

    private static ResponseRowColumns Columns(int characters, double textScale)
    {
        var scale = textScale > 0 ? textScale : 1;
        return new ResponseRowColumns(Math.Ceiling((characters * 10 + 8) * scale));
    }

    private static ResponseWhen WithoutChoiceLines(ResponseWhen when)
    {
        var choices = when.Lines.Where(line => line.IsChoice).ToList();
        return choices.Count == 0 ? when : when.WithoutLines(choices);
    }

    /// <summary>
    ///     The mark every row has with the same reason (M3), or null: two or more rows, else none is shared.
    /// </summary>
    private static ResponseWhen? SharedMark(List<ResponseWhen> whens)
    {
        if (whens.Count < 2 || whens[0].Mark is null)
        {
            return null;
        }

        var first = whens[0];
        return whens.TrueForAll(entry => entry.Mark == first.Mark &&
                                         string.Equals(entry.Reason, first.Reason, StringComparison.Ordinal))
            ? first
            : null;
    }
}
