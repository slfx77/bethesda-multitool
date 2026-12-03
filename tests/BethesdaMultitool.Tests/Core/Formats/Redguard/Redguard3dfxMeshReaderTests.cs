using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

public sealed class Redguard3dfxMeshReaderTests
{
    private static readonly int[] QuadFan = [0, 1, 2, 0, 2, 3];

    // A face followed by wide frame zero, its frame table and, when requested, a second pose.
    internal static byte[] Mesh(string tag = "v4.0", uint material = 0x440eda01, bool quad = false,
        int frameCount = 1, int flags = 0, bool compiled = false)
    {
        var count = quad ? 4 : 3;
        var basePoints = 64 + 10 + 8 * count;
        var baseNormal = basePoints + 12 * count;
        var table = baseNormal + 12;
        var nextPoints = table + 16 * frameCount;
        var stride = compiled ? (flags & 15) switch { 1 => 3, 2 => 6, _ => 12 } : 12;
        var nextNormal = nextPoints + stride * count;
        var bytes = new byte[frameCount == 1 ? nextPoints : nextNormal + (compiled ? 4 : 12)];
        using var stream = new MemoryStream(bytes, writable: true);
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: false);
        writer.Write(Encoding.ASCII.GetBytes(tag));
        foreach (var word in new[] { count, 1, 512, frameCount, table, count, 0, 0, 0, 0, 0,
                     basePoints, baseNormal, count, 64 })
        {
            writer.Write(word);
        }

        writer.Write((byte)count);
        writer.Write((byte)6);
        writer.Write(material);
        writer.Write(0); // Runtime cache in the face header, zero on disk.
        (short U, short V)[] uv = [(16, 32), (32, -16), (-16, 48), (48, -32)];
        for (var corner = 0; corner < count; corner++)
        {
            writer.Write(corner);
            writer.Write(uv[corner].U);
            writer.Write(uv[corner].V);
        }

        (int X, int Y, int Z)[] points = [(0, 0, 0), (256, 0, 0), (256, 256, 0), (0, 256, 0)];
        foreach (var (x, y, z) in points.Take(count))
        {
            writer.Write(x);
            writer.Write(y);
            writer.Write(z);
        }

        writer.Write(0);
        writer.Write(0);
        writer.Write(256);
        writer.Write(basePoints);
        writer.Write(baseNormal);
        writer.Write(0);
        writer.Write(flags);
        if (frameCount == 1)
        {
            return bytes;
        }

        writer.Write(nextPoints);
        writer.Write(nextNormal);
        writer.Write(0);
        writer.Write(0);
        foreach (var (x, y, z) in points.Take(count))
        {
            switch (stride)
            {
                case 3:
                    writer.Write((sbyte)-1);
                    writer.Write((sbyte)2);
                    writer.Write((sbyte)0);
                    break;
                case 6:
                    writer.Write((short)-64);
                    writer.Write((short)128);
                    writer.Write((short)0);
                    break;
                default:
                    writer.Write(x + 256);
                    writer.Write(y - 128);
                    writer.Write(z);
                    break;
            }
        }

        if (compiled)
        {
            // Signed ten-bit X = -192, Y = 0, Z = 256.
            writer.Write(0x10000340);
        }
        else
        {
            writer.Write(-192);
            writer.Write(0);
            writer.Write(256);
        }

