using System.Text;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

internal static class DialogueTranscriptText
{
    /// <summary>Keep paragraph breaks, tokens and interior spacing. Daggerfall's stored short lines reflow together.</summary>
    internal static string ForReading(string text, bool reflow)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!text.AsSpan().ContainsAny('\r', '\n'))
        {
            return text.Trim();
        }

        var result = new StringBuilder(text.Length);
        var paragraphBreak = false;
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            var words = line.AsSpan().Trim();
            if (words.IsEmpty)
            {
                paragraphBreak = true;
                continue;
            }

            if (result.Length > 0)
            {
                result.Append(paragraphBreak ? "\n\n" : reflow ? " " : "\n");
            }

            result.Append(words);
            paragraphBreak = false;
        }

        return result.ToString();
    }
}
