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
///         <b>The lens.</b> The closest plain lens to the game's view (<see cref="TravelsSceneLook" />: 288 pixels a
///         cell from the back edge of the player's cell) spans 2 atan(78 / 288), 0.529 radians or 30.3 degrees, over
///         the game's 156 view rows (S6 1.2); the scene states it (<see cref="VerticalFieldOfViewRadians" />), where
///         other scenes open at Shared's 60 degrees. The scene also states the game's view shape, 176 / 156 (S6 1.2;
///         <see cref="PreferredAspectRatio" />), in which the 3D view frames its picture by default, black bars at the
///         sides (above and below in a narrower view); unframed, a wider window shows more to the sides than the game's
///         176 columns. The frame is the game's shape; the picture inside it is derived.
///     </para>
///     <para>
///         <b>The start.</b> The eye stands at the art's eye height, <see cref="BackEdgeClearance" /> units inside the
///         start cell's back edge: the walk body's half width (<see cref="TravelsGridCollision.BodyRadius" />) plus
///         one unit, the least whole distance at which the body's four corners lie in the start cell for every facing
///         (the back edge of a cell faced north or west belongs to the cell behind). The game's horizon lies on row
///         <see cref="TravelsSceneArt.Horizon" /> of 156, in the upper quarter, so the direction tilts down by
///         atan((78 - horizon) / 288) and a level ray meets the frame on that row; a lens shift would place the
///         horizon without the tilt's keystone, a tilt only nearly. After the start the camera input owns the pose:
///         walking stays level. Not compared with the game.
///     </para>
/// </remarks>
internal static class TravelsSceneCamera
{
    /// <summary>The rule of the fitted camera.</summary>
    public const string Rule = "bmt.travels.matched-camera/1";

    /// <summary>Half the game's view rows, 78: the middle row of a level lens.</summary>
    public const int ViewCenterRow = TravelsViewTable.Height / 2; // S6 1.2: rows 0 to 155

    /// <summary>The start eye's distance inside the start cell's back edge: the body's 24 units plus one.</summary>
    public const float BackEdgeClearance = TravelsGridCollision.BodyRadius + 1f;

    /// <summary>
    ///     The game's view shape, the width over the height of its view area: 176 / 156 (S6 1.2), which every scene
    ///     states so that the 3D view can frame its picture in it (Shared's preferred aspect ratio).
    /// </summary>
    public const double PreferredAspectRatio = (double)TravelsViewTable.Width / TravelsViewTable.Height;

    /// <summary>The vertical field of view, 2 atan(78 / 288) radians (see the type remarks).</summary>
    public static float VerticalFieldOfViewRadians { get; } =
        (float)(2 * Math.Atan((double)ViewCenterRow / TravelsSceneLook.FocalPixels));

    /// <summary>How far the start direction looks down: atan((78 - horizon) / 288) radians.</summary>
    /// <param name="art">The map's art.</param>
    /// <returns>The angle below level, in radians.</returns>
    /// <exception cref="ArgumentNullException">The art is null.</exception>
    public static double Tilt(TravelsSceneArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        return Math.Atan((ViewCenterRow - art.Horizon) / TravelsSceneLook.FocalPixels);
    }

    /// <summary>The start pose of a scene (see the type remarks).</summary>
    /// <param name="origin">The map's north-west floor corner in the world.</param>
    /// <param name="start">The start cell and facing.</param>
    /// <param name="art">The map's art (its eye height and horizon).</param>
    /// <returns>The pose.</returns>
    /// <exception cref="ArgumentNullException">The start or the art is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    public static CameraPose StartPose(Vector3 origin, TravelsSceneStart start, TravelsSceneArt art)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(art);
        var ahead = TravelsWorldSceneBuilder.Forward(start.Facing);
        var middle = new Vector3(origin.X + TravelsSceneUnits.CellUnits * start.X + TravelsSceneUnits.HalfCell,
            art.EyeHeight, origin.Z + TravelsSceneUnits.CellUnits * start.Y + TravelsSceneUnits.HalfCell);
        var eye = middle - ahead * (TravelsSceneUnits.HalfCell - BackEdgeClearance);
        var tilt = Tilt(art);
        var level = Math.Cos(tilt);
        var forward = new Vector3((float)(ahead.X * level), (float)-Math.Sin(tilt), (float)(ahead.Z * level));
        return new CameraPose(eye, forward, TravelsWorldFrame.WorldUp);
    }

    /// <summary>The camera in words, for the Inspection panel.</summary>
    /// <param name="art">The map's art.</param>
    /// <returns>The text, such as "30.3 degrees from top to bottom; ...", about 210 characters.</returns>
    /// <exception cref="ArgumentNullException">The art is null.</exception>
    public static string Describe(TravelsSceneArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        var degrees = 180 / Math.PI;
        return string.Create(CultureInfo.InvariantCulture,
            $"{VerticalFieldOfViewRadians * degrees:0.0} degrees from top to bottom; the eye {BackEdgeClearance:0} " +
            $"units inside the start cell's back edge, looking {Tilt(art) * degrees:0.0} degrees down, so the " +
            $"horizon falls on row {art.Horizon:0.###} of the game's {TravelsViewTable.Height} view rows " +
            $"(derived, {Rule})");
    }
}
