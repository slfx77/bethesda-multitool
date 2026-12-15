using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>A decoded model's submeshes one behind the other, as the arena packs them.</summary>
/// <param name="submeshes">The submeshes in their order.</param>
/// <param name="vertexCount">Vertices of all of them.</param>
/// <param name="indexCount">Indices of all of them.</param>
internal sealed class DecodedMeshStreams12(IReadOnlyList<DecodedSubmesh12> submeshes, int vertexCount, int indexCount)
    : IGeometryStreams12
{
    /// <inheritdoc />
    public int VertexBytes { get; } = checked(vertexCount * GpuMeshUploader.GpuVertexSize);

    /// <inheritdoc />
    public int IndexBytes { get; } = checked(indexCount * sizeof(ushort));

    /// <inheritdoc />
    public void WriteVertices(Span<byte> destination)
    {
        foreach (var submesh in submeshes)
        {
            var bytes = MemoryMarshal.AsBytes(submesh.Vertices.AsSpan());
            bytes.CopyTo(destination);
            destination = destination[bytes.Length..];
        }

        // A lent block is freed when nothing refers to its model any more, and a span does not count.
        GC.KeepAlive(submeshes);
    }

    /// <inheritdoc />
    public void WriteIndices(Span<byte> destination)
    {
        foreach (var submesh in submeshes)
        {
            var bytes = MemoryMarshal.AsBytes(submesh.Indices.AsSpan());
            bytes.CopyTo(destination);
            destination = destination[bytes.Length..];
        }
    }
}
