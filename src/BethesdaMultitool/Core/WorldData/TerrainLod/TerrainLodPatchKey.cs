using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.WorldData.ObjectLod;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     One terrain LOD patch: a square of <see cref="CellsPerSide" /> cells drawn from BTD level <see cref="BtdLevel" />
///     as a <see cref="GridSize" /> x <see cref="GridSize" /> vertex grid (128 segments a side, spacing
///     <see cref="Spacing" />). Level l is level 0 sampled every 2^l samples (Read-3P, <c>BtdFile.GetCellHeightMap</c>),
///     so a level-l patch of 1 &lt;&lt; l cells has exactly the footprint SIZE of one level-l compressed block, though not
///     its position: the <c>.lod</c> origin (-190, -221) is offset from the BTD's (FO76-TERRLOD 1.2, Measured).
/// </summary>
/// <param name="BtdLevel">The BTD level the patch reads (1 to 4).</param>
/// <param name="SwCellX">The south-west cell X.</param>
/// <param name="SwCellY">The south-west cell Y.</param>
internal readonly record struct TerrainLodPatchKey(int BtdLevel, int SwCellX, int SwCellY)
{
    /// <summary>Vertices along a patch side (128 segments, the 129th row and column shared with the next patch).</summary>
    public const int GridSize = 129;

    /// <summary>The finest BTD level a terrain LOD patch reads; level 0 stays the full-resolution path.</summary>
    public const int FinestBtdLevel = 1;

    /// <summary>The coarsest level a BTD stores (Read-3P: levels 0 to 4; the LOD4 header maps).</summary>
    public const int CoarsestBtdLevel = 4;

    /// <summary>The patch side in cells, 1 &lt;&lt; <see cref="BtdLevel" />.</summary>
    public int CellsPerSide => 1 << BtdLevel;

    /// <summary>The sample spacing in world units at a 4096-unit cell, 32 &lt;&lt; <see cref="BtdLevel" />.</summary>
    public int Spacing => 32 << BtdLevel;

    /// <summary>
    ///     The key the GPU cell cache is keyed by (an <c>(int, int)</c> pair, <c>GpuTerrainCellCache12</c>): X =
    ///     <see cref="SwCellX" />, Y = <see cref="SwCellY" /> x 8 + <see cref="BtdLevel" />. Injective for levels 0 to 7
    ///     and any int16 cell (the level is the floor remainder of Y by 8).
    /// </summary>
    public (int X, int Y) CacheKey => (SwCellX, SwCellY * 8 + BtdLevel);

    /// <summary>
    ///     THE block-size to file-level map (T2, H2; Inferred, Open: owner call 8.4, O-1): a node of L cells draws BTD
    ///     level log2(L) - 1, so L4, L8, L16 and L32 read levels 1, 2, 3 and 4 and every node has 256 segments a side. The
    ///     alternative H1 (log2(L), 128 segments a node) would need level 5 for L32, which the file does not store. This
    ///     member is the only place the map is written: <see cref="PatchesOf" /> derives the patch layout from it. A
    ///     runtime image of Fallout76.exe (its BTD-to-mesh builder) would settle it.
    /// </summary>
    /// <param name="nodeLevel">A node level in cells.</param>
    /// <returns>The BTD level, 1 to 4.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The level is not a node level, or maps to a BTD level the file does not store.
    /// </exception>
    public static int BtdLevelForNode(int nodeLevel)
    {
        if (!ObjectLodSettings.IsNodeLevel(nodeLevel))
        {
            throw new ArgumentOutOfRangeException(nameof(nodeLevel), nodeLevel,
                string.Create(CultureInfo.InvariantCulture,
                    $"{nodeLevel} is not a node level (a power of two from {ObjectLodSettings.SmallestLevel} to {ObjectLodSettings.LargestLevel})"));
        }

        var btdLevel = BitOperations.Log2((uint)nodeLevel) - 1;
        if (btdLevel < FinestBtdLevel || btdLevel > CoarsestBtdLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(nodeLevel), nodeLevel,
                string.Create(CultureInfo.InvariantCulture,
                    $"a level {nodeLevel} node would draw BTD level {btdLevel} under the block-size map T2 (level log2(L) - 1), and a BTD stores levels 0 to {CoarsestBtdLevel} only"));
        }

        return btdLevel;
    }

    /// <summary>
    ///     The patches a node draws: the node square split into patches of 1 &lt;&lt; <see cref="BtdLevelForNode" />
    ///     cells, rows south first, west to east (under H2 the 2 x 2 patches SW, SE, NW, NE).
    /// </summary>
    /// <param name="node">A quadtree node.</param>
    /// <returns>The patches, SW first.</returns>
    public static TerrainLodPatchKey[] PatchesOf(ObjectLodBlockKey node)
    {
        var btdLevel = BtdLevelForNode(node.Level);
        var cells = 1 << btdLevel;
        var perSide = node.Level / cells;
        var patches = new TerrainLodPatchKey[perSide * perSide];
        for (var row = 0; row < perSide; row++)
        {
            for (var column = 0; column < perSide; column++)
            {
                patches[row * perSide + column] =
                    new TerrainLodPatchKey(btdLevel, node.X + column * cells, node.Y + row * cells);
            }
        }

        return patches;
    }

    /// <summary>
    ///     The patch's vertex grid: origin (SwCellX x cs, SwCellY x cs), spacing cs / (128 &gt;&gt; BtdLevel),
    ///     <see cref="GridSize" /> vertices a side.
    /// </summary>
    /// <param name="cellSize">The world's cell size (4096 in Fallout 76).</param>
    /// <returns>The grid.</returns>
    public TerrainCellGrid Grid(float cellSize)
    {
        return new TerrainCellGrid(SwCellX * cellSize, SwCellY * cellSize, cellSize / (128 >> BtdLevel), GridSize);
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"L{BtdLevel}.{SwCellX}.{SwCellY}");
    }
}
