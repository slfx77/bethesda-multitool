using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     Where a zone's scene opens: the cell, whether its ceiling clears the eye, the feet height and the map point.
/// </summary>
/// <param name="Column">The cell column.</param>
/// <param name="Row">The cell row.</param>
/// <param name="ClearsEye">Whether the cell's lowest ceiling corner clears its highest floor corner by the eye height.</param>
/// <param name="Feet">The cell's highest floor corner, in mesh units (raw 8.8 tiles).</param>
internal readonly record struct ShadowkeyWorldStart(int Column, int Row, bool ClearsEye, double Feet)
{
    /// <summary>The map point at the cell's center.</summary>
    public MapPoint Position => ShadowkeyWorldFrame.FromTile(Column + 0.5, Row + 0.5);

    /// <summary>A short description for the Inspection panel.</summary>
    public string Describe()
    {
        return ClearsEye
            ? string.Create(CultureInfo.InvariantCulture,
                $"cell {Column}, {Row}: the open cell nearest the grid's center whose ceiling clears the eye (no start is read from the zone)")
            : string.Create(CultureInfo.InvariantCulture,
                $"cell {Column}, {Row}: the open cell nearest the grid's center (no start is read from the zone, and no open cell's ceiling clears the eye)");
    }
}

/// <summary>A Shadowkey zone's scene, the zone it was built from and where it opens.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Zone">The zone.</param>
/// <param name="Start">The start the pose was taken from.</param>
internal sealed record ShadowkeyWorldSceneResult(WorldSceneDocument Document, ShadowkeyWorldZone Zone,
    ShadowkeyWorldStart Start);

/// <summary>
///     Builds the scene document of one Shadowkey zone: its frame (shared with its map), one instance of the zone's composed
///     geometry, the start pose and the black frame clear. The geometry is the <c>ModelDocument</c> the zone reader
///     composes (<see cref="ShadowkeyZoneModelReader" />, <c>bmt.shadowkey.zone</c>: the terrain of the one face rule, the
///     sky and every resident placement), which the content provider loads by the instance's model key, the zone's
///     identity, when a view first needs it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="ShadowkeyWorldFrame" />: the zone reader's document frame (mesh units, +Z up), so the one
///         instance is placed with the identity transform. Units: the reader's own, <see cref="ShadowkeyModelUnits.Units" />
///         (1/512 m per mesh unit, Assumed, RE-6).
///     </para>
///     <para>
///         <b>Start.</b> The zone's <c>.ent</c> id-1 rows hold the start pose InitLevel writes into the camera
///         (0x10025C64; what gates that write, [sp+0xCC], is Open), and the zone scripts call <c>SetCameraStart</c> per
///         arrival; the scene does not open there yet (the script-state package), so it opens at a documented
///         presentation choice: the open
///         cell nearest the grid's center ((W - 1) / 2, (H - 1) / 2), ties to the lower row and then the lower column, whose
///         lowest ceiling corner clears its highest floor corner by the eye height; else the nearest open cell; else the
///         grid's center. The eye stands an eye height above the cell's highest floor corner at the cell's center and faces
///         the map's top (document +Y), also a presentation default.
///     </para>
///     <para>
///         <b>Walk.</b> No document collision: no walk rule of <c>6r51.app</c> has been read (RE-6), so the shared presenter
///         walks on the shown geometry (the terrain's floors, walls and ceiling undersides, the roofs and sky lids at
///         ceiling height where the old full ceilings were, and the placed meshes, drawn as <c>6r51.app</c> composes them
///         since 2026-10-27: a door leaf now hangs in its doorway, 375 of 380 thin doors, so the walk is blocked at the
///         doors the game opens by script; whether doors stay colliders is an owner call). No walk metric has
///         been read either, so <c>MotionOptions</c> stays null and the shared defaults apply at the document's unit scale
///         (the World tab's 112-unit, 1.6 m eye: about 819 mesh units, 3.2 tiles, under the 4-tile standard room height);
///         the start pose uses the same eye height (<see cref="WorldSceneCameraPlan.CreateMotionOptions" />).
///     </para>
///     <para>
///         <b>Bounds.</b> The grid, every open cell's floor and ceiling corners and every placement position, widened on
///         every side by <see cref="PlacedReach" />: approximate, for framing and the far plane only.
///     </para>
///     <para>
///         Not placed in the document: the <c>.zon</c> triggers and <c>.pth</c> paths (map markers; the cut-2 marker contract
///         has not landed) and the zone's light and fog tables (the reader keeps them as native state).
///     </para>
///     <para>
///         <b>Background</b> (2026-10-22, docs/formats/classic-frame-clears-20261022.md section 3). The document's screen
///         background is black (<see cref="FrameClear" />), behind the zone reader's sky node. 6r51.app draws the zone's
///         <c>.zsk</c> sky instead of clearing when the zone has one (0x10016CB8..0x10016D4C: the sky drawer 0x10057890,
///         else 36,608 words of the frame set to this[0x630] | 0x7FFF0000); this[0x630] is 0 (its one store, the
///         constructor at 0x10010150), and the present pass 0x1005DFE0 shows it through the zone's <c>.zlu</c>, whose
///         entry 0 is 0 in all 21 retail zones, so the no-sky clear is black. The 12 outdoor skies close around the eye, so
///         nothing of the clear shows there; the 9 interior skies are caps around the eye that leave part of the directions
///         uncovered (their share under the sky placement read 2026-10-27, scale 2 and lifted 270, is not re-measured:
///         Open; it was 3.5 to 4.7% under the former placement), and where they do not reach the game keeps the previous
///         frame, which has no faithful stand-in: BMT draws it black (a stated approximation).
///     </para>
/// </remarks>
internal static class ShadowkeyWorldSceneBuilder
{
    /// <summary>The Inspection panel's description of <see cref="FrameClear" />.</summary>
    public const string FrameClearSummary =
        "black, 6r51.app's no-sky clear (0x10016CB8..0x10016D4C: this[0x630], 0 from the constructor at 0x10010150, " +
        "shown through the zone's .zlu, whose entry 0 is 0 in all 21 retail zones); the game draws the zone's .zsk sky " +
        "instead of clearing, which closes around the eye outdoors; where an interior's sky cap does not reach, the game " +
        "keeps the previous frame, which BMT draws as this black (a stated approximation)";

