namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     A pack member or an entity that <see cref="OblivionPspActorSet.Load(BethesdaMultitool.Core.Formats.Travels.OblivionPsp.OblivionPspPackSource, CancellationToken)" />
///     did not list, or a bound it reached, with the reason.
/// </summary>
/// <param name="MemberName">The pack member's name.</param>
/// <param name="MemberIndex">The member's index in the pack's record table.</param>
/// <param name="EntityOrdinal">The entity's ordinal in the member, or null for a note about the whole member.</param>
/// <param name="Reason">Why, in one sentence.</param>
internal sealed record OblivionPspActorNote(string MemberName, int MemberIndex, int? EntityOrdinal, string Reason);
