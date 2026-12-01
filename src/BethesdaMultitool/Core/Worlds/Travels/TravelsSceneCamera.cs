using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The camera a Stormhold or Dawnstar scene opens with, fitted to the game's screen: the lens, the start eye
///     and the start direction. DERIVED: the game has no camera, and no lens reproduces its view.
/// </summary>
/// <remarks>
///     <para>
///         <b>The lens</b> (D9). The games draw a front face one cell wide 144, 108 and 72 pixels wide two to four
///         cells ahead and leave a 36-pixel opening at the far edge of the fourth (S6 5.4, 5.5), linear in depth,
///         which no perspective lens reproduces. The lens is the least-squares fit of f 144 / (144 k - 25) to those
///         four widths (<see cref="GameFaceWidth" />) at k = 2 to 5 cells from the start cell's back edge, the eye
///         standing <see cref="BackEdgeClearance" /> units inside it: <see cref="FocalPixels" />, about 267.3
///         pixels a cell, spanning 2 atan(78 / f), about 0.568 radians or 32.5 degrees, over the game's 156 view
///         rows (S6 1.2); the scene states it (<see cref="VerticalFieldOfViewRadians" />), where other scenes open
///         at Shared's 60 degrees. Not reproduced, stated: a level lens with its eye on the back edge, which fits
///         the game's wall outlines better (it needs a Shared lens shift and an eye apart from the walk body), and
///         the wall ONE cell ahead, which the game draws 180 pixels wide where this lens draws about 323
///         (267.3 x 144 / 119, the face 119 units from the start eye). The floor and ceiling tiles keep their own
///         288-pixel lens from the back edge (<see cref="TravelsSceneLook.FocalPixels" />). The scene also states
///         the game's view shape, 176 / 156 (S6 1.2; <see cref="PreferredAspectRatio" />), in which the 3D view
///         frames its picture by default, black bars at the sides (above and below in a narrower view); unframed, a
///         wider window shows more to the sides than the game's 176 columns. The frame is the game's shape; the
///         picture inside it is derived.
///     </para>
///     <para>
///         <b>The start.</b> The eye stands at the art's eye height, <see cref="BackEdgeClearance" /> units inside the
///         start cell's back edge: the walk body's half width (<see cref="TravelsGridCollision.BodyRadius" />) plus
///         one unit, the least whole distance at which the body's four corners lie in the start cell for every facing
///         (the back edge of a cell faced north or west belongs to the cell behind). The game's ten 18-pixel columns
///         center its faces on x = 90 of its 176 (S6 5.1, 1.2; <see cref="FaceCenterColumn" />), so the direction
///         turns left by atan(2 / f) (<see cref="TurnRadians" />, about 0.43 degrees) and the scene moves two
///         pixels right; the eye does not move with the turn. The game's horizon lies on row
///         <see cref="TravelsSceneArt.Horizon" /> of 156, in the upper quarter, so the direction tilts down by
///         atan((78 - horizon) / f) and a level ray meets the frame on that row; a lens shift would place both
///         without the turn's and the tilt's keystone. After the start the camera input owns the pose: walking
///         stays level. Measured against the game's wall outlines (TRAVELS-3D D9): see
///         docs/formats/reference/travels-mobile.md.
///     </para>
/// </remarks>
internal static class TravelsSceneCamera
{
    /// <summary>The rule of the fitted camera.</summary>
    public const string Rule = "bmt.travels.matched-camera/2";

    /// <summary>Half the game's view rows, 78: the middle row of a level lens.</summary>
    public const int ViewCenterRow = TravelsViewTable.Height / 2; // S6 1.2: rows 0 to 155

    /// <summary>The start eye's distance inside the start cell's back edge: the body's 24 units plus one.</summary>
    public const float BackEdgeClearance = TravelsGridCollision.BodyRadius + 1f;

    /// <summary>
    ///     The nearest depth of the lens's fit, in cells from the start cell's back edge: the face two cells ahead.
    /// </summary>
    public const int FirstFittedDepth = 2; // S6 5.5, row (0, 2)

