using System.Numerics;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     Where a world viewer's 2D map shows its 3D camera: the compass marker's point in the map's viewport, the way it
///     points and whether the eye itself is in view, from the camera pose, the two documents' frames and the map's
///     viewport transform alone.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frames.</b> A marker exists only when the map's and the scene's frames are one frame with a world mapping
///         (<see cref="MapCoordinateSpace.HasSameFrame" />, <see cref="MapCoordinateSpace.HasWorldMapping" />), the
///         condition under which the world viewer already carries the place between its 2D and 3D views
///         (<c>WorldFocus.TryCapture</c>).
///     </para>
///     <para>
///         <b>Position.</b> The eye maps into the map plane as that focus transfer maps it
///         (<see cref="MapCoordinateSpace.TryFromWorld" />: its height along the plane's normal is dropped), then onto
///         the screen through the map's own transform (<see cref="MapViewportState.ToScreen" />: map +X to the right,
///         map +Y down, one scale for both axes, no rotation and no flip). A frame that mirrors or turns the world does
///         so through its declared axes; no game rule is coded here.
///     </para>
///     <para>
///         <b>Bearing.</b> The camera's forward direction is projected onto the map plane by the same least-squares
///         solve without the origin. A camera looking along the plane's normal (straight down) has no such direction;
///         the picture's top (<see cref="CameraPose.Up" />) stands in for it. The bearing is in degrees clockwise from
///         the top of the map view, 0 to 360: on a map drawn north up it is the compass bearing (0 north, 90 east).
///     </para>
///     <para>
///         <b>Off the view.</b> An eye inside the viewport, edges included, is placed exactly, even where the marker
///         overhangs the edge. An eye outside it is pinned to the nearest point of the viewport inset by the marker's
///         radius (half the viewport when that is smaller), with <see cref="InView" /> false. The map document's bounds
///         play no part: an eye over the empty space beside a level is shown where it is.
///     </para>
/// </remarks>
/// <param name="X">The marker's position in DIPs from the viewport's left edge.</param>
/// <param name="Y">The marker's position in DIPs from the viewport's top edge.</param>
/// <param name="Bearing">The way the marker points, in degrees clockwise from the top of the view, 0 to 360.</param>
/// <param name="InView">Whether the eye lies in the viewport; false when the marker is pinned to the edge.</param>
internal readonly record struct WorldMapCompass(double X, double Y, double Bearing, bool InView)
{
    /// <summary>Degrees per radian.</summary>
    private const double DegreesPerRadian = 180 / Math.PI;

    /// <summary>The shortest in-plane part of a unit direction that still gives a bearing.</summary>
    private const double MinimumInPlane = 1e-6;

    /// <summary>Places the marker of a camera on a map.</summary>
    /// <param name="map">The map document's frame.</param>
    /// <param name="scene">The scene document's frame.</param>
    /// <param name="pose">The 3D camera's pose in the scene document's coordinates.</param>
    /// <param name="view">The map's current viewport.</param>
    /// <param name="radius">The marker's radius in DIPs: how far inside the edge a pinned marker stands.</param>
    /// <param name="compass">The placement on success; otherwise the default value.</param>
    /// <returns>
    ///     False when the frames differ, the frame has no world mapping, or the eye or its screen point cannot be
    ///     represented.
    /// </returns>
    /// <exception cref="ArgumentNullException">A frame, the pose or the viewport is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The radius is negative or not finite.</exception>
    public static bool TryPlace(MapCoordinateSpace map, MapCoordinateSpace scene, CameraPose pose,
        MapViewportState view, double radius, out WorldMapCompass compass)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(pose);
        ArgumentNullException.ThrowIfNull(view);
        if (!double.IsFinite(radius) || radius < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(radius));
        }

        compass = default;
        if (!map.HasSameFrame(scene) || map.HorizontalAxis is not { } horizontal ||
            map.VerticalAxis is not { } vertical || !map.TryFromWorld(pose.Position, out var point))
        {
            return false;
        }

        if (!TryBearing(horizontal, vertical, pose.Forward, out var bearing) &&
            !TryBearing(horizontal, vertical, pose.Up, out bearing))
        {
            return false;
        }

        MapPoint screen;
        try
        {
            screen = view.ToScreen(point);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }

        var inView = screen.X >= 0 && screen.X <= view.ViewportWidth && screen.Y >= 0 &&
                     screen.Y <= view.ViewportHeight;
        compass = inView
            ? new WorldMapCompass(screen.X, screen.Y, bearing, true)
            : new WorldMapCompass(Pin(screen.X, view.ViewportWidth, radius), Pin(screen.Y, view.ViewportHeight, radius),
                bearing, false);
        return true;
    }

    /// <summary>
    ///     The bearing of a world direction on the map: its map-plane part by the least-squares solve
    ///     <see cref="MapCoordinateSpace.TryFromWorld" /> applies to points, measured clockwise from the view's top.
    /// </summary>
    /// <param name="horizontal">The world displacement of one map unit to the right.</param>
    /// <param name="vertical">The world displacement of one map unit down.</param>
    /// <param name="direction">A unit world direction.</param>
    /// <param name="bearing">Degrees clockwise from the view's top, 0 to 360, on success; otherwise 0.</param>
    /// <returns>False when the direction has no part in the map plane.</returns>
    private static bool TryBearing(Vector3 horizontal, Vector3 vertical, Vector3 direction, out double bearing)
    {
        bearing = 0;
        var hh = Dot(horizontal, horizontal);
        var vv = Dot(vertical, vertical);
        var hv = Dot(horizontal, vertical);
        var determinant = hh * vv - hv * hv;
        var dh = Dot(direction, horizontal);
        var dv = Dot(direction, vertical);
        var x = (dh * vv - dv * hv) / determinant;
        var y = (dv * hh - dh * hv) / determinant;
        // The squared world length of the in-plane part: x horizontal + y vertical.
        var inPlane = x * x * hh + 2 * x * y * hv + y * y * vv;
        if (!double.IsFinite(inPlane) || inPlane < MinimumInPlane * MinimumInPlane)
        {
            return false;
        }

        // Screen up is map -Y; clockwise is toward map +X. A tiny negative angle (-sin pi in a heading table) rounds to
        // 360 when 360 is added: that is 0.
        var degrees = Math.Atan2(x, -y) * DegreesPerRadian;
        if (degrees < 0)
        {
            degrees += 360;
        }

        bearing = degrees >= 360 ? degrees - 360 : degrees;
        return true;
    }

    /// <summary>A coordinate outside the view, pinned inside it at the marker's radius from the edge.</summary>
    /// <param name="value">The coordinate in DIPs.</param>
    /// <param name="extent">The viewport's extent on that axis.</param>
    /// <param name="radius">The marker's radius.</param>
    /// <returns>The pinned coordinate.</returns>
    private static double Pin(double value, double extent, double radius)
    {
        var inset = Math.Min(radius, extent / 2);
        return Math.Clamp(value, inset, extent - inset);
    }

    /// <summary>A dot product of two Float32 vectors in double precision.</summary>
    /// <param name="left">The first vector.</param>
    /// <param name="right">The second vector.</param>
    /// <returns>The dot product.</returns>
    private static double Dot(Vector3 left, Vector3 right)
    {
        return (double)left.X * right.X + (double)left.Y * right.Y + (double)left.Z * right.Z;
    }
}
