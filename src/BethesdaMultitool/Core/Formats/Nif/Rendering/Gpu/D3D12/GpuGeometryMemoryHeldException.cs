namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>Distinguishes a temporary live physical-growth hold from the arena's fixed backing budget and native failures.</summary>
#pragma warning disable RCS1194 // Internal control result has one fixed meaning and is translated to pending materialization.
internal sealed class GpuGeometryMemoryHeldException : InvalidOperationException
{
    /// <summary>Reports pending geometry work that can resume after actual capacity or live policy changes.</summary>
    internal GpuGeometryMemoryHeldException()
        : base("Geometry upload is pending while live physical-memory growth is held.")
    {
    }
}
#pragma warning restore RCS1194
