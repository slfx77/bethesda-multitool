using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One PS2 element payload: a VIF1 command stream of <see cref="Qwords" /> 16-byte qwords (element <c>+0x08</c>),
///     sent to VU1 by a DMA REF (spec 6.1). Only its extent is read here; decoding it is slice S2.
/// </summary>
/// <param name="Offset">Byte offset of the packet in the world section.</param>
/// <param name="Qwords">Packet length in qwords.</param>
internal readonly record struct BosPs2WorldPacket(int Offset, int Qwords)
{
    /// <summary>Bytes the packet occupies.</summary>
    public int Length => Qwords * BosWorldPayloads.QwordLength;
}

/// <summary>
///     One Xbox element payload: the 16-byte mesh record at element <c>+0x00</c> (spec 7.1): i32 vertex-block offset,
///     i32 vertex count (positive on disk), i32 index-buffer offset, i32 index count. The vertex block is a u32 byte
///     length (16 x the vertex count, enforced here) and the 16-byte vertices; the index buffer is index-count u16.
///     <see cref="BosXboxWorldMesh" /> decodes the vertices and the strip (slice S5).
/// </summary>
/// <param name="Offset">Byte offset of the record (on an absolute 128-byte boundary on every retail record).</param>
/// <param name="VertexBlockOffset">Offset of the vertex block's u32 length.</param>
/// <param name="VertexCount">Vertices in the block.</param>
/// <param name="IndexBufferOffset">Offset of the index buffer.</param>
/// <param name="IndexCount">Indices in the buffer.</param>
internal readonly record struct BosXboxWorldMeshRecord(
    int Offset,
    int VertexBlockOffset,
    int VertexCount,
    int IndexBufferOffset,
    int IndexCount)
{
    /// <summary>Bytes of the vertex block, its u32 length included.</summary>
    public int VertexBlockLength => 4 + BosWorldPayloads.XboxVertexLength * VertexCount;

    /// <summary>Bytes of the index buffer.</summary>
    public int IndexBufferLength => 2 * IndexCount;
}

/// <summary>
///     One 144-byte water record (spec 10): four s16 neighbour element indices (slot 0 = -y, 1 = +y, 2 = -x,
///     3 = +x, -1 = none), a runtime pointer at <c>+0x08</c> (zero on disk), four zero bytes, and 128 bytes at
///     <c>+0x10</c> whose meaning is not established (kept raw).
/// </summary>
internal sealed class BosWorldWaterRecord
{
    /// <summary>Bytes per record.</summary>
    public const int Length = 144;

    /// <summary>Byte offset of the record.</summary>
    public required int Offset { get; init; }

    /// <summary><c>+0x00</c>: the neighbour toward -y, or -1.</summary>
    public required short NeighbourMinusY { get; init; }

    /// <summary><c>+0x02</c>: the neighbour toward +y, or -1.</summary>
    public required short NeighbourPlusY { get; init; }

    /// <summary><c>+0x04</c>: the neighbour toward -x, or -1.</summary>
    public required short NeighbourMinusX { get; init; }

    /// <summary><c>+0x06</c>: the neighbour toward +x, or -1.</summary>
    public required short NeighbourPlusX { get; init; }

    /// <summary><c>+0x08</c>: the runtime pointer, zero on disk.</summary>
    public required uint RuntimeWord08 { get; init; }

    /// <summary><c>+0x0C</c>: zero on disk.</summary>
    public required uint Word0C { get; init; }

    /// <summary><c>+0x10</c>: 128 bytes a debug mode fills with 0xFF; meaning not established.</summary>
    public required ReadOnlyMemory<byte> Block10 { get; init; }
}

/// <summary>The element payloads of one world, each distinct offset read once.</summary>
internal sealed class BosWorldPayloads
{
    /// <summary>Bytes per qword.</summary>
    public const int QwordLength = 16;

    /// <summary>Bytes per Xbox world vertex (SHORT3 position, NORMSHORT3 normal, NORMSHORT2 uv; spec 7.2).</summary>
    public const int XboxVertexLength = 16;

    /// <summary>Bytes per Xbox mesh record.</summary>
    public const int XboxMeshRecordLength = 16;

    private BosWorldPayloads(IReadOnlyList<BosPs2WorldPacket> packets, IReadOnlyList<BosXboxWorldMeshRecord> meshes,
        IReadOnlyList<BosWorldWaterRecord> water)
    {
        Packets = packets;
        MeshRecords = meshes;
        WaterRecords = water;
    }

    /// <summary>PS2: the distinct VIF packets (6,505 over the 54 retail worlds), ordered by offset.</summary>
    public IReadOnlyList<BosPs2WorldPacket> Packets { get; }

    /// <summary>Xbox: the distinct mesh records (6,392 over the 53 retail worlds), ordered by offset.</summary>
    public IReadOnlyList<BosXboxWorldMeshRecord> MeshRecords { get; }

    /// <summary>The distinct water records (1,078 PS2, 1,061 Xbox), ordered by offset.</summary>
    public IReadOnlyList<BosWorldWaterRecord> WaterRecords { get; }