    /// <summary>
    ///     The margin the bounds keep around placement positions, which are origins, not extents: 8,192 mesh units (32
    ///     tiles). Measured: the farthest any retail placed vertex reaches from its placement is 5,763 units (lakvan, a
    ///     mesh scaled 29 times; <c>extent_census.py</c>).
    /// </summary>
    public const float PlacedReach = 8_192f;

    /// <summary>The frame clear every zone's scene declares: black (see the type remarks).</summary>
    public static ClassicSolidScreenBackground FrameClear { get; } = new(0, 0, 0, FrameClearSummary);

    /// <summary>Builds the scene of a zone.</summary>
    /// <param name="zone">The zone, which shows a scene.</param>
    /// <param name="content">The provider that resolves the instance's model key.</param>
    /// <returns>The scene and its start.</returns>
    /// <exception cref="ArgumentException">The zone shows no map.</exception>
    public static ShadowkeyWorldSceneResult Build(ShadowkeyWorldZone zone, IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(content);
        if (zone.Map is not { } map || zone.Prototypes is not { } prototypes)
        {
            throw new ArgumentException("The zone shows no scene: " + zone.Refusal, nameof(zone));
        }

        var coordinates = ShadowkeyWorldFrame.Coordinates(zone.Key);
        var up = ShadowkeyWorldFrame.WorldUp;
        var bounds = Bounds(zone, map, prototypes);
        var eyeHeight = WorldSceneCameraPlan.CreateMotionOptions(
            new WorldSceneDocument(coordinates, up, ShadowkeyModelUnits.Units, bounds), up).EyeHeight;
        var start = Start(map, prototypes, eyeHeight);
        var geometry = new WorldSceneInstance(ShadowkeyWorldLegend.GeometryElement, ShadowkeyWorldIds.Zone(zone.Key),
            Matrix4x4.Identity);
        var document = new WorldSceneDocument(coordinates, up, ShadowkeyModelUnits.Units, bounds)
        {
            Instances = [geometry],
            StartPose = StartPose(start, eyeHeight),
            Content = content,
            ScreenBackground = FrameClear
        };
        return new ShadowkeyWorldSceneResult(document, zone, start);
    }

