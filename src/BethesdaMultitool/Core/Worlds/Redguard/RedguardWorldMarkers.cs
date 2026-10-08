using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>The markers of one Redguard world map, by layer, and the navigation routes drawn under them.</summary>
/// <param name="Entries">Start, MPMK markers, entries and exits, world entries (the entry-point layer).</param>
/// <param name="Placements">MPOB objects and other rows, MPSO statics, MPSF flats, MPSL lights, MPRP ropes.</param>
/// <param name="Navigation">WDNM nodes.</param>
/// <param name="Routes">One line per pair of WDNM nodes a route joins, either way.</param>
/// <param name="OmittedRoutes">
///     Routes not drawn: those naming a node their graph does not hold, and any past the document's shape budget.
/// </param>
internal sealed record RedguardWorldMarkerSet(
    IReadOnlyList<MapMarker> Entries,
    IReadOnlyList<MapMarker> Placements,
    IReadOnlyList<MapMarker> Navigation,
    IReadOnlyList<MapShape> Routes,
    int OmittedRoutes);

/// <summary>
///     Turns a Redguard map's RGM rows into structured map markers (<see cref="RedguardWorldLegend" />) at the positions
///     RG.EXE uses (<see cref="RedguardWorldFrame" />), and describes a marker from its row for the Inspection panel.
/// </summary>
/// <remarks>
///     <para>
///         <b>What is placed.</b> Every used MPMK slot (the one WORLD.INI's <c>start_marker</c> names, on the start world's
///         documents, in the start category instead); every MPOB row, by type; every MPSO static and MPSF flat; the MPSL
///         lights of the document's world and the second kind (world 0), or every light of an unregistered map (ISLAND
///         carries one list per world 1, 27 and 28, the day, night and sunset worlds, and a document shows its own);
///         every MPRP anchor and every WDNM node, with the routes between nodes as lines.
///     </para>
///     <para>
///         <b>Footprints.</b> An MPOB object whose mesh has an MPSZ row (its <c>+56</c> slot, the row of the mesh's clamped
///         bounding box in whole world units, 614 of 614 retail prefix rows) and whose rotation is a pure yaw (the X and Z
///         words are 0 after RG.EXE's 0x7FF mask) carries that box as its footprint, turned by the heading of the mesh's +X
///         axis under the scene's own transform (<c>RedguardSceneUnits.Object</c>), so the outline on the map and the mesh
///         in 3D turn together. Any other row is a dot.
///     </para>
/// </remarks>
internal static class RedguardWorldMarkers
{
    /// <summary>The engine's angle mask (RG.EXE FUN_00082FC2, 0x7FF of 2,048 a turn).</summary>
    private const int AngleMask = 0x7FF;

