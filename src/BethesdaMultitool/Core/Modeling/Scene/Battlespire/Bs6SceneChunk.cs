using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>One chunk of a level's GNRL tree, located in the level's bytes (<see cref="Bs6SceneLevel.Chunks" />).</summary>
/// <param name="Index">The chunk's ordinal in pre-order (GNRL is 0).</param>
/// <param name="Tag">The four-byte tag as the parser read it.</param>
/// <param name="Offset">The byte offset of the chunk's 8-byte header in the level.</param>
/// <param name="Length">The payload length the header declares.</param>
/// <param name="Depth">The nesting depth (GNRL is 0).</param>
/// <param name="Parent">The parent chunk's ordinal, or -1 for GNRL.</param>
/// <param name="Chunk">The parsed chunk.</param>
internal sealed record Bs6SceneChunk(int Index, string Tag, int Offset, int Length, int Depth, int Parent, Bs6Chunk Chunk)
{
    /// <summary>The census identity of the chunk: <c>chunk@&lt;header offset&gt;</c>, unique within a level.</summary>
    public string Identity => "chunk@" + Offset.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The census kind: <c>bs6:&lt;tag&gt;</c> with any byte outside printable ASCII shown as a dot.</summary>
    public string Kind => "bs6:" + new string(Tag.Select(static c => c is < ' ' or > '~' ? '.' : c).ToArray());
}
