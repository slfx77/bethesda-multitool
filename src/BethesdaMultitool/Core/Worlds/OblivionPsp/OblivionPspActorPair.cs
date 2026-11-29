namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One pair of a spawner's <c>CLootableSpawner</c> section (from 13) or a template's <c>CEnemyBehaviourLoot</c>
///     section (from 12): a non-empty text and the word stored after it, read as a little-endian u32. BMT's label: a
///     pair. In the 2007-1-31 program (read by both readers, rule Q6) a pair is an item name and its count, given to the created
///     character.
/// </summary>
/// <param name="TextIndex">The command index of the text; the word is at the next index.</param>
/// <param name="Text">The stored text.</param>
/// <param name="Word">The word after it (0 when that command is absent or not four bytes; the actor's notes say so).</param>
internal sealed record OblivionPspActorPair(int TextIndex, string Text, uint Word);
