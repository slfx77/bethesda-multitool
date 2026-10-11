using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>The markers of one Battlespire level map, by layer.</summary>
/// <param name="Markers">The FLADs GAME.EXE turns into markers, each in its kind's category.</param>
/// <param name="Flats">The FLADs GAME.EXE draws.</param>
/// <param name="Placements">The OBJD mesh placements and the LITD lights.</param>
internal sealed record BattlespireWorldMarkerSet(
    IReadOnlyList<MapMarker> Markers,
    IReadOnlyList<MapMarker> Flats,
    IReadOnlyList<MapMarker> Placements);

/// <summary>
///     Turns a level's rows into structured map markers (<see cref="BattlespireWorldLegend" />) at their POSI
///     (<see cref="BattlespireWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>What is placed.</b> Every FLAD, as a marker of its kind when GAME.EXE's loader turns it into one
///         (<see cref="Bs6FlatRules.MarkerRuleOf" />), labeled with its FILN (the marker the loader leaves at [0x3C338C],
///         where LoadMap starts the player, with <see cref="FirstStartSuffix" /> when it is the first <c>start</c> marker and
///         <see cref="RecordStartSuffix" /> when a STRU record of kind 0x65 names it, <see cref="Bs6StartMarker" />), else as
///         a drawn flat labeled with its FILN; every OBJD,
///         labeled with the LFIL name its IDFI indexes (or the IDFI when it indexes outside the mesh list); every LITD, labeled
///         with its brightness and radius. A FLAD that names no sprite is neither drawn nor a marker and is not placed
///         (the scene reader keeps it as a native row; no retail FLAD lacks a name).
///     </para>
///     <para>
///         <b>No footprints.</b> A placement's extent is its mesh's, which only the 3D read knows; the map's floor plan
///         (<see cref="BattlespireWorldPlanRaster" />) draws the meshes themselves. A light's RADI is not drawn as an extent
///         either: that LITD's BRIT and RADI are GAME.EXE's light intensity and radius is not verified (lighting doc section
///         8), and the radius is given in the label and the Inspection panel only.
///     </para>
/// </remarks>
internal static class BattlespireWorldMarkers
{
    /// <summary>The label suffix of the first start marker when GAME.EXE's loader keeps it.</summary>
    public const string FirstStartSuffix = " (first)";

    /// <summary>The label suffix of a FLAD a STRU record of kind 0x65 makes the start, over the first start marker.</summary>
    public const string RecordStartSuffix = " (start, STRU 0x65)";

    /// <summary>The marker kind whose first FLAD the loader keeps (<see cref="Bs6FlatRules.MarkerRules" />).</summary>
    public const string StartKind = "start";

    /// <summary>Builds every marker of a level (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <param name="cancellationToken">Cancels between groups.</param>
    /// <returns>The markers by layer.</returns>
    public static BattlespireWorldMarkerSet Build(BattlespireWorldLevel level, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        var file = level.File;
        var markers = new List<MapMarker>();
        var flats = new List<MapMarker>();
        var placements = new List<MapMarker>(file.Objects.Count + file.Lights.Count);
        var start = level.StartMarker;
        for (var k = 0; k < file.Flats.Count; k++)
        {
            var flat = file.Flats[k];
            var point = BattlespireWorldFrame.FromPosition(flat.Position);
            if (level.FlatRules[k] is { } rule)
            {
                var category = BattlespireWorldLegend.MarkerCategory(rule);
                var label = flat.FileName;
                if (start is { } kept && k == kept.FlatOrdinal)
                {
                    label += kept.IsFirstStart ? FirstStartSuffix : RecordStartSuffix;
                }

                markers.Add(new MapMarker(BattlespireWorldLegend.Element(category, k), point, label, category));
            }
            else if (flat.FileName.Length > 0)
            {
                flats.Add(new MapMarker(BattlespireWorldLegend.Element(BattlespireWorldLegend.DrawnFlat, k), point,
                    flat.FileName, BattlespireWorldLegend.DrawnFlat));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        for (var k = 0; k < file.Objects.Count; k++)
        {
            var placed = file.Objects[k];
            placements.Add(new MapMarker(BattlespireWorldLegend.Element(BattlespireWorldLegend.Placement, k),
                BattlespireWorldFrame.FromPosition(placed.Position), PlacementLabel(file, placed),
                BattlespireWorldLegend.Placement));
        }

        cancellationToken.ThrowIfCancellationRequested();
        for (var k = 0; k < file.Lights.Count; k++)
        {
            var light = file.Lights[k];
            placements.Add(new MapMarker(BattlespireWorldLegend.Element(BattlespireWorldLegend.Light, k),
                BattlespireWorldFrame.FromPosition(light.Position), LightLabel(light), BattlespireWorldLegend.Light));
        }

        return new BattlespireWorldMarkerSet(markers, flats, placements);
    }

    /// <summary>The mesh an OBJD places: its LFIL name, or its IDFI when that indexes outside the mesh list.</summary>
    /// <param name="file">The level.</param>
    /// <param name="placed">The placement.</param>
    /// <returns>The label.</returns>
    public static string PlacementLabel(Bs6File file, Bs6Object placed)
    {
        ArgumentNullException.ThrowIfNull(file);
        return placed.MeshIndex >= 0 && placed.MeshIndex < file.MeshNames.Count
            ? file.MeshNames[placed.MeshIndex]
            : string.Create(CultureInfo.InvariantCulture,
                $"IDFI {placed.MeshIndex} (outside the {file.MeshNames.Count}-name mesh list)");
    }

    /// <summary>A light's label: its brightness and radius as LITD stores them.</summary>
    /// <param name="light">The light.</param>
    /// <returns>The label.</returns>
    public static string LightLabel(Bs6Light light)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"Light, brightness {light.Brightness}, radius {light.Radius}");
    }
}
