namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One record of an Oblivion PSP <c>rwID_ICONS</c> table as <see cref="OblivionPspIconReader" /> read it (40 bytes,
///     little-endian on disk; <see cref="OblivionPspNamedTextLayout" />).
/// </summary>
/// <param name="Index">The array index.</param>
/// <param name="BlockOffset">The record's block offset.</param>
/// <param name="Name">The icon's name (+0x00); a table may hold a name twice (Measured: ICON_SCROLL in the 2007-1 and 2007-2 builds, three names in 2007-4-27).</param>
/// <param name="Picture">The picture name (+0x24), Latin-1, or null for a null pointer (Measured: only record 0, UNDEFINED, holds one).</param>
internal sealed record OblivionPspIcon(int Index, int BlockOffset, OblivionPspHashedName Name, string? Picture);
