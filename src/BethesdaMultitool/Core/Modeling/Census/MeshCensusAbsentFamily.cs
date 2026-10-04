namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     A tag family of an independent oracle's vocabulary that no reader row exposes (plan section 5): the census never
///     emits it and never approximates it, and an oracle comparison skips it.
/// </summary>
/// <param name="Family">The family (<see cref="MeshCensusTagFamily.Of" /> spells it).</param>
/// <param name="Reason">Why the reader's rows cannot decide it.</param>
internal sealed record MeshCensusAbsentFamily(string Family, string Reason);
