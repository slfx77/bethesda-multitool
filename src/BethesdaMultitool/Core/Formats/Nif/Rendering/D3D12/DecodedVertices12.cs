using System.Collections;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     One decoded submesh's packed vertices. They are either an array of their own, kept as long as anything uses it,
///     or the first part of an array on loan from a <see cref="DecodedVertexPool12" /> that goes back once the model is
///     on the GPU. Reading lent vertices after that throws, so a late reader never sees another model's vertices.
/// </summary>
internal readonly record struct DecodedVertices12 : IReadOnlyList<GpuMeshUploader.GpuVertex>
{
    private readonly GpuMeshUploader.GpuVertex[]? _array;
    private readonly DecodedVertexLease12? _lease;

    /// <summary>Describes the first <paramref name="length" /> vertices of an array.</summary>
    /// <param name="array">The array, which can be longer when it is on loan.</param>
    /// <param name="length">Vertices that belong to the submesh.</param>
    /// <param name="lease">The loan the array belongs to, or null for an array of the submesh's own.</param>
    internal DecodedVertices12(GpuMeshUploader.GpuVertex[] array, int length, DecodedVertexLease12? lease)
    {
        ArgumentNullException.ThrowIfNull(array);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, array.Length);
        _array = array;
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
    /// <exception cref="ObjectDisposedException">The array went back to its pool.</exception>
    public ref readonly GpuMeshUploader.GpuVertex this[int index] => ref AsSpan()[index];

    /// <summary>The array itself, for a holder that keeps the vertices after the upload.</summary>
    /// <exception cref="InvalidOperationException">The array is on loan, so nobody may keep it.</exception>
    internal GpuMeshUploader.GpuVertex[] OwnArray => _lease is null
        ? _array ?? []
        : throw new InvalidOperationException("These vertices are on loan and cannot be kept after the upload.");

    public static implicit operator DecodedVertices12(GpuMeshUploader.GpuVertex[] array)
    {
        ArgumentNullException.ThrowIfNull(array);
        return new DecodedVertices12(array, array.Length, null);
    }

    public static implicit operator ReadOnlySpan<GpuMeshUploader.GpuVertex>(DecodedVertices12 vertices) =>
        vertices.AsSpan();

    /// <summary>The submesh's vertices.</summary>
    /// <exception cref="ObjectDisposedException">The array went back to its pool.</exception>
    internal ReadOnlySpan<GpuMeshUploader.GpuVertex> AsSpan()
    {
        if (_lease is { IsReleased: true })
        {
            throw new ObjectDisposedException(
                nameof(DecodedVertices12), "These vertices went back to their pool after the model's upload.");
        }

        return new ReadOnlySpan<GpuMeshUploader.GpuVertex>(_array, 0, Length);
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