    /// <summary>
    ///     The farthest depth of the lens's fit: the far edge of the fourth cell ahead, past which the game draws
    ///     nothing.
    /// </summary>
    public const int LastFittedDepth = 5; // S6 5.4

    /// <summary>The view column the game's faces center on: half its ten 18-pixel columns, 90.</summary>
    public const int FaceCenterColumn = TravelsViewTable.ColumnCount * TravelsViewTable.ColumnWidth / 2; // S6 5.1

    /// <summary>
    ///     The game's view shape, the width over the height of its view area: 176 / 156 (S6 1.2), which every scene
    ///     states so that the 3D view can frame its picture in it (Shared's preferred aspect ratio).
    /// </summary>
    public const double PreferredAspectRatio = (double)TravelsViewTable.Width / TravelsViewTable.Height;

    /// <summary>
    ///     The lens's focal length in pixels a cell: the least-squares fit from the start eye (see the type remarks),
    ///     about 267.3. Declared before every member computed from it, which static initialization reads in order.
    /// </summary>
    public static double FocalPixels { get; } = FitFocalPixels();

    /// <summary>
    ///     How far the start direction turns left, in radians: atan((90 - 88) / <see cref="FocalPixels" />), about
    ///     0.43 degrees, so that the game's faces center on its column 90 of 176 (see the type remarks).
    /// </summary>
    public static double TurnRadians { get; } =
        Math.Atan((FaceCenterColumn - TravelsViewTable.Width / 2.0) / FocalPixels);

    /// <summary>
    ///     The vertical field of view, 2 atan(78 / <see cref="FocalPixels" />) radians, about 0.568 (see the type
    ///     remarks).
    /// </summary>
    public static float VerticalFieldOfViewRadians { get; } =
        (float)(2 * Math.Atan(ViewCenterRow / FocalPixels));

    /// <summary>How far the start direction looks down: atan((78 - horizon) / FocalPixels) radians.</summary>
    /// <param name="art">The map's art.</param>
    /// <returns>The angle below level, in radians.</returns>
    /// <exception cref="ArgumentNullException">The art is null.</exception>
    public static double Tilt(TravelsSceneArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        return Math.Atan((ViewCenterRow - art.Horizon) / FocalPixels);
    }

    /// <summary>
    ///     The width in pixels the game gives a front face one cell wide <paramref name="cells" /> cells ahead, its
    ///     plane that many cells from the start cell's back edge: 18 (10 - 2 (k - 1)), so 180, 144, 108 and 72 one
    ///     to four cells ahead and 36 at the far edge of the fourth, the opening the side walls leave (S6 5.4, 5.5).
    /// </summary>
    /// <param name="cells">The cells ahead, 1 to <see cref="LastFittedDepth" />.</param>
    /// <returns>The width in pixels.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The cells are outside 1 to 5.</exception>
    public static int GameFaceWidth(int cells)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(cells, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(cells, LastFittedDepth);
        return TravelsViewTable.ColumnWidth * (TravelsViewTable.ColumnCount - 2 * (cells - 1));
    }

    /// <summary>
    ///     The pose the game's depth scale reads for a cell and facing: the cell's middle moved
    ///     <see cref="TravelsSceneUnits.HalfCell" /> - <see cref="BackEdgeClearance" /> (47) units back against the
    ///     facing, at the eye height, looking level along the facing, unturned. <see cref="StartPose" /> under the game
    ///     lens is this pose; the lens toggle's carry lands the camera on it (design d20 D9).
    /// </summary>
    /// <param name="origin">The map's north-west floor corner in the world.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="facing">The facing, 1 north, 2 east, 3 south, 4 west.</param>
    /// <param name="eyeHeight">The eye height above the floor in units.</param>
    /// <returns>The pose.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    public static CameraPose LensPose(Vector3 origin, int x, int y, int facing, float eyeHeight)
    {
        var ahead = TravelsWorldSceneBuilder.Forward(facing);
        var middle = new Vector3(origin.X + TravelsSceneUnits.CellUnits * x + TravelsSceneUnits.HalfCell, eyeHeight,
            origin.Z + TravelsSceneUnits.CellUnits * y + TravelsSceneUnits.HalfCell);
        var eye = middle - ahead * (TravelsSceneUnits.HalfCell - BackEdgeClearance);
        return new CameraPose(eye, ahead, TravelsWorldFrame.WorldUp);
    }