    /// <summary>Where a zone's scene opens (see the type remarks).</summary>
    /// <param name="map">The grid.</param>
    /// <param name="prototypes">The grid's prototypes.</param>
    /// <param name="eyeHeight">The eye height in mesh units.</param>
    /// <returns>The start.</returns>
    public static ShadowkeyWorldStart Start(ShadowkeyZoneMap map, ShadowkeyCellPrototypes prototypes,
        float eyeHeight)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(prototypes);
        var centerColumn = (map.Width - 1) / 2.0;
        var centerRow = (map.Height - 1) / 2.0;
        ShadowkeyWorldStart? clearing = null, nearest = null;
        double clearingDistance = double.PositiveInfinity, nearestDistance = double.PositiveInfinity;
        for (var row = 0; row < map.Height; row++)
        {
            for (var column = 0; column < map.Width; column++)
            {
                var cell = map.Cell(column, row);
                if (cell.IsBlocked)
                {
                    continue;
                }

                var prototype = prototypes.Records[cell.PrototypeIndex];
                var floor = prototype.FloorCorners.Max();
                var ceiling = prototype.CeilingCorners.Min();
                var distance = (column - centerColumn) * (column - centerColumn) +
                               (row - centerRow) * (row - centerRow);
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = new ShadowkeyWorldStart(column, row, false, floor);
                }

                if (ceiling - floor >= eyeHeight && distance < clearingDistance)
                {
                    clearingDistance = distance;
                    clearing = new ShadowkeyWorldStart(column, row, true, floor);
                }
            }
        }

        return clearing ?? nearest ?? new ShadowkeyWorldStart(map.Width / 2, map.Height / 2, false, 0);
    }

    /// <summary>The start pose: an eye height above the start's feet at the cell's center, facing the map's top.</summary>
    /// <param name="start">The start.</param>
    /// <param name="eyeHeight">The eye height in mesh units.</param>
    /// <returns>The pose.</returns>
    public static CameraPose StartPose(ShadowkeyWorldStart start, float eyeHeight)
    {
        var position = ShadowkeyWorldFrame.ToDocument(start.Position, start.Feet) +
                       ShadowkeyWorldFrame.WorldUp * eyeHeight;
        return new CameraPose(position, ShadowkeyWorldFrame.MapUp, ShadowkeyWorldFrame.WorldUp);
    }

    /// <summary>The scene's bounds (see the type remarks), in document units.</summary>
    /// <param name="zone">The zone.</param>
    /// <param name="map">The zone's grid.</param>
    /// <param name="prototypes">The grid's prototypes.</param>
    /// <returns>The bounds.</returns>
    public static Bounds3 Bounds(ShadowkeyWorldZone zone, ShadowkeyZoneMap map, ShadowkeyCellPrototypes prototypes)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(prototypes);
        float low = float.PositiveInfinity, high = float.NegativeInfinity;
        foreach (var cell in map.Cells)
        {
            if (cell.IsBlocked)
            {
                continue;
            }

            var prototype = prototypes.Records[cell.PrototypeIndex];
            low = Math.Min(low, Math.Min(prototype.FloorCorners.Min(), prototype.CeilingCorners.Min()));
            high = Math.Max(high, Math.Max(prototype.FloorCorners.Max(), prototype.CeilingCorners.Max()));
        }

        if (!float.IsFinite(low))
        {
            low = 0;
            high = 0;
        }

        var minimum = new Vector3(0, 0, low);
        var maximum = new Vector3((float)map.Width * ShadowkeyWorldFrame.UnitsPerTile,
            (float)map.Height * ShadowkeyWorldFrame.UnitsPerTile, high);
        foreach (var row in zone.Placements)
        {
            var position = new Vector3(row.RawX, row.RawY, row.RawZ);
            minimum = Vector3.Min(minimum, position);
            maximum = Vector3.Max(maximum, position);
        }

        var margin = new Vector3(PlacedReach);
        return new Bounds3(minimum - margin, maximum + margin);
    }
}
