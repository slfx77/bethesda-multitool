using BethesdaMultitool.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>One position an RGM places something at, in the world frame (<see cref="RedguardWorldFrame" />).</summary>
/// <param name="Point">The map point.</param>
/// <param name="Height">The height in world units, positive up.</param>
internal readonly record struct RedguardWorldPosition(MapPoint Point, double Height);

/// <summary>
///     Where an RGM places things: every MPOB row (where RG.EXE draws it), MPSO static, MPSF flat, MPSL light (every
///     world's), used MPMK marker, MPRP anchor and WDNM node, each in its own unit (<see cref="RedguardWorldFrame" />), and
///     the extents the map's framing and the scene's bounds are taken from.
/// </summary>
internal static class RedguardWorldExtent
{
    /// <summary>Every position the map places something at, in chunk order (MPOB, MPSO, MPSF, MPSL, MPMK, MPRP, WDNM).</summary>
    /// <param name="map">The parsed map.</param>
    /// <returns>The positions.</returns>
    public static IEnumerable<RedguardWorldPosition> Positions(RedguardRgmFile map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return EnumeratePositions(map);
    }

    private static IEnumerable<RedguardWorldPosition> EnumeratePositions(RedguardRgmFile map)
    {
        foreach (var row in map.Placements)
        {
            yield return new RedguardWorldPosition(RedguardWorldFrame.FromObject(row.Position),
                RedguardWorldFrame.ObjectHeight(row.Position));
        }

        foreach (var row in map.StaticMeshes)
        {
            yield return World(row.Position);
        }

        foreach (var row in map.Flats)
        {
            yield return World(row.Position);
        }

        foreach (var row in map.Lights)
        {
            yield return World(row.Position);
        }

        foreach (var row in map.Markers)
        {
            if (row.IsUsed)
            {
                yield return World(row.Position);
            }
        }

        foreach (var row in map.Ropes)
        {
            yield return new RedguardWorldPosition(RedguardWorldFrame.FromNative(row.Anchor),
                -row.Anchor.Y / (double)RedguardWorldFrame.NativeUnitsPerWorldUnit);
        }

        foreach (var graph in map.NavigationMaps)
        {
            foreach (var node in graph.Nodes)
            {
                yield return new RedguardWorldPosition(RedguardWorldFrame.FromWorld(node.X, node.Z), -node.Y);
            }
        }
    }

    /// <summary>
    ///     The map rectangle the map's positions span, widened on every side by a twentieth of its larger extent and at
    ///     least one WLD cell (256 world units): the rectangle an entry frames when it opens. Null for a map that places
    ///     nothing.
    /// </summary>
    /// <param name="map">The parsed map.</param>
    /// <returns>The rectangle, or null.</returns>
    public static MapRectangle? Content(RedguardRgmFile map)
    {
        ArgumentNullException.ThrowIfNull(map);
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        foreach (var position in Positions(map))
        {
            minX = Math.Min(minX, position.Point.X);
            minY = Math.Min(minY, position.Point.Y);
            maxX = Math.Max(maxX, position.Point.X);
            maxY = Math.Max(maxY, position.Point.Y);
        }

        if (!double.IsFinite(minX))
        {
            return null;
        }

        var margin = Math.Max(RedguardWorldFrame.CellSize, Math.Max(maxX - minX, maxY - minY) / 20);
        return new MapRectangle(minX - margin, minY - margin, maxX - minX + 2 * margin, maxY - minY + 2 * margin);
    }

    /// <summary>
    ///     The largest total extent an MPSZ row records (a mesh's clamped bounding size in whole world units), at least one
    ///     WLD cell: the margin the scene's bounds keep around the placement positions, which are origins, not extents.
    /// </summary>
    /// <param name="map">The parsed map.</param>
    /// <returns>The margin in world units.</returns>
    public static double MeshMargin(RedguardRgmFile map)
    {
        ArgumentNullException.ThrowIfNull(map);
        double largest = RedguardWorldFrame.CellSize;
        foreach (var row in map.MeshSizes)
        {
            largest = Math.Max(largest, Math.Max(row.Extent.X, Math.Max(row.Extent.Y, row.Extent.Z)));
        }

        return largest;
    }

    private static RedguardWorldPosition World(RedguardRgmVector position)
    {
        return new RedguardWorldPosition(RedguardWorldFrame.FromWorld(position), -position.Y);
    }
}
