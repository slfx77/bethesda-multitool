using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A response's conditions in one short line (QUEST-DIALOGUE-UI P3-MINIMAL B.2): the mark's icon when the row
///     shows its mark, the named line's words, and how many lines more. <see cref="Text" /> is the line as read
///     ("Stage of Newheim's Flagon is 33 and 1 more"); <see cref="Name" /> is what a screen reader says;
///     <see cref="Tooltip" /> the named line's full text and its own note.
/// </summary>
internal sealed record ShortWhen(NewGameMark? Icon, string Named, int More, string Text, string? Tooltip)
{
    /// <summary>The screen-reader name: the mark's words when the icon is shown, then "When: " and the text.</summary>
    internal string Name { get; init; } = Text;

    /// <summary>The icon's tooltip: the mark's words, reason, meaning and assumption (null without an icon).</summary>
    internal string? IconTooltip { get; init; }

    /// <summary>
    ///     The part of <see cref="Text" /> a narrow row may cut with an ellipsis (the named words, after "Every
    ///     response: " in the header); <see cref="Tail" /> is the rest (" and 2 more"), never cut.
    /// </summary>
    internal string Head { get; init; } = Text;

    /// <summary>The count of the other lines as the line ends (" and 2 more"), or empty.</summary>
    internal string Tail { get; init; } = "";
}

/// <summary>
///     The short form of a response's conditions (P3-MINIMAL B.2, B.3). OURS, mechanical, stated once in the count
///     line's Info tooltip (Dialogue_Short_Note): the line named is the phrased line (no part in script terms) that
///     the FEWEST shown rows hold, ties to the first in stored order; it ranks nothing by meaning. An OR group reads
///     its first stored member and "or n others"; a Morrowind journal line reads without its entry text; the other
///     lines are counted ("and n more"). A line that names no condition in words is not drawn (the main session's
///     R1): a row whose lines are all in script terms has no short line, and the Info note says once that a row
///     without one may still have conditions. The icon is the row's mark, never a line's state.
/// </summary>
internal static class ConditionShortForm
{
    /// <summary>For each line key (ResponseListLayout.LineKey), how many rows hold that line (a row once).</summary>
    internal static Dictionary<string, int> Counts(IEnumerable<ResponseWhen> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            foreach (var key in row.Lines.Select(ResponseListLayout.LineKey).Distinct(StringComparer.Ordinal))
            {
                counts[key] = counts.GetValueOrDefault(key) + 1;
            }
        }

        return counts;
    }

    /// <summary>
    ///     A row's short line from its own lines (after the shared and Choice lines left them), or null when none of
    ///     them is phrased (none, or all in script terms). <paramref name="showMark" />: the rows' marks differ, so the
    ///     row's mark leads the line.
    /// </summary>
    internal static ShortWhen? For(ResponseWhen own, IReadOnlyDictionary<string, int> counts, bool showMark,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(counts);
        ArgumentNullException.ThrowIfNull(strings);
        var lines = own.Lines;
        if (lines.Count == 0)
        {
            return null;
        }

        ConditionLine? named = null;
        var fewest = int.MaxValue;
        foreach (var line in lines)
        {
            if (line.IsScript)
            {
                continue;
            }

            var held = counts.GetValueOrDefault(ResponseListLayout.LineKey(line), 1);
            if (held < fewest)
            {
                fewest = held;
                named = line;
            }
        }

        if (named is null)
        {
            return null;
        }

        var mark = showMark ? own : null;
        var words = Words(named, strings);
        return Make(mark, words, lines.Count - 1, WithMore(words, lines.Count - 1, strings), Tooltip(named),
            strings);
    }

    /// <summary>
    ///     The header's line for what every row shares (B.3): "Every response: " and the first phrased shared line in
    ///     stored order with " and n more"; the shared mark's words when no shared line is phrased (R1); null for
    ///     neither. <paramref name="sharedMark" /> is the mark every row has for the same reason, or null.
    /// </summary>
    internal static ShortWhen? ForShared(IReadOnlyList<ConditionLine> shared, ResponseWhen? sharedMark,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(strings);
        var first = shared.FirstOrDefault(line => !line.IsScript);
        if (first is null)
        {
            if (sharedMark?.MarkText is not { Length: > 0 } markText)
            {
                return null;
            }

            var only = LowerFirst(markText, strings);
            return Make(sharedMark, only, 0, strings.Format("Dialogue_Short_Every", only), sharedMark.Detail,
                strings, every: true);
        }

        var words = Words(first, strings);
        return Make(sharedMark, words, shared.Count - 1,
            strings.Format("Dialogue_Short_Every", WithMore(words, shared.Count - 1, strings)), Tooltip(first),
            strings, every: true);
    }

    /// <summary>The named line's words: its short parts, an OR group's first member with "or n others".</summary>
    internal static string Words(ConditionLine line, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(strings);
        var text = line.ShortParts is { } parts ? string.Concat(parts.Select(part => part.Text)) : line.Text;
        if (line.Alternatives < 2)
        {
            return text;
        }

        var others = line.Alternatives - 1;
        return others == 1
            ? strings.Format("Dialogue_Short_OrOne", text)
            : strings.Format("Dialogue_Short_Or", text, others.ToString(strings.Culture));
    }

    private static string WithMore(string words, int more, IStringCatalog strings) =>
        more > 0 ? strings.Format("Dialogue_Short_More", words, more.ToString(strings.Culture)) : words;

    private static string Tooltip(ConditionLine line) =>
        line.Tooltip is { Length: > 0 } note ? line.Text + Environment.NewLine + note : line.Text;

    private static ShortWhen Make(ResponseWhen? mark, string named, int more, string text, string? tooltip,
        IStringCatalog strings, bool every = false)
    {
        var icon = mark?.Mark;
        var spoken = every ? text : strings.Format("Dialogue_LineName", strings.GetString("Dialogue_When"), text);
        string? iconTooltip = null;
        if (icon is not null && mark!.MarkText is { Length: > 0 } markText)
        {
            iconTooltip = strings.Format("Dialogue_NewGame_MarkName", markText, mark.Detail);
            spoken = RowAccessibleName.Columns(markText, spoken);
        }

        // The head is the line up to its count of the others; a catalog whose words put the count first keeps the
        // whole line as the head (nothing is cut that the count needs).
        var head = every ? strings.Format("Dialogue_Short_Every", named) : named;
        var tail = "";
        if (more > 0 && text.StartsWith(head, StringComparison.Ordinal))
        {
            tail = text[head.Length..];
        }
        else
        {
            head = text;
        }

        return new ShortWhen(icon, named, more, text, tooltip)
        {
            Name = spoken,
            IconTooltip = iconTooltip,
            Head = head,
            Tail = tail
        };
    }

    private static string LowerFirst(string text, IStringCatalog strings) =>
        text.Length == 0 ? text : char.ToLower(text[0], strings.Culture) + text[1..];
}
