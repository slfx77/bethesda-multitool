using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The stored outcome of looking up a TES3 editor id in some record types: the id as stored, the winning
///     FormID (null when no requested type holds it), the winner's record type and the number of definitions
///     the requested types hold.
/// </summary>
/// <remarks>A deleted winner resolves to no FormID with <c>Deleted</c> set: it is never linked.</remarks>
internal readonly record struct Tes3IdResolution(string Id, uint? FormId, string? RecordType, int Definitions,
    bool Deleted = false);

/// <summary>
///     A typed, case-insensitive index of the editor ids of a TES3 <see cref="RecordCollection" />: (record type,
///     id) to the FormIDs that define it. A Morrowind reference is an editor-id string, and one id can name an
///     object and a topic, class, faction or spell at once (289 ids in Morrowind.esm, none between two objects),
///     so a field resolves only in the record types it names (<see cref="Tes3ReferenceFields" />), never by the
///     id alone.
///     <para>
///         Ids compare with <see cref="StringComparer.OrdinalIgnoreCase" />, here and in every caller. The winner
///         of an id is its highest FormID, that is the last loaded definition (the stamped high byte is the load
///         index, then file order): our rule, consistent with the measured merge of the three masters. A cell
///         resolves by name among named cells (interior names and named exterior regions); of several cells of one
///         name the lowest FormID is linked (ours). The index is built once per collection instance and cached.
///     </para>
/// </summary>
internal sealed class Tes3IdIndex
{
    private const string CellType = "CELL";

    private static readonly ConditionalWeakTable<RecordCollection, Tes3IdIndex> Cache = new();

    private readonly Dictionary<string, Dictionary<string, List<uint>>> _byType = new(StringComparer.Ordinal);
    private readonly Dictionary<uint, string?> _names = [];
    private readonly Dictionary<uint, string> _storedIds = [];
    private readonly HashSet<uint> _deleted = [];

    private Tes3IdIndex(RecordCollection records)
    {
        foreach (var record in records.GenericRecords)
        {
            if (string.IsNullOrEmpty(record.EditorId) || record.RecordType == "INFO")
            {
                continue;
            }

            Add(record.RecordType, record.EditorId, record.FormId);
            if (record.Tes3 is { Deleted: true })
            {
                _deleted.Add(record.FormId);
            }

            // A BODY's FNAM is its skin race (wbDefinitionsTES3.pas:980), not a name.
            _names[record.FormId] = record.RecordType == "BODY" ? null : record.FullName;
        }

        foreach (var cell in records.Cells)
        {
            // The parser's synthetic ids of unnamed cells (Tes3RecordParser.CellEditorId) are not references.
            if (string.IsNullOrEmpty(cell.EditorId) || cell.EditorId.StartsWith('[') ||
                cell.EditorId.StartsWith("Interior 0x", StringComparison.Ordinal))
            {
                continue;
            }

            Add(CellType, cell.EditorId, cell.FormId);
            _names.TryAdd(cell.FormId, null);
        }

        foreach (var byId in _byType.Values)
        {
            foreach (var formIds in byId.Values)
            {
                formIds.Sort();
            }
        }
    }

    /// <summary>The index of <paramref name="records" />, built on first use and kept with the instance.</summary>
    internal static Tes3IdIndex For(RecordCollection records)
    {
        return Cache.GetValue(records, static r => new Tes3IdIndex(r));
    }

    /// <summary>
    ///     Case-insensitive lookup of <paramref name="id" /> in <paramref name="recordTypes" /> (signatures, "CELL"
    ///     for cells). The winner is the highest FormID among the non-cell types that hold it, else the lowest cell.
    /// </summary>
    internal Tes3IdResolution Resolve(string? id, string[] recordTypes)
    {
        if (string.IsNullOrEmpty(id))
        {
            return new Tes3IdResolution(id ?? "", null, null, 0);
        }

        uint? winner = null;
        string? winnerType = null;
        uint? firstCell = null;
        var definitions = 0;
        foreach (var type in recordTypes)
        {
            if (!_byType.TryGetValue(type, out var byId) || !byId.TryGetValue(id, out var formIds))
            {
                continue;
            }

            definitions += formIds.Count;
            if (type == CellType)
            {
                if (firstCell is null || formIds[0] < firstCell)
                {
                    firstCell = formIds[0];
                }

                continue;
            }

            if (winner is null || formIds[^1] > winner)
            {
                winner = formIds[^1];
                winnerType = type;
            }
        }

        if (winner is null && firstCell is not null)
        {
            winner = firstCell;
            winnerType = CellType;
        }

        // A deleted winner (a DELE or the deleted flag): the reference resolves to nothing and is never linked.
        if (winner is { } chosen && _deleted.Contains(chosen))
        {
            return new Tes3IdResolution(id, null, winnerType, definitions, Deleted: true);
        }

        return new Tes3IdResolution(id, winner, winnerType, definitions);
    }

    /// <summary>The display name of a record the index holds (null for BODY and records without FNAM).</summary>
    internal string? NameOf(uint formId)
    {
        return _names.GetValueOrDefault(formId);
    }

    /// <summary>
    ///     "Name (id)", "Name" (when it equals the id) or the id alone (no name), followed by "(last of N
    ///     definitions)" or "(N cells of this name)" when several definitions exist; "id (not found)" when nothing
    ///     defines it. Ours.
    ///     <para>
    ///         A resolved reference shows the id as its winning definition stores it, whatever case the reference
    ///         was written in: the display names the record the link opens (ours). A reference that resolves to
    ///         nothing, or to a deleted winner, shows its own stored text, since no definition stands behind it.
    ///     </para>
    /// </summary>
    internal string Display(Tes3IdResolution resolution)
    {
        if (resolution.Deleted)
        {
            return $"{resolution.Id} (deleted)";
        }

        if (resolution.FormId is not { } formId)
        {
            return $"{resolution.Id} (not found)";
        }

        var id = _storedIds.GetValueOrDefault(formId) ?? resolution.Id;
        var name = NameOf(formId);
        string text;
        if (string.IsNullOrEmpty(name))
        {
            text = id;
        }
        else if (string.Equals(name, id, StringComparison.OrdinalIgnoreCase))
        {
            text = name;
        }
        else
        {
            text = $"{name} ({id})";
        }

        if (resolution.Definitions <= 1)
        {
            return text;
        }

        return resolution.RecordType == CellType
            ? $"{text} ({resolution.Definitions} cells of this name)"
            : $"{text} (last of {resolution.Definitions} definitions)";
    }

    private void Add(string recordType, string id, uint formId)
    {
        if (!_byType.TryGetValue(recordType, out var byId))
        {
            byId = new Dictionary<string, List<uint>>(StringComparer.OrdinalIgnoreCase);
            _byType.Add(recordType, byId);
        }

        if (!byId.TryGetValue(id, out var formIds))
        {
            formIds = [];
            byId.Add(id, formIds);
        }

        formIds.Add(formId);
        _storedIds[formId] = id;
    }
}
