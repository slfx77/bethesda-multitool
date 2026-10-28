using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The frame a Daggerfall wilderness's map document and scene document share (one per location), so a focus moves
///     between its 2D and 3D views (<c>WorldFocus</c>, <c>MapCoordinateSpace.HasSameFrame</c>).
/// </summary>
/// <remarks>
///     Map units are block units (<see cref="DaggerfallWorldFrame.BlockUnits" />): map (x, y) = (X - X0, Ztop0 - Z) of the
///     engine point, with (X0, Ztop0) the resident block's north-west corner (<see cref="DaggerfallWildernessUnits.BlockOrigin" />),
///     so map +X is east and map +Y south (up is north, as on the game's maps) and the block covers (0, 0, 65,536, 65,536).
///     <c>MapCoordinateSpace(wilderness, null, BlockUnits, (0, 0, 0), (256, 0, 0), (0, 0, 256))</c> maps map (x, y) to the
///     document point (256 x, 0, 256 y) of the scene (<see cref="DaggerfallWildernessUnits" />), whose plane normal
///     cross(vertical, horizontal) is +Y, world up, as the exteriors' frame (<see cref="DaggerfallExteriorFrame" />). Map
///     vertex (r, c) is map (256 c, 256 r); slot s's pixel covers (32,768 (s &amp; 1), 32,768 (s &gt;&gt; 1), 32,768, 32,768).
/// </remarks>
internal static class DaggerfallWildernessFrame
{
    /// <summary>The resident block's side in block units.</summary>
    public const int BlockSide = DaggerfallWildernessUnits.BlockSide;

    /// <summary>A map pixel's side in block units.</summary>
    public const int PixelSide = DaggerfallTerrainTables.PixelUnits;

    /// <summary>Document (native) units per block unit.</summary>
    public const float NativeUnitsPerBlockUnit = DaggerfallWildernessUnits.NativeUnitsPerBlockUnit;

    /// <summary>The block's map rectangle: (0, 0, 65,536, 65,536).</summary>
    public static MapRectangle BlockBounds { get; } = new(0, 0, BlockSide, BlockSide);

    /// <summary>The coordinate space a wilderness's map and scene share.</summary>
    /// <param name="documentId">The wilderness document's identity.</param>
    /// <returns>The coordinate space.</returns>
    public static MapCoordinateSpace Coordinates(string documentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        return new MapCoordinateSpace(documentId, null, DaggerfallWorldFrame.BlockUnits, Vector3.Zero,
            new Vector3(NativeUnitsPerBlockUnit, 0, 0), new Vector3(0, 0, NativeUnitsPerBlockUnit));
    }

    /// <summary>The map point of an engine position.</summary>
    /// <param name="x">The engine X.</param>
    /// <param name="z">The engine Z.</param>
    /// <param name="x0">The block's X0.</param>
    /// <param name="ztop0">The block's Ztop0.</param>
    /// <returns>(x - X0, Ztop0 - z).</returns>
    public static MapPoint Point(double x, double z, long x0, long ztop0)
    {
        return new MapPoint(x - x0, ztop0 - z);
    }

    /// <summary>The engine position of a map point.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="x0">The block's X0.</param>
    /// <param name="ztop0">The block's Ztop0.</param>
    /// <returns>(X0 + x, Ztop0 - y).</returns>
    public static (double X, double Z) EnginePosition(MapPoint point, long x0, long ztop0)
    {
        return (x0 + point.X, ztop0 - point.Y);
    }

    /// <summary>A slot's map pixel as a map rectangle.</summary>
    /// <param name="slot">The slot, 0 to 3.</param>
    /// <returns>(32,768 (slot &amp; 1), 32,768 (slot &gt;&gt; 1), 32,768, 32,768).</returns>
    public static MapRectangle PixelBounds(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(slot, DaggerfallTerrainMaps.Slots);
        return new MapRectangle((double)PixelSide * (slot & 1), (double)PixelSide * (slot >> 1), PixelSide, PixelSide);
    }

    /// <summary>A plateau's rectangle on the map: its vertices' tiles, 256 block units a vertex.</summary>
    /// <param name="plateau">A flattened plateau.</param>
    /// <returns>The rectangle (256 column, 256 row, 256 width, 256 height) of its map vertices.</returns>
    public static MapRectangle PlateauBounds(DaggerfallTerrainPlateau plateau)
    {
        ArgumentNullException.ThrowIfNull(plateau);
        return new MapRectangle((double)DaggerfallTerrainTables.TileUnits * plateau.MapColumn,
            (double)DaggerfallTerrainTables.TileUnits * plateau.MapRow,
            (double)DaggerfallTerrainTables.TileUnits * Math.Max(plateau.Width, 1),
            (double)DaggerfallTerrainTables.TileUnits * Math.Max(plateau.Height, 1));
    }

    /// <summary>The map-pixel grid over the block: 32,768-unit cells from the block's corner.</summary>
    /// <returns>The grid.</returns>
    public static MapGrid PixelGrid()
    {
        return new MapGrid(new MapPoint(0, 0), PixelSide, PixelSide);
    }

    /// <summary>The document point of a map point at a height.</summary>
    /// <param name="point">The map point.</param>
    /// <param name="height">The height in block units, positive up.</param>
    /// <returns>(256 x, 256 height, 256 y).</returns>
    public static Vector3 ToDocument(MapPoint point, double height)
    {
        return DaggerfallWorldFrame.ToDocument(point, height);
    }
}
