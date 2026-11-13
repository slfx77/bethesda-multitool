using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     Builds one terrain LOD patch from a BTD's coarser levels (FO76-TERRLOD 4.6), through <see cref="BtdFile" />'s
///     own per-cell readers only. BMT's own drawing of data the file holds; what the game builds from the same file is
///     Open (O-1, O-2, O-3).
///     <list type="number">
///         <item>
///             Heights (Read-3P, <c>BtdFile.GetCellHeightMap</c>): level l of a cell is level 0 every 2^l samples. A patch
///             vertex (i, j) takes the level-0 sample (x0 + i x 2^l, y0 + j x 2^l) of the cell frame, the cell-frame
///             sample 128 (cell - CellMin) + local, which BtdFile maps to file sample res/2 + 128 cell + local (past
///             the file the reader gives 0, as the game's reader fills a request there), read RAW from its cell's
///             <c>GetCellHeightMap</c> buffer at the patch's level, so the 129th row and column are
///             the next cell's sample 0 (<c>GetCellHeightSample</c> returns a float height and cannot fill the raw
///             samples, review N2). A coordinate before the BTD takes sample 0; a coordinate at or past the BTD's east
///             or north edge (cells x 128) takes the last level-4 lattice sample, cells x 128 - 16, which every level
///             stores at the same position (the sample <c>Level4Lattice</c> clamps to). Every level therefore holds the
///             same height at the edge, so patches of different levels whose shared border reaches the east or north
///             edge still meet on identical heights there (T4; BMT's own choice, review RULE-1 and T1 of the staged
///             package: a per-level clamp to cells x 128 - 2^l put 202 units between a level-2 and a level-3 patch on
///             the synthetic fixture). Real samples below the edge are kept. The cost, BMT's own drawing: the last LOD
///             quad of an in-BTD edge cell slopes to a sample up to 15 level-0 samples back, and where the cut meets
///             the BTD's east or north edge the LOD cut-line vertex holds that sample while the near terrain's edge
///             vertex holds the level-0 last sample (cells x 128 - 1, <c>FillSharedEdges</c>). What the game draws at
///             the world edge is Open (O-2).
///         </item>
///         <item>
///             Edge snap (T4, <see cref="TerrainLodEdgeSnap" />) on a copy of the heights; the raw samples are kept.
///         </item>
///         <item>
///             Normals: interior vertices (1 to 127 on both axes) by <c>TerrainMeshBuilder.ComputeNormal</c>'s
///             central differences over the snapped heights; every border vertex by the linear interpolation, along its
///             border, of the normals at the two level-4 lattice points around it, each a central difference over the
///             level-4 samples one lattice step (512 units at a 4,096-unit cell) away on both axes, clamped at the BTD
///             edge (revision 2, S4). Both patches on a border read the same samples at the same positions, so their
///             shared border vertices get the same bits; the cost is a one-vertex band along each border shaded at the
///             512-unit detail (SA-3).
///         </item>
///         <item>
///             Land textures (2.3, SA-5; Read data, Inferred faithful): each vertex takes its own sample's quadrant set
///             (<c>GetCellTextureSet</c>) and alphas (<c>GetCellLandTexture</c> at the patch's level), adds each set layer
///             at weight w / 7 and the base at 1 - their sum (the engine-default sentinel FormID 0 when the quadrant has
///             no base), as <c>CellLayerWeightTable.BuildInto</c> models the near cells, renormalized per vertex as it
///             does; the patch then goes through <see cref="CellTerrainTextureSet.Project" />, the near cells' top-16 rule.
///             Unlike the near cells, a vertex does not average its neighbor quadrants.
///         </item>
///     </list>
///     A <see cref="BtdFile" /> is thread-affine: one builder call at a time per instance.
/// </summary>
internal static class TerrainLodPatchBuilder
{
    /// <summary>
    ///     Decompressed tiles (8 x 8 file blocks each) the builder asks the reader to keep (FO76-TERRLOD 4.6): a level-3
    ///     patch (8 cells plus its 129th row and column, 9 cells a side) reaches at most three tiles a side, so each of
    ///     its tiles decodes once. Under the game's cell origin (file sample res/2 + 128 cell) a level-4 patch (16 cells
    ///     plus the 129th, 17 a side) can reach four tiles a side; its reads load only the uncompressed level-4 base, so
    ///     a reload is a 64 x 64 copy from the mapped file (FO76-BTD-ORIGIN design 3.1).
    /// </summary>
    public const int TileCacheSize = 9;

