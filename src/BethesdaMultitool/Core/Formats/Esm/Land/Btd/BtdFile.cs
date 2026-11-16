// Ported from fo76utils (MIT, https://github.com/fo76utils/fo76utils) src/btdfile.cpp.
// Decodes Bethesda Terrain Data (.btd) landscape files used by Fallout 76 (Appalachia.btd)
// and — as a simplified variant — Starfield. These store the entire worldspace heightmap,
// land-texture alphas, ground cover and terrain color as a multi-LOD, zlib-compressed tile
// pyramid, instead of per-cell VHGT subrecords inside the ESM.
//
// Appalachia.btd header / layout (little-endian throughout):
//   0x00 "BTDB" magic
//   0x04 int32   format version (5 or 6)
//   0x08 float   world minimum height (e.g. -700.0)
//   0x0C float   world maximum height (e.g. 38209.996)
//   0x10 int32   total resolution X (nCellsX * 128)
//   0x14 int32   total resolution Y (nCellsY * 128)
//   0x18 int32   minimum cell X (west)
//   0x1C int32   minimum cell Y (south)
//   0x20 int32   maximum cell X (east)
//   0x24 int32   maximum cell Y (north)
//   0x28 int32   number of land textures (LTEX form-ID records)
//        ...      LTEX form-ID table, per-cell min/max height map, per-quadrant LTEX map,
//                 GCVR count + form-ID table + per-quadrant GCVR map, LOD4 base maps
//                 (height / land-texture / vertex-color), zlib block-offset tables
//                 (LOD3..LOD0), then the zlib-compressed data blocks.
// Cell c starts at sample res/2 + 128c (Fallout 76, the game's rule); Starfield keeps 128 (c - CellMin).
// In Starfield BTD files the SW/NE cell coordinates are all zero (the bounds are derived from
// the resolution), and terrain color and ground cover are absent. The two height floats are in
// Starfield world units as-is — the reference's x8 multiply is a self-flagged guess and is NOT
// reproduced here; see the note in the IsStarfield branch of the constructor.

using System.Buffers;
using System.IO.Compression;

namespace BethesdaMultitool.Core.Formats.Esm.Land.Btd;

/// <summary>
///     Reader for Bethesda Terrain Data (<c>.btd</c>) files (Fallout 76 / Starfield landscape).
///     Decodes per-cell height maps, land-texture alphas, ground cover and vertex colors from the
///     compressed multi-LOD tile pyramid. Thread-affine: a single instance keeps a small decompressed
///     tile cache and is not safe for concurrent <c>GetCell*</c> calls; open one per worker.
///     <para>
///         Accepts either a loose file (memory-mapped, so Fallout 76's 1.48 GB
///         <c>Appalachia.btd</c> stays off the managed heap) or raw bytes — Starfield ships every
///         terrain file inside <c>Starfield - Terrain*.ba2</c>, and archive entries arrive as bytes.
///         See <see cref="IBtdBytes" />.
///     </para>
/// </summary>
public sealed class BtdFile : IDisposable
{
    // "BTDB" read as a little-endian uint32.
    private const uint MagicBtdb = 'B' | ('T' << 8) | ('D' << 16) | ('B' << 24);

    // 1,024 level-0 samples a tile side (8 file blocks of 128); 256 level-2 color samples.
    private const int TileShift = 10;

    private const int TileMask = (1 << TileShift) - 1;

    // Runs one axis of a cell window can split into (SplitAxis): at most 3.
    private const int MaxAxisRuns = 3;

    // The coarsest clipmap level: the level-4 base arrays alone (ReadLevelWindow).
    private const int MaxClipmapLevel = 4;

    // One inflated height block (b = 0): 12,288 height words, then 12,288 land-texture words (LoadBlock).
    private const int HeightBlockBytes = 49_152;
    private const int HeightBlockWords = 12_288;

    // Header / layout, mirroring BTDFile member names.
    private readonly long _cellHeightMinMaxMapOffs;
    private readonly long _gcvrMapOffs;
    private readonly long _gcvrOffs;
    private readonly long _heightMapLod4;
    private readonly long _landTexturesLod4;
    private readonly long _ltexMapOffs;
    private readonly long _ltexOffs;
    private readonly int _resX; // header 0x10 (heightMapResX), kept
    private readonly int _resY; // header 0x14

    // The level-0 samples a cell window reads from: the resolution, never past the stored blocks (128 x the cell
    // count). A position at or past it reads 0.
    private readonly int _sampleLimitX;
    private readonly int _sampleLimitY;

    private readonly IBtdBytes _source;

    // Tile cache (8 x 8 file blocks per tile; a cell window may span 2 x 2 tiles). Ring buffer + map, matching the
    // reference implementation.
    private readonly Dictionary<uint, TileData> _tileCacheMap = new();
    private readonly long _vertexColorLod4; // 0 for Starfield
    private readonly long _zlibBlkTableOffsLod0;
    private readonly long _zlibBlkTableOffsLod1;
    private readonly long _zlibBlkTableOffsLod2;
    private readonly long _zlibBlkTableOffsLod3;
    private readonly long _zlibBlocksDataOffs;
    private bool _disposed;
    private List<TileData> _tileCache = [];
    private int _tileCacheIndex;

    /// <summary>Open a loose BTD file for reading (memory-mapped).</summary>
    public BtdFile(string fileName)
        : this(new MappedBtdBytes(fileName))
    {
    }

    /// <summary>
    ///     Open a BTD held in memory — the archive path, where the VFS returns an entry's bytes.
    ///     The array is used in place, not copied.
    /// </summary>
    public BtdFile(byte[] data)
        : this(new ArrayBtdBytes(data ?? throw new ArgumentNullException(nameof(data))))
    {
    }

