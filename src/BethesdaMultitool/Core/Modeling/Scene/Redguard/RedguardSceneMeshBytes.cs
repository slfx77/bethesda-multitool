using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Owned bytes for one selected ROB segment, preserving its exact native header, its directory position and its
///     archive-local identity.
/// </summary>
/// <param name="Name">Original segment spelling.</param>
/// <param name="HeaderOffset">Original ROB offset of the 80-byte header.</param>
/// <param name="Header">Owned native header bytes, including unidentified values.</param>
/// <param name="Payload">Owned inline mesh bytes; empty means an external .3DC reference, never a drawable empty mesh.</param>
/// <param name="Index">The segment's 0-based position in the ROB directory, in file order.</param>
/// <param name="EntryCount">The number of segments the ROB directory declares.</param>
internal sealed record RedguardSceneMeshBytes(string Name, long HeaderOffset,
    ReadOnlyMemory<byte> Header, ReadOnlyMemory<byte> Payload, int Index, int EntryCount)
{
    /// <summary>Only a zero-size segment asks for this exact loose .3DC; a nonempty segment never falls back.</summary>
    internal string? PlaceholderName => Payload.IsEmpty ? Name + ".3DC" : null;

    /// <summary>The original offset of the payload, immediately after the 80-byte header.</summary>
    internal long PayloadOffset => HeaderOffset + RedguardSceneRob.SegmentHeaderBytes;

    /// <summary>The header's type word, the little-endian u32 at +12 (0, 256 or 512 on retail; 0x5A000200 once).</summary>
    internal uint TypeWord => BinaryPrimitives.ReadUInt32LittleEndian(Header.Span[12..]);
}
