namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>One chunk of a MIF map as its structure walk found it.</summary>
/// <param name="Offset">The offset of the chunk's 6-byte header (tag and u16 size).</param>
/// <param name="Tag">The four-character tag (<c>MHDR</c>, <c>LEVL</c>, or a level's chunk tag).</param>
/// <param name="Length">The declared payload size.</param>
/// <param name="Level">The level the chunk belongs to (a <c>LEVL</c> header carries its own index), or -1 for MHDR.</param>
internal sealed record ArenaSceneChunk(int Offset, string Tag, int Length, int Level);
