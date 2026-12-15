namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     The vertex and index stream of one upload, written straight into the memory the GPU copies or draws from. A mesh
///     whose parts lie apart needs no combined copy of itself first.
/// </summary>
internal interface IGeometryStreams12
{
    /// <summary>Bytes of the vertex stream. More than zero.</summary>
    int VertexBytes { get; }

    /// <summary>Bytes of the index stream, or zero for none.</summary>
    int IndexBytes { get; }

    /// <summary>Writes the vertex stream.</summary>
    /// <param name="destination">
    ///     Exactly <see cref="VertexBytes" /> bytes of write-combined memory: write all of it from start to end and never
    ///     read it.
    /// </param>
    void WriteVertices(Span<byte> destination);

    /// <summary>Writes the index stream, under the same rules. Not called without one.</summary>
    /// <param name="destination">Exactly <see cref="IndexBytes" /> bytes.</param>
    void WriteIndices(Span<byte> destination);
}
