using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.View;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     The frame and units of a Stormhold or Dawnstar map model: 144 units a cell, +X east, +Y up, +Z south, cell
///     (x, y) of the games' grid spanning X from 144 x to 144 (x + 1) and Z from 144 y to 144 (y + 1).
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> The games index a map as d[x][y], x growing east from the west column and y growing south
///         from the north row (TRAVELS-3D S2, coordinates). The model keeps that order: no column is mirrored and no
///         axis is negated (Arena's column 0 is its east edge; these games' x 0 is the west). The floor lies at Y 0
///         and the ceiling at the wall height, which each document takes from the install's own wall tile.
///     </para>
///     <para>
///         <b>Basis.</b> The camera at facing 1 looks north, toward y - 1, that is -Z (S6 4.2). As the XnGine and
///         Arena readers state it, forward is the side of the world that faces that camera and right is its screen
///         right, with right x up = forward: forward +Z (south), right +X (east), up +Y. Right-handed, normalized by
///         the reader.
///     </para>
///     <para>
///         <b>Units.</b> The front face two cells ahead is drawn in screen columns 1 to 8 (S6 5.5, row (0, 2)),
///         eight columns of 18 pixels (S6 5.1), one texel a pixel (the games copy their pictures unscaled), so a cell
///         is 144 units wide and a unit is a screen pixel of that face (DERIVED). A wall repeats its picture the
///         number of times its face states (<see cref="TravelsSceneMetrics.WallRepeat" />): 4 for a face cut from the
///         game's front pieces, so an 18-texel strip spans 36 units (Stormhold's strip two cells ahead, and the far wall
///         a Dawnstar sheet keeps where its flattening is refused); <see cref="TravelsSceneLook.FlatWallRepeat" /> for
///         a flattened brick side wall, whose one brick period then spans 144 / FlatWallRepeat units;
///         <see cref="TravelsSceneLook.IceWallRepeat" /> for a flattened ice side wall, whose tile and mirror image
///         then span 144 / IceWallRepeat units. About 2 m a cell is the Arena convention, not a value of these games
///         (ASSUMED). Written from the clean-room specification of the games' view code (TRAVELS-3D S6), itself read
///         from the games' classes with <c>javap</c> as a behavior oracle; nothing is transliterated.
///     </para>
/// </remarks>
internal static class TravelsSceneUnits
{
    /// <summary>The screen columns the front face two cells ahead covers.</summary>
    public const int ReferenceFaceColumns = 8; // S6 5.5, row (0, 2): columns 1 to 8

    /// <summary>The units of one cell: eight 18-pixel columns, 144.</summary>
    public const int CellUnits = TravelsViewTable.ColumnWidth * ReferenceFaceColumns;

    /// <summary>Half a cell, 72 units.</summary>
    public const int HalfCell = CellUnits / 2;

    /// <summary>Meters a cell: the Arena convention (Assumed).</summary>
    public const double MetersPerCell = 2.0;

    /// <summary>Meters a unit: 2 m over 144 units, 1/72.</summary>
    public const double MetersPerUnit = MetersPerCell / CellUnits;

    /// <summary>The frame rule every Stormhold and Dawnstar model follows.</summary>
    public const string FrameRuleId = "bmt.travels.frame/1";

    /// <summary>The unit evidence every model carries.</summary>
    public const string UnitEvidence =
        "144 units a cell: one unit is one screen pixel of the front face two cells ahead, which spans " +
        "eight 18-pixel screen columns (DERIVED from the games' column table); about 2 m a cell (ASSUMED, as " +
        "Arena's voxel), so 1/72 m a unit. The wall height is the tile's opaque rows on the install's own sheet " +
        "(DERIVED, per document).";

    /// <summary>The basis evidence every model carries.</summary>
    public const string BasisEvidence =
        "+X east, +Y up, +Z south (bmt.travels.frame/1): cell (x, y) of the games' grid d[x][y] (x east, y " +
        "south) spans X 144 x to 144 (x + 1) and Z 144 y to 144 (y + 1), no mirror; facing 1 looks north " +
        "(y - 1, -Z), so the side facing that camera is south (forward +Z) and its screen right is east (right " +
        "+X), right x up = forward as the XnGine readers state it.";

    /// <summary>The document's units: 1/72 m a unit, Assumed.</summary>
    public static SceneUnits Units { get; } = new(MetersPerUnit, SceneValueProvenance.Assumed, UnitEvidence);

    /// <summary>
    ///     The document's basis: up +Y, forward +Z (south, the side facing the camera at facing 1), right +X (east, that
    ///     camera's screen right), right-handed, normalized by the reader, ReverseEngineered (see the type remarks).
    /// </summary>
    public static SceneSourceBasis Basis { get; } = new(Vector3.UnitY, Vector3.UnitZ, SceneHandedness.RightHanded,
        normalizedByReader: true, SceneValueProvenance.ReverseEngineered, BasisEvidence, right: Vector3.UnitX);

    /// <summary>The north-west floor corner of a cell: (144 x, 0, 144 y).</summary>
    /// <param name="x">The column, 0 the west; any value (no range check).</param>
    /// <param name="y">The row, 0 the north; any value.</param>
    /// <returns>The corner.</returns>
    public static Vector3 CellCorner(int x, int y)
    {
        return new Vector3(CellUnits * x, 0f, CellUnits * y);
    }
}