        return bytes;
    }

    [Theory]
    [InlineData("v4.0")]
    [InlineData("v5.0")]
    public void ReadsNamedSurfaceAndEveryCornerUv(string tag)
    {
        var bytes = Mesh(tag, quad: true);
        Assert.True(Redguard3dfxMeshReader.HasTag(bytes));
        var mesh = Redguard3dfxMeshReader.Read(bytes, "asset.3D", cancellationToken: TestContext.Current.CancellationToken);
        var surface = Assert.Single(mesh.SubMeshes);
        Assert.Equal((161, 1), (surface.TextureArchive, surface.TextureRecord));
        Assert.Equal(2f, mesh.Radius);
        Assert.Equal(new Vector3(1, 1, 0), mesh.Size);
        Assert.Equal(QuadFan, surface.Indices);
        Assert.Equal(new[] { new Vector2(1, 2), new Vector2(3, 1), new Vector2(2, 4), new Vector2(5, 2) },
            surface.Vertices.Select(v => v.TexelUv));
        Assert.Equal(new Vector3(1, 1, 0), surface.Vertices[2].Position);
        Assert.All(surface.Vertices, v => Assert.Equal(Vector3.UnitZ, v.Normal));
    }

    [Theory]
    [InlineData(1, 1f, -2f)]
    [InlineData(2, 0.25f, -0.5f)]
    [InlineData(0x12, 64f, -128f)]
    [InlineData(4, 1f, -0.5f)]
    public void CompiledLaterFramesUseTheirPointModeAndPackedNormals(int flags, float x, float y)
    {
        var bytes = Mesh(frameCount: 2, flags: flags, compiled: true);
        var token = TestContext.Current.CancellationToken;
        var first = Assert.Single(Redguard3dfxMeshReader.Read(bytes, "actor.3dc", cancellationToken: token).SubMeshes).Vertices[0];
        var later = Assert.Single(Redguard3dfxMeshReader.Read(bytes, "actor.3dc", 1, token).SubMeshes).Vertices[0];
        Assert.Equal(Vector3.Zero, first.Position);
        Assert.Equal(Vector3.UnitZ, first.Normal);
        Assert.Equal(new Vector3(x, y, 0), later.Position);
        Assert.Equal(new Vector3(-0.6f, 0, 0.8f), later.Normal);
    }

    [Fact]
    public void RawMultiFrameRobMemberKeepsItsWideNormals()
    {
        var mesh = Redguard3dfxMeshReader.Read(Mesh(frameCount: 2), "MENUA001.3D", 1, TestContext.Current.CancellationToken);
        var corner = Assert.Single(mesh.SubMeshes).Vertices[0];
        Assert.Equal(new Vector3(1, -0.5f, 0), corner.Position);
        Assert.Equal(new Vector3(-0.6f, 0, 0.8f), corner.Normal);
    }

    [Fact]
    public void FlatAndUnrecognizedMaterialsRetainTheirSourceWords()
    {
        foreach (var (key, archive) in new[] { (0xfff0fc00u, Redguard3dfxMeshReader.FlatMaterialArchive),
                     (0xfe000000u, Redguard3dfxMeshReader.UnknownMaterialArchive) })
        {
            var mesh = Redguard3dfxMeshReader.Read(Mesh(material: key), "mesh.3D", cancellationToken: TestContext.Current.CancellationToken);
            var surface = Assert.Single(mesh.SubMeshes);
            Assert.Equal((archive, key), (surface.TextureArchive, unchecked((uint)surface.TextureRecord)));
        }
    }

    [Theory]
    [InlineData(4, int.MaxValue)]
    [InlineData(20, -1)]
    [InlineData(56, 4)]
    [InlineData(74, 3)]
    public void RejectsCountsOffsetsAndMissingPoints(int offset, int value)
    {
        var bytes = Mesh();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset), value);
        Assert.Throws<InvalidDataException>(() =>
            Redguard3dfxMeshReader.Read(bytes, "bad.3D", cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void DoesNotUseTheRuntimeMemorySizeAsACornerCount()
    {
        var bytes = Mesh();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), 123456);
        var mesh = Redguard3dfxMeshReader.Read(bytes, "test.3D", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, mesh.TriangleCount);
    }

    [Fact]
    public void DeclinesSoftwareLayoutEvenWhenItsTagIsReplaced()
    {
        var software = XnGineTestMeshBuilder.EightByteRecord();
        Assert.False(Redguard3dfxMeshReader.HasTag(software));
        "v4.0"u8.CopyTo(software);
        Assert.Throws<InvalidDataException>(() =>
            Redguard3dfxMeshReader.Read(software, "wrong.3D", cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void RejectsACompiledPoseWhosePointsOverlapTheFrameTable()
    {
        var bytes = Mesh(frameCount: 2, flags: 2, compiled: true);
        var table = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(20));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(table + 16), table + 16);
        Assert.Throws<InvalidDataException>(() =>
            Redguard3dfxMeshReader.Read(bytes, "overlap.3DC", cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ChecksLaterFrameExtentEvenForTheFrameZeroPreview()
    {
        var bytes = Mesh(frameCount: 2, flags: 2, compiled: true);
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<InvalidDataException>(() => Redguard3dfxMeshReader.Read(bytes[..^1], "short.3DC", cancellationToken: token));
        Assert.Throws<ArgumentOutOfRangeException>(() => Redguard3dfxMeshReader.Read(bytes, "ok.3DC", 2, token));
        Assert.Throws<OperationCanceledException>(() =>
            Redguard3dfxMeshReader.Read(bytes, "ok.3DC", cancellationToken: new CancellationToken(true)));
    }
}
