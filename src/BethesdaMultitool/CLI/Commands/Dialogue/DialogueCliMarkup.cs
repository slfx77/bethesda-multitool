using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>
///     The dialogue commands' cells for Spectre.Console, which reads a table cell and a MarkupLine text as markup ("["
///     opens a style tag). A record's own text, a file name or what the user typed goes through
///     <see cref="Literal" /> so it prints as itself: before, a stored "[Speech 30]" or the topic Flags marks ended the
///     command with "Encountered malformed markup tag" (DIALOGUE-CLI-MARKUP). Styling the code writes ("[dim]",
///     "[red]") stays markup.
/// </summary>
internal static class DialogueCliMarkup
{
    /// <summary>
    ///     <paramref name="text" /> as markup that renders exactly that text: every "[" and "]" doubled
    ///     (<see cref="Markup.Escape" />). Text without brackets comes back unchanged; null gives an empty cell.
    /// </summary>
    /// <param name="text">A record's text, a file name or a value the user typed.</param>
    /// <returns>The literal cell.</returns>
    internal static string Literal(string? text)
    {
        return string.IsNullOrEmpty(text) ? "" : Markup.Escape(text);
    }

    /// <summary>
    ///     The Flags cell of <c>dialogue topic</c>: the stored byte, then " [Rumors]" (bit 0) and " [TopLevel]" (bit 1)
    ///     as literal text, the words the command has printed since its first version (for example "0x02 [TopLevel]").
    /// </summary>
    /// <param name="topic">The topic whose flags are printed.</param>
    /// <returns>The literal cell.</returns>
    internal static string TopicFlags(DialogTopicRecord topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        if (topic.StarfieldSubtype.HasValue)
        {
            return $"0x{topic.TopicFlags.GetValueOrDefault():X2}";
        }

        var text = $"0x{topic.Flags:X2}";
        if (topic.IsRumors)
        {
            text += " [Rumors]";
        }

        if (topic.IsTopLevel)
        {
            text += " [TopLevel]";
        }

        return Literal(text);
    }
}
