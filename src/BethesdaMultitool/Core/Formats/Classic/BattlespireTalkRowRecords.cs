using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>Addressable rows of one TXT.BSA talk table, indexed by the lines the game finds.</summary>
internal sealed class BattlespireTalkRowRecords
{
    internal const string RecordType = "BROW";
    internal const byte Domain = 0x24;

    /// <summary>What a line break inside a talk table's cell is shown as.</summary>
    internal const string LineBreak = " / ";

    /// <summary>The Saycode's column as the game reads it (<see cref="BattlespireTalkTable" />).</summary>
    private const int SaycodeColumn = 1;

    /// <summary>The NPC SAY column as the game reads it.</summary>
    private const int NpcSayColumn = 2;

    /// <summary>The Replycode's column as the game reads it.</summary>
    private const int ReplycodeColumn = 3;

    /// <summary>The PC REPLY column as the game reads it.</summary>
    private const int PcReplyColumn = 7;

    private readonly uint _firstIndex;
    private readonly Dictionary<int, uint> _lines = [];

    internal BattlespireTalkRowRecords(BattlespireTalkTable table, uint firstIndex)
    {
        ArgumentNullException.ThrowIfNull(table);
        Table = table;
        _firstIndex = firstIndex;
        for (var index = 0; index < table.Rows.Count; index++)
        {
            var row = table.Rows[index];
            var id = IdAt(index);
            for (var line = row.Line; line <= row.LastLine; line++)
            {
                _lines.Add(line, id);
            }
        }
    }

    internal BattlespireTalkTable Table { get; }

    internal uint IdAt(int index) => ClassicFormIdScheme.Compose(Domain, checked(_firstIndex + (uint)index));

    internal uint? AtLine(int line) => _lines.TryGetValue(line, out var id) ? id : null;

    internal IEnumerable<GenericEsmRecord> Records(int tableIndex, string tableName)
    {
        var tableId = ClassicFormIdScheme.Compose(BattlespireRecordSource.TextDomain, (uint)tableIndex);
        for (var index = 0; index < Table.Rows.Count; index++)
        {
            var row = Table.Rows[index];
            var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["TalkTable"] = tableName,
                ["TalkTableRecord"] = tableId,
                ["Line"] = row.Line,
                ["RowIndex"] = index,
                ["Cells"] = string.Join('\t', row.Cells)
            };

            if (Table.ReplyOf(row) is { } reply)
            {
                if (reply.GoTo.Kind == BattlespireTalkGoToKind.Step)
                {
                    AddDestination(fields, 0, reply.GoTo.Code, string.Empty, false);
                }
                else if (reply.GoTo.Kind == BattlespireTalkGoToKind.Random)
                {
                    for (var n = 0; n < reply.GoTo.Entries.Count; n++)
                    {
                        var entry = reply.GoTo.Entries[n];
                        AddDestination(fields, n, entry.Code, entry.Range, entry.End);
                    }
                }
            }

            var (code, line) = NameOf(Table.Header, row.Cells);
            yield return new GenericEsmRecord
            {
                FormId = IdAt(index),
                RecordType = BattlespireTalkRowRecords.RecordType,
                EditorId = code.Length > 0 ? code : string.Create(CultureInfo.InvariantCulture,
                    $"{tableName}:{row.Line}"),
                FullName = ClassicRecordNaming.Summarize(line),
                Fields = fields
            };
        }
    }

    /// <summary>
    ///     The code and the line a talk row is named by, each read under its word in the table's own header (case
    ///     ignored), or at the game's column number when the header lacks the word: the Saycode, else the Replycode,
    ///     and the NPC SAY line, else the PC REPLY line, as <see cref="Shown" /> gives it. The game reads fixed column
    ///     numbers; the names are ours. Retail: 73 of the 76 headers name the four at the game's numbers (DN1T's
    ///     "ReplyCode" among them), SA1T leaves column 3 unnamed, and GH2T and TF1T, which no level opens, name each
    ///     one column to the left (by number, GH2T's row GH1A11 was named "Death is the Mother of Beauty." and its
    ///     replies "TRUE").
    /// </summary>
    /// <param name="header">The header line's cells as stored.</param>
    /// <param name="cells">The row's cells from column 0.</param>
    /// <returns>The code, empty for none, and the line as shown, empty for none.</returns>
    internal static (string Code, string Line) NameOf(IReadOnlyList<string> header, IReadOnlyList<string> cells)
    {
        ArgumentNullException.ThrowIfNull(header);
        ArgumentNullException.ThrowIfNull(cells);
        var code = Named(header, cells, SaycodeColumn);
        if (code.Length == 0)
        {
            code = Named(header, cells, ReplycodeColumn);
        }

        var line = Named(header, cells, NpcSayColumn);
        if (line.Length == 0)
        {
            line = Named(header, cells, PcReplyColumn);
        }

        return (code, Shown(line));
    }

    /// <summary>
    ///     A cell as a row's name shows it: a line in double brackets, past spaces and double quotes on either side, as
    ///     the status message the game makes of it, brackets and quotes removed (124 retail NPC lines, SK1T's
    ///     "[[It hisses and spits at you.]]" and three quoted ones among them; BattlespireTalkConversation's rule gives
    ///     the same text for all 124); any other cell as stored, a line opening with one bracket included ("[Sober] Why
    ///     do you deal with me?"). A line break is <see cref="LineBreak" />, as the row's Fields show it.
    /// </summary>
    /// <param name="cell">The cell as stored.</param>
    /// <returns>The cell as shown.</returns>
    internal static string Shown(string cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        var start = 0;
        while (start < cell.Length && (char.IsWhiteSpace(cell[start]) || cell[start] == '"'))
        {
            start++;
        }

        var end = cell.Length;
        while (end > start && (char.IsWhiteSpace(cell[end - 1]) || cell[end - 1] == '"'))
        {
            end--;
        }

        var inner = cell[start..end];
        var text = inner.Length >= 4 && inner.StartsWith("[[", StringComparison.Ordinal) &&
                   inner.EndsWith("]]", StringComparison.Ordinal)
            ? inner[2..^2]
            : cell;
        return text.Replace("\r\n", LineBreak, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The cell under the header's word for the game's <paramref name="column" />, or the cell at that column when
    ///     no header cell holds the word.
    /// </summary>
    private static string Named(IReadOnlyList<string> header, IReadOnlyList<string> cells, int column)
    {
        var word = BattlespireTalkTable.ColumnNames[column];
        var at = column;
        for (var c = 0; c < header.Count; c++)
        {
            if (string.Equals(header[c], word, StringComparison.OrdinalIgnoreCase))
            {
                at = c;
                break;
            }
        }

        return at < cells.Count ? cells[at] : string.Empty;
    }

    private void AddDestination(Dictionary<string, object?> fields, int index, int pointer, string range, bool end)
    {
        if (Table.Text.WordAt(pointer) is not { Length: > 0 } word)
        {
            return;
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"GoTo{index:D3}");
        fields[key] = Encoding.Latin1.GetString(word);
        if (range.Length > 0)
        {
            fields[key + "Range"] = range;
        }

        if (!end && Table.Text.Find(0, 1, word) is { } found && AtLine(Table.Text.LineOf(found)) is { } id)
        {
            fields[key + BattlespireRecordSource.RecordSuffix] = id;
        }
    }
}
