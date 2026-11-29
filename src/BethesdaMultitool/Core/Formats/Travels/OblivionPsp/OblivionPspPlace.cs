using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Where one conversation or quest of an Oblivion PSP pack is stored: the pack member, the resource among that
///     member's <c>0x0716</c> chunks, and the record's index in its resource's Conversation or Quest array. Nothing here
///     is read from the data (the data is little-endian; this type only names a place).
/// </summary>
/// <remarks>
///     Pack order is the order of the pack's record table, then the resource ordinal, then the index (Measured, the
///     identity census of 2026-11-17: the table lists the members in ascending pack offset in all five builds that hold
///     conversation or quest resources, so table order and offset order number the places alike).
/// </remarks>
/// <param name="MemberName">The pack member's name.</param>
/// <param name="MemberIndex">The member's index in the pack's record table.</param>
/// <param name="ResourceOrdinal">The resource's index among the member's <c>0x0716</c> chunks (<see cref="OblivionPspBlockPayload.ResourceOrdinal" />).</param>
/// <param name="IndexInResource">The Conversation's or Quest's index in its resource's array, stored order.</param>
internal sealed record OblivionPspPlace(string MemberName, int MemberIndex, int ResourceOrdinal, int IndexInResource)
{
    /// <summary>The place in the census's form: the member, a slash, R and the ordinal, the index in brackets (<c>Quests/R32[1]</c>).</summary>
    public string Label => string.Create(CultureInfo.InvariantCulture,
        $"{MemberName}/R{ResourceOrdinal}[{IndexInResource}]");
}