    private BtdFile(IBtdBytes source)
    {
        _source = source;
        SourceLength = source.Length;

        long pos = 0;
        if (SourceLength < 4 || ReadU32(pos) != MagicBtdb)
        {
            _source.Dispose();
            throw new InvalidDataException("Input file format is not BTD (missing 'BTDB' magic).");
        }

        pos += 4;
        var version = ReadU32(pos);
        pos += 4;
        if (((version - 5u) & ~1u) != 0) // must be 5 or 6
        {
            _source.Dispose();
            throw new InvalidDataException($"Unsupported BTD format version {version} (expected 5 or 6).");
        }

        MinHeight = ReadF32(pos);
        pos += 4;
        MaxHeight = ReadF32(pos);
        pos += 4;
        var heightMapResX = ReadU32(pos);
        pos += 4;
        var heightMapResY = ReadU32(pos);
        pos += 4;
        CellMinX = ReadI32(pos);
        pos += 4;
        CellMinY = ReadI32(pos);
        pos += 4;
        CellMaxX = ReadI32(pos);
        pos += 4;
        CellMaxY = ReadI32(pos);
        pos += 4;

        IsStarfield = (CellMinX | CellMinY | CellMaxX | CellMaxY) == 0;
        if (IsStarfield)
        {
            // NOTE: the fo76utils reference multiplies these two floats by 8 here, and flags the factor
            // in its own source as possibly incorrect (fo76utils/src/btdfile.cpp:408). It is
            // incorrect — the header floats are already Starfield world units. Bethesda states each
            // block's height range itself, in the SFBK (Surface Block) record whose ANAM names the
            // .btd: Starfield.esm gives Data\TERRAIN\NewAtlantis.btd an ENAM of (0, 260.502) and
            // akilacity/NeonCity/CydoniaCity (-500, 1000), each matching the raw header exactly and
            // each an eighth of what the x8 produced. Do not reintroduce the factor.
            //
            // The cell bounds below stay derived from the resolution: SFBK NAM2/NAM3 ("Cell Min"/
            // "Cell Max") look like a better source but are degenerate on many blocks — akilacity
            // reports (0,0)-(0,0) for a grid that is really 9x9, which this derivation gets right.
            CellMinX = -(int)(heightMapResX >> 8);
            CellMinY = -(int)(heightMapResY >> 8);
            CellMaxX = CellMinX + (int)(heightMapResX >> 7) - 1;
            CellMaxY = CellMinY + (int)(heightMapResY >> 7) - 1;
        }

        NCellsX = CellMaxX + 1 - CellMinX;
        NCellsY = CellMaxY + 1 - CellMinY;
        if (NCellsX <= 0 || NCellsY <= 0 || (long)NCellsX * NCellsY > 0x10000000L)
        {
            _source.Dispose();
            throw new InvalidDataException($"BTD cell grid {NCellsX}x{NCellsY} is invalid or unreasonably large.");
        }

        // Fallout 76 places cell c at sample res/2 + 128c (CellOriginSampleX). A resolution that is a multiple of 128
        // makes res/2 a multiple of 64, so every level's positions fall on stored positions and quadrant boundaries
        // stay on 64. BMT's refusal of a layout it cannot place exactly, not a game rule.
        if (!IsStarfield && (((heightMapResX | heightMapResY) & 127u) != 0 || heightMapResX > int.MaxValue ||
                             heightMapResY > int.MaxValue))
        {
            _source.Dispose();
            throw new InvalidDataException(
                $"Fallout 76 BTD resolution {heightMapResX}x{heightMapResY} is not a multiple of 128 (or is out of " +
                "range): its cells cannot be placed at res/2 + 128c.");
        }

        _resX = (int)Math.Min(heightMapResX, (uint)int.MaxValue);
        _resY = (int)Math.Min(heightMapResY, (uint)int.MaxValue);
        _sampleLimitX = (int)Math.Min(Math.Min(heightMapResX, (long)NCellsX << 7), int.MaxValue);
        _sampleLimitY = (int)Math.Min(Math.Min(heightMapResY, (long)NCellsY << 7), int.MaxValue);

        var nCells = (long)NCellsX * NCellsY;

        LandTextureCount = (int)ReadU32(pos);
        pos += 4;
        _ltexOffs = pos;
        pos += (long)LandTextureCount * 4;
        _cellHeightMinMaxMapOffs = pos;
        pos += nCells << 3; // 2 floats (min,max) per cell
        _ltexMapOffs = pos;
        pos += nCells << 5; // 4 quadrants * 8 bytes per cell

        if (IsStarfield)
        {
            GroundCoverCount = 0;
            _gcvrOffs = 0;
            _gcvrMapOffs = 0;
        }
        else
        {
            GroundCoverCount = (int)ReadU32(pos);
            pos += 4;
            _gcvrOffs = pos;
            pos += (long)GroundCoverCount * 4;
            _gcvrMapOffs = pos;
            pos += nCells << 5;
        }

        _heightMapLod4 = pos;
        pos += nCells << 7; // 8x8 samples * 2 bytes per cell
        _landTexturesLod4 = pos;
        pos += nCells << 7;

        if (IsStarfield)
        {
            _vertexColorLod4 = 0;
            _zlibBlkTableOffsLod3 = pos;
            pos += (long)((NCellsY + 7) >> 3) * ((NCellsX + 7) >> 3) * 8;
            _zlibBlkTableOffsLod2 = pos;
            pos += (long)((NCellsY + 3) >> 2) * ((NCellsX + 3) >> 2) * 8;
            _zlibBlkTableOffsLod1 = pos;
            pos += (long)((NCellsY + 1) >> 1) * ((NCellsX + 1) >> 1) * 8;
            _zlibBlkTableOffsLod0 = pos;
            pos += nCells * 8;
        }
        else
        {
            _vertexColorLod4 = pos;
            pos += nCells << 7;
            _zlibBlkTableOffsLod3 = pos;
            pos += (long)((NCellsY + 7) >> 3) * ((NCellsX + 7) >> 3) * 2 * 8;
            _zlibBlkTableOffsLod2 = pos;
            pos += (long)((NCellsY + 3) >> 2) * ((NCellsX + 3) >> 2) * 2 * 8;
            _zlibBlkTableOffsLod1 = pos;
            pos += (long)((NCellsY + 1) >> 1) * ((NCellsX + 1) >> 1) * 8;
            _zlibBlkTableOffsLod0 = pos;
            pos += nCells * 2 * 8;
        }

        _zlibBlocksDataOffs = pos;

        // A cell window may span 2 x 2 tiles: four slots keep them resident, so one cell read twice does not decode
        // its tiles again (with two slots the FIFO ring re-decodes all four on every repeat).
        SetTileCacheSize(4);
    }

    /// <summary>World minimum terrain height (game units).</summary>
    public float MinHeight { get; }

    /// <summary>World maximum terrain height (game units).</summary>
    public float MaxHeight { get; }

    /// <summary>X coordinate of the south-west corner cell.</summary>
    public int CellMinX { get; }

    /// <summary>Y coordinate of the south-west corner cell.</summary>
    public int CellMinY { get; }

    /// <summary>X coordinate of the north-east corner cell.</summary>
    public int CellMaxX { get; }

    /// <summary>Y coordinate of the north-east corner cell.</summary>
    public int CellMaxY { get; }

    /// <summary>World map width in cells.</summary>
    public int NCellsX { get; }

    /// <summary>World map height in cells.</summary>
    public int NCellsY { get; }

    /// <summary>Number of land-texture (LTEX) form-ID entries.</summary>
    public int LandTextureCount { get; }

    /// <summary>Number of ground-cover (GCVR) form-ID entries (0 for Starfield).</summary>
    public int GroundCoverCount { get; }

    /// <summary>True if this is a Starfield-style BTD (no vertex color / ground cover).</summary>
    public bool IsStarfield { get; }

    /// <summary>
    ///     True when the source is a memory-mapped loose file — pageable, so keeping it open for
    ///     lazy per-cell decode costs no managed heap. False for the archive route, where the whole
    ///     payload is held as a heap array for as long as this instance lives.
    /// </summary>
    public bool IsMemoryMapped => _source is MappedBtdBytes;

    /// <summary>Length of the underlying BTD payload in bytes.</summary>
    public long SourceLength { get; }

    /// <summary>The header's level-0 sample resolution on X (0x10).</summary>
    internal int SampleResolutionX => _resX;

    /// <summary>The header's level-0 sample resolution on Y (0x14).</summary>
    internal int SampleResolutionY => _resY;

    /// <summary>
    ///     The file's level-0 sample X where cell <paramref name="cellX" /> starts.
    ///     Fallout 76: the game's res/2 + 128c (Fallout76.exe 0x073A245, 0x0735C2D, 0x074F350; FO76-CLIPMAP VERDICT
    ///     row 4). Starfield: 128 (c - CellMin), BMT's rule since the fo76utils port, unchanged: Starfield.exe was not
    ///     read; its files' per-cell tables fit this rule exactly (FO76-BTD-ORIGIN survey 5).
    /// </summary>
    internal int CellOriginSampleX(int cellX)
    {
        return IsStarfield ? (cellX - CellMinX) << 7 : (_resX >> 1) + (cellX << 7);
    }

