namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One record of an Oblivion PSP <c>rwID_RULES</c> table as <see cref="OblivionPspRuleReader" /> read it (40 bytes,
///     little-endian on disk; <see cref="OblivionPspNamedTextLayout" />).
/// </summary>
/// <param name="Index">The array index.</param>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="Name">The rule's name (+0x00); 165 of the 179 names of every build are <c>RM_UR_&lt;rank&gt;_&lt;action&gt;</c> (Measured; <see cref="OblivionPspRuleName" />).</param>
/// <param name="Text">The rule's text (+0x24), Latin-1, or null for a null pointer (Measured: never null in retail; 14 empty texts in the 2007 builds, 4 in 2006-11-21).</param>
internal sealed record OblivionPspRule(int Index, int BlockOffset, OblivionPspHashedName Name, string? Text);
