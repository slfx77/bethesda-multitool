namespace BethesdaMultitool.Core.Formats.Esm.Records;

/// <summary>The object one physical placed reference places (its record's NAME), without the placement itself.</summary>
/// <param name="FormId">The placed reference. Never zero.</param>
/// <param name="BaseFormId">The object it places. Never zero.</param>
/// <param name="RecordType">REFR, ACHR, ACRE or PGRE.</param>
internal readonly record struct PlacementBase(uint FormId, uint BaseFormId, string RecordType);
