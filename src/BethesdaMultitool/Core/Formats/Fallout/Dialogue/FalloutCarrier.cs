namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>One carrier of a script: a prototype, or the objects of one prototype placed on one map.</summary>
/// <param name="Kind">A prototype or placed objects.</param>
/// <param name="Name">The prototype's name from its family's <c>PRO_*.MSG</c>, or null when it has none.</param>
/// <param name="ProtoId">The prototype's id.</param>
/// <param name="Map">The map's stem for placed objects; null for a prototype.</param>
/// <param name="Count">How many objects (1 for a prototype).</param>
internal sealed record FalloutCarrier(FalloutCarrierKind Kind, string? Name, uint ProtoId, string? Map, int Count);
