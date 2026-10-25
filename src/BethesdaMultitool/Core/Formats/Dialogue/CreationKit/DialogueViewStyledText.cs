namespace BethesdaMultitool.Core.Formats.Dialogue.CreationKit;

/// <summary>A literal text run with the small, non-executable style subset used by CK sidecars.</summary>
public sealed record DialogueViewTextRun(string Text, bool Bold, bool Italic, bool Underline);

/// <summary>The bounded source text and typography used by a non-table label, without legacy size or alignment conversion.</summary>
/// <param name="Text">The item's direct authored text, separate from aggregate inspection text.</param>
/// <param name="FontFamily">A literal family name, or empty for the viewer's inherited family.</param>
/// <param name="Bold">The explicit font's bold flag.</param>
/// <param name="Italic">The explicit font's italic flag.</param>
/// <param name="Underline">The explicit font's underline flag.</param>
/// <param name="Strikeout">The explicit font's strikeout flag.</param>
/// <param name="StyledText">Whether the shape explicitly enables the existing inert b/i/u subset.</param>
public sealed record DialogueViewLabelText(string Text, string FontFamily, bool Bold, bool Italic,
    bool Underline, bool Strikeout, bool StyledText);

/// <summary>Interprets only balanced b/i/u tags; unknown or malformed markup stays literal.</summary>
public static class DialogueViewStyledText
{
    /// <summary>Reads styled text without HTML, links, scripts, external resources, or recursive parsing.</summary>
    public static IReadOnlyList<DialogueViewTextRun> Read(string text, bool enabled)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!enabled) { return [new(text, false, false, false)]; }
        var runs = new List<DialogueViewTextRun>();
        var stack = new Stack<char>();
        var position = 0;
        while (position < text.Length)
        {
            var open = text.IndexOf('<', position);
            var end = open < 0 ? text.Length : open;
            if (end > position)
            {
                runs.Add(new DialogueViewTextRun(Decode(text[position..end]), stack.Contains('b'), stack.Contains('i'), stack.Contains('u')));
            }
            if (open < 0) { position = text.Length; break; }
            var close = text.IndexOf('>', open + 1);
            if (close < 0) { return Literal(text); }
            var tag = text[(open + 1)..close];
            if (runs.Count > 4096) { return Literal(text); }
            if (tag.Length == 1 && (tag[0] is 'b' or 'i' or 'u') && stack.Count < 32)
            {
                stack.Push(tag[0]);
            }
            else if (tag.Length == 2 && tag[0] == '/' && stack.TryPeek(out var current) && current == tag[1])
            {
                stack.Pop();
            }
            else { return Literal(text); }
            position = close + 1;
        }
        return stack.Count == 0 ? runs : Literal(text);
    }

    private static IReadOnlyList<DialogueViewTextRun> Literal(string text) => [new(text, false, false, false)];
    private static string Decode(string text) => text.Replace("&lt;", "<", StringComparison.Ordinal)
        .Replace("&gt;", ">", StringComparison.Ordinal).Replace("&amp;", "&", StringComparison.Ordinal);
}
