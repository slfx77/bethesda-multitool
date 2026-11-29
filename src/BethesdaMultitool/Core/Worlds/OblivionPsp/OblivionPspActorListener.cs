namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One non-empty listener slot of a placed Oblivion PSP spawner (BMT's label for the <c>CGenericSpawner</c> slots
///     17 to 24 of SPAWN_G36 and 9 to 16 of SPAWN_G40), with its stored text split at the first space. The 2007-1-31
///     program (read by both readers, rule Q7) splits it the same way and listens for the name; the number it then uses is the
///     sender's, not the slot's.
/// </summary>
/// <param name="CommandIndex">The <c>CGenericSpawner</c> command index.</param>
/// <param name="Text">The stored text.</param>
/// <param name="Name">The text before the first space, or the whole text when it holds none.</param>
/// <param name="Number">The text after the first space (kept as stored, a further space included), or null when there is no space.</param>
internal sealed record OblivionPspActorListener(int CommandIndex, string Text, string Name, string? Number);
