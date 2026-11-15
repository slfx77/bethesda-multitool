#if WINDOWS_GUI
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Per-cell bindless texture indices for the 16 blend slots. The original diffuse
///     <c>uint4[4]</c> remains first (and therefore ABI-stable), followed by the FNV normal-map
///     <c>uint4[4]</c> and one <c>uint4</c> of decode metadata. A normal index of
///     <c>uint.MaxValue</c> means exact flat/identity; metadata x is the 16-slot BC5 mask.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct TerrainTextureIndices
{
    public fixed uint Index[CellTerrainTextureSet.MaxSlots];
    public fixed uint NormalIndex[CellTerrainTextureSet.MaxSlots];
    public fixed uint NormalDecodeMetadata[4];
}

/// <summary>Borrowed terrain draw metadata; the cell residency cache owns its range and retirement.</summary>
internal sealed class CachedCellMesh12
{
    /// <summary>
    ///     This cell's range inside <see cref="GpuTerrainArena12" />: both stream GPU addresses and
    ///     their sizes. The cell no longer owns <c>ID3D12Resource</c>s — it owns a sub-allocation of
    ///     a shared 16 MiB block, which is what removes the per-cell 64 KiB alignment padding (43% of
    ///     a 33-grid cell).
    /// </summary>
    public required TerrainAllocation12 Geometry { get; init; }

    /// <summary>
    ///     Where this cell's vertex grid sits in the world, as the builder laid it out. Load-bearing
    ///     rather than informational: <see cref="TerrainVertex" /> stores only heights, so the draw
    ///     call must hand these four numbers to the vertex shader as root constants or the cell has
    ///     no horizontal position at all. Carried from the build instead of re-derived from the cell
    ///     key, so the renderer cannot disagree with the geometry about the cell size.
    /// </summary>
    public required TerrainCellGrid Grid { get; init; }

    /// <summary>
    ///     Exact minimum and maximum world Z from the uploaded height stream. Combined with
    ///     <see cref="Grid" /> only for conservative main color/depth draw rejection; malformed
    ///     bounds fail open and do not affect streaming or the shadow/mirror passes.
    /// </summary>
    public required TerrainCellHeightBounds HeightBounds { get; init; }

    /// <summary>
    ///     Layer-weight quads this cell's blend stream carries (1..<see cref="TerrainVertexLayout.MaxBlendQuads" />).
    ///     Chosen at build time from the cell's active slot count, and load-bearing at draw time in
    ///     two places: it selects the shader permutation whose <c>VSInput</c> declares exactly this
    ///     many weight attributes, and it is the stride the blend-weight vertex-buffer view is bound
    ///     with. Binding a wider permutation over a narrower stream reads the next vertices' weights.
    /// </summary>
    public required int BlendQuadCount { get; init; }

    /// <summary>
    ///     The cell's hidden LAND quadrants (<c>CellRecord.HiddenLandQuadrants</c>) when it was built. Every pass
    ///     draws only the other quadrants' index ranges (<c>LandQuadrants.VisibleIndexRanges</c>), as the engine
    ///     culls those quad nodes, and skips the cell when all four are hidden.
    /// </summary>
    public byte HiddenQuadrants { get; init; }

    public required TerrainTextureIndices TextureIndices { get; init; }

    /// <summary>Borrowed resolver entries let the current cell identify its own held texture work.</summary>
    public GpuTextureCache12.Entry[] DiffuseTextureEntries { get; init; } = [];

    /// <summary>
    ///     Resolver-owned entries retained only so each draw observes placeholder → resident metadata
    ///     promotion. In particular, an Xbox ATI2/BC5 upload changes <c>NormalDecodeMode</c> after the
    ///     cell's stable bindless indices have already been cached.
    /// </summary>
    public required GpuTextureCache12.Entry?[]? NormalTextureEntries { get; init; }

    /// <summary>Checks only textures used by this cell; stale work elsewhere in the resolver is irrelevant.</summary>
    /// <param name="resolver">The resolver that owns these borrowed terrain entries.</param>
    /// <param name="diffuse">Whether the live draw uses diffuse textures.</param>
    /// <returns>Whether a texture required by this cell is prepared and held.</returns>
    internal bool HasLiveTextureAdmissionHold(TerrainTextureResolver12 resolver, bool diffuse)
    {
        if (diffuse)
        {
            foreach (var entry in DiffuseTextureEntries)
            {
                if (resolver.IsLiveAdmissionHeld(entry)) return true;
            }
        }
        if (NormalTextureEntries is { } normals)
        {
            var count = Math.Min(normals.Length, DiffuseTextureEntries.Length);
            for (var slot = 0; slot < count; slot++)
            {
                if (resolver.IsLiveAdmissionHeld(normals[slot])) return true;
            }
        }
        return false;
    }

    /// <summary>
    ///     GPU bytes this cell costs the arena: its aligned sub-allocation. Feeds the cell LRU's byte
    ///     budget. Note this is now the SUB-ALLOCATION size, not two 64 KiB-rounded committed
    ///     buffers — the arena pays that rounding once per block instead of twice per cell, so the
    ///     same worldspace now fits far more resident terrain in the same budget.
    /// </summary>
    public long ByteSize => Geometry.Allocation.AlignedSize;

    /// <summary>
    ///     Vertex-buffer view for stream slot 0 (height/normal/colour).
    /// </summary>
    public VertexBufferView VertexView() => new()
    {
        BufferLocation = Geometry.VertexGpuAddress,
        SizeInBytes = Geometry.VertexBytes,
        StrideInBytes = TerrainVertex.SizeInBytes
    };

    /// <summary>
    ///     Vertex-buffer view for stream slot 1 (per-vertex layer blend weights). The stride comes
    ///     from this cell's own <see cref="BlendQuadCount" /> rather than from the caller: it varies
    ///     per cell now, and a caller that passed the wrong one would silently walk into the next
    ///     vertices' weights instead of failing.
    /// </summary>
    public VertexBufferView BlendWeightView() => new()
    {
        BufferLocation = Geometry.BlendGpuAddress,
        SizeInBytes = Geometry.BlendBytes,
        StrideInBytes = TerrainVertexLayout.BlendWeightStrideFor(BlendQuadCount)
    };

}
#endif