    /// <summary>Builds every marker of a level (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <param name="cancellationToken">Cancels between chunks.</param>
    /// <returns>The markers by layer.</returns>
    public static RedguardWorldMarkerSet Build(RedguardWorldLevel level, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        var map = level.Rgm;
        var entries = new List<MapMarker>();
        var placements = new List<MapMarker>();
        foreach (var marker in map.Markers)
        {
            if (!marker.IsUsed)
            {
                continue;
            }

            var start = level.StartMarker == marker.Index;
            var category = start ? RedguardWorldLegend.Start : RedguardWorldLegend.Marker;
            var label = start
                ? string.Create(CultureInfo.InvariantCulture, $"Start (WORLD.INI start_marker {marker.Index})")
                : string.Create(CultureInfo.InvariantCulture, $"Marker {marker.Index}");
            entries.Add(new MapMarker(RedguardWorldLegend.Element(category, marker.Index),
                RedguardWorldFrame.FromWorld(marker.Position), label, category));
        }

        cancellationToken.ThrowIfCancellationRequested();
        foreach (var row in map.Placements)
        {
            var category = Category(row);
            var marker = ObjectMarker(map, row, category);
            if (category is RedguardWorldLegend.Entrance or RedguardWorldLegend.WorldEntry)
            {
                entries.Add(marker);
            }
            else
            {
                placements.Add(marker);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        foreach (var row in map.StaticMeshes)
        {
            placements.Add(new MapMarker(RedguardWorldLegend.Element(RedguardWorldLegend.Static, row.Index),
                RedguardWorldFrame.FromWorld(row.Position), row.MeshName, RedguardWorldLegend.Static));
        }

        foreach (var row in map.Flats)
        {
            placements.Add(new MapMarker(RedguardWorldLegend.Element(RedguardWorldLegend.Flat, row.Index),
                RedguardWorldFrame.FromWorld(row.Position), TextureLabel(row), RedguardWorldLegend.Flat));
        }

        foreach (var row in map.Lights)
        {
            if (!Shows(level, row))
            {
                continue;
            }

            var label = row.WorldIndex == 0
                ? string.Create(CultureInfo.InvariantCulture, $"Light, radius {row.Radius}")
                : string.Create(CultureInfo.InvariantCulture, $"Light, radius {row.Radius}, world {row.WorldIndex}");
            placements.Add(new MapMarker(RedguardWorldLegend.Element(RedguardWorldLegend.Light, row.Index),
                RedguardWorldFrame.FromWorld(row.Position), label, RedguardWorldLegend.Light));
        }

        foreach (var row in map.Ropes)
        {
            placements.Add(new MapMarker(RedguardWorldLegend.Element(RedguardWorldLegend.Rope, row.Index),
                RedguardWorldFrame.FromNative(row.Anchor),
                string.Create(CultureInfo.InvariantCulture, $"Rope, {row.LinkCount} x {row.LinkMeshName}"),
                RedguardWorldLegend.Rope));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (navigation, routes, omitted) = Navigation(map, cancellationToken);
        return new RedguardWorldMarkerSet(entries, placements, navigation, routes, omitted);
    }

    /// <summary>The legend category of an MPOB row, by its type word and, for type 2, its name.</summary>
    /// <param name="row">The row.</param>
    /// <returns>The legend ordinal.</returns>
    public static int Category(RedguardRgmPlacement row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Type switch
        {
            1 or 257 => RedguardWorldLegend.Object,
            2 => row.IsEntryOrExit ? RedguardWorldLegend.Entrance : RedguardWorldLegend.PointMarker,
            3 => RedguardWorldLegend.Emitter,
            4 => RedguardWorldLegend.LightObject,
            6 => RedguardWorldLegend.WorldEntry,
            _ => RedguardWorldLegend.OtherObject
        };
    }

    /// <summary>Whether a document shows a light: its own world's list and the second kind, or every light when unregistered.</summary>
    /// <param name="level">The level.</param>
    /// <param name="row">The MPSL row.</param>
    /// <returns>True when the map places the light's marker.</returns>
    public static bool Shows(RedguardWorldLevel level, RedguardRgmLight row)
    {
        ArgumentNullException.ThrowIfNull(level);
        return level.World is not { } world || row.WorldIndex == 0 || row.WorldIndex == world.Index;
    }

    /// <summary>
    ///     The footprint and heading of an MPOB object (see the type remarks), or null for a row without an MPSZ box or with
    ///     a rotation other than a yaw.
    /// </summary>
    /// <param name="map">The parsed map.</param>
    /// <param name="row">The MPOB row.</param>
    /// <returns>The footprint and the heading in radians from map +X toward map +Y, or null.</returns>
    public static (MapMarkerFootprint Footprint, double Heading)? Footprint(RedguardRgmFile map, RedguardRgmPlacement row)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(row);
        if (!row.HasMesh || row.MeshSlot < 0 || row.MeshSlot >= map.MeshSizes.Count ||
            (row.Rotation.X & AngleMask) != 0 || (row.Rotation.Z & AngleMask) != 0)
        {
            return null;
        }

        // The box is in the mesh's native axes (+X right, +Y down, +Z forward); the map's local axes are +X and -Z.
        var size = map.MeshSizes[row.MeshSlot];
        double left = -size.NegativeHalfExtent.X, right = size.PositiveHalfExtent.X;
        double top = -size.PositiveHalfExtent.Z, bottom = size.NegativeHalfExtent.Z;
        if (right < left || bottom < top || (right - left <= 0 && bottom - top <= 0))
        {
            return null;
        }

        var axis = Vector3.TransformNormal(Vector3.UnitX, RedguardSceneUnits.Object(row));
        return (new MapMarkerFootprint(left, top, right, bottom), Math.Atan2(axis.Z, axis.X));
    }

    /// <summary>A flat's texture, as TEXTURE.nnn and record.</summary>
    /// <param name="row">The MPSF row.</param>
    /// <returns>The label.</returns>
    public static string TextureLabel(RedguardRgmFlat row)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"TEXTURE.{row.TextureArchive:D3} record {row.TextureRecord}");
    }

