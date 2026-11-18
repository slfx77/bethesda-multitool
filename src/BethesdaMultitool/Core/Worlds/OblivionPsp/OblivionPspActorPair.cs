namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One pair of a spawner's <c>CLootableSpawner</c> section (from 13) or a template's <c>CEnemyBehaviourLoot</c>
///     section (from 12): a non-empty text and the word stored after it, read as a little-endian u32. BMT's label: a
///     pair. What the program does with the text and the word is not read.
/// </summary>
/// <param name="TextIndex">The command index of the text; the word is at the next index.</param>
/// <param name="Text">The stored text.</param>
/// <param name="Word">The word after it (0 when that command is absent or not four bytes; the actor's notes say so).</param>
internal sealed record OblivionPspActorPair(int TextIndex, string Text, uint Word);