    /// <summary>The file's level-0 sample Y where cell <paramref name="cellY" /> starts (as <see cref="CellOriginSampleX" />).</summary>
    internal int CellOriginSampleY(int cellY)
    {
        return IsStarfield ? (cellY - CellMinY) << 7 : (_resY >> 1) + (cellY << 7);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _source.Dispose();
        _disposed = true;
    }

    /// <summary>Converts a raw 16-bit height sample (0..65535) to a world height in game units.</summary>
    public float SampleToHeight(ushort value)
    {
        return MinHeight + value * ((MaxHeight - MinHeight) / 65535.0f);
    }

    /// <summary>Land-texture form ID at table index <paramref name="n" /> (0 if out of range).</summary>
    public uint GetLandTexture(int n)
    {
        if ((uint)n >= (uint)LandTextureCount)
        {
            return 0u;
        }

        return ReadU32(_ltexOffs + ((long)n << 2));
    }

    /// <summary>Ground-cover form ID at table index <paramref name="n" /> (0 if out of range).</summary>
    public uint GetGroundCover(int n)
    {
        if ((uint)n >= (uint)GroundCoverCount)
        {
            return 0u;
        }

        return ReadU32(_gcvrOffs + ((long)n << 2));
    }

    /// <summary>
    ///     Reads the per-cell (min, max) entry from the header's per-cell height map (game units,
    ///     row-major south-to-north). On Fallout 76 it is the min and max of the cell's in-file
    ///     129 x 129 level-0 samples at res/2 + 128c (Measured on Appalachia, FO76-BTD-ORIGIN: exact on
    ///     406 of 406 cells at level 0, survey m4a; the in-file level-4 base samples of all 40,401 cells
    ///     lie inside it, design d1_walks and FO76-CLIPMAP verify v_origin; past-file positions, which
    ///     read 0, are not part of the table); on Starfield of its 128 x 128 samples
    ///     (survey 5). Indexed by cell, so it is not moved by the
    ///     cell origin. On Fallout 76 its global extremes equal the world height range; on Starfield they
    ///     do not, because the header range there is a wide authored quantization envelope (Akila City
    ///     stores -500..1000 for content spanning roughly -3..49).
    /// </summary>
    public (float Min, float Max) GetCellHeightRange(int cellX, int cellY)
    {
        var index = (long)(cellY - CellMinY) * NCellsX + (cellX - CellMinX);
        var offs = _cellHeightMinMaxMapOffs + (index << 3);
        return (ReadF32(offs), ReadF32(offs + 4));
    }

    /// <summary>
    ///     Decodes one cell's height map into <paramref name="buf" /> as 16-bit samples
    ///     (0..65535 maps to <see cref="MinHeight" />..<see cref="MaxHeight" />). The buffer must hold
    ///     N*N entries where N = 128 &gt;&gt; <paramref name="lod" />, row-major south-to-north. The cell
    ///     starts at <see cref="CellOriginSampleX" />, <see cref="CellOriginSampleY" />; a sample past the
    ///     file reads 0 (<see cref="MinHeight" />).
    /// </summary>
    public void GetCellHeightMap(ushort[] buf, int cellX, int cellY, int lod = 0)
    {
        CopyCellWindow(buf, CellOriginSampleX(cellX), CellOriginSampleY(cellY), lod,
            (~0u << (lod + lod)) & 0x0155u, false, static t => t.HmapData!);
    }

    /// <summary>
    ///     Convenience wrapper around <see cref="GetCellHeightMap(ushort[],int,int,int)" /> returning a
    ///     fresh N*N array of world heights (game units) for the cell.
    /// </summary>
    public float[] GetCellHeightGrid(int cellX, int cellY, int lod = 0)
    {
        var n = 128 >> lod;
        var raw = new ushort[n * n];
        GetCellHeightMap(raw, cellX, cellY, lod);
        var heights = new float[n * n];
        for (var i = 0; i < heights.Length; i++)
        {
            heights[i] = SampleToHeight(raw[i]);
        }

        return heights;
    }

    /// <summary>
    ///     Reads a single height sample (world units) at intra-cell sample coordinates
    ///     (<paramref name="sampleX" />, <paramref name="sampleY" />), each in 0..(128&gt;&gt;<paramref name="lod" />)-1,
    ///     where (0,0) is the cell's south-west corner. Used to pull a neighboring cell's shared edge
    ///     row/column without decoding its whole grid (Fallout 76 stores 128 disjoint samples per cell,
    ///     so a watertight per-cell mesh needs its east/north edge taken from the next cell's sample 0).
    ///     A coordinate of 128 &gt;&gt; <paramref name="lod" /> is accepted too: sampleX = 128 &gt;&gt; lod
    ///     reads the next cell's sample 0 (the cell's 129th sample); outside the file the sample is 0, so
    ///     the height is <see cref="MinHeight" />.
    /// </summary>
    public float GetCellHeightSample(int cellX, int cellY, int sampleX, int sampleY, int lod = 0)
    {
        var x = CellOriginSampleX(cellX) + ((long)sampleX << lod);
        var y = CellOriginSampleY(cellY) + ((long)sampleY << lod);
        if (x < 0 || x >= _sampleLimitX || y < 0 || y >= _sampleLimitY)
        {
            // Past the file: the game's reader zero-fills a request there (FO76-CLIPMAP re/REPORT line 28).
            return SampleToHeight(0);
        }

        var tile = LoadTileAt((int)(x >> TileShift), (int)(y >> TileShift), (~0u << (lod + lod)) & 0x0155u);
        return SampleToHeight(tile.HmapData![((int)(y & TileMask) << TileShift) + (int)(x & TileMask)]);
    }

    /// <summary>Decodes one cell's land-texture alpha map (pixelFormatA16 layout).</summary>
    public void GetCellLandTexture(ushort[] buf, int cellX, int cellY, int lod = 0)
    {
        CopyCellWindow(buf, CellOriginSampleX(cellX), CellOriginSampleY(cellY), lod,
            (~0u << (lod + lod)) & 0x0155u, false, static t => t.LtexData!);

        // The stored word in place, row-major (yc << m) | xc = yc * n + xc; a past-file 0 stays 0.
        var count = (128 >> lod) * (128 >> lod);
        for (var i = 0; i < count; i++)
        {
            uint tmp = buf[i];
            tmp = ((tmp & 0x7E00) >> 9) | (tmp & 0x01C0) | ((tmp & 0x003F) << 9);
            tmp = ((tmp & 0x7038) >> 3) | (tmp & 0x01C0) | ((tmp & 0x0E07) << 3);
            buf[i] = (ushort)tmp;
        }
    }

