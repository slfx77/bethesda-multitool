using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     One entry of a Fallout (1997) or Fallout 2 (1998) <c>.MSG</c> message file as a person reads it (F12-TEXT):
///     <c>classic text</c> prints it, and Explore &gt; Assets lists it as a row of a message file's table
///     (<c>FalloutMessagePreviewSource</c>). Every entry of the file stands, in file order, each copy of a repeated
///     number included: which copy the game takes is not known (the message file's record lists them all the same way).
/// </summary>
/// <param name="Number">
///     The entry's label as the message file's record keys it (<see cref="FalloutMessageRecordSource.EntryKey" />): its
///     number, and for a later copy of a number that copy's ordinal (<c>100 (2nd)</c>).
/// </param>
/// <param name="Speech">
///     The second field as stored, trimmed: the speech file's name (<c>Kill65</c>), or empty for most entries.
/// </param>
/// <param name="Text">
///     The third field as stored, trimmed, its line ends kept: a spoken line wrapped in the source spans lines (3,877
///     of the 23,126 DIALOG entries of the Fallout CD, F12-TEXT's measure/m1_msg_census.out.txt).
/// </param>
internal sealed record FalloutMessageLine(string Number, string Speech, string Text)
{
    /// <summary>The unique matching speech file in the open Assets tree, if one exists.</summary>
    public string? AudioVirtualPath { get; init; }

    /// <summary>The lines of a message file's entries, in file order (<see cref="FalloutMessageFile.ReadEntries" />).</summary>
    /// <param name="entries">The entries, every copy of a repeated number included.</param>
    /// <returns>One line per entry; a repeated number's later copies are labeled by their ordinal.</returns>
    public static IReadOnlyList<FalloutMessageLine> Of(IReadOnlyList<FalloutMessageEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var copies = new Dictionary<int, int>();
        var lines = new List<FalloutMessageLine>(entries.Count);
        foreach (var entry in entries)
        {
            var copy = copies.GetValueOrDefault(entry.Number) + 1;
            copies[entry.Number] = copy;
            lines.Add(new FalloutMessageLine(FalloutMessageRecordSource.EntryKey(entry.Number, copy), entry.Speech,
                entry.Text));
        }

        return lines;
    }

    /// <summary>
    ///     The lines a filter keeps (<see cref="Matches" />), in their order. A filter that is empty or white space
    ///     once trimmed keeps every line: the list given is returned as it is.
    /// </summary>
    /// <param name="lines">The lines of one message file.</param>
    /// <param name="filter">The text typed into the filter, or null.</param>
    /// <returns>The lines kept.</returns>
    public static IReadOnlyList<FalloutMessageLine> Filter(IReadOnlyList<FalloutMessageLine> lines, string? filter)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var wanted = filter?.Trim();
        if (string.IsNullOrEmpty(wanted))
        {
            return lines;
        }

        var kept = new List<FalloutMessageLine>();
        foreach (var line in lines)
        {
            if (line.Matches(wanted))
            {
                kept.Add(line);
            }
        }

        return kept;
    }

    /// <summary>Whether the line's label, speech field or text holds the filter, ignoring case.</summary>
    /// <param name="filter">The filter, as it is matched (not trimmed here).</param>
    /// <returns>True when one of the three holds it.</returns>
    public bool Matches(string filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        return Number.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
               Speech.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
               Text.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The row's accessible name: the label, the speech field when there is one, then the text.</summary>
    public override string ToString() => RowAccessibleName.Columns(Number, Speech, Text);
}