    /// <summary>
    ///     Reads every element's payload for <paramref name="platform" />, validating each extent against the section.
    ///     A PS2 packet must hold at least one qword; an Xbox record must name at least one vertex, a vertex block whose
    ///     stored length is 16 x its vertex count, and an index buffer, all inside the section.
    /// </summary>
    public static bool TryRead(ReadOnlySpan<byte> section, ReadOnlyMemory<byte> memory, BosPlatform platform,
        IReadOnlyList<BosWorldElement> elements, string name, out BosWorldPayloads payloads, out string error)
    {
        ArgumentNullException.ThrowIfNull(elements);
        payloads = null!;
        var packets = new SortedDictionary<int, BosPs2WorldPacket>();
        var meshes = new SortedDictionary<int, BosXboxWorldMeshRecord>();
        var water = new SortedDictionary<int, BosWorldWaterRecord>();
        foreach (var element in elements)
        {
            var at = element.PayloadOffset;
            if (at > int.MaxValue)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"{name}: element {element.Index}'s payload offset {at} is outside the section.");
                return false;
            }

            var offset = (int)at;
            string? why = null;
            if (element.IsWater)
            {
                if (!water.ContainsKey(offset) && TryReadWater(section, memory, offset, out var record, out why))
                {
                    water[offset] = record;
                }
            }
            else if (platform == BosPlatform.Ps2)
            {
                if (!packets.ContainsKey(offset) && TryReadPacket(section.Length, element, out var packet, out why))
                {
                    packets[offset] = packet;
                }
            }
            else if (!meshes.ContainsKey(offset) && TryReadMeshRecord(section, offset, out var mesh, out why))
            {
                meshes[offset] = mesh;
            }

            if (why is not null)
            {
                error = string.Create(CultureInfo.InvariantCulture, $"{name}: element {element.Index}: {why}");
                return false;
            }
        }

        payloads = new BosWorldPayloads([.. packets.Values], [.. meshes.Values], [.. water.Values]);
        error = string.Empty;
        return true;
    }

    private static bool TryReadPacket(int sectionLength, BosWorldElement element, out BosPs2WorldPacket packet,
        out string? why)
    {
        packet = default;
        var qwords = (long)element.Word08;
        if (qwords < 1 || !BosWorldFile.Fits(sectionLength, element.PayloadOffset, qwords * QwordLength))
        {
            why = string.Create(CultureInfo.InvariantCulture,
                $"the {qwords}-qword VIF packet at {element.PayloadOffset} is empty or leaves the section.");
            return false;
        }

        packet = new BosPs2WorldPacket((int)element.PayloadOffset, (int)qwords);
        why = null;
        return true;
    }

    private static bool TryReadMeshRecord(ReadOnlySpan<byte> section, int at, out BosXboxWorldMeshRecord mesh,
        out string? why)
    {
        mesh = default;
        if (!BosWorldFile.Fits(section.Length, at, XboxMeshRecordLength))
        {
            why = string.Create(CultureInfo.InvariantCulture, $"the mesh record at {at} leaves the section.");
            return false;
        }

        var vertexBlock = BinaryPrimitives.ReadInt32LittleEndian(section[at..]);
        var vertexCount = BinaryPrimitives.ReadInt32LittleEndian(section[(at + 4)..]);
        var indexBuffer = BinaryPrimitives.ReadInt32LittleEndian(section[(at + 8)..]);
        var indexCount = BinaryPrimitives.ReadInt32LittleEndian(section[(at + 12)..]);
        if (vertexCount < 1 || indexCount < 0 || !BosWorldFile.Fits(section.Length, vertexBlock, 4) ||
            !BosWorldFile.Fits(section.Length, indexBuffer, 2L * indexCount))
        {
            why = string.Create(CultureInfo.InvariantCulture,
                $"the mesh record at {at} names {vertexCount} vertices at {vertexBlock} and {indexCount} indices at {indexBuffer}, which do not fit.");
            return false;
        }

        var stored = BinaryPrimitives.ReadUInt32LittleEndian(section[vertexBlock..]);
        if (stored != (long)XboxVertexLength * vertexCount ||
            !BosWorldFile.Fits(section.Length, vertexBlock + 4L, stored))
        {
            why = string.Create(CultureInfo.InvariantCulture,
                $"the vertex block at {vertexBlock} stores {stored} bytes for {vertexCount} vertices, or leaves the section.");
            return false;
        }

        mesh = new BosXboxWorldMeshRecord(at, vertexBlock, vertexCount, indexBuffer, indexCount);
        why = null;
        return true;
    }

    private static bool TryReadWater(ReadOnlySpan<byte> section, ReadOnlyMemory<byte> memory, int at,
        out BosWorldWaterRecord record, out string? why)
    {
        record = null!;
        if (!BosWorldFile.Fits(section.Length, at, BosWorldWaterRecord.Length))
        {
            why = string.Create(CultureInfo.InvariantCulture, $"the water record at {at} leaves the section.");
            return false;
        }

        record = new BosWorldWaterRecord
        {
            Offset = at,
            NeighbourMinusY = BinaryPrimitives.ReadInt16LittleEndian(section[at..]),
            NeighbourPlusY = BinaryPrimitives.ReadInt16LittleEndian(section[(at + 2)..]),
            NeighbourMinusX = BinaryPrimitives.ReadInt16LittleEndian(section[(at + 4)..]),
            NeighbourPlusX = BinaryPrimitives.ReadInt16LittleEndian(section[(at + 6)..]),
            RuntimeWord08 = BinaryPrimitives.ReadUInt32LittleEndian(section[(at + 8)..]),
            Word0C = BinaryPrimitives.ReadUInt32LittleEndian(section[(at + 12)..]),
            Block10 = memory.Slice(at + 16, BosWorldWaterRecord.Length - 16)
        };
        why = null;
        return true;
    }
}
