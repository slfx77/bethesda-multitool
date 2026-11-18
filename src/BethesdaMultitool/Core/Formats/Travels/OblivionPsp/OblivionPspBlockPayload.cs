namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One resource that <see cref="OblivionPspBlockResourceScan" /> found by its exact type name, with a copy of its
///     payload.
/// </summary>
/// <param name="MemberName">The pack member's name.</param>
/// <param name="MemberIndex">The member's index in the pack's record table.</param>
/// <param name="ResourceOrdinal">
///     The resource's index among the member's <c>0x0716</c> chunks in stored order
///     (<see cref="OblivionPspEntryContent.Resources" />), the same ordinal as the member catalog's.
/// </param>
/// <param name="Wrapper">The resource's wrapper as the strict entry reader read it; its payload offset is in the member's bytes.</param>
/// <param name="Payload">Exactly <see cref="OblivionPspResourceWrapper.PayloadLength" /> bytes, the slack after them left out.</param>
internal sealed record OblivionPspBlockPayload(
    string MemberName,
    int MemberIndex,
    int ResourceOrdinal,
    OblivionPspResourceWrapper Wrapper,
    ReadOnlyMemory<byte> Payload);
