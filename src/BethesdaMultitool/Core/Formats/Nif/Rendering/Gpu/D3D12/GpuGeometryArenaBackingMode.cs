namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     Selects where <see cref="GpuGeometryArena12" /> keeps its long-lived vertex and index data. The zero value is
///     the persistently mapped UPLOAD heap, which the viewer session and CPU-hashing validation use; the world's
///     reference geometry uses the DEFAULT heap, filled through a copy command and the staging ring.
/// </summary>
internal enum GpuGeometryArenaBackingMode
{
    UploadHeap = 0,
    DefaultHeap = 1
}
