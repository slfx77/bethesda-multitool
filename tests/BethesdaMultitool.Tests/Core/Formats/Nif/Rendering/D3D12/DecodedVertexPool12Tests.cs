using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>The world's decoded models use the same large vertex arrays one after another.</summary>
public sealed class DecodedVertexPool12Tests
{
    private static int Large => DecodedVertexPool12.SmallestLentLength;

    [Theory]
    [InlineData(1, 1)]
    [InlineData(7, 7)]
    [InlineData(9, 10)]
    [InlineData(1024, 1024)]
    [InlineData(1025, 1280)]
    [InlineData(1281, 1536)]
    [InlineData(2047, 2048)]
    [InlineData(65_535, 65_536)]
    public void RoundUp_TakesFourStepsPerDoubling(int count, int expected)
    {
        Assert.Equal(expected, DecodedVertexPool12.RoundUp(count));
        Assert.Equal(expected, DecodedVertexPool12.RoundUp(expected));
    }

    [Fact]
    public void AReleasedArrayServesTheNextModelAndTheFirstCanNoLongerBeRead()
    {
        var pool = new DecodedVertexPool12();
        var first = new DecodedVertexLease12(pool);
        var firstVertices = first.Rent(Large, out var firstMemory);
        firstMemory.Fill(new GpuMeshUploader.GpuVertex { Position = Vector3.One });
        Assert.Equal(Vector3.One, firstVertices[Large - 1].Position);
        Assert.Throws<InvalidOperationException>(() => firstVertices.OwnArray);

        first.Release();
        first.Release();

        Assert.Equal(1, pool.GetStats().EntryCount);
        Assert.Equal(Large, firstVertices.Length);
        Assert.Throws<ObjectDisposedException>(() => firstVertices[0].Position);
        Assert.Throws<ObjectDisposedException>(() => firstVertices.ToArray());
        Assert.Throws<ObjectDisposedException>(() => first.Rent(Large, out _));

        var second = new DecodedVertexLease12(pool);
        var secondVertices = second.Rent(Large + 1, out var secondMemory);
        Assert.Equal(Large + 1, secondMemory.Length);
        // The memory still holds the first model: it is the same array.
        Assert.Equal(Vector3.One, secondVertices[0].Position);
        var stats = pool.GetStats();
        Assert.Equal(0, stats.EntryCount);
        Assert.Equal(0, stats.EstimatedBytes);
        Assert.Equal(1, stats.Hits);
        Assert.Equal(1, stats.Misses);
    }

    [Fact]
    public void ASmallSubmeshGetsAnArrayOfItsOwn()
    {
        var pool = new DecodedVertexPool12();
        var lease = new DecodedVertexLease12(pool);
        var vertices = lease.Rent(Large - 1, out var memory);
        memory[0].Position = Vector3.UnitX;

        lease.Release();

        Assert.Equal(Vector3.UnitX, vertices[0].Position);
        Assert.Equal(Large - 1, vertices.OwnArray.Length);
        Assert.Equal(0, pool.GetStats().EntryCount);
    }

    [Fact]
    public void ThePoolDropsTheLongestWaitingArraysAboveItsLimit()
    {
        var bytes = (long)DecodedVertexPool12.RoundUp(Large) * GpuMeshUploader.GpuVertexSize;
        var pool = new DecodedVertexPool12(bytes * 2);
        var arrays = Enumerable.Range(0, 3).Select(_ => pool.Rent(Large)).ToArray();
        foreach (var array in arrays)
        {
            pool.Return(array);
        }

        // An array above the whole limit is not kept and pushes nothing out.
        pool.Return(pool.Rent(Large * 16));

        Assert.Equal(2, pool.GetStats().EntryCount);
        Assert.Equal(bytes * 2, pool.GetStats().EstimatedBytes);
        Assert.Same(arrays[2], pool.Rent(Large));
        Assert.Same(arrays[1], pool.Rent(Large));
        Assert.NotSame(arrays[0], pool.Rent(Large));
        Assert.Equal(0, pool.GetStats().EstimatedBytes);
    }

    [Fact]
    public void DecodingIntoAUsedArrayGivesTheSameVerticesAsANewOne()
    {
        var pool = new DecodedVertexPool12();
        var used = pool.Rent(Large);
        Array.Fill(used, new GpuMeshUploader.GpuVertex
        {
            Position = new Vector3(9f), Normal = new Vector3(9f), TexCoord = new Vector2(9f),
            VertexColorRgba = 0x12345678u, Tangent = new Vector3(9f), Bitangent = new Vector3(9f)
        });
        pool.Return(used);
        // Positions and triangles only: normals, texture coordinates, tangents and bitangents stay zero.
        var submesh = new RenderableSubmesh
        {
            Positions = [.. Enumerable.Range(0, Large * 3).Select(static value => (float)value)],
            Triangles = [0, 1, 2]
        };
        var lease = new DecodedVertexLease12(pool);

        var lent = ReferenceSubmeshDecoder12.Decode(
            submesh, new ReferenceSubmeshDecodeOptions12(null, null, VertexLease: lease));
        var own = ReferenceSubmeshDecoder12.Decode(submesh, new ReferenceSubmeshDecodeOptions12(null, null));

        Assert.Equal(1, pool.GetStats().Hits);
        Assert.Equal(own.Vertices.ToArray(), lent.Vertices.ToArray());
        Assert.Equal(Vector3.Zero, lent.Vertices[0].Normal);
        Assert.Equal(own.Vertices.OwnArray.Length, lent.Vertices.Length);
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

    [Fact]
    public void FillVertices_RejectsADestinationOfAnotherLength()
    {
        var submesh = new RenderableSubmesh { Positions = new float[9], Triangles = [0, 1, 2] };

        Assert.Throws<ArgumentException>(() =>
            GpuMeshUploader.FillVertices(submesh, new GpuMeshUploader.GpuVertex[4]));
    }
}