    /// <summary>Decodes one cell's ground-cover bit mask (pixelFormatA8 layout; Fallout 76 only).</summary>
    public void GetCellGroundCover(byte[] buf, int cellX, int cellY, int lod = 0)
    {
        var originX = CellOriginSampleX(cellX);
        var originY = CellOriginSampleY(cellY);
        CopyCellWindow(buf, originX, originY, lod, 0x0002, false, static t => t.GcvrData!);
        var n = 128 >> lod;
        var m = 7 - lod;
        uint gcvrMask = 0;
        for (var yc = 0; yc < n; yc++)
        {
            for (var xc = 0; xc < n; xc++)
            {
                if ((xc & ((n >> 1) - 1)) == 0)
                {
                    // gcvrMask is intentionally NOT reset here: like the reference, it accumulates the
                    // union of ground-cover presence across the cell's quadrants as they are scanned.
                    // A quadrant is 64 level-0 samples, so the one under (xc, yc) is origin >> 6 plus 0 or 1.
                    var offs = QuadrantEntryOffset(_gcvrMapOffs, (originX >> 6) + (xc >> (m - 1)),
                        (originY >> 6) + (yc >> (m - 1)));

                    // A quadrant past the map has no entry and adds no mask bits, so it cannot unmask the
                    // in-file samples of the same cell. BMT's choice until the game's ground-cover and t27
                    // edge reads are made: FO76-BTD-ORIGIN read owed 1.
                    if (offs >= 0)
                    {
                        for (var i = 7; i >= 0; i--, offs++)
                        {
                            gcvrMask |= (uint)(ReadU8(offs) < GroundCoverCount ? 1 : 0) << i;
                        }
                    }
                }

                uint tmp = buf[(yc << m) | xc];
                tmp = (byte)((tmp << 4) | (tmp >> 4)); // rotl 4
                tmp = ((tmp & 0xCC) >> 2) | ((tmp & 0x33) << 2);
                tmp = (((tmp & 0xAA) >> 1) | ((tmp & 0x55) << 1)) & gcvrMask;
                buf[(yc << m) | xc] = (byte)tmp;
            }
        }
    }

    /// <summary>Decodes one cell's vertex (terrain) color in packed RGBA16 (5 bits/channel); lod &gt;= 2.</summary>
    public void GetCellTerrainColor(ushort[] buf, int cellX, int cellY, int lod = 2)
    {
        // Colors are stored at level 2: the cell's level-2 origin is its level-0 origin / 4.
        CopyCellWindow(buf, CellOriginSampleX(cellX) >> 2, CellOriginSampleY(cellY) >> 2, lod,
            (~0u << (lod + lod)) & 0x02A0u, true, static t => t.VclrData!);
    }

    /// <summary>
    ///     Fills the 64-byte per-cell texture set: bytes 0..15 = SW quadrant (8 land-texture IDs then
    ///     8 ground-cover IDs), 16..31 = SE, 32..47 = NW, 48..63 = NE. 0xFF means "none"; index 0 of each
    ///     quadrant is the default land texture. IDs map through <see cref="GetLandTexture" /> /
    ///     <see cref="GetGroundCover" />.
    /// </summary>
    public void GetCellTextureSet(byte[] buf, int cellX, int cellY)
    {
        // A quadrant is 64 level-0 samples: the cell's SW quadrant is its origin sample >> 6 (entry Q pairs with
        // samples [64Q, 64Q + 64), FO76-BTD-ORIGIN survey m4b).
        var quadrantX = CellOriginSampleX(cellX) >> 6;
        var quadrantY = CellOriginSampleY(cellY) >> 6;
        for (var q = 0; q < 4; q++)
        {
            var t = q << 4;
            var ltexEntry = QuadrantEntryOffset(_ltexMapOffs, quadrantX + (q & 1), quadrantY + (q >> 1));
            if (ltexEntry < 0)
            {
                // A quadrant past the map has no entry: all 16 bytes "none" (no land texture, no ground
                // cover), the default-texture byte included. BMT's choice until the game's ground-cover and
                // t27 edge reads are made: FO76-BTD-ORIGIN read owed 1.
                buf.AsSpan(t, 16).Fill((byte)0xFF);
                continue;
            }

            for (var i = 0; i < 8; i++)
            {
                var tmp = ReadU8(ltexEntry + i);
                if (tmp == 0 || tmp > LandTextureCount)
                {
                    tmp = 0xFF;
                }
                else
                {
                    tmp = (byte)(LandTextureCount - tmp);
                }

                if (i < 5)
                {
                    buf[t + (5 - i)] = tmp;
                }

                if (tmp != 0xFF)
                {
                    buf[t] = tmp; // default texture
                }
            }

            buf[t + 6] = 0xFF;
            buf[t + 7] = 0xFF;
            var gcvrEntry = QuadrantEntryOffset(_gcvrMapOffs, quadrantX + (q & 1), quadrantY + (q >> 1));
            var g = (q << 4) + 8;
            for (var i = 0; i < 8; i++)
            {
                var tmp = GroundCoverCount > 0 ? ReadU8(gcvrEntry + i) : (byte)0xFF;
                if (tmp >= GroundCoverCount)
                {
                    tmp = 0xFF;
                }

                buf[g + (7 - i)] = tmp;
            }
        }
    }

    /// <summary>
    ///     Sets the number of decompressed tiles (8 x 8 file blocks each) kept resident (default 4: a cell
    ///     window may span 2 x 2 tiles).
    /// </summary>
    public void SetTileCacheSize(int n)
    {
        var prevSize = _tileCache.Count;
        if (n <= prevSize)
        {
            return;
        }

        var newCache = new List<TileData>(n);
        newCache.AddRange(_tileCache);
        for (var i = prevSize; i < n; i++)
        {
            newCache.Add(new TileData { X0 = 0x8000, Y0 = 0x8000, BlockMask = 0 });
        }

        _tileCache = newCache;
        // _tileCacheMap entries still reference the same TileData objects, which are preserved.
    }

    // ---- level windows (Fallout 76's clipmap levels) -------------------------

