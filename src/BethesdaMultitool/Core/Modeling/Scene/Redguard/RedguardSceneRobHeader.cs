using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     One ROB directory entry read from its 80-byte header alone (no payload byte is read): the scene keeps the first
///     entry's, whose container facts name the map's ROB for the texture requests that belong to no segment (flats and
///     terrain choose the map's palette through the ROB's stem, as a segment's mesh does).
/// </summary>
/// <param name="Name">The segment name, as the directory spells it.</param>
/// <param name="Index">The segment's 0-based position in the directory.</param>
/// <param name="HeaderOffset">The header's offset in the ROB.</param>
/// <param name="Size">The payload size the header declares.</param>
/// <param name="Header">The owned 80 header bytes.</param>
internal sealed record RedguardSceneRobHeader(string Name, int Index, long HeaderOffset, int Size,
    ReadOnlyMemory<byte> Header)
{
    /// <summary>The header's type word, the little-endian u32 at +12.</summary>
    internal uint TypeWord => BinaryPrimitives.ReadUInt32LittleEndian(Header.Span[12..]);

    /// <summary>The payload's offset, immediately after the header.</summary>
    internal long PayloadOffset => HeaderOffset + RedguardSceneRob.SegmentHeaderBytes;
}
