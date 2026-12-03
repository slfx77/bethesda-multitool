using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>Reads the Glide edition's v4.0/v5.0 polygons from a loose mesh or ROB member.</summary>
internal static class Redguard3dfxMeshReader
{
    /// <summary>A fill plane. Its record carries the original 32-bit surface value.</summary>
    public const int FlatMaterialArchive = -1;

    /// <summary>A surface whose name does not identify a numeric TEXBSI image.</summary>
    public const int UnknownMaterialArchive = -2;

    private const int HeaderLength = 64;
    private const int FrameRecordLength = 16;
    private const int PlaneHeaderLength = 10;
    private const int CornerLength = 8;

    /// <summary>Recognizes either hardware mesh signature. Read validates the complete face and frame tables.</summary>
    public static bool HasTag(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith("v4.0"u8) || bytes.StartsWith("v5.0"u8);

    /// <summary>
    ///     Builds the given pose (frame zero for a standalone preview). Raw .3D frames have wide absolute points and
    ///     face normals. Compiled .3DC frames after the first have a common point encoding and packed normals.
    ///     All corners carry UVs, including the fourth and later corners of an n-gon.
    /// </summary>
    public static XnGineTriangleMesh Read(byte[] bytes, string name, int frame = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        cancellationToken.ThrowIfCancellationRequested();
        var data = bytes.AsSpan();
        if (data.Length < HeaderLength || !HasTag(data))
        {
            throw new InvalidDataException($"Redguard 3dfx mesh {name} has no complete v4.0/v5.0 header.");
        }

        var pointCount = Int32(data, 4);
        var faceCount = Int32(data, 8);
        var frameCount = Int32(data, 16);
        var table = Int32(data, 20);
        var cornerCount = Int32(data, 56);
        var planeStart = Int32(data, 60);
        if (pointCount <= 0 || faceCount <= 0 || frameCount <= 0 || cornerCount < 3L * faceCount)
        {
            throw new InvalidDataException($"Redguard 3dfx mesh {name} has invalid point, face, corner or frame counts.");
        }

        if ((uint)frame >= (uint)frameCount)
        {
            throw new ArgumentOutOfRangeException(nameof(frame), frame, $"The mesh has {frameCount} frames.");
        }

        RequireRange(table, (long)frameCount * FrameRecordLength, data.Length, "frame table");
        var basePoints = Int32(data, table);
        var baseNormals = Int32(data, table + 4);
        if (basePoints != Int32(data, 48) || baseNormals != Int32(data, 52))
        {
            throw new InvalidDataException("Redguard 3dfx mesh frame zero disagrees with the header.");
        }

        var isCompiled = name.EndsWith(".3DC", StringComparison.OrdinalIgnoreCase);
        var flags = Int32(data, table + 12);
        var laterPointStride = isCompiled ? (flags & 15) switch { 1 => 3, 2 => 6, _ => 12 } : 12;
        var faceBytes = (long)faceCount * PlaneHeaderLength + (long)cornerCount * CornerLength;
        RequireRange(planeStart, faceBytes, basePoints, "plane list");
        var planeEnd = planeStart + (int)faceBytes;

        // Both retail distributions put the reference pose before the table and the later pose pairs after it.
        // Use the recorded offsets (there may be gaps), but never admit overlapping point, normal or table blocks.
        var nextFrameStart = table + frameCount * FrameRecordLength;
        for (var i = 0; i < frameCount; i++)
        {
            if ((i & 255) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var entry = table + i * FrameRecordLength;
            var points = Int32(data, entry);
            var normals = Int32(data, entry + 4);
            var normalLength = (long)faceCount * (i == 0 || !isCompiled ? 12 : 4);
            RequireRange(points, (long)pointCount * (i == 0 ? 12 : laterPointStride), normals,
                "frame points", i == 0 ? planeEnd : nextFrameStart);
            RequireRange(normals, normalLength, i == 0 ? table : data.Length, "frame normals");
            if (i > 0)
            {
                nextFrameStart = normals + (int)normalLength;
            }
        }

        var selected = table + frame * FrameRecordLength;
        var positions = ReadPositions(data, pointCount, basePoints, Int32(data, selected),
            frame == 0 ? 12 : laterPointStride, flags, cancellationToken, out var extent);
        var normalOffset = Int32(data, selected + 4);
        var packedNormals = isCompiled && frame != 0;
        var groups = new Dictionary<uint, Surface>();
        var cursor = planeStart;
        for (var i = 0; i < faceCount; i++)
        {
            if ((i & 63) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            RequireRange(cursor, PlaneHeaderLength, planeEnd, "plane header");
            var corners = data[cursor];
            var key = BinaryPrimitives.ReadUInt32LittleEndian(data[(cursor + 2)..]);
            if (corners < 3)
            {
                throw new InvalidDataException($"Redguard 3dfx plane {i} has fewer than three corners.");
            }

            if (!groups.TryGetValue(key, out var surface))
            {
                var (archive, record) = Material(key);
                groups.Add(key, surface = new Surface(archive, record));
            }

            cursor += PlaneHeaderLength;
            RequireRange(cursor, corners * CornerLength, planeEnd, "plane corners");
            var normal = ReadNormal(data, normalOffset, i, packedNormals);
            var first = surface.Vertices.Count;
            int u = 0, v = 0;
            for (var j = 0; j < corners; j++, cursor += CornerLength)
            {
                var point = Int32(data, cursor);
                if ((uint)point >= (uint)positions.Length)
                {
                    throw new InvalidDataException($"Redguard 3dfx plane {i} references missing point {point}.");
                }

                u += Int16(data, cursor + 4);
                v += Int16(data, cursor + 6);
                surface.Vertices.Add(new XnGineVertex(positions[point], normal, new Vector2(u, v) / 16f));
                if (j >= 2)
                {
                    surface.Indices.Add(first);
                    surface.Indices.Add(first + j - 1);
                    surface.Indices.Add(first + j);
                }
            }
        }

        if (cursor != planeEnd)
        {
            throw new InvalidDataException("Redguard 3dfx face records disagree with the declared corner count.");
        }

        return new XnGineTriangleMesh(0, Int32(data, 12) / 256f, extent,
            groups.Values.Select(s => new XnGineSubMesh(s.Archive, s.Record, s.Vertices, s.Indices)).ToArray());
    }

    private static Vector3[] ReadPositions(ReadOnlySpan<byte> data, int count, int baseOffset, int offset,
        int stride, int flags, CancellationToken token, out Vector3 extent)
    {
        var positions = new Vector3[count];
        var min = new Vector3(float.PositiveInfinity);
        var max = new Vector3(float.NegativeInfinity);
        for (var i = 0; i < count; i++, offset += stride, baseOffset += 12)
        {
            if ((i & 1023) == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            Vector3 position;
            if (stride == 12)
            {
                position = WideVector(data, offset) / 256f;
            }
            else
            {
                var delta = stride == 3
                    ? new Vector3(unchecked((sbyte)data[offset]), unchecked((sbyte)data[offset + 1]),
                        unchecked((sbyte)data[offset + 2]))
                    : new Vector3(Int16(data, offset), Int16(data, offset + 2), Int16(data, offset + 4));
                position = WideVector(data, baseOffset) / 256f -
                           (stride == 6 && (flags & 16) == 0 ? delta / 256f : delta);
            }

            positions[i] = position;
            min = Vector3.Min(min, position);
            max = Vector3.Max(max, position);
        }

        extent = max - min;
        return positions;
    }

    private static Vector3 ReadNormal(ReadOnlySpan<byte> data, int offset, int face, bool packed)
    {
        Vector3 normal;
        if (packed)
        {
            var bits = Int32(data, offset + face * 4);
            normal = new Vector3(bits << 22 >> 22, bits << 12 >> 22, bits << 2 >> 22);
        }
        else
        {
            normal = WideVector(data, offset + face * 12);
        }

        return normal == Vector3.Zero ? normal : Vector3.Normalize(normal);
    }

    private static (int Archive, int Record) Material(uint key)
    {
        if (BattlespireTextureName.IsSolidColor(key))
        {
            return (FlatMaterialArchive, unchecked((int)key));
        }

        // RGFX uses the same six-character base-40 alphabet. B61001 is image B61001 in TEXBSI.161.
        var name = BattlespireTextureName.Decode(key);
        if (name is { Length: 6 } && name[0] is >= 'a' and <= 'j' &&
            int.TryParse(name.AsSpan(1, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var set) &&
            int.TryParse(name.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out var image))
        {
            return ((name[0] - 'a') * 100 + set, image);
        }

        return (UnknownMaterialArchive, unchecked((int)key));
    }

    private static Vector3 WideVector(ReadOnlySpan<byte> data, int offset) =>
        new(Int32(data, offset), Int32(data, offset + 4), Int32(data, offset + 8));

    private static short Int16(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadInt16LittleEndian(data[offset..]);

    private static int Int32(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);

    private static void RequireRange(int offset, long length, int limit, string field, int minimum = HeaderLength)
    {
        if (offset < minimum || offset + length > limit)
        {
            throw new InvalidDataException($"Redguard 3dfx {field} extends outside its data region.");
        }
    }

    private sealed class Surface(int archive, int record)
    {
        public int Archive { get; } = archive;
        public int Record { get; } = record;
        public List<XnGineVertex> Vertices { get; } = [];
        public List<int> Indices { get; } = [];
    }
}
