using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Parser;

/// <summary>A part of a Fallout 4 or 76 mesh that the game can hide on its own.</summary>
/// <param name="UserIndex">The body slot (30 to 61) it belongs to, or another number the game knows.</param>
/// <param name="FirstIndex">Its first entry in the triangle list, three for each triangle.</param>
/// <param name="TriangleCount">Its triangles.</param>
internal readonly record struct NifSubIndexSegment(uint UserIndex, int FirstIndex, int TriangleCount);

/// <summary>Reads the sub-segments a BSSubIndexTriShape stores behind its triangles (BS 130 to 155).</summary>
internal static class NifSubIndexSegments
{
    /// <summary>Returns the sub-segments that carry a user index; empty for another shape or a block cut short.</summary>
    internal static IReadOnlyList<NifSubIndexSegment> Read(byte[] data, NifInfo nif, int blockIndex)
    {
        var block = nif.Blocks[blockIndex];
        if (block.TypeName != "BSSubIndexTriShape" || nif.BsVersion is < 130 or > 155 ||
            NifSceneGraphBlockReader.ParseBsTriShape(data, block, nif.BsVersion, nif.BinaryVersion, nif.IsBigEndian)
                is not { } shape)
        {
            return [];
        }
        var start = shape.TriangleBufferOffset + shape.NumTriangles * 6;
        return Read(data.AsSpan(start, block.DataOffset + block.Size - start), shape.NumTriangles, nif.IsBigEndian);
    }

    /// <summary>Reads nif.xml's Num Primitives, Segment and Segment Data fields.</summary>
    internal static IReadOnlyList<NifSubIndexSegment> Read(ReadOnlySpan<byte> tail, int triangles, bool bigEndian)
    {
        var reader = new Reader(tail, bigEndian);
        _ = reader.Next();
        var segmentCount = reader.Next();
        var total = reader.Next();
        if (segmentCount >= total || total > tail.Length / 12)
        {
            return [];
        }
        var parts = new List<(int Segment, int Sub, uint First, uint Count)>();
        for (var segment = 0; segment < segmentCount; segment++)
        {
            reader.Skip(3);
            var subs = reader.Next();
            for (var sub = 0; sub < subs && !reader.Failed; sub++)
            {
                parts.Add((segment, sub, reader.Next(), reader.Next()));
                reader.Skip(2);
            }
        }
        reader.Skip(2);
        var starts = new uint[segmentCount];
        for (var segment = 0; segment < segmentCount; segment++)
        {
            starts[segment] = reader.Next();
        }
        var users = new uint[total];
        for (var entry = 0; entry < total && !reader.Failed; entry++)
        {
            users[entry] = reader.Next();
            reader.Skip(1);
            reader.Skip(reader.Next());
        }
        // Each segment owns one entry, and its sub-segments the entries behind it (GetUserIndex, 1.10.155).
        return reader.Failed || parts.Any(part => starts[part.Segment] + 1 + part.Sub >= total ||
                part.First % 3 != 0 || part.First / 3 + (ulong)part.Count > (ulong)triangles)
            ? []
            : [.. parts.Select(part => new NifSubIndexSegment(users[starts[part.Segment] + 1 + part.Sub],
                (int)part.First, (int)part.Count))];
    }

    private ref struct Reader(ReadOnlySpan<byte> data, bool bigEndian)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private readonly bool _bigEndian = bigEndian;
        private long _position;

        internal bool Failed { get; private set; }

        internal uint Next()
        {
            if (Failed || _position + 4 > _data.Length)
            {
                Failed = true;
                return 0;
            }
            var value = BinaryUtils.ReadUInt32(_data, (int)_position, _bigEndian);
            _position += 4;
            return value;
        }

        internal void Skip(uint fields) => _position += fields * 4L;
    }
}
