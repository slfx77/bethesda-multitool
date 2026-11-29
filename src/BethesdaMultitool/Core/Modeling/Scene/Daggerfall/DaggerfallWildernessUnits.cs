using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The document frame of a Daggerfall wilderness (one location's resident 2 x 2 block of map pixels): FALL.EXE's engine
///     point (X, Y, Z) at document 256 (X - X0, -Y, Ztop0 - Z), with (X0, Ztop0) the block's north-west corner, so +X is
///     east, +Y up and +Z south; the exteriors' convention (<c>DaggerfallExteriorFrame</c>), right-handed.
/// </summary>
/// <remarks>
///     <para>
///         The block of an arrival pixel (column, row) is the aligned pair of columns and rows that holds it: X0 = 32,768
///         (column &amp; ~1) and Ztop0 = 32,768 (500 - (row &amp; ~1)) (<see cref="BlockOrigin" />). Map vertex (r, c), the
///         north-west corner of terrain tile (r, c) in the 256 x 256 resident maps, is the document point (65,536 c, 256 T[h],
///         65,536 r) for its height index h (<see cref="Vertex" />): every coordinate is a multiple of 256 up to 2^24 and exact
///         in float32.
///     </para>
///     <para>
///         A city block (column, row) of the arrival location, the RMB scene reader's block document, is placed by
///         <c>DaggerfallRmbSceneUnits.BlockOffset</c>(column, row) followed by the translation 256 (OriginX - X0, H, Ztop0 -
///         OriginZ - 4,096) (<see cref="CityBlockTransform" />): the block document's point 256 (x, -y, 4,096 - z) relative to
///         the location's origin becomes 256 (OriginX + x - X0, H - y, Ztop0 - OriginZ - z), FALL.EXE's object at the ground
///         height H (the plateau's T[level] where the location was flattened). Units: the RMB scene's own
///         (<see cref="Units" />, 1/10,240 m a native unit, Assumed, RE-2).
///     </para>
/// </remarks>
internal static class DaggerfallWildernessUnits
{
    /// <summary>The frame rule.</summary>
    public const string FrameRuleId = "bmt.daggerfall.wilderness.frame/1";

    /// <summary>The evidence of <see cref="FrameRuleId" />.</summary>
    public const string FrameEvidence =
        "FALL.EXE's native frame (+X east, +Y down, +Z north; RE-26, RE-30) shown right-handed by BMT's half turn Q = " +
        "diag(1, -1, -1): document = 256 (X - X0, -Y, Ztop0 - Z) with the resident block's north-west corner (X0, Ztop0); map " +
        "vertex (r, c) at X = X0 + 256 c and Z = Ztop0 - 256 r (claims heights-1 and heights-12: row = (Ztop - Z) >> 8, " +
        "column = X >> 8, each & 0xFF)";

    /// <summary>Document (native) units per block unit, the RMB scenes' 256.</summary>
    public const int NativeUnitsPerBlockUnit = DaggerfallSceneUnits.NativeUnitsPerBlockUnit;

    /// <summary>The resident block's side in block units: two map pixels of 32,768.</summary>
    public const int BlockSide = 2 * DaggerfallTerrainTables.PixelUnits;

    /// <summary>The side of a terrain tile in block units.</summary>
    public const int TileSide = DaggerfallTerrainTables.TileUnits;

    /// <summary>The scene document's units: the RMB scene's (<see cref="DaggerfallRmbSceneUnits.Units" />).</summary>
    public static SceneUnits Units => DaggerfallRmbSceneUnits.Units;

    /// <summary>The north-west corner (X0, Ztop0) of the resident block holding an arrival pixel (see the type remarks).</summary>
    /// <param name="arrivalColumn">The arrival pixel's column.</param>
    /// <param name="arrivalRow">The arrival pixel's row, row 0 north.</param>
    /// <returns>(32,768 (column &amp; ~1), 32,768 (500 - (row &amp; ~1))).</returns>
    public static (long X0, long Ztop0) BlockOrigin(int arrivalColumn, int arrivalRow)
    {
        return ((long)DaggerfallTerrainTables.PixelUnits * (arrivalColumn & ~1),
            (long)DaggerfallTerrainTables.PixelUnits * (DaggerfallWoodsFile.RetailHeight - (arrivalRow & ~1)));
    }

    /// <summary>The document point of a map vertex at a height index: 256 (256 column, T[h], 256 row).</summary>
    /// <param name="mapRow">The map row, 0 to 255.</param>
    /// <param name="mapColumn">The map column, 0 to 255.</param>
    /// <param name="heightIndex">The vertex's height index (raw byte &amp; 0x7F).</param>
    /// <returns>The point.</returns>
    public static Vector3 Vertex(int mapRow, int mapColumn, int heightIndex)
    {
        return new Vector3((float)NativeUnitsPerBlockUnit * TileSide * mapColumn,
            (float)NativeUnitsPerBlockUnit * DaggerfallTerrainTables.Units(heightIndex),
            (float)NativeUnitsPerBlockUnit * TileSide * mapRow);
    }

    /// <summary>The document translation of an engine position: 256 (x - X0, up, Ztop0 - z).</summary>
    /// <param name="x">The engine X.</param>
    /// <param name="up">The height in block units, positive up (FALL.EXE's -Y).</param>
    /// <param name="z">The engine Z.</param>
    /// <param name="x0">The block's X0.</param>
    /// <param name="ztop0">The block's Ztop0.</param>
    /// <returns>The translation.</returns>
    public static Vector3 Translation(double x, double up, double z, long x0, long ztop0)
    {
        return new Vector3((float)(NativeUnitsPerBlockUnit * (x - x0)), (float)(NativeUnitsPerBlockUnit * up),
            (float)(NativeUnitsPerBlockUnit * (ztop0 - z)));
    }

    /// <summary>
    ///     The transform of a city block's RMB document (see the type remarks): the RMB location offset of its grid cell, then
    ///     the translation 256 (OriginX - X0, groundUnits, Ztop0 - OriginZ - 4,096).
    /// </summary>
    /// <param name="layout">The location's layout (its origin).</param>
    /// <param name="column">The block's grid column.</param>
    /// <param name="row">The block's grid row.</param>
    /// <param name="groundUnits">The height the block stands at, in block units up (the plateau's T[level]).</param>
    /// <param name="x0">The block's X0.</param>
    /// <param name="ztop0">The block's Ztop0.</param>
    /// <returns>The transform.</returns>
    public static Matrix4x4 CityBlockTransform(DaggerfallExteriorLayout layout, int column, int row, int groundUnits,
        long x0, long ztop0)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return DaggerfallRmbSceneUnits.BlockOffset(column, row) * Matrix4x4.CreateTranslation(
            Translation(layout.OriginX, groundUnits, (double)layout.OriginZ + DaggerfallRmbSceneUnits.BlockSide, x0,
                ztop0));
    }
}
