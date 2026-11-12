using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     One built terrain LOD patch (FO76-TERRLOD 4.7): the 129 x 129 vertices of <see cref="Key" /> in the near terrain's
///     12-byte vertex format, its land-texture blend projected onto at most 16 slots as the near cells' blend is, and the
///     raw samples it was built from. Built by <see cref="TerrainLodPatchBuilder.Build" />; immutable after that. The
///     vertices carry heights only: <see cref="Grid" /> places them, as for a near terrain cell.
/// </summary>
internal sealed class TerrainLodPatch
{
    private const int VertexCount = TerrainLodPatchKey.GridSize * TerrainLodPatchKey.GridSize;

    /// <summary>Bytes of one <see cref="Vector4" /> weight group.</summary>
    private const int Vector4Bytes = 16;

    /// <summary>Creates a patch from built parts.</summary>
    /// <param name="key">The patch.</param>
    /// <param name="grid">Its vertex grid (<see cref="TerrainLodPatchKey.Grid" />).</param>
    /// <param name="vertices">16,641 vertices, row-major, row 0 south.</param>
    /// <param name="rawHeights">16,641 raw BTD samples before the edge snap, in the same order.</param>
    /// <param name="textureSet">The projected land-texture blend, or null when no vertex names a texture.</param>
    /// <param name="namedTextureCount">The BTD land-texture table entries the vertices name (before the top-16 cut).</param>
    /// <param name="heightBounds">The vertical extent the culling uses, widened down to the fold floor.</param>
    /// <exception cref="ArgumentException">An array does not hold 129 x 129 entries.</exception>
    public TerrainLodPatch(TerrainLodPatchKey key, TerrainCellGrid grid, TerrainVertex[] vertices, ushort[] rawHeights,
        CellTerrainTextureSet? textureSet, int namedTextureCount, TerrainCellHeightBounds heightBounds)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        ArgumentNullException.ThrowIfNull(rawHeights);
        if (vertices.Length != VertexCount)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"a patch has {VertexCount} vertices, not {vertices.Length}"),
                nameof(vertices));
        }

        if (rawHeights.Length != VertexCount)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"a patch has {VertexCount} raw samples, not {rawHeights.Length}"),
                nameof(rawHeights));
        }

        Key = key;
        Grid = grid;
        Vertices = vertices;
        RawHeights = rawHeights;
        TextureSet = textureSet;
        NamedTextureCount = namedTextureCount;
        HeightBounds = heightBounds;
        BlendQuadCount = TerrainBlendWeightPacking.QuadCountFor(textureSet?.ActiveSlotCount ?? 0);
    }

    /// <summary>The patch this is.</summary>
    public TerrainLodPatchKey Key { get; }

    /// <summary>The vertex grid: origin at the SW cell's corner, spacing cell size / (128 &gt;&gt; level), 129 a side.</summary>
    public TerrainCellGrid Grid { get; }

    /// <summary>
    ///     The 16,641 vertices (index j x 129 + i, row 0 south): heights after the edge snap (T4), normals (interior
    ///     central differences, borders from the level-4 lattice, 4.6), and the near terrain's color for a land without
    ///     vertex colors (<see cref="TerrainMeshBuilder.UntintedWithoutVclr" />).
    /// </summary>
    public TerrainVertex[] Vertices { get; }

    /// <summary>The raw BTD samples (0 to 65,535) before the edge snap, in vertex order. For the tests and the pins.</summary>
    public ushort[] RawHeights { get; }

    /// <summary>
    ///     The land-texture blend through <see cref="CellTerrainTextureSet.Project" />: the 16 heaviest textures of the
    ///     patch, renormalized. Its weight table is row-major with row 0 NORTH (the near cells' convention), so the
    ///     weights of vertex (i, j) sit at table index (128 - j) x 129 + i.
    /// </summary>
    public CellTerrainTextureSet? TextureSet { get; }

    /// <summary>
    ///     The distinct BTD land-texture table entries the patch's vertices name: a vertex's quadrant base whenever the
    ///     quadrant has one, and each quadrant layer whose alpha at the vertex is not zero (the rule of the design's
    ///     <c>band.py</c> and <c>pins.py</c>). More than 16 means the projection dropped the lightest.
    /// </summary>
    public int NamedTextureCount { get; }

    /// <summary>
    ///     Weight quads a vertex carries on the GPU (<see cref="TerrainBlendWeightPacking.QuadCountFor" /> of the active
    ///     slots; 1 to 4).
    /// </summary>
    public int BlendQuadCount { get; }

    /// <summary>
    ///     The vertical extent for <c>TerrainCellDrawCulling.ShouldDraw</c>: the vertex heights' extrema, the minimum
    ///     widened down to the fold floor (<see cref="TerrainLodRingPlan.FoldFloor" />), since a folded draw lowers vertices
    ///     there. Invalid (NaN) when a height is not finite.
    /// </summary>
    public TerrainCellHeightBounds HeightBounds { get; }

    /// <summary>
    ///     Managed bytes the patch holds: the vertices (12 a vertex), the raw samples (2), the projected weights (four
    ///     <see cref="Vector4" />s a vertex) and the 16 slot FormIDs.
    /// </summary>
    public long CpuBytes => (long)Vertices.Length * TerrainVertex.SizeInBytes
                            + (long)RawHeights.Length * sizeof(ushort)
                            + (TextureSet is null
                                ? 0L
                                : (long)TextureSet.VertexWeights.Length * Vector4Bytes
                                  + (long)TextureSet.SlotFormIds.Length * sizeof(uint));

    /// <summary>
    ///     GPU geometry bytes once uploaded as the near terrain uploads a cell: 16,641 x (12 + 8 x
    ///     <see cref="BlendQuadCount" />), at most 732,204 (FO76-TERRLOD 2.3).
    /// </summary>
    public long GpuBytes => (long)Vertices.Length *
                            (TerrainVertex.SizeInBytes + TerrainBlendWeightPacking.BytesPerVertexFor(BlendQuadCount));
}
