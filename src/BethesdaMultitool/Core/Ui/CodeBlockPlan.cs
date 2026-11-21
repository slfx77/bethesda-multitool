namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     How one script is drawn as code in the Records and Dialogue tabs (QUEST-DIALOGUE-UI R2-1, design R2 section 1):
///     its lines, whether it scrolls, what Copy copies and whether its scroller takes the keyboard. The App's
///     CodeBlockView draws it: a surface with a visible edge, indented <see cref="Indent" /> under its label, in the
///     app's code face. One cap for every inline script: <see cref="MaxInlineLines" /> lines, then it scrolls; a
///     script record's own text is shown whole.
/// </summary>
internal sealed record CodeBlockPlan
{
    /// <summary>An inline script shows at most this many lines; a longer one scrolls inside its surface.</summary>
    internal const int MaxInlineLines = 20;

    /// <summary>The height of one line of the code text: the type ramp's Body (14 on a 20 epx line).</summary>
    internal const double LineHeight = 20;

    /// <summary>The block's left edge to the right of its label's: one TreeView indent step.</summary>
    internal const double Indent = 16;

    /// <summary>The padding above and below the code text, inside the surface's edge.</summary>
    internal const double VerticalPadding = 8;

    /// <summary>The highest a scrolling block's text area grows: 20 lines, 400 epx.</summary>
    internal const double ViewportMaxHeight = MaxInlineLines * LineHeight;

    /// <summary>The highest a scrolling block's scroller grows: the 20 lines and the padding, 416 epx.</summary>
    internal const double ScrollerMaxHeight = ViewportMaxHeight + (2 * VerticalPadding);

    /// <summary>The script's text as stored: what the block shows and what Copy copies (CRLF kept).</summary>
    public required string Text { get; init; }

    /// <summary>Whether the script sits inside another record or is the record itself.</summary>
    public CodeBlockKind Kind { get; init; }

    /// <summary>The number of lines the block shows (<see cref="CountLines" />).</summary>
    public int LineCount { get; init; }

    /// <summary>Whether the block scrolls: an inline script of more than <see cref="MaxInlineLines" /> lines.</summary>
    public bool Scrolls { get; init; }

    /// <summary>What the Copy button and the block's menu copy: the whole text as stored.</summary>
    public string CopyText => Text;

    /// <summary>The plan of one script.</summary>
    internal static CodeBlockPlan For(string text, CodeBlockKind kind)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = CountLines(text);
        return new CodeBlockPlan
        {
            Text = text,
            Kind = kind,
            LineCount = lines,
            Scrolls = kind == CodeBlockKind.Inline && lines > MaxInlineLines
        };
    }

    /// <summary>
    ///     The lines a text shows: its line breaks plus one, a trailing break not counted (the rule of the stage
    ///     summary's "1 line", QuestStageEntrySection); none for an empty text.
    /// </summary>
    internal static int CountLines(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 0 ? 0 : text.TrimEnd('\r', '\n').Split('\n').Length;
    }

    /// <summary>
    ///     Whether a value the record panel draws is a code block: one its producer marked as code (script source, a
    ///     reconstruction, compiled script bytes), and not empty. A line break alone makes no block: a value of several
    ///     lines nobody marked (an NPC's FaceGen "Raw Hex", a list item's text) keeps the panel's drawing of HEAD.
    /// </summary>
    internal static bool IsCodeValue(bool isCode, string? value) => isCode && !string.IsNullOrEmpty(value);

    /// <summary>
    ///     Whether the block's scroller is a tab stop: a block that scrolls, in a panel (Fields), so the keyboard
    ///     reaches and scrolls it; never inside a list row (the conversation), where the arrow keys at its ends would
    ///     move the list's selection. There the Copy button is the keyboard's route.
    /// </summary>
    internal bool IsTabStop(bool insideListRow) => Scrolls && !insideListRow;

    /// <summary>
    ///     The row that labels the code item at <paramref name="codeIndex" /> of a list: the item before it when that
    ///     one has a name ("Result Script"), else -1, the row that opened the list ("Source Text").
    /// </summary>
    internal static int LabelIndex(IReadOnlyList<string> names, int codeIndex)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentOutOfRangeException.ThrowIfNegative(codeIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(codeIndex, names.Count);
        return codeIndex > 0 && !string.IsNullOrEmpty(names[codeIndex - 1]) ? codeIndex - 1 : -1;
    }
}