    private static MapMarker ObjectMarker(RedguardRgmFile map, RedguardRgmPlacement row, int category)
    {
        var position = RedguardWorldFrame.FromObject(row.Position);
        var id = RedguardWorldLegend.Element(category, row.Index);
        var label = category switch
        {
            RedguardWorldLegend.WorldEntry => string.Create(CultureInfo.InvariantCulture,
                $"{row.ObjectName} (world {row.WorldIndex})"),
            RedguardWorldLegend.Emitter => "Emitter " + row.ObjectName,
            RedguardWorldLegend.LightObject => string.Create(CultureInfo.InvariantCulture,
                $"Light {row.ObjectName}, radius {row.LightRadius}"),
            _ => row.HasMesh && row.MeshName.Length > 0 ? row.ObjectName + " (" + row.MeshName + ")" : row.ObjectName
        };
        if (category == RedguardWorldLegend.Object && Footprint(map, row) is { } shape)
        {
            return new MapMarker(id, position, label, category, shape.Heading, shape.Footprint);
        }

        return new MapMarker(id, position, label, category);
    }

    private static (List<MapMarker> Nodes, List<MapShape> Routes, int Omitted) Navigation(RedguardRgmFile map,
        CancellationToken cancellationToken)
    {
        var nodes = new List<MapMarker>();
        var routes = new List<MapShape>();
        var omitted = 0;
        var swatch = RedguardWorldLegend.Legend.Categories[RedguardWorldLegend.NavigationNode].Color;
        var stroke = swatch with { W = 0.55f };
        for (var g = 0; g < map.NavigationMaps.Count; g++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var graph = map.NavigationMaps[g];
            var drawn = new HashSet<(int, int)>();
            for (var n = 0; n < graph.Nodes.Count; n++)
            {
                var node = graph.Nodes[n];
                var point = RedguardWorldFrame.FromWorld(node.X, node.Z);
                nodes.Add(new MapMarker(RedguardWorldLegend.NavigationElement(g, n), point,
                    string.Create(CultureInfo.InvariantCulture, $"Node {g}:{n}"), RedguardWorldLegend.NavigationNode));
                foreach (var route in node.Routes)
                {
                    var target = (int)route.TargetNode;
                    if (target >= graph.Nodes.Count)
                    {
                        omitted++;
                        continue;
                    }

                    if (target == n || !drawn.Add((Math.Min(n, target), Math.Max(n, target))))
                    {
                        continue;
                    }

                    if (routes.Count >= MapLimits.MaximumShapes)
                    {
                        omitted++;
                        continue;
                    }

                    var other = graph.Nodes[target];
                    routes.Add(new MapShape(MapShapeKind.Polyline,
                        [point, RedguardWorldFrame.FromWorld(other.X, other.Z)], stroke));
                }
            }
        }

        return (nodes, routes, omitted);
    }
}
