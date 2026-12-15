using System.Collections;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     One decoded submesh's packed vertices. They are either an array of their own, kept as long as anything uses it,
///     or native memory of a <see cref="DecodedVertexLease12" /> that is freed once the model is on the GPU. Reading lent
///     vertices after that throws. A span over them is good only as long as the decoded model is referenced.
/// </summary>
internal readonly unsafe record struct DecodedVertices12 : IReadOnlyList<GpuMeshUploader.GpuVertex>
{
    private readonly GpuMeshUploader.GpuVertex[]? _array;
    private readonly nint _block;
    private readonly DecodedVertexLease12? _lease;

    private DecodedVertices12(GpuMeshUploader.GpuVertex[] array)
    {
        _array = array;
        Length = array.Length;
    }

    /// <summary>Describes vertices on loan.</summary>
    /// <param name="block">Their native memory.</param>
    /// <param name="length">How many there are.</param>
    /// <param name="lease">The loan that owns the memory.</param>
    internal DecodedVertices12(nint block, int length, DecodedVertexLease12 lease)
    {
        ArgumentOutOfRangeException.ThrowIfZero(block);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(lease);
        _block = block;
        _lease = lease;
        Length = length;
    }

    /// <summary>No vertices.</summary>
    internal static DecodedVertices12 Empty => default;

    /// <summary>Vertices of the submesh. Stays readable after the loan ends.</summary>
    public int Length { get; }

    int IReadOnlyCollection<GpuMeshUploader.GpuVertex>.Count => Length;

    GpuMeshUploader.GpuVertex IReadOnlyList<GpuMeshUploader.GpuVertex>.this[int index] => this[index];

    /// <summary>One vertex, without copying it.</summary>
    /// <param name="index">Vertex index below <see cref="Length" />.</param>
    /// <exception cref="ObjectDisposedException">The lent memory is freed.</exception>
    public ref readonly GpuMeshUploader.GpuVertex this[int index] => ref AsSpan()[index];

    /// <summary>The array itself, for a holder that keeps the vertices after the upload.</summary>
    /// <exception cref="InvalidOperationException">The vertices are on loan, so nobody may keep them.</exception>
    internal GpuMeshUploader.GpuVertex[] OwnArray => _lease is null
        ? _array ?? []
        : throw new InvalidOperationException("These vertices are on loan and cannot be kept after the upload.");

    public static implicit operator DecodedVertices12(GpuMeshUploader.GpuVertex[] array)
    {
        ArgumentNullException.ThrowIfNull(array);
        return new DecodedVertices12(array);
    }

    public static implicit operator ReadOnlySpan<GpuMeshUploader.GpuVertex>(DecodedVertices12 vertices) =>
        vertices.AsSpan();

    /// <summary>The submesh's vertices.</summary>
    /// <exception cref="ObjectDisposedException">The lent memory is freed.</exception>
    internal ReadOnlySpan<GpuMeshUploader.GpuVertex> AsSpan()
    {
        if (_lease is null)
        {
            return _array;
        }

        if (_lease.IsReleased)
        {
            throw new ObjectDisposedException(
                nameof(DecodedVertices12), "The memory of these vertices was freed after the model's upload.");
        }

        return new ReadOnlySpan<GpuMeshUploader.GpuVertex>((void*)_block, Length);
    }

    /// <summary>Copies the vertices into a new array, for a caller that changes or keeps them.</summary>
    internal GpuMeshUploader.GpuVertex[] ToArray() => AsSpan().ToArray();

    /// <summary>Enumerates the vertices without boxing.</summary>
    public ReadOnlySpan<GpuMeshUploader.GpuVertex>.Enumerator GetEnumerator() => AsSpan().GetEnumerator();

    IEnumerator<GpuMeshUploader.GpuVertex> IEnumerable<GpuMeshUploader.GpuVertex>.GetEnumerator()
    {
        for (var i = 0; i < Length; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<GpuMeshUploader.GpuVertex>)this).GetEnumerator();
}
