namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One anchor of a <c>CGenericSpawner</c> layout (<see cref="OblivionPspSpawnerLayout" />): a command index whose
///     value every placed spawner of the builds measured holds, checked before the layout is used.
/// </summary>
/// <param name="Index">The command index.</param>
/// <param name="Kind">
///     <see cref="OblivionPspCommandKind.Text" />: the command is a padded string, equal to <paramref name="Text" /> when
///     that is set (ordinal); <see cref="OblivionPspCommandKind.Word" />: the command is four bytes whose little-endian
///     u32 is <paramref name="Word" />.
/// </param>
/// <param name="Text">The text a text anchor must hold, or null for any padded string.</param>
/// <param name="Word">The word a word anchor must hold, or null for a text anchor.</param>
internal sealed record OblivionPspSpawnerAnchor(int Index, OblivionPspCommandKind Kind, string? Text, uint? Word);
