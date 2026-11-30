using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     What the classic record views link (<see cref="ClassicRecordViews" />), for one loaded collection: its records
///     by form ID, and each place under the record it belongs to, read from the place's own form ID, never from a
///     name. An Arena location (<c>ALOC</c>) belongs to its province (<c>APRV</c>): the location's index is the
///     province in its high bits and the slot in its low 8 (<see cref="ArenaRecordSource.BuildLocationRecord" />), the
///     province's id is its index + 1. A Daggerfall location (<c>DLOC</c>) belongs to its region (<c>DREG</c>):
///     region in the bits above 16, table index below (<see cref="DaggerfallRecordSource.LocationIndex" />), the
///     region's id its index + 1. Built once per collection on the first view and kept while the collection lives.
/// </summary>
internal sealed class ClassicRecordLinks
{
    private static readonly ConditionalWeakTable<RecordCollection, ClassicRecordLinks> Built = new();

    private readonly Dictionary<uint, GenericEsmRecord> _byFormId;
    private readonly Dictionary<uint, List<GenericEsmRecord>> _children = [];

    private ClassicRecordLinks(RecordCollection records)
    {
        _byFormId = new Dictionary<uint, GenericEsmRecord>(records.GenericRecords.Count);
        foreach (var record in records.GenericRecords)
        {
            _byFormId.TryAdd(record.FormId, record);
            if (ParentOf(records.Game, record) is not { } parent)
            {
                continue;
            }

            if (!_children.TryGetValue(parent, out var children))
            {
                children = [];
                _children[parent] = children;
            }

            children.Add(record);
        }

        foreach (var children in _children.Values)
        {
            children.Sort(static (left, right) => left.FormId.CompareTo(right.FormId));
        }
    }

    /// <summary>The links of <paramref name="records" />, built on the first call for that collection.</summary>
    /// <param name="records">The loaded collection.</param>
    /// <returns>Its links.</returns>
    internal static ClassicRecordLinks For(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return Built.GetValue(records, static collection => new ClassicRecordLinks(collection));
    }

    /// <summary>Whether the collection holds a record of <paramref name="formId" />.</summary>
    internal bool Contains(uint formId)
    {
        return _byFormId.ContainsKey(formId);
    }

    /// <summary>The places that belong to the record of <paramref name="formId" />, in form ID (table) order.</summary>
    internal IReadOnlyList<GenericEsmRecord> ChildrenOf(uint formId)
    {
        return _children.TryGetValue(formId, out var children) ? children : [];
    }

    /// <summary>
    ///     The form ID of the record a place belongs to: an Arena location's province, a Daggerfall location's region;
    ///     null for every other record, and for a record of another game or domain.
    /// </summary>
    /// <param name="game">The game of the record's collection.</param>
    /// <param name="record">The record.</param>
    /// <returns>The owner's form ID, or null.</returns>
    internal static uint? ParentOf(BethesdaGame game, GenericEsmRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        var domain = ClassicFormIdScheme.DomainOf(record.FormId);
        var index = ClassicFormIdScheme.IndexOf(record.FormId);
        return game switch
        {
            BethesdaGame.Arena when record.RecordType == ArenaRecordSource.LocationRecordType &&
                                    domain == ArenaRecordSource.LocationDomain
                => ClassicFormIdScheme.Compose(ArenaRecordSource.ProvinceDomain, (index >> 8) + 1),
            BethesdaGame.Daggerfall when record.RecordType == DaggerfallRecordSource.LocationRecordType &&
                                         domain == DaggerfallRecordSource.LocationDomain
                => ClassicFormIdScheme.Compose(DaggerfallRecordSource.RegionDomain, (index >> 16) + 1),
            _ => null
        };
    }
}
