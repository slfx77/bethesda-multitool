namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One non-empty listener slot of a placed Oblivion PSP spawner (BMT's label for the <c>CGenericSpawner</c> slots
///     17 to 24 of SPAWN_G36 and 9 to 16 of SPAWN_G40), with BMT's split of its stored text at the first space. How the
///     program registers a slot's text is not read.
/// </summary>
/// <param name="CommandIndex">The <c>CGenericSpawner</c> command index.</param>
/// <param name="Text">The stored text.</param>
/// <param name="Name">The text before the first space, or the whole text when it holds none.</param>
/// <param name="Number">The text after the first space (kept as stored, a further space included), or null when there is no space.</param>
internal sealed record OblivionPspActorListener(int CommandIndex, string Text, string Name, string? Number);