    private const int GridSize = TerrainLodPatchKey.GridSize;

    private const int Last = GridSize - 1;

    private const int CellSamples = 128;

    private const int QuadrantHalf = CellSamples / 2;

    private const int QuadrantLayerSlots = 5;

    private const float PackedWeightMax = 7f;

    private const int LatticeSamplesPerCell = CellSamples >> TerrainLodPatchKey.CoarsestBtdLevel;

    /// <summary>log2 of the 16 level-0 samples between two level-4 lattice points.</summary>
    private const int LatticeSampleShift = TerrainLodPatchKey.CoarsestBtdLevel;

    private const byte NoTexture = 0xFF;

    /// <summary>Builds one patch.</summary>
    /// <param name="btd">The terrain file (its tile cache is grown to <see cref="TileCacheSize" />).</param>
    /// <param name="key">The patch.</param>
    /// <param name="cellSize">The world's cell size (4,096 in Fallout 76).</param>
    /// <param name="token">Cancels between cell reads and between vertex rows.</param>
    /// <returns>The patch.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 1 to 4, or the cell size is not positive and finite.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    public static TerrainLodPatch Build(BtdFile btd, TerrainLodPatchKey key, float cellSize, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(btd);
        var level = key.BtdLevel;
        if (level < TerrainLodPatchKey.FinestBtdLevel || level > TerrainLodPatchKey.CoarsestBtdLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(key), key,
                string.Create(CultureInfo.InvariantCulture,
                    $"a terrain LOD patch reads BTD levels {TerrainLodPatchKey.FinestBtdLevel} to {TerrainLodPatchKey.CoarsestBtdLevel}"));
        }

        if (!float.IsFinite(cellSize) || cellSize <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(cellSize), cellSize,
                string.Create(CultureInfo.InvariantCulture, $"the cell size must be positive and finite, not {cellSize}"));
        }

        token.ThrowIfCancellationRequested();
        btd.SetTileCacheSize(TileCacheSize);

        var grid = key.Grid(cellSize);
        var columns = SampleCoordinates(key.SwCellX - (long)btd.CellMinX, btd.NCellsX, level);
        var rows = SampleCoordinates(key.SwCellY - (long)btd.CellMinY, btd.NCellsY, level);
        var cells = PatchCells.Read(btd, columns, rows, level, token);

        var raw = new ushort[GridSize * GridSize];
        var heights = new float[GridSize * GridSize];
        for (var j = 0; j < GridSize; j++)
        {
            for (var i = 0; i < GridSize; i++)
            {
                var sample = cells.HeightAt(columns[i], rows[j]);
                raw[j * GridSize + i] = sample;
                heights[j * GridSize + i] = btd.SampleToHeight(sample);
            }
        }

        TerrainLodEdgeSnap.Snap(heights, level);

        var vertices = BuildVertices(btd, key, heights, grid.Spacing, cellSize, token);
        var (textureSet, namedTextureCount) = BuildTextureSet(btd, cells, columns, rows, token);

        var bounds = TerrainCellHeightBounds.FromVertices(vertices);
        if (float.IsFinite(bounds.MinWorldZ))
        {
            bounds = new TerrainCellHeightBounds(
                MathF.Min(bounds.MinWorldZ, TerrainLodRingPlan.FoldFloor(btd)), bounds.MaxWorldZ);
        }

        return new TerrainLodPatch(key, grid, vertices, raw, textureSet, namedTextureCount, bounds);
    }

    /// <summary>
    ///     The cell-frame level-0 sample coordinate, 128 (cell - CellMin) + local (BtdFile maps it to file sample
    ///     res/2 + 128 cell + local; past the file the reader gives 0), of each of the 129 vertices along one axis:
    ///     0 before the BTD, the last level-4 lattice sample (cells x 128 - 16, the same at every level) at or past its
    ///     far edge, the sample itself otherwise. Every value is a multiple of 2^l, and all of them lie in one contiguous
    ///     run of cells (a far-edge value lies in the last cell, as every real sample past it does).
    /// </summary>
    private static int[] SampleCoordinates(long swCellFromBtd, int btdCells, int level)
    {
        var edge = (long)btdCells * CellSamples;
        var edgeSample = edge - (1 << TerrainLodPatchKey.CoarsestBtdLevel);
        var coordinates = new int[GridSize];
        for (var k = 0; k < GridSize; k++)
        {
            var sample = swCellFromBtd * CellSamples + ((long)k << level);
            coordinates[k] = (int)(sample >= edge ? edgeSample : Math.Max(sample, 0L));
        }

        return coordinates;
    }

    private static TerrainVertex[] BuildVertices(BtdFile btd, TerrainLodPatchKey key, float[] heights, float spacing,
        float cellSize, CancellationToken token)
    {
        var grid2d = new float[GridSize, GridSize];
        for (var j = 0; j < GridSize; j++)
        {
            for (var i = 0; i < GridSize; i++)
            {
                grid2d[j, i] = heights[j * GridSize + i];
            }
        }

        var lattice = new Level4Lattice(btd, cellSize);
        var step = TerrainLodEdgeSnap.LatticeStep(key.BtdLevel);
        var swSampleX = ((long)key.SwCellX - btd.CellMinX) * CellSamples;
        var swSampleY = ((long)key.SwCellY - btd.CellMinY) * CellSamples;
        var southRow = LatticeIndex(swSampleY);
        var northRow = LatticeIndex(swSampleY + ((long)Last << key.BtdLevel));
        var westColumn = LatticeIndex(swSampleX);
        var eastColumn = LatticeIndex(swSampleX + ((long)Last << key.BtdLevel));

        var vertices = new TerrainVertex[GridSize * GridSize];
        for (var j = 0; j < GridSize; j++)
        {
            token.ThrowIfCancellationRequested();
            for (var i = 0; i < GridSize; i++)
            {
                Vector3 normal;
                if (j == 0 || j == Last)
                {
                    normal = BorderNormal(lattice, i, step, key.BtdLevel, swSampleX, j == 0 ? southRow : northRow,
                        alongX: true);
                }
                else if (i == 0 || i == Last)
                {
                    normal = BorderNormal(lattice, j, step, key.BtdLevel, swSampleY, i == 0 ? westColumn : eastColumn,
                        alongX: false);
                }
                else
                {
                    normal = TerrainMeshBuilder.ComputeNormal(grid2d, i, j, spacing, GridSize);
                }

                vertices[j * GridSize + i] = new TerrainVertex(heights[j * GridSize + i], normal,
                    TerrainMeshBuilder.UntintedWithoutVclr);
            }
        }

        return vertices;
    }

    /// <summary>
    ///     The normal of border vertex <paramref name="k" /> (its index along the border): the level-4 lattice normal
    ///     there when it is a lattice vertex, else the normalized linear interpolation of the two around it with the same
    ///     dyadic fraction the edge snap uses.
    /// </summary>
    private static Vector3 BorderNormal(Level4Lattice lattice, int k, int step, int level, long swSample,
        long fixedLatticeIndex, bool alongX)
    {
        var offset = k % step;
        var first = LatticeIndex(swSample + ((long)(k - offset) << level));
        var a = alongX ? lattice.Normal(first, fixedLatticeIndex) : lattice.Normal(fixedLatticeIndex, first);
        if (offset == 0)
        {
            return a;
        }

        var b = alongX ? lattice.Normal(first + 1, fixedLatticeIndex) : lattice.Normal(fixedLatticeIndex, first + 1);
        return Vector3.Normalize(Vector3.Lerp(a, b, offset / (float)step));
    }

    /// <summary>
    ///     The level-4 lattice index of a level-0 sample coordinate that is a multiple of 16 (exact for negative ones
    ///     too: the shift is arithmetic).
    /// </summary>
    private static long LatticeIndex(long sample)
    {
        return sample >> LatticeSampleShift;
    }

    private static (CellTerrainTextureSet? Set, int Named) BuildTextureSet(BtdFile btd, PatchCells cells,
        int[] columns, int[] rows, CancellationToken token)
    {
        var table = new CellLayerWeightTable(GridSize);
        Span<bool> named = stackalloc bool[256];
        for (var j = 0; j < GridSize; j++)
        {
            token.ThrowIfCancellationRequested();
            for (var i = 0; i < GridSize; i++)
            {
                var x = columns[i];
                var y = rows[j];
                var quadrant = ((y & (CellSamples - 1)) >= QuadrantHalf ? 2 : 0) |
                               ((x & (CellSamples - 1)) >= QuadrantHalf ? 1 : 0);
                var textureSet = cells.TextureSetAt(x, y);
                var alpha = cells.AlphaAt(x, y);
                var quadrantBase = quadrant << 4;

                // The table's row 0 is NORTH (CellLayerWeightTable, PopulateBlendWeights flips it back): vertex (i, j),
                // j = 0 south, goes to row 128 - j (revision 2, M5).
                ref var weights = ref table.At(i, Last - j);
                var layerSum = 0f;
                for (var slot = 0; slot < QuadrantLayerSlots; slot++)
                {
                    var index = textureSet[quadrantBase + 1 + slot];
                    if (index == NoTexture)
                    {
                        continue;
                    }

                    var packed = (alpha >> (slot * 3)) & 0x7;
                    if (packed == 0)
                    {
                        continue;
                    }

                    named[index] = true;
                    var formId = btd.GetLandTexture(index);
                    if (formId == 0)
                    {
                        continue;
                    }

                    var opacity = packed / PackedWeightMax;
                    layerSum += opacity;
                    weights.Add(formId, opacity);
                }

                var baseIndex = textureSet[quadrantBase];
                if (baseIndex != NoTexture)
                {
                    named[baseIndex] = true;
                }

                var baseWeight = 1f - layerSum;
                if (baseWeight > 0f)
                {
                    var baseFormId = baseIndex != NoTexture
                        ? btd.GetLandTexture(baseIndex)
                        : CellLayerWeightTable.EngineDefaultSentinelFormId;
                    weights.Add(baseFormId, baseWeight);
                }

                var total = weights.TotalWeight();
                if (total > 0f && MathF.Abs(total - 1f) > 1e-4f)
                {
                    weights.Scale(1f / total);
                }
            }
        }

        var namedCount = 0;
        foreach (var isNamed in named)
        {
            if (isNamed)
            {
                namedCount++;
            }
        }

        return (CellTerrainTextureSet.Project(table), namedCount);
    }

    /// <summary>
    ///     The cells a patch reads, decoded once each in BTD tile order: heights and alphas at the patch's level and the
    ///     64-byte texture set. Indexed by the clamped global sample coordinates, so every vertex finds its cell's data.
    /// </summary>
    private sealed class PatchCells
    {
        private readonly ushort[][] _alphas;
        private readonly int _firstColumn;
        private readonly int _firstRow;
        private readonly ushort[][] _heights;
        private readonly int _level;
        private readonly int _samplesPerCell;
        private readonly byte[][] _textureSets;
        private readonly int _width;

        private PatchCells(int firstColumn, int firstRow, int width, int height, int level)
        {
            _firstColumn = firstColumn;
            _firstRow = firstRow;
            _width = width;
            _level = level;
            _samplesPerCell = CellSamples >> level;
            _heights = new ushort[width * height][];
            _alphas = new ushort[width * height][];
            _textureSets = new byte[width * height][];
        }

        public static PatchCells Read(BtdFile btd, int[] columns, int[] rows, int level, CancellationToken token)
        {
            // The first coordinate is the smallest and the last lies in the last cell any coordinate reaches (a far-edge
            // value sits in the BTD's last cell, like every real sample past it), so the cells form one contiguous
            // rectangle even though a far-edge value can be smaller than the real sample before it.
            var firstColumn = columns[0] / CellSamples;
            var lastColumn = columns[Last] / CellSamples;
            var firstRow = rows[0] / CellSamples;
            var lastRow = rows[Last] / CellSamples;
            var cells = new PatchCells(firstColumn, firstRow, lastColumn - firstColumn + 1, lastRow - firstRow + 1,
                level);

            var order = new List<(int X, int Y)>(cells._heights.Length);
            for (var y = firstRow; y <= lastRow; y++)
            {
                for (var x = firstColumn; x <= lastColumn; x++)
                {
                    order.Add((x, y));
                }
            }

            // BTD tile order (8 x 8-cell tiles), as BtdTerrainInjector's sweep: each tile's pyramid decompresses once.
            order.Sort(static (a, b) =>
            {
                var byTileRow = (a.Y >> 3).CompareTo(b.Y >> 3);
                if (byTileRow != 0)
                {
                    return byTileRow;
                }

                var byTileColumn = (a.X >> 3).CompareTo(b.X >> 3);
                if (byTileColumn != 0)
                {
                    return byTileColumn;
                }

                var byRow = a.Y.CompareTo(b.Y);
                return byRow != 0 ? byRow : a.X.CompareTo(b.X);
            });

            var count = cells._samplesPerCell * cells._samplesPerCell;
            foreach (var (x, y) in order)
            {
                token.ThrowIfCancellationRequested();
                var cellX = btd.CellMinX + x;
                var cellY = btd.CellMinY + y;
                var slot = (y - firstRow) * cells._width + (x - firstColumn);

                var heights = new ushort[count];
                btd.GetCellHeightMap(heights, cellX, cellY, level);
                var alphas = new ushort[count];
                btd.GetCellLandTexture(alphas, cellX, cellY, level);

                // GetCellTextureSet leaves a quadrant's base byte alone when the quadrant has no texture.
                var textureSet = new byte[64];
                Array.Fill(textureSet, NoTexture);
                btd.GetCellTextureSet(textureSet, cellX, cellY);

                cells._heights[slot] = heights;
                cells._alphas[slot] = alphas;
                cells._textureSets[slot] = textureSet;
            }

            return cells;
        }

        public ushort HeightAt(int x, int y)
        {
            return _heights[Slot(x, y)][SampleIndex(x, y)];
        }

        public ushort AlphaAt(int x, int y)
        {
            return _alphas[Slot(x, y)][SampleIndex(x, y)];
        }

        public byte[] TextureSetAt(int x, int y)
        {
            return _textureSets[Slot(x, y)];
        }

        private int Slot(int x, int y)
        {
            return (y / CellSamples - _firstRow) * _width + (x / CellSamples - _firstColumn);
        }

        private int SampleIndex(int x, int y)
        {
            return ((y & (CellSamples - 1)) >> _level) * _samplesPerCell + ((x & (CellSamples - 1)) >> _level);
        }
    }

    /// <summary>
    ///     The level-4 lattice of the whole BTD (every 16th sample, 8 a cell), read through
    ///     <c>GetCellHeightMap(..., 4)</c> (the uncompressed LOD4 header maps) and kept per cell for one build.
    /// </summary>
    private sealed class Level4Lattice
    {
        private readonly BtdFile _btd;
        private readonly Dictionary<(int X, int Y), ushort[]> _cells = new();
        private readonly int _lastX;
        private readonly int _lastY;
        private readonly float _spacing;

        public Level4Lattice(BtdFile btd, float cellSize)
        {
            _btd = btd;
            _lastX = btd.NCellsX * LatticeSamplesPerCell - 1;
            _lastY = btd.NCellsY * LatticeSamplesPerCell - 1;
            _spacing = cellSize / LatticeSamplesPerCell;
        }

        /// <summary>
        ///     The normal at lattice point (x, y), clamped into the BTD: central differences over the lattice neighbors on
        ///     both axes (one-sided where a neighbor is clamped away, over the distance actually spanned), in
        ///     <c>TerrainMeshBuilder.ComputeNormal</c>'s form, (-dz/dx, -dz/dy, 1) normalized.
        /// </summary>
        public Vector3 Normal(long x, long y)
        {
            var cx = (int)Math.Clamp(x, 0L, _lastX);
            var cy = (int)Math.Clamp(y, 0L, _lastY);
            var west = Math.Max(cx - 1, 0);
            var east = Math.Min(cx + 1, _lastX);
            var south = Math.Max(cy - 1, 0);
            var north = Math.Min(cy + 1, _lastY);

            var dx = east > west
                ? (Height(east, cy) - Height(west, cy)) / ((east - west) * _spacing)
                : 0f;
            var dy = north > south
                ? (Height(cx, north) - Height(cx, south)) / ((north - south) * _spacing)
                : 0f;

            var normal = new Vector3(-dx, -dy, 1f);
            var length = normal.Length();
            return length > 0f ? normal / length : Vector3.UnitZ;
        }

        private float Height(int x, int y)
        {
            var key = (x / LatticeSamplesPerCell, y / LatticeSamplesPerCell);
            if (!_cells.TryGetValue(key, out var samples))
            {
                samples = new ushort[LatticeSamplesPerCell * LatticeSamplesPerCell];
                _btd.GetCellHeightMap(samples, _btd.CellMinX + key.Item1, _btd.CellMinY + key.Item2,
                    TerrainLodPatchKey.CoarsestBtdLevel);
                _cells[key] = samples;
            }

            return _btd.SampleToHeight(
                samples[(y % LatticeSamplesPerCell) * LatticeSamplesPerCell + x % LatticeSamplesPerCell]);
        }
    }
}
