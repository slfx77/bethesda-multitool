using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     The Quest view's one Info button per section (QUEST-DIALOGUE-UI R2-4): the notes of the sentences of ours in a
///     section's rows (What it does: Quest_ScriptNote; an xEdit flag label: Quest_XEditLabelNote) are said once, on
///     the section's header, where an Info icon used to follow every such sentence (Q15, Q21). A section runs from its
///     header to the next header. The rows keep their notes as help text (QuestSummaryView).
/// </summary>
internal static class QuestSectionNotes
{
    /// <summary>
    ///     Per row of <paramref name="rows" />: on a section header, its section's notes joined by a space (each once,
    ///     the script note first), or null when its rows hold no sentence of ours; null on every other row.
    /// </summary>
    internal static string?[] For(IReadOnlyList<QuestViewRow> rows, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(strings);
        var notes = new string?[rows.Count];
        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Kind != QuestViewRowKind.SectionHeader)
            {
                continue;
            }

            var script = false;
            var xEdit = false;
            for (var j = i + 1; j < rows.Count && rows[j].Kind != QuestViewRowKind.SectionHeader; j++)
            {
                script |= rows[j].WhatItDoesText is not null;
                xEdit |= rows[j].Flags.Any(flag => flag.IsXEditLabel);
            }

            var parts = new List<string>(2);
            if (script)
            {
                parts.Add(strings.GetString("Quest_ScriptNote"));
            }

            if (xEdit)
            {
                parts.Add(strings.GetString("Quest_XEditLabelNote"));
            }

            notes[i] = parts.Count == 0 ? null : string.Join(" ", parts);
        }

        return notes;
    }
}
