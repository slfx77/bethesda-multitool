namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>Why <see cref="OblivionPspBlockResourceScan" /> did not read a pack member, or did not keep one of its resources.</summary>
/// <param name="MemberName">The member's name.</param>
/// <param name="MemberIndex">The member's index in the pack's record table.</param>
/// <param name="Reason">The reason, one or two sentences.</param>
internal sealed record OblivionPspBlockMemberNote(string MemberName, int MemberIndex, string Reason);
