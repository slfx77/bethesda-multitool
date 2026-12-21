using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The links of a PSP record derived from member identities in the same pack: its zone, template and member records
///     and, for a placed actor, its marker on the zone's map.
/// </summary>
/// <remarks>
///     Kept beside the record instance (<see cref="Attach" />, <see cref="Of" />), not in a type derived from
///     <see cref="GenericEsmRecord" />: the record model's generic union refuses an instance of a derived type, and only
///     the model namespace carries the trimming marker. A copy of the record has no links, as a copy of the derived
///     record had none (the model rebaser copies public properties only).
/// </remarks>
internal sealed record OblivionPspRecordLinks
{
    /// <summary>The links of each record, held by the record's identity for as long as the record lives.</summary>
    private static readonly ConditionalWeakTable<GenericEsmRecord, OblivionPspRecordLinks> Table = new();

    internal uint? ZoneRecordId { get; init; }
    internal uint? TemplateRecordId { get; init; }
    internal uint? MemberRecordId { get; init; }
    internal OblivionPspMapPlacement? MapPlacement { get; init; }

    /// <summary>Keeps <paramref name="links" /> beside <paramref name="record" /> and returns the record.</summary>
    /// <param name="record">The record, as the record source made it.</param>
    /// <param name="links">Its links.</param>
    /// <returns><paramref name="record" />.</returns>
    internal static GenericEsmRecord Attach(GenericEsmRecord record, OblivionPspRecordLinks links)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(links);
        Table.AddOrUpdate(record, links);
        return record;
    }

    /// <summary>The links kept beside a record, or null for any other object, an equal copy of the record included.</summary>
    /// <param name="record">A record or any other object, or null.</param>
    /// <returns>The links, or null.</returns>
    internal static OblivionPspRecordLinks? Of(object? record) =>
        record is GenericEsmRecord generic && Table.TryGetValue(generic, out var links) ? links : null;
}

/// <summary>A zone and the map marker for one authored PSP placement.</summary>
internal readonly record struct OblivionPspMapPlacement(string EntryId, ulong ElementId);
