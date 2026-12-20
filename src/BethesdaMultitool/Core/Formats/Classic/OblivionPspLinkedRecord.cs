using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>A PSP record with links derived from member identities in the same pack.</summary>
internal sealed record OblivionPspLinkedRecord : GenericEsmRecord
{
    internal uint? ZoneRecordId { get; init; }
    internal uint? TemplateRecordId { get; init; }
    internal uint? MemberRecordId { get; init; }
    internal OblivionPspMapPlacement? MapPlacement { get; init; }
}

/// <summary>A zone and the map marker for one authored PSP placement.</summary>
internal readonly record struct OblivionPspMapPlacement(string EntryId, ulong ElementId);
