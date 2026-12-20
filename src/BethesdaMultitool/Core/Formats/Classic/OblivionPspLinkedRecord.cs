using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>A PSP record with links derived from member identities in the same pack.</summary>
internal sealed record OblivionPspLinkedRecord : GenericEsmRecord
{
    internal uint? ZoneRecordId { get; init; }
    internal uint? TemplateRecordId { get; init; }
    internal uint? MemberRecordId { get; init; }
}