    /// <summary>The start pose of a scene (see the type remarks).</summary>
    /// <param name="origin">The map's north-west floor corner in the world.</param>
    /// <param name="start">The start cell and facing.</param>
    /// <param name="art">The map's art (its eye height and horizon).</param>
    /// <param name="gameLens">
    ///     Whether the scene draws the game's depth scale (<see cref="TravelsGameLens" />): the eye then looks level
    ///     along the facing, unturned, because the scale itself centers the view on column 90 and the eye row.
    /// </param>
    /// <returns>The pose.</returns>
    /// <exception cref="ArgumentNullException">The start or the art is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    public static CameraPose StartPose(Vector3 origin, TravelsSceneStart start, TravelsSceneArt art,
        bool gameLens = false)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(art);
        var lens = LensPose(origin, start.X, start.Y, start.Facing, art.EyeHeight);
        if (gameLens)
        {
            return lens;
        }

        var ahead = TravelsWorldSceneBuilder.Forward(start.Facing);
        var eye = lens.Position;

        // D9: the level direction turned left by TurnRadians, so that the game's faces center on its column 90.
        var turnedX = ahead.X * Math.Cos(TurnRadians) + ahead.Z * Math.Sin(TurnRadians);
        var turnedZ = -ahead.X * Math.Sin(TurnRadians) + ahead.Z * Math.Cos(TurnRadians);
        var tilt = Tilt(art);
        var level = Math.Cos(tilt);
        var forward = new Vector3((float)(turnedX * level), (float)-Math.Sin(tilt), (float)(turnedZ * level));
        return new CameraPose(eye, forward, TravelsWorldFrame.WorldUp);
    }

    /// <summary>The camera in words, for the Inspection panel.</summary>
    /// <param name="art">The map's art.</param>
    /// <returns>The text, such as "32.5 degrees from top to bottom, a lens of ...", about 360 characters.</returns>
    /// <exception cref="ArgumentNullException">The art is null.</exception>
    public static string Describe(TravelsSceneArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        var degrees = 180 / Math.PI;
        return string.Create(CultureInfo.InvariantCulture,
            $"{VerticalFieldOfViewRadians * degrees:0.0} degrees from top to bottom, a lens of {FocalPixels:0.0} " +
            $"pixels a cell fitted from the eye {BackEdgeClearance:0} units inside the start cell's back edge; the " +
            $"start turned {TurnRadians * degrees:0.00} degrees left, so the game's faces center on x = " +
            $"{FaceCenterColumn} of its {TravelsViewTable.Width} view columns, and looking {Tilt(art) * degrees:0.0} " +
            $"degrees down, so the horizon falls on row {art.Horizon:0.###} of the game's " +
            $"{TravelsViewTable.Height} view rows (derived, {Rule})");
    }

    /// <summary>
    ///     The least-squares focal length: the sum of a_k y_k over the sum of a_k a_k for k =
    ///     <see cref="FirstFittedDepth" /> to <see cref="LastFittedDepth" />, where a_k = 144 / (144 k - 25) is the
    ///     width in cells a face one cell wide k cells ahead spans as the start eye sees it, and y_k
    ///     (<see cref="GameFaceWidth" />) the width the game draws it.
    /// </summary>
    /// <returns>The focal length in pixels a cell, about 267.3.</returns>
    private static double FitFocalPixels()
    {
        var across = 0d;
        var squares = 0d;
        for (var cells = FirstFittedDepth; cells <= LastFittedDepth; cells++)
        {
            var seen = TravelsSceneUnits.CellUnits / (TravelsSceneUnits.CellUnits * cells - (double)BackEdgeClearance);
            across += seen * GameFaceWidth(cells);
            squares += seen * seen;
        }

        return across / squares;
    }
}