    /// <summary>
    ///     Reads the level-<paramref name="level" /> texels [<paramref name="texelX0" />, + <paramref name="width" />)
    ///     x [<paramref name="texelY0" />, + <paramref name="height" />) into <paramref name="heights" />[j x width +
    ///     i], row-major south to north, and their stored land-texture words into <paramref name="landTextureWords" />
    ///     when it is given. Texel g of level L is file sample g &lt;&lt; L, so level L is the game's clipmap level L:
    ///     the level-4 base arrays merged with the stored blocks of levels 3 down to L (FO76-CLIPMAP VERDICT rows 1
    ///     and 2). Each file sample has one source: the base for a sample at a multiple of 16 on both axes, else the
    ///     block of level l for a sample at a multiple of 2^l on both axes and not of 2^(l + 1) on both. A level's
    ///     block does not store its even-even positions (it stores 12,288 of its 128 x 128): they come from the
    ///     coarser levels.
    ///     A sample below 0, or at or past the file's sample limit, reads 0 (height 0 is <see cref="MinHeight" />; the
    ///     game zero-fills a request there, FO76-EDGE-READS VERDICT row 3). The land-texture words are the stored
    ///     words, not reordered as <see cref="GetCellLandTexture" /> reorders them.
    ///     <para>
    ///         Each stored block the window touches is decompressed once per call, outside the tile cache, which this
    ///         method neither reads nor changes; with <paramref name="blockCache" /> given, a block it holds is taken
    ///         from it and a block decoded is stored in it, so consecutive windows that share a block row inflate it
    ///         once (the terrain grids' bands; the command line passes none). The texels are the same either way. A
    ///         block that fails to decode (<see cref="IOException" />,
    ///         <see cref="InvalidDataException" /> or <see cref="NotSupportedException" />, the three that
    ///         <c>BtdHeightSource.ReadExactHeights</c> catches) leaves its samples 0 and is counted in the result: this
    ///         method never throws for one. The caller chooses: a viewer draws and logs once, the command line exits 1.
    ///     </para>
    /// </summary>
    /// <exception cref="NotSupportedException">A Starfield-style file: its terrain program is not read.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A level outside 0..4, or a negative width or height.</exception>
    /// <exception cref="ArgumentException">An array shorter than width x height.</exception>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="texelX0">The window's first level texel on X (negative past the file's west edge).</param>
    /// <param name="texelY0">The window's first level texel on Y.</param>
    /// <param name="width">The window's texels on X.</param>
    /// <param name="height">The window's texels on Y.</param>
    /// <param name="heights">The raw heights, at least width x height.</param>
    /// <param name="landTextureWords">The stored land-texture words, or null.</param>
    /// <param name="blockCache">Decoded blocks shared with earlier calls on THIS file (null: none, as before).</param>
    /// <returns>The blocks read and failed.</returns>
    internal BtdWindowReadResult ReadLevelWindow(int level, int texelX0, int texelY0, int width, int height,
        ushort[] heights, ushort[]? landTextureWords, BtdBlockCache? blockCache = null)
    {
        ArgumentNullException.ThrowIfNull(heights);
        if (IsStarfield)
        {
            throw new NotSupportedException(
                "BTD level windows are read for Fallout 76 only: the Starfield terrain program is not read.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, MaxClipmapLevel);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        var count = (long)width * height;
        if (heights.Length < count)
        {
            throw new ArgumentException($"The height array holds {heights.Length} of the window's {count} texels.",
                nameof(heights));
        }

        if (landTextureWords is not null && landTextureWords.Length < count)
        {
            throw new ArgumentException(
                $"The land-texture array holds {landTextureWords.Length} of the window's {count} texels.",
                nameof(landTextureWords));
        }

        // Every element starts at 0: a sample past the file, and a sample of a block that fails, stays 0.
        Array.Clear(heights, 0, (int)count);
        if (landTextureWords is not null)
        {
            Array.Clear(landTextureWords, 0, (int)count);
        }

        if (count == 0)
        {
            return new BtdWindowReadResult(0, 0, null);
        }

        var window = new LevelWindow(level, texelX0, texelY0, width, height);
        ReadBaseWindow(window, heights, landTextureWords);
        if (level == MaxClipmapLevel)
        {
            return new BtdWindowReadResult(0, 0, null);
        }

        var blocksRead = 0;
        var failedBlocks = 0;
        string? firstFailure = null;
        var zlibBuf = ArrayPool<byte>.Shared.Rent(HeightBlockBytes);
        try
        {
            for (var blockLevel = MaxClipmapLevel - 1; blockLevel >= level; blockLevel--)
            {
                var (read, failed, failure) =
                    ReadBlockWindows(window, blockLevel, zlibBuf, heights, landTextureWords, blockCache);
                blocksRead += read;
                failedBlocks += failed;
                firstFailure ??= failure;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(zlibBuf);
        }

        return new BtdWindowReadResult(blocksRead, failedBlocks, firstFailure);
    }

    /// <summary>
    ///     Writes the level-4 base samples of a level window: the base holds the file samples at multiples of 16 on
    ///     both axes, base column s &gt;&gt; 4 and row s &gt;&gt; 4, 8 a cell from file sample 0 (LoadTileAt's
    ///     level-4 loop). A level-L texel is one when it is a multiple of 16 &gt;&gt; L.
    /// </summary>
    private void ReadBaseWindow(LevelWindow window, ushort[] heights, ushort[]? landTextureWords)
    {
        var step = 16 >> window.Level;
        var baseWidth = (long)NCellsX << 3;
        for (var j = FirstMultiple(window.TexelY0, step); j < window.Height; j += step)
        {
            var sy = ((long)window.TexelY0 + j) << window.Level;
            if (sy < 0 || sy >= _sampleLimitY)
            {
                continue;
            }

            var rowOffs = (sy >> 4) * baseWidth;
            for (var i = FirstMultiple(window.TexelX0, step); i < window.Width; i += step)
            {
                var sx = ((long)window.TexelX0 + i) << window.Level;
                if (sx < 0 || sx >= _sampleLimitX)
                {
                    continue;
                }

                var offs = (rowOffs + (sx >> 4)) << 1;
                var index = (j * window.Width) + i;
                heights[index] = ReadU16(_heightMapLod4 + offs);
                if (landTextureWords is not null)
                {
                    landTextureWords[index] = ReadU16(_landTexturesLod4 + offs);
                }
            }
        }
    }

    /// <summary>
    ///     Writes the samples that the stored blocks of <paramref name="blockLevel" /> hold in a level window:
    ///     level-l texel t is file sample t &lt;&lt; l, so level-L texel t &lt;&lt; (l - L). Each block the window
    ///     touches inside the file is inflated once, or taken from <paramref name="blockCache" /> when it holds it (a
    ///     block decoded is stored there); a block that fails is counted, never stored, and its samples stay 0.
    /// </summary>
    /// <returns>The blocks read, the blocks that failed, and the first failure's message (null if none).</returns>
    private (int Read, int Failed, string? FirstFailure) ReadBlockWindows(LevelWindow window, int blockLevel,
        byte[] zlibBuf, ushort[] heights, ushort[]? landTextureWords, BtdBlockCache? blockCache)
    {
        var shift = blockLevel - window.Level;

        // The level-l texels whose samples lie in the window and in [0, the sample limit).
        var firstX = Math.Max(CeilShift(window.TexelX0, shift), 0L);
        var lastX = Math.Min(((long)window.TexelX0 + window.Width - 1) >> shift, (_sampleLimitX - 1L) >> blockLevel);
        var firstY = Math.Max(CeilShift(window.TexelY0, shift), 0L);
        var lastY = Math.Min(((long)window.TexelY0 + window.Height - 1) >> shift, (_sampleLimitY - 1L) >> blockLevel);
        if (firstX > lastX || firstY > lastY)
        {
            return (0, 0, null);
        }

        var blocksPerRow = (NCellsX + (1 << blockLevel) - 1) >> blockLevel;
        var read = 0;
        var failed = 0;
        string? firstFailure = null;
        for (var by = (int)(firstY >> 7); by <= (int)(lastY >> 7); by++)
        {
            for (var bx = (int)(firstX >> 7); bx <= (int)(lastX >> 7); bx++)
            {
                var blockIndex = ((long)by * blocksPerRow) + bx;
                if (blockCache is null || !blockCache.TryGet(blockLevel, blockIndex, out var block))
                {
                    try
                    {
                        DecompressHeightBlock(blockLevel, blockIndex, zlibBuf);
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException)
                    {
                        failed++;
                        firstFailure ??= $"level {blockLevel} block ({bx}, {by}): {ex.Message}";
                        continue;
                    }

                    blockCache?.Add(blockLevel, blockIndex, zlibBuf);
                    block = zlibBuf;
                }

                read++;
                var blockX0 = (long)bx << 7;
                var blockY0 = (long)by << 7;
                var c0 = (int)(Math.Max(firstX, blockX0) - blockX0);
                var c1 = (int)(Math.Min(lastX, blockX0 + 127) - blockX0);
                var r0 = (int)(Math.Max(firstY, blockY0) - blockY0);
                var r1 = (int)(Math.Min(lastY, blockY0 + 127) - blockY0);
                for (var r = r0; r <= r1; r++)
                {
                    var rowIndex = (int)(((blockY0 + r) << shift) - window.TexelY0) * window.Width;

                    // LoadBlockLines16's order: per row pair, the even row's 64 odd columns, then the odd row's 128
                    // columns. An even row's even columns are not stored here: the coarser levels hold them.
                    var odd = (r & 1) != 0;
                    var rowWord = ((r >> 1) * 192) + (odd ? 64 : 0);
                    for (var c = odd ? c0 : c0 | 1; c <= c1; c += odd ? 1 : 2)
                    {
                        var at = (rowWord + (odd ? c : c >> 1)) << 1;
                        var index = rowIndex + (int)(((blockX0 + c) << shift) - window.TexelX0);
                        heights[index] = (ushort)(block[at] | (block[at + 1] << 8));
                        if (landTextureWords is not null)
                        {
                            var ltexAt = at + (HeightBlockWords << 1);
                            landTextureWords[index] = (ushort)(block[ltexAt] | (block[ltexAt + 1] << 8));
                        }
                    }
                }
            }
        }

        return (read, failed, firstFailure);
    }

    /// <summary>
    ///     Inflates height block <paramref name="n" /> (b = 0: heights, then land textures) of
    ///     <paramref name="level" /> into <paramref name="zlibBuf" />, by LoadBlock's table and size rules.
    /// </summary>
    private void DecompressHeightBlock(int level, long n, byte[] zlibBuf)
    {
        // Levels 2 and 3 pair each height block with a color block in their tables: entry (n << 1) + 0.
        var tableOffs = level switch
        {
            1 => _zlibBlkTableOffsLod1,
            2 => _zlibBlkTableOffsLod2,
            3 => _zlibBlkTableOffsLod3,
            _ => _zlibBlkTableOffsLod0
        } + ((level >= 2 ? n << 1 : n) << 3);

        var offs = ReadU32(tableOffs) + _zlibBlocksDataOffs;
        var compressedSize = (int)ReadU32(tableOffs + 4);
        if (offs + compressedSize > SourceLength)
        {
            throw new InvalidDataException("BTD: compressed block extends past end of file.");
        }

        DecompressBlock(offs, compressedSize, zlibBuf, HeightBlockBytes);
    }

    /// <summary>The first i &gt;= 0 at which <paramref name="origin" /> + i is a multiple of a power of 2.</summary>
    private static int FirstMultiple(int origin, int powerOfTwo)
    {
        return (int)(-(long)origin & (powerOfTwo - 1));
    }

    /// <summary>The smallest t with t &lt;&lt; <paramref name="shift" /> &gt;= <paramref name="value" />.</summary>
    private static long CeilShift(long value, int shift)
    {
        return -(-value >> shift);
    }

    // ---- cell windows in sample space ----------------------------------------

    /// <summary>
    ///     The address of quadrant entry (<paramref name="qx" />, <paramref name="qy" />) of a 2N x 2N quadrant map
    ///     (8 bytes an entry, row-major south-to-north), or -1 when the quadrant lies past the map: "no entry".
    ///     A caller never reads at -1.
    /// </summary>
    private long QuadrantEntryOffset(long mapOffs, int qx, int qy)
    {
        var mapWidth = (long)NCellsX << 1;
        if (qx < 0 || qy < 0 || qx >= mapWidth || qy >= (long)NCellsY << 1)
        {
            return -1;
        }

        return mapOffs + (((long)qy * mapWidth + qx) << 3);
    }

    /// <summary>
    ///     Splits one axis of a cell window into runs: element i sits at position
    ///     origin + ((i &lt;&lt; up) &gt;&gt; down); a run is a maximal span of elements in one tile
    ///     (tile = position &gt;&gt; tileShift) or all outside [0, limit) (tile -1). Positions are computed as
    ///     long, so they grow with i and never wrap. At most 3 runs: a window spans under 128 level-0 samples
    ///     (32 level-2), a tile 1,024 (256), so the in-file part lies in at most 2 tiles, and when it has
    ///     outside runs on both sides it is the whole of [0, limit), under one tile wide: 1 tile.
    /// </summary>
    /// <returns>The number of runs written to <paramref name="runs" />.</returns>
    private static int SplitAxis(Span<AxisRun> runs, int origin, int count, int up, int down, int tileShift,
        int limit)
    {
        var used = 0;
        for (var i = 0; i < count; i++)
        {
            var position = origin + ((long)(i << up) >> down);
            var tile = position >= 0 && position < limit ? (int)(position >> tileShift) : -1;
            if (used > 0 && runs[used - 1].Tile == tile)
            {
                var last = runs[used - 1];
                runs[used - 1] = new AxisRun(last.First, last.Count + 1, tile);
                continue;
            }

            runs[used++] = new AxisRun(i, 1, tile);
        }

        return used;
    }

    /// <summary>
    ///     Copies one cell window of a tile plane into <paramref name="dst" />[(yc &lt;&lt; m) | xc], m = 7 - lod,
    ///     N = 128 &gt;&gt; lod a side. Level-0 planes (height, LTEX word, ground cover): the origin is the cell's
    ///     level-0 origin and element i sits i &lt;&lt; lod samples on. The color plane (<paramref name="colorPlane" />):
    ///     the origin is the level-2 origin (level-0 / 4), element i sits i &lt;&lt; (lod - 2) on, or i &gt;&gt; (2 - lod)
    ///     below level 2 (each level-2 color repeated). A position outside the file reads 0, written here, never read
    ///     from a tile (the game's reader zero-fills a request there, FO76-CLIPMAP re/REPORT line 28).
    ///     <para>
    ///         Order: load one tile, copy its run, then load the next. The cache recycles a tile object: LoadTileAt
    ///         reassigns a slot to a new key without clearing its arrays, so a run must be copied before the next
    ///         LoadTileAt, whatever the cache size. <paramref name="plane" /> is called once per run, never per sample.
    ///     </para>
    /// </summary>
    private void CopyCellWindow<T>(T[] dst, int originX, int originY, int lod, uint blockMask, bool colorPlane,
        Func<TileData, T[]> plane) where T : unmanaged
    {
        var n = 128 >> lod;
        var m = 7 - lod;
        var up = colorPlane ? Math.Max(lod - 2, 0) : lod;
        var down = colorPlane ? Math.Max(2 - lod, 0) : 0;
        var tileShift = colorPlane ? TileShift - 2 : TileShift;
        var tileMask = (1 << tileShift) - 1;
        var limitX = colorPlane ? (int)(((long)_sampleLimitX + 3) >> 2) : _sampleLimitX;
        var limitY = colorPlane ? (int)(((long)_sampleLimitY + 3) >> 2) : _sampleLimitY;

        Span<AxisRun> xRuns = stackalloc AxisRun[MaxAxisRuns];
        Span<AxisRun> yRuns = stackalloc AxisRun[MaxAxisRuns];
        var xRunCount = SplitAxis(xRuns, originX, n, up, down, tileShift, limitX);
        var yRunCount = SplitAxis(yRuns, originY, n, up, down, tileShift, limitY);
        for (var ry = 0; ry < yRunCount; ry++)
        {
            var yRun = yRuns[ry];
            for (var rx = 0; rx < xRunCount; rx++)
            {
                var xRun = xRuns[rx];
                if (yRun.Tile < 0 || xRun.Tile < 0)
                {
                    for (var yc = yRun.First; yc < yRun.First + yRun.Count; yc++)
                    {
                        for (var xc = xRun.First; xc < xRun.First + xRun.Count; xc++)
                        {
                            dst[(yc << m) | xc] = default;
                        }
                    }

                    continue;
                }

                var src = plane(LoadTileAt(xRun.Tile, yRun.Tile, blockMask));
                for (var yc = yRun.First; yc < yRun.First + yRun.Count; yc++)
                {
                    var row = (int)((originY + ((long)(yc << up) >> down)) & tileMask) << tileShift;
                    for (var xc = xRun.First; xc < xRun.First + xRun.Count; xc++)
                    {
                        dst[(yc << m) | xc] = src[row + (int)((originX + ((long)(xc << up) >> down)) & tileMask)];
                    }
                }
            }
        }
    }

    // ---- tile loading ------------------------------------------------------

    /// <summary>
    ///     The tile (<paramref name="tileX" />, <paramref name="tileY" />) of the file: 8 x 8 file blocks starting at
    ///     block (8 tileX, 8 tileY), level-0 samples 1,024 tileX.. on X. Loads the levels <paramref name="blockMask" />
    ///     names that the cached tile does not hold yet.
    /// </summary>
    private TileData LoadTileAt(int tileX, int tileY, uint blockMask)
    {
        // Block units, masked to 16 bits as the cache key and TileData.X0 / Y0 hold them.
        var x0 = ((uint)tileX << 3) & 0xFFF8u;
        var y0 = ((uint)tileY << 3) & 0xFFF8u;
        var cacheKey = (y0 << 16) | x0;
        if (!_tileCacheMap.TryGetValue(cacheKey, out var tileData))
        {
            tileData = _tileCache[_tileCacheIndex];
            var oldKey = ((uint)tileData.Y0 << 16) | tileData.X0;
            _tileCacheMap.Remove(oldKey);
            tileData.X0 = (ushort)x0;
            tileData.Y0 = (ushort)y0;
            tileData.BlockMask = 0;
            _tileCacheMap[cacheKey] = tileData;
            _tileCacheIndex++;
            if (_tileCacheIndex >= _tileCache.Count)
            {
                _tileCacheIndex = 0;
            }
        }

        blockMask = blockMask & ~tileData.BlockMask & 0x03F7u;
        if (blockMask == 0)
        {
            return tileData;
        }

        if ((blockMask & 0x0155) != 0)
        {
            tileData.HmapData ??= new ushort[0x00100000];
            tileData.LtexData ??= new ushort[0x00100000];
        }

        if ((blockMask & 0x0002) != 0)
        {
            tileData.GcvrData ??= new byte[0x00100000];
        }

        if ((blockMask & 0x02A0) != 0)
        {
            tileData.VclrData ??= new ushort[0x00010000];
        }

        if (_vertexColorLod4 == 0)
        {
            if ((blockMask & 0x02A0) != 0)
            {
                Array.Fill(tileData.VclrData!, (ushort)0xFFFF);
            }

            blockMask &= 0x0155u;
        }

        // LOD4 base layer (read directly from the uncompressed header maps).
        if ((blockMask & 0x0300) != 0)
        {
            for (var yy = 0; yy < 64; yy++)
            {
                if (CellMinY + (int)((yy >> 3) + y0) > CellMaxY)
                {
                    break;
                }

                for (var xx = 0; xx < 64; xx++)
                {
                    if (CellMinX + (int)((xx >> 3) + x0) > CellMaxX)
                    {
                        break;
                    }

                    var offs = (yy + (y0 << 3)) * (NCellsX << 3) + xx + (x0 << 3);
                    if ((blockMask & 0x0155) != 0)
                    {
                        tileData.HmapData![((yy << 10) + xx) << 4] = ReadU16(_heightMapLod4 + (offs << 1));
                        tileData.LtexData![((yy << 10) + xx) << 4] = ReadU16(_landTexturesLod4 + (offs << 1));
                    }

                    if ((blockMask & 0x02A0) != 0)
                    {
                        tileData.VclrData![((yy << 8) + xx) << 2] = ReadU16(_vertexColorLod4 + (offs << 1));
                    }
                }
            }
        }

        // LOD3..LOD0 detail layers (single-threaded; the reference fans these across cores).
        LoadBlocks(tileData, x0, y0, blockMask);
        tileData.BlockMask |= blockMask;
        return tileData;
    }

    private void LoadBlocks(TileData tileData, uint x, uint y, uint blockMask)
    {
        if (_vertexColorLod4 == 0)
        {
            LoadBlocksStarfield(tileData, x, y, blockMask);
            return;
        }

        var zlibBuf = ArrayPool<byte>.Shared.Rent(0xC000); // 0x6000 uint16
        try
        {
            for (var l = 4; l-- > 0;) // LOD3..LOD0
            {
                for (var yy = 0; yy < 8 >> l; yy++)
                {
                    long yc = (y >> l) + (uint)yy;
                    if (yc >= (NCellsY + (1 << l) - 1) >> l)
                    {
                        break;
                    }

                    for (var xx = 0; xx < 8 >> l; xx++)
                    {
                        long xc = (x >> l) + (uint)xx;
                        if (xc >= (NCellsX + (1 << l) - 1) >> l)
                        {
                            break;
                        }

                        var n = yc * ((NCellsX + (1 << l) - 1) >> l) + xc;
                        if ((blockMask & 0x55 & (1 << (l + l))) != 0)
                        {
                            LoadBlock(tileData, ((yy << 10) + xx) << (l + 7), n, l, 0, zlibBuf);
                        }

                        if ((blockMask & 0xA0 & (1 << (l + l + 1))) != 0)
                        {
                            LoadBlock(tileData, ((yy << 8) + xx) << (l + 5), n, l, 1, zlibBuf);
                        }

                        if ((blockMask & 0x02 & (1 << (l + l + 1))) != 0)
                        {
                            LoadBlock(tileData, ((yy << 10) + xx) << (l + 7), n, l, 1, zlibBuf);
                        }
                    }
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(zlibBuf);
        }
    }

    private void LoadBlocksStarfield(TileData tileData, uint x, uint y, uint blockMask)
    {
        var zlibBuf = ArrayPool<byte>.Shared.Rent(0x10000); // 0x8000 uint16
        try
        {
            for (var l = 0; l < 4; l++) // LOD0..LOD3, first present level only
            {
                if ((blockMask & (1u << (l + l))) == 0)
                {
                    continue;
                }

                for (var yy = 0; yy < 8 >> l; yy++)
                {
                    long yc = (y >> l) + (uint)yy;
                    if (yc >= (NCellsY + (1 << l) - 1) >> l)
                    {
                        break;
                    }

                    for (var xx = 0; xx < 8 >> l; xx++)
                    {
                        long xc = (x >> l) + (uint)xx;
                        if (xc >= (NCellsX + (1 << l) - 1) >> l)
                        {
                            break;
                        }

                        var n = yc * ((NCellsX + (1 << l) - 1) >> l) + xc;
                        LoadBlockStarfield(tileData, ((yy << 10) + xx) << (l + 7), n, l, zlibBuf);
                    }
                }

                break;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(zlibBuf);
        }
    }

    private void LoadBlock(TileData tileData, int dataOffs, long n, int l, int b, byte[] zlibBuf)
    {
        if (l >= 2)
        {
            n = (n << 1) + b;
        }
        else if (l == 0 && b != 0)
        {
            n += (long)NCellsY * NCellsX;
        }

        var tableOffs = l switch
        {
            1 => _zlibBlkTableOffsLod1,
            2 => _zlibBlkTableOffsLod2,
            3 => _zlibBlkTableOffsLod3,
            _ => _zlibBlkTableOffsLod0
        } + (n << 3);

        var offs = ReadU32(tableOffs) + _zlibBlocksDataOffs;
        var compressedSize = (int)ReadU32(tableOffs + 4);
        if (offs + compressedSize > SourceLength)
        {
            throw new InvalidDataException("BTD: compressed block extends past end of file.");
        }

        int expected;
        if (l == 0 && b != 0)
        {
            expected = 16384;
        }
        else if (l >= 2 && b != 0)
        {
            expected = 32768;
        }
        else
        {
            expected = 49152;
        }

        DecompressBlock(offs, compressedSize, zlibBuf, expected);

        var xd = 1 << (b == 0 || l == 0 ? l : l - 2);
        var yd = (b == 0 || l == 0 ? 1024 - 128 : (256 - 128) >> 2) << l;
        var p = 0;
        for (var yRow = 0; yRow < 128; yRow += 2)
        {
            if (b == 0) // vertex height
            {
                LoadBlockLines16(tileData.HmapData!, dataOffs + (yRow << (l + 10)), zlibBuf, p, xd, yd);
                p += 384;
            }
            else if (l == 0) // ground cover
            {
                LoadBlockLines8(tileData.GcvrData!, dataOffs + (yRow << 10), zlibBuf, p);
                p += 256;
            }
            else // vertex color
            {
                LoadBlockLines16(tileData.VclrData!, dataOffs + (yRow << (l + 6)), zlibBuf, p, xd, yd);
                p += 384;
            }
        }

        if (b != 0)
        {
            return;
        }

        for (var yRow = 0; yRow < 128; yRow += 2) // land textures (second half of the height block)
        {
            LoadBlockLines16(tileData.LtexData!, dataOffs + (yRow << (l + 10)), zlibBuf, p, xd, yd);
            p += 384;
        }
    }

    private void LoadBlockStarfield(TileData tileData, int dataOffs, long n, int l, byte[] zlibBuf)
    {
        var tableOffs = l switch
        {
            1 => _zlibBlkTableOffsLod1,
            2 => _zlibBlkTableOffsLod2,
            3 => _zlibBlkTableOffsLod3,
            _ => _zlibBlkTableOffsLod0
        } + (n << 3);

        var offs = ReadU32(tableOffs) + _zlibBlocksDataOffs;
        var compressedSize = (int)ReadU32(tableOffs + 4);
        if (offs + compressedSize > SourceLength)
        {
            throw new InvalidDataException("BTD: compressed block extends past end of file.");
        }

        DecompressBlock(offs, compressedSize, zlibBuf, 65536);

        var xd = 1 << l;
        var p = 0;
        for (var yRow = 0; yRow < 128; yRow++) // vertex height
        {
            var dst = dataOffs + (yRow << (l + 10));
            for (var i = 0; i < 128; i++, dst += xd, p += 2)
            {
                tileData.HmapData![dst] = (ushort)(zlibBuf[p] | (zlibBuf[p + 1] << 8));
            }
        }

        for (var yRow = 0; yRow < 128; yRow++) // land textures
        {
            var dst = dataOffs + (yRow << (l + 10));
            for (var i = 0; i < 128; i++, dst += xd, p += 2)
            {
                tileData.LtexData![dst] = (ushort)(zlibBuf[p] | (zlibBuf[p + 1] << 8));
            }
        }
    }

    private static void LoadBlockLines16(ushort[] dst, int dstStart, byte[] src, int srcStart, int xd, int yd)
    {
        var d = dstStart;
        var s = srcStart;
        for (var i = 0; i < 64; i++)
        {
            d += xd;
            dst[d] = (ushort)(src[s] | (src[s + 1] << 8));
            d += xd;
            s += 2;
        }

        d += yd;
        for (var i = 0; i < 128; i++)
        {
            dst[d] = (ushort)(src[s] | (src[s + 1] << 8));
            d += xd;
            s += 2;
        }
    }

    private static void LoadBlockLines8(byte[] dst, int dstStart, byte[] src, int srcStart)
    {
        var d = dstStart;
        var s = srcStart;
        for (var i = 0; i < 128; i++)
        {
            dst[d++] = src[s++];
        }

        d += 1024 - 128;
        for (var i = 0; i < 128; i++)
        {
            dst[d++] = src[s++];
        }
    }

    // ---- compression / raw reads ------------------------------------------

    private void DecompressBlock(long fileOffset, int compressedSize, byte[] dst, int expectedSize)
    {
        if (compressedSize <= 0)
        {
            throw new InvalidDataException("BTD: empty compressed block.");
        }

        var packed = ArrayPool<byte>.Shared.Rent(compressedSize);
        try
        {
            _source.ReadArray(fileOffset, packed, 0, compressedSize);

            // The reference auto-detects an LZ4 frame (CMF/FLG == 0x0422 read big-endian) before
            // falling through to zlib. Retail Fallout 76 and Starfield use zlib; flag LZ4 clearly.
            if (compressedSize >= 2 && packed[0] == 0x04 && packed[1] == 0x22)
            {
                throw new NotSupportedException(
                    "LZ4-frame compressed BTD blocks are not supported (retail Fallout 76 uses zlib).");
            }

            using var ms = new MemoryStream(packed, 0, compressedSize);
            try
            {
                // The raw-deflate fallback reuses the packed bytes after this decoder is disposed.
                using var zlib = new ZLibStream(ms, CompressionMode.Decompress, leaveOpen: true);
                zlib.ReadExactly(dst, 0, expectedSize);
            }
            catch (InvalidDataException)
            {
                ms.Position = 0;
                using var deflate = new DeflateStream(ms, CompressionMode.Decompress);
                deflate.ReadExactly(dst, 0, expectedSize);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(packed);
        }
    }

    private byte ReadU8(long offset)
    {
        return _source.ReadU8(offset);
    }

    private ushort ReadU16(long offset)
    {
        return _source.ReadU16(offset);
    }

    private uint ReadU32(long offset)
    {
        return _source.ReadU32(offset);
    }

    private int ReadI32(long offset)
    {
        return _source.ReadI32(offset);
    }

    private float ReadF32(long offset)
    {
        return _source.ReadF32(offset);
    }

    /// <summary>
    ///     One run of a cell window along one axis (<see cref="SplitAxis" />): elements First..First + Count - 1,
    ///     all in tile <c>Tile</c>, or all outside the file when Tile is -1.
    /// </summary>
    private readonly record struct AxisRun(int First, int Count, int Tile);

    /// <summary>
    ///     One level window of <see cref="ReadLevelWindow" />: level-<c>Level</c> texels TexelX0..TexelX0 + Width - 1
    ///     by TexelY0..TexelY0 + Height - 1, element (i, j) at j x Width + i.
    /// </summary>
    private readonly record struct LevelWindow(int Level, int TexelX0, int TexelY0, int Width, int Height);

    /// <summary>
    ///     One decompressed tile of 8 x 8 file blocks (1024x1024 height/ltex, 256x256 vertex color); a cell window
    ///     may span 2 x 2 tiles.
    /// </summary>
    private sealed class TileData
    {
        public uint BlockMask;
        public byte[]? GcvrData;
        public ushort[]? HmapData;
        public ushort[]? LtexData;
        public ushort[]? VclrData;
        public ushort X0;
        public ushort Y0;
    }
}
