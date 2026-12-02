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

            var code = row.Cell(1).Length > 0 ? row.Cell(1) : row.Cell(3);
            var spoken = row.Cell(2).Length > 0 ? row.Cell(2) : row.Cell(7);
            yield return new GenericEsmRecord
            {
                FormId = IdAt(index),
                RecordType = BattlespireTalkRowRecords.RecordType,
                EditorId = code.Length > 0 ? code : string.Create(CultureInfo.InvariantCulture,
                    $"{tableName}:{row.Line}"),
                FullName = ClassicRecordNaming.Summarize(spoken),
                Fields = fields
            };
        }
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
