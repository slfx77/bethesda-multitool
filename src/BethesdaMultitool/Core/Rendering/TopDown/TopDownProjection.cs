using System.Numerics;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     How a top view projects the 3D world onto its map: a world point's map point, the affine form of
///     <see cref="MapCoordinateSpace.TryFromWorld" /> computed once, and its height along the world's up axis (textured 2D
///     maps design, section 3.2).
/// </summary>
/// <remarks>
///     <para>
///         Pixels, markers and the 2D/3D focus share this one transform: a focus crosses only between spaces for which
///         <see cref="MapCoordinateSpace.HasSameFrame" /> holds, and the projection is that space's own mapping, so a painted
///         surface lies under the marker and the 3D point of the same world position. For Arena it is map (x, y) = document
///         (X, Z), height Y (<c>ArenaWorldFrame</c>).
///     </para>
///     <para>
///         <see cref="MapCoordinateSpace.TryFromWorld" /> solves the 2 x 2 normal equations of the map axes per point; the
///         solution is linear in the point, so it is precomputed here as two coefficient vectors over the point's offset from
///         the space's origin. Everything is evaluated in double precision; the two forms agree to rounding.
///     </para>
/// </remarks>
internal sealed class TopDownProjection
{
    private readonly double _originX;
    private readonly double _originY;
    private readonly double _originZ;
    private readonly double _horizontalX;
    private readonly double _horizontalY;
    private readonly double _horizontalZ;
    private readonly double _verticalX;
    private readonly double _verticalY;
    private readonly double _verticalZ;
    private readonly double _upX;
    private readonly double _upY;
    private readonly double _upZ;

    private TopDownProjection(Vector3 origin, (double X, double Y, double Z) horizontal,
        (double X, double Y, double Z) vertical, (double X, double Y, double Z) up)
    {
        _originX = origin.X;
        _originY = origin.Y;
        _originZ = origin.Z;
        (_horizontalX, _horizontalY, _horizontalZ) = horizontal;
        (_verticalX, _verticalY, _verticalZ) = vertical;
        (_upX, _upY, _upZ) = up;
    }

    /// <summary>The unit up direction heights are measured along, in document coordinates.</summary>
    public Vector3 Up => new((float)_upX, (float)_upY, (float)_upZ);

    /// <summary>The unit up direction in double precision.</summary>
    public (double X, double Y, double Z) UpDirection => (_upX, _upY, _upZ);

    /// <summary>The projection of a map's coordinate space with the world's up axis.</summary>
    /// <param name="coordinates">The map's coordinate space; it must carry a world mapping.</param>
    /// <param name="worldUp">The world's up direction (<c>WorldSceneDocument.WorldUp</c>); normalized here.</param>
    /// <returns>The projection.</returns>
    /// <exception cref="ArgumentException">The space has no world mapping, or the up direction is zero or not finite.</exception>
    public static TopDownProjection FromCoordinates(MapCoordinateSpace coordinates, Vector3 worldUp)
    {
        ArgumentNullException.ThrowIfNull(coordinates);
        if (coordinates.WorldOrigin is not { } origin || coordinates.HorizontalAxis is not { } horizontal ||
            coordinates.VerticalAxis is not { } vertical)
        {
            throw new ArgumentException("A top view needs a map coordinate space with a world mapping.",
                nameof(coordinates));
        }

        var hh = Dot(horizontal, horizontal);
        var vv = Dot(vertical, vertical);
        var hv = Dot(horizontal, vertical);
        var determinant = hh * vv - hv * hv;
        if (!(determinant > 0) || !double.IsFinite(determinant))
        {
            throw new ArgumentException("The map axes must be nonzero and independent.", nameof(coordinates));
        }

        // x = (d.h vv - d.v hv) / det and y = (d.v hh - d.h hv) / det, d the offset from the origin.
        var xCoefficients = ((horizontal.X * vv - vertical.X * hv) / determinant,
            (horizontal.Y * vv - vertical.Y * hv) / determinant, (horizontal.Z * vv - vertical.Z * hv) / determinant);
        var yCoefficients = ((vertical.X * hh - horizontal.X * hv) / determinant,
            (vertical.Y * hh - horizontal.Y * hv) / determinant, (vertical.Z * hh - horizontal.Z * hv) / determinant);
        var length = Math.Sqrt((double)worldUp.X * worldUp.X + (double)worldUp.Y * worldUp.Y +
                               (double)worldUp.Z * worldUp.Z);
        if (!(length > 0) || !double.IsFinite(length))
        {
            throw new ArgumentException("World up must be a finite nonzero direction.", nameof(worldUp));
        }

        return new TopDownProjection(origin, xCoefficients, yCoefficients,
            (worldUp.X / length, worldUp.Y / length, worldUp.Z / length));
    }

    /// <summary>The map point of a world position.</summary>
    /// <param name="world">The position in document coordinates.</param>
    /// <returns>The map point.</returns>
    public MapPoint ToMap(Vector3 world)
    {
        var dx = world.X - _originX;
        var dy = world.Y - _originY;
        var dz = world.Z - _originZ;
        return new MapPoint(dx * _horizontalX + dy * _horizontalY + dz * _horizontalZ,
            dx * _verticalX + dy * _verticalY + dz * _verticalZ);
    }

    /// <summary>The height of a world position: its component along the unit up direction.</summary>
    /// <param name="world">The position in document coordinates.</param>
    /// <returns>The height in document units.</returns>
    public double Height(Vector3 world)
    {
        return world.X * _upX + world.Y * _upY + world.Z * _upZ;
    }

    private static double Dot(Vector3 left, Vector3 right)
    {
        return (double)left.X * right.X + (double)left.Y * right.Y + (double)left.Z * right.Z;
    }
}
