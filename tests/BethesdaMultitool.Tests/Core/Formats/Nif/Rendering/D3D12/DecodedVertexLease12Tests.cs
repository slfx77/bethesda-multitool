using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>The world's decoded models keep large vertex blocks in native memory until they are on the GPU.</summary>
public sealed class DecodedVertexLease12Tests
{
    private static int Large => DecodedVertexLease12.SmallestLentLength;

    [Fact]
    public void ReleasedVerticesCanNoLongerBeRead()
    {
        var lease = new DecodedVertexLease12();
        var first = lease.Rent(Large, out var firstMemory);
        var second = lease.Rent(Large * 3, out var secondMemory);
        firstMemory.Fill(new GpuMeshUploader.GpuVertex { Position = Vector3.One });
        secondMemory.Fill(new GpuMeshUploader.GpuVertex { Position = Vector3.UnitY });

        Assert.Equal(Large * 3, secondMemory.Length);
        Assert.Equal(Vector3.One, first[Large - 1].Position);
        Assert.Equal(Vector3.UnitY, second[Large * 3 - 1].Position);
        Assert.Equal(Large, first.ToArray().Length);
        Assert.Throws<IndexOutOfRangeException>(() => first[Large].Position);
        Assert.Throws<InvalidOperationException>(() => first.OwnArray);

        lease.Release();
        lease.Release();

        Assert.True(lease.IsReleased);
        Assert.Equal(Large, first.Length);
        Assert.Throws<ObjectDisposedException>(() => first[0].Position);
        Assert.Throws<ObjectDisposedException>(() => second.ToArray());
        Assert.Throws<ObjectDisposedException>(() => lease.Rent(Large, out _));
    }

    [Fact]
    public void ASmallSubmeshGetsAnArrayOfItsOwn()
    {
        var lease = new DecodedVertexLease12();
        var vertices = lease.Rent(Large - 1, out var memory);
        memory[0].Position = Vector3.UnitX;

        lease.Release();

        Assert.Equal(Vector3.UnitX, vertices[0].Position);
        Assert.Equal(Large - 1, vertices.OwnArray.Length);
    }

    [Fact]
    public void LentAndOwnVerticesAreTheSame()
    {
        var submesh = Submesh(Large, 0);
        var lease = new DecodedVertexLease12();

        var lent = ReferenceSubmeshDecoder12.Decode(
            submesh, new ReferenceSubmeshDecodeOptions12(null, null, VertexLease: lease));
        var own = ReferenceSubmeshDecoder12.Decode(submesh, new ReferenceSubmeshDecodeOptions12(null, null));

        Assert.Throws<InvalidOperationException>(() => lent.Vertices.OwnArray);
        Assert.Equal(own.Vertices.OwnArray, lent.Vertices.ToArray());
        lease.Release();
    }

    /// <summary>New native memory holds anything, so a field the model does not have must be written as zero.</summary>
    [Fact]
    public void FillVertices_WritesEveryField()
    {
        // Positions and triangles only: normals, texture coordinates, tangents and bitangents stay zero.
        var submesh = Submesh(3, 0);
        var destination = new GpuMeshUploader.GpuVertex[3];
        Array.Fill(destination, new GpuMeshUploader.GpuVertex
        {
            Position = new Vector3(9f), Normal = new Vector3(9f), TexCoord = new Vector2(9f),
            VertexColorRgba = 0x12345678u, Tangent = new Vector3(9f), Bitangent = new Vector3(9f)
        });

        GpuMeshUploader.FillVertices(submesh, destination);

        Assert.Equal(GpuMeshUploader.BuildVertices(submesh), destination);
        Assert.Equal(Vector3.Zero, destination[0].Normal);
    }

    [Fact]
    public void FillVertices_RejectsADestinationOfAnotherLength()
    {
        var submesh = Submesh(3, 0);

        Assert.Throws<ArgumentException>(() =>
            GpuMeshUploader.FillVertices(submesh, new GpuMeshUploader.GpuVertex[4]));
    }

    [Fact]
    public void EmptyVerticesReadAsNothing()
    {
        var empty = DecodedVertices12.Empty;

        Assert.Equal(0, empty.Length);
        Assert.Empty(empty.OwnArray);
        Assert.Empty(empty.ToArray());
        Assert.True(empty.AsSpan().IsEmpty);
    }

    /// <summary>The upload writes the submeshes one behind the other, whether their vertices are lent or their own.</summary>
    [Fact]
    public void TheStreamsHoldEverySubmeshInOrder()
    {
        var lease = new DecodedVertexLease12();
        DecodedSubmesh12[] submeshes =
        [
            ReferenceSubmeshDecoder12.Decode(Submesh(4, 100), new ReferenceSubmeshDecodeOptions12(null, null, VertexLease: lease)),
            ReferenceSubmeshDecoder12.Decode(Submesh(Large, 200), new ReferenceSubmeshDecodeOptions12(null, null, VertexLease: lease)),
            ReferenceSubmeshDecoder12.Decode(Submesh(3, 300), new ReferenceSubmeshDecodeOptions12(null, null))
        ];
        var streams = new DecodedMeshStreams12(submeshes, Large + 7, 9);
        var vertices = new GpuMeshUploader.GpuVertex[Large + 7];
        var indices = new ushort[9];

        Assert.Equal(MemoryMarshal.AsBytes(vertices.AsSpan()).Length,
            streams.VertexBytes);
        Assert.Equal(18, streams.IndexBytes);
        streams.WriteVertices(MemoryMarshal.AsBytes(vertices.AsSpan()));
        streams.WriteIndices(MemoryMarshal.AsBytes(indices.AsSpan()));

        Assert.Equal(submeshes.SelectMany(static submesh => submesh.Vertices.ToArray()), vertices);
        Assert.Equal(submeshes.SelectMany(static submesh => submesh.Indices), indices);
        Assert.Equal([100f, 200f, 300f], new[] { vertices[0], vertices[4], vertices[4 + Large] }.Select(static v => v.Position.X));
        lease.Release();
    }

    private static RenderableSubmesh Submesh(int vertices, float start) => new()
    {
        Positions = [.. Enumerable.Range(0, vertices * 3).Select(value => start + value)],
        Triangles = [0, 1, 2]
    };
}
