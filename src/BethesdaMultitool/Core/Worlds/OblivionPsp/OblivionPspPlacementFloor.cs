using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>Finds the highest upward-facing original collision surface under the authored spawner.</summary>
internal static class OblivionPspPlacementFloor
{
    private const int CompiledHeaderLength = 44;
    private const int VertexStride = 16;
    private const int TriangleStride = 8;
    private const int PlaneStride = 16;
    private const int PlaneIndexMask = 0x1fff;

    public static float? FromCompiled(ReadOnlySpan<byte> data, Vector3 start, CancellationToken cancellationToken)
    {
        if (data.Length < CompiledHeaderLength || !RwChunk.TryRead(data, 0, data.Length, out var root) ||
            root.Type != 0x1200 || root.End != data.Length || UInt32(data, 12) != 0x0C011B59 ||
            UInt32(data, 16) != 1)
        {
            return null;
        }

        var vertexCount = UInt32(data, 20);
        var triangleCount = UInt32(data, 24);
        var triangleStart = CompiledHeaderLength + (long)vertexCount * VertexStride;
        var triangleEnd = triangleStart + (long)triangleCount * TriangleStride;
        var planeStart = triangleEnd + (long)UInt32(data, 28) * sizeof(ushort);
        var planeCount = UInt32(data, 32);
        var end = planeStart + (long)planeCount * PlaneStride +
                  (long)UInt32(data, 36) * 8 + (long)UInt32(data, 40) * sizeof(ushort);
        if (end != data.Length)
        {
            return null;
        }

        double? highest = null;
        for (var offset = (int)triangleStart; offset < triangleEnd; offset += TriangleStride)
        {
            if ((offset - (int)triangleStart) % (TriangleStride * 1024) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var triangle = data.Slice(offset, TriangleStride);
            var a = BinaryPrimitives.ReadUInt16LittleEndian(triangle);
            var b = BinaryPrimitives.ReadUInt16LittleEndian(triangle[2..]);
            var c = BinaryPrimitives.ReadUInt16LittleEndian(triangle[4..]);
            var plane = BinaryPrimitives.ReadUInt16LittleEndian(triangle[6..]) & PlaneIndexMask;
            if (a >= vertexCount || b >= vertexCount || c >= vertexCount || plane >= planeCount)
            {
                return null;
            }

            var normalOffset = (int)planeStart + plane * PlaneStride;
            var normal = ReadVector(data, normalOffset);
            if (normal.Y <= 0 || !Contains(start,
                    ReadVector(data, CompiledHeaderLength + a * VertexStride),
                    ReadVector(data, CompiledHeaderLength + b * VertexStride),
                    ReadVector(data, CompiledHeaderLength + c * VertexStride),
                    out _, out _, out _))
            {
                continue;
            }

            var distance = BinaryPrimitives.ReadSingleLittleEndian(data[(normalOffset + 12)..]);
            var y = -((double)normal.X * start.X + (double)normal.Z * start.Z + distance) / normal.Y;
            Consider(ref highest, y, start.Y);
        }

        return (float?)highest;
    }

    public static float? FromWorld(RwWorld world, Vector3 start, CancellationToken cancellationToken)
    {
        double? highest = null;
        foreach (var sector in world.Sectors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (start.X < sector.Inf.X || start.X > sector.Sup.X ||
                start.Z < sector.Inf.Z || start.Z > sector.Sup.Z)
            {
                continue;
            }

            var positions = sector.Positions;
            for (var i = 0; i < sector.Triangles.Length; i++)
            {
                if (i % 1024 == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                var triangle = sector.Triangles[i];
                var a = positions[triangle.A];
                var b = positions[triangle.B];
                var c = positions[triangle.C];
                if (Contains(start, a, b, c, out var u, out var v, out var determinant) && determinant < 0)
                {
                    Consider(ref highest, a.Y + u * ((double)b.Y - a.Y) + v * ((double)c.Y - a.Y), start.Y);
                }
            }
        }

        return (float?)highest;
    }

    private static bool Contains(Vector3 point, Vector3 a, Vector3 b, Vector3 c,
        out double u, out double v, out double determinant)
    {
        var ux = (double)b.X - a.X;
        var uz = (double)b.Z - a.Z;
        var vx = (double)c.X - a.X;
        var vz = (double)c.Z - a.Z;
        var px = (double)point.X - a.X;
        var pz = (double)point.Z - a.Z;
        determinant = ux * vz - uz * vx;
        u = (px * vz - pz * vx) / determinant;
        v = (ux * pz - uz * px) / determinant;
        return determinant != 0 && u >= 0 && v >= 0 && u + v <= 1;
    }

    private static void Consider(ref double? highest, double y, float startY)
    {
        if (double.IsFinite(y) && y >= -float.MaxValue && y <= startY && (highest is null || y > highest))
        {
            highest = y;
        }
    }

    private static Vector3 ReadVector(ReadOnlySpan<byte> data, int offset)
    {
        return new Vector3(BinaryPrimitives.ReadSingleLittleEndian(data[offset..]),
            BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 4)..]),
            BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 8)..]));
    }

    private static uint UInt32(ReadOnlySpan<byte> data, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
    }
}
