using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>Where a zone's start pose comes from.</summary>
internal enum ShadowkeyStartKind
{
    /// <summary>The zone's last <c>.ent</c> row with entity id 1, as InitLevel places the camera (every retail zone).</summary>
    EntityRecord,

    /// <summary>A zone with no id-1 row (no retail zone): BMT's grid rule, a presentation choice.</summary>
    GridFallback
}

/// <summary>
///     Where a zone's scene opens: the start row (or the grid rule's cell), the feet, the angles and the cell under the
///     feet.
/// </summary>
/// <param name="Kind">Where the pose comes from.</param>
/// <param name="Column">The cell column under the feet.</param>
/// <param name="Row">The cell row under the feet.</param>
/// <param name="ClearsEye">
///     An <see cref="ShadowkeyStartKind.EntityRecord" /> start: the eye (feet + 650) lies between the cell's highest floor
///     corner and its lowest ceiling corner. The grid rule: the cell's lowest ceiling corner clears its highest floor corner
///     by the eye height.
/// </param>
/// <param name="Feet">The feet height in mesh units: the row's z (s16), or the grid cell's highest floor corner.</param>
internal readonly record struct ShadowkeyWorldStart(ShadowkeyStartKind Kind, int Column, int Row, bool ClearsEye,
    double Feet)
{
    /// <summary>The <c>.ent</c> row of an <see cref="ShadowkeyStartKind.EntityRecord" /> start, else null.</summary>
    public int? EntityRow { get; init; }

    /// <summary>The earlier id-1 rows the winning row supersedes (InitLevel's loop continues, so the last wins).</summary>
    public IReadOnlyList<int> SupersededRows { get; init; } = [];

    /// <summary>The raw 24.8 x of the feet (the row's rec+0).</summary>
    public int RawX { get; init; }

    /// <summary>The raw 24.8 y of the feet (rec+4).</summary>
    public int RawY { get; init; }

    /// <summary>The yaw (Angle2, rec+0x14, the camera's +0xB6), a binary angle 65,536 a turn.</summary>
    public int Yaw { get; init; }

    /// <summary>The pitch (Angle1, rec+0x10, +0xA8): reported, not applied (its sense is not established).</summary>
    public int Pitch { get; init; }

    /// <summary>The roll (Angle0, rec+0x0C, +0xB2): reported, not applied.</summary>
    public int Roll { get; init; }

    /// <summary>The eye height in mesh units: the feet plus <see cref="ShadowkeyWalkMotion.EyeHeight" />.</summary>
    public double Eye => Feet + ShadowkeyWalkMotion.EyeHeight;

    /// <summary>The map point of the feet: the row's raw position, or the grid cell's center.</summary>
    public MapPoint Position => Kind == ShadowkeyStartKind.EntityRecord
        ? ShadowkeyWorldFrame.FromRaw(RawX, RawY)
        : ShadowkeyWorldFrame.FromTile(Column + 0.5, Row + 0.5);

    /// <summary>The forward direction in the document: (sin a, cos a, 0) for a row (R13), the map's top for the grid rule.</summary>
    public Vector3 Forward
    {
        get
        {
            if (Kind != ShadowkeyStartKind.EntityRecord)
            {
                return ShadowkeyWorldFrame.MapUp;
            }

            var angle = Math.Tau * Yaw / ShadowkeyModelUnits.AngleUnitsPerTurn;
            return new Vector3((float)Math.Sin(angle), (float)Math.Cos(angle), 0);
        }
    }

    /// <summary>The 2D map heading of the start: a - pi/2 in radians from map +X toward map +Y (null for the grid rule).</summary>
    public double? MapHeading => Kind == ShadowkeyStartKind.EntityRecord
        ? Math.Tau * Yaw / ShadowkeyModelUnits.AngleUnitsPerTurn - Math.PI / 2
        : null;

    /// <summary>A short description for the Inspection panel.</summary>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        if (Kind == ShadowkeyStartKind.EntityRecord)
        {
            var angles = Pitch != 0 || Roll != 0
                ? string.Create(culture, $"; pitch {Pitch} and roll {Roll} are not applied (their sense is not established)")
                : string.Empty;
            return string.Create(culture,
                $"the zone's player start, .ent row {EntityRow} (the last entity-id-1 row, as InitLevel places the camera " +
                $"with no arrival pending; a new game opens azra here): feet ({RawX}, {RawY}, {Feet}), eye {Eye} (feet + " +
                $"650), yaw {Yaw} ({Math.Round(Yaw * 360.0 / ShadowkeyModelUnits.AngleUnitsPerTurn, 3)} degrees, forward " +
                $"(sin a, cos a) in raw x, y; Assumed sense, review D-14){angles}");
        }

        return ClearsEye
            ? string.Create(culture,
                $"cell {Column}, {Row}: the open cell nearest the grid's center whose ceiling clears the eye (the zone has no entity-id-1 start row)")
            : string.Create(culture,
                $"cell {Column}, {Row}: the open cell nearest the grid's center (the zone has no entity-id-1 start row, and no open cell's ceiling clears the eye)");
    }
}

/// <summary>A Shadowkey zone's scene, the zone it was built from, its script state and where it opens.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Zone">The zone.</param>
/// <param name="State">The zone's script state (its rows, start, arrivals and exits).</param>
internal sealed record ShadowkeyWorldSceneResult(WorldSceneDocument Document, ShadowkeyWorldZone Zone,
    ShadowkeyWorldZoneState State)
{
    /// <summary>The start the pose was taken from.</summary>
    public ShadowkeyWorldStart Start => State.Start;
}

/// <summary>
///     Builds the scene document of one Shadowkey zone: its frame (shared with its map), the zone's geometry as the first
///     instance, one instance per created placement, the start pose, the walk's eye and the black frame clear. The geometry
///     is the <c>ModelDocument</c> the zone reader composes for the world view
///     (<see cref="ShadowkeyZoneModelReader.ReadGeometry(Slfx77.Multitool.Core.Models.Sources.ModelSourceItem, Slfx77.Multitool.Core.Models.Sources.ModelReadContext, ShadowkeyZoneLightRequest, CancellationToken)" />:
///     the terrain of the one face rule and the sky), and each
///     placement's model is the Placement-shape document of its effective slot, skin and frame
///     (<see cref="ShadowkeyWorldIds.Slot" />, <see cref="ShadowkeyPlacementState" />), both loaded by the content provider
///     when a view first needs them.
/// </summary>
/// <remarks>
///     <para>
///         <b>Frame.</b> <see cref="ShadowkeyWorldFrame" />: the zone reader's document frame (mesh units, +Z up), so the zone
///         instance is placed with the identity transform. Units: the reader's own, <see cref="ShadowkeyModelUnits.Units" />
///         (1/512 m per mesh unit, Assumed, RE-6).
///     </para>
///     <para>
///         <b>Instances</b> (2026-10-28, docs/formats/shadowkey-6r51-script-state-20261028.md). First the zone geometry,
///         <see cref="ShadowkeyWorldLegend.GeometryElement" /> at the identity (ordinal 0, so its composed name stays
///         <c>4000000000000000#0</c>), then one instance per <c>.ent</c> row InitLevel creates whose slot resolves, in file
///         order: its id the row's 2D marker's (<see cref="ShadowkeyWorldLegend.Element" /> of
///         <see cref="ShadowkeyWorldLegend.PlacementFamily" />), so a 3D click names the object and a 2D selection follows
///         into 3D; its key <see cref="ShadowkeyWorldIds.Slot" />; its transform
///         <see cref="ShadowkeyModelUnits.PlacementMatrix(ShadowkeyEntity, ushort)" /> at the state's scale (the zone
///         document's frame is the scene's, so the matrix maps model space straight into document coordinates); its local
///         bounds the record's drawn positions at its frame; and <see cref="WorldElementStates.Disabled" /> when its Init calls
///         <c>ShowEntity(false)</c> (owner call O4; the entity draw skips it, 0x10065008, read by one reader in the
///         staging run). The id-1 rows place no instance:
///         they are the start.
///     </para>
///     <para>
///         <b>Effects</b> (docs/formats/reference/shadowkey.md, BILLBOARDS). After the placements, one instance per
///         effect the zone's level script's Init creates and <c>6r51.app</c> draws
///         (<see cref="ShadowkeyWorldZoneState.Billboards" />), in call order: its id the effect's 2D marker's
///         (<see cref="ShadowkeyWorldLegend.Element" /> of <see cref="ShadowkeyWorldLegend.EffectFamily" />); its key
///         <see cref="ShadowkeyWorldIds.Billboard" />, the one-node billboard document of its creation slot, which is the
///         call's first frame, sized by the game's rule; its transform the translation to the call's (x, y, z), the
///         picture's bottom center, with no 64-unit drop (that is the mesh drawer's); its local bounds
///         <see cref="ShadowkeyBillboardDocuments.LocalBounds" />. What the view does not reproduce (the first frame only,
///         the creation slot taken as the first frame, the mix without the game's 4-bit floor, no depth write, the blend
///         order, the mix with the fogged picture behind, no cell list, no screen limits, sampling at pixel centers) is the
///         stated approximations A1 to A9, <see cref="ShadowkeyBillboardDocuments.EffectApproximations" />.
///     </para>
///     <para>
///         <b>Start</b> (owner call O1). With no arrival pending, InitLevel's id-1 branch (0x10025C68) creates no entity and
///         writes the row into the camera: feet (rec+0, rec+4, rec+8), yaw rec+0x14, pitch rec+0x10, roll rec+0x0C, eye =
///         feet + world+0x1A (650) (0x10025D90..0x10025E84; emulated: azra row 216 gives eye -3190); the loop continues, so
///         the LAST id-1 row wins (ffarena's two differ in pitch, -50 then 0). A new game opens azra this way. The scene
///         opens there, facing (sin a, cos a) in raw (x, y) (R13, its premise Assumed); a nonzero pitch or roll is reported,
///         not applied (all retail 0). What gates the camera write ([sp+0xCC]) is Open. The 49 arrivals the scripts store
///         (<c>SetCameraStart</c>) are 2D markers. A zone with no id-1 row (no retail zone) keeps BMT's grid rule, a
///         presentation choice: the open cell nearest the grid's center ((W - 1) / 2, (H - 1) / 2), ties to the lower row
///         and then the lower column, whose lowest ceiling corner clears its highest floor corner by the eye height; else
///         the nearest open cell; else the grid's center, facing the map's top (document +Y).
///     </para>
///     <para>
///         <b>Walk.</b> No document collision: no walk rule of <c>6r51.app</c> has been read (RE-6), so the shared presenter
///         walks on the shown geometry (the terrain's floors, walls and ceiling undersides, the roofs and sky lids at
///         ceiling height where the old full ceilings were, and the placed meshes, drawn as <c>6r51.app</c> composes them
///         since 2026-10-27: a door leaf now hangs in its doorway, 375 of 380 thin doors, so the walk is blocked at the
///         doors the game opens by script; whether doors stay colliders is an owner call). The eye is the game's,
///         <see cref="ShadowkeyWalkMotion.EyeHeight" /> (650) above the feet (R12, <see cref="ShadowkeyWalkMotion.Options" />);
///         no other walk metric has been read, so speeds, jump and gravity stay the shared defaults at the document's unit
///         scale. The former eye was Shared's 1.6 m default, about 819 mesh units.
///     </para>
///     <para>
///         <b>Bounds.</b> The grid, every open cell's floor and ceiling corners, every placement position and every drawn
///         effect's bottom center and top, widened on every side by <see cref="PlacedReach" />: approximate, for framing
///         and the far plane only.
///     </para>
///     <para>
///         Not placed in the document: the <c>.zon</c> triggers and <c>.pth</c> paths (map markers; the cut-2 marker contract
///         has not landed) and the zone's light and fog tables (the reader keeps them as native state).
///     </para>
///     <para>
///         <b>Background</b> (2026-10-22, docs/formats/classic-frame-clears-20261022.md section 3). The screen background
///         of a zone without a drawn effect is black (<see cref="FrameClear" />), behind the zone reader's sky node; a zone
///         with one declares none (see the end of this paragraph). 6r51.app draws the zone's
///         <c>.zsk</c> sky instead of clearing when the zone has one (0x10016CB8..0x10016D4C: the sky drawer 0x10057890,
///         else 36,608 words of the frame set to this[0x630] | 0x7FFF0000); this[0x630] is 0 (its one store, the
///         constructor at 0x10010150), and the present pass 0x1005DFE0 shows it through the zone's <c>.zlu</c>, whose
///         entry 0 is 0 in all 21 retail zones, so the no-sky clear is black. The 12 outdoor skies close around the eye, so
///         nothing of the clear shows there; the 9 interior skies are caps around the eye that leave part of the directions
///         uncovered (their share under the sky placement read 2026-10-27, scale 2 and lifted 270, is not re-measured:
///         Open; it was 3.5 to 4.7% under the former placement), and where they do not reach the game keeps the previous
///         frame, which has no faithful stand-in: BMT draws it black (a stated approximation). The view's ordinary clear
///         is the same black in every zone (<see cref="ShadowkeyDisplayBlends.FrameClear" />). A zone with a drawn effect
///         declares no screen background (<see cref="ScreenBackgroundFor" />), because Shared mixes the effects on
///         display-encoded values only over an ordinary clear; the black it shows is that clear.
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

    /// <summary>
    ///     The Inspection panel's description of the frame clear of a zone with a drawn effect: the view's ordinary clear
    ///     color, with no screen background.
    /// </summary>
    public const string FrameClearAsClearSummary =
        FrameClearSummary + "; in this zone, which holds effects, the black is the view's ordinary clear color, not " +
        "a screen-background pass (the same black), because the shared viewer mixes the effects on display-encoded " +
        "values only over an ordinary clear";

    /// <summary>The frame clear the scene of every zone without a drawn effect declares: black (see the type remarks).</summary>
    public static ClassicSolidScreenBackground FrameClear { get; } = new(0, 0, 0, FrameClearSummary);

    /// <summary>
    ///     The screen background a zone's scene declares: <see cref="FrameClear" /> when no effect is drawn, else none (the
    ///     view's clear, black in every zone, <see cref="ShadowkeyDisplayBlends.FrameClear" />, shows instead).
    /// </summary>
    /// <param name="billboards">The zone's effects.</param>
    /// <returns>The screen background, or null.</returns>
    /// <exception cref="ArgumentNullException">The list is null.</exception>
    public static ClassicSolidScreenBackground? ScreenBackgroundFor(IReadOnlyList<ShadowkeyBillboardPlacement> billboards)
    {
        ArgumentNullException.ThrowIfNull(billboards);
        return billboards.Any(static billboard => billboard.IsDrawn) ? null : FrameClear;
    }

    /// <summary>
    ///     The Inspection panel's Background line of a zone's scene: <see cref="FrameClearAsClearSummary" /> when the
    ///     document declares no screen background (a zone with effects), else the background's own line.
    /// </summary>
    /// <param name="document">The zone's scene document.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    public static string BackgroundText(WorldSceneDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.ScreenBackground is null
            ? FrameClearAsClearSummary
            : ClassicSolidScreenBackground.InspectionText(document.ScreenBackground);
    }

    /// <summary>Builds the scene of a zone.</summary>
    /// <param name="zone">The zone, which shows a scene.</param>
    /// <param name="state">The zone's script state.</param>
    /// <param name="content">The provider that resolves the instances' model keys.</param>
    /// <returns>The scene and its state.</returns>
    /// <exception cref="ArgumentException">The zone shows no map.</exception>
    public static ShadowkeyWorldSceneResult Build(ShadowkeyWorldZone zone, ShadowkeyWorldZoneState state,
        IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(content);
        if (zone.Map is not { } map || zone.Prototypes is not { } prototypes)
        {
            throw new ArgumentException("The zone shows no scene: " + zone.Refusal, nameof(zone));
        }

        var coordinates = ShadowkeyWorldFrame.Coordinates(zone.Key);
        var up = ShadowkeyWorldFrame.WorldUp;
        var bounds = Bounds(zone, map, prototypes, state.Billboards);
        var motion = ShadowkeyWalkMotion.Options(new WorldSceneDocument(coordinates, up, ShadowkeyModelUnits.Units,
            bounds));
        var instances = new List<WorldSceneInstance>(state.Placements.Count + 1)
        {
            new(ShadowkeyWorldLegend.GeometryElement, ShadowkeyWorldIds.Zone(zone.Key), Matrix4x4.Identity)
        };
        for (var index = 0; index < state.Placements.Count && index < zone.Placements.Count; index++)
        {
            var placement = state.Placements[index];
            if (!placement.IsComposed || placement.Slot is not { } slot)
            {
                continue;
            }

            instances.Add(new WorldSceneInstance(
                ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.PlacementFamily, index),
                ShadowkeyWorldIds.Slot(slot, placement.Skin, placement.Frame),
                ShadowkeyModelUnits.PlacementMatrix(zone.Placements[index], placement.MatrixScale),
                index < state.LocalBounds.Count ? state.LocalBounds[index] : null,
                flags: placement.Hidden ? WorldElementStates.Disabled : WorldElementStates.None));
        }

        foreach (var billboard in state.Billboards)
        {
            if (!billboard.IsDrawn)
            {
                continue;
            }

            var call = billboard.Call;
            instances.Add(new WorldSceneInstance(
                ShadowkeyWorldLegend.Element(ShadowkeyWorldLegend.EffectFamily, call.Ordinal),
                ShadowkeyWorldIds.Billboard(billboard.CreationSlot, billboard.HalfWidth, billboard.HalfHeight,
                    billboard.Blend),
                Matrix4x4.CreateTranslation(call.X, call.Y, call.Z),
                ShadowkeyBillboardDocuments.LocalBounds(billboard.HalfWidth, billboard.HalfHeight)));
        }

        var document = new WorldSceneDocument(coordinates, up, ShadowkeyModelUnits.Units, bounds)
        {
            Instances = instances,
            StartPose = StartPose(state.Start),
            MotionOptions = motion,
            Content = content,
            ScreenBackground = ScreenBackgroundFor(state.Billboards)
        };
        return new ShadowkeyWorldSceneResult(document, zone, state);
    }

    /// <summary>
    ///     Where a zone's scene opens (see the type remarks): the last <c>.ent</c> row with entity id 1, else the grid rule
    ///     at the game's eye.
    /// </summary>
    /// <param name="zone">The zone.</param>
    /// <param name="map">The grid.</param>
    /// <param name="prototypes">The grid's prototypes.</param>
    /// <returns>The start.</returns>
    public static ShadowkeyWorldStart Start(ShadowkeyWorldZone zone, ShadowkeyZoneMap map,
        ShadowkeyCellPrototypes prototypes)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(prototypes);
        var rows = Enumerable.Range(0, zone.Placements.Count).Where(i => zone.Placements[i].EntityId == 1).ToList();
        if (rows.Count == 0)
        {
            return Start(map, prototypes, ShadowkeyWalkMotion.EyeHeight);
        }

        var row = rows[^1];
        var entity = zone.Placements[row];
        var feet = unchecked((short)entity.RawZ);
        var column = entity.RawX >> 8;
        var line = entity.RawY >> 8;
        var clears = false;
        if (column >= 0 && line >= 0 && column < map.Width && line < map.Height && !map.IsBlocked(column, line) &&
            map.Cell(column, line).PrototypeIndex < prototypes.Count)
        {
            var prototype = prototypes.Records[map.Cell(column, line).PrototypeIndex];
            var eye = feet + ShadowkeyWalkMotion.EyeHeight;
            clears = prototype.FloorCorners.Max() <= eye && eye <= prototype.CeilingCorners.Min();
        }

        return new ShadowkeyWorldStart(ShadowkeyStartKind.EntityRecord, column, line, clears, feet)
        {
            EntityRow = row,
            SupersededRows = rows.Take(rows.Count - 1).ToList().AsReadOnly(),
            RawX = entity.RawX,
            RawY = entity.RawY,
            Yaw = entity.Angle2,
            Pitch = entity.Angle1,
            Roll = entity.Angle0
        };
    }

    /// <summary>The grid rule (a zone with no id-1 row; see the type remarks).</summary>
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
                    nearest = new ShadowkeyWorldStart(ShadowkeyStartKind.GridFallback, column, row, false, floor);
                }

                if (ceiling - floor >= eyeHeight && distance < clearingDistance)
                {
                    clearingDistance = distance;
                    clearing = new ShadowkeyWorldStart(ShadowkeyStartKind.GridFallback, column, row, true, floor);
                }
            }
        }

        return clearing ?? nearest ??
            new ShadowkeyWorldStart(ShadowkeyStartKind.GridFallback, map.Width / 2, map.Height / 2, false, 0);
    }

    /// <summary>
    ///     The start pose: <see cref="ShadowkeyWalkMotion.EyeHeight" /> above the start's feet at its position, facing its
    ///     <see cref="ShadowkeyWorldStart.Forward" /> (a row's yaw, or the map's top for the grid rule), +Z up.
    /// </summary>
    /// <param name="start">The start.</param>
    /// <returns>The pose.</returns>
    public static CameraPose StartPose(ShadowkeyWorldStart start)
    {
        var position = ShadowkeyWorldFrame.ToDocument(start.Position, start.Feet) +
                       ShadowkeyWorldFrame.WorldUp * ShadowkeyWalkMotion.EyeHeight;
        return new CameraPose(position, start.Forward, ShadowkeyWorldFrame.WorldUp);
    }

    /// <summary>The scene's bounds without effects (see the type remarks), in document units.</summary>
    /// <param name="zone">The zone.</param>
    /// <param name="map">The zone's grid.</param>
    /// <param name="prototypes">The grid's prototypes.</param>
    /// <returns>The bounds.</returns>
    public static Bounds3 Bounds(ShadowkeyWorldZone zone, ShadowkeyZoneMap map, ShadowkeyCellPrototypes prototypes)
    {
        return Bounds(zone, map, prototypes, []);
    }

    /// <summary>The scene's bounds with its drawn effects (see the type remarks), in document units.</summary>
    /// <param name="zone">The zone.</param>
    /// <param name="map">The zone's grid.</param>
    /// <param name="prototypes">The grid's prototypes.</param>
    /// <param name="billboards">The zone's effects; each drawn one adds its bottom center and its top.</param>
    /// <returns>The bounds.</returns>
    public static Bounds3 Bounds(ShadowkeyWorldZone zone, ShadowkeyZoneMap map, ShadowkeyCellPrototypes prototypes,
        IReadOnlyList<ShadowkeyBillboardPlacement> billboards)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(prototypes);
        ArgumentNullException.ThrowIfNull(billboards);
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

        foreach (var billboard in billboards)
        {
            if (!billboard.IsDrawn)
            {
                continue;
            }

            var anchor = new Vector3(billboard.Call.X, billboard.Call.Y, billboard.Call.Z);
            var top = anchor + new Vector3(0, 0, billboard.Height);
            minimum = Vector3.Min(minimum, Vector3.Min(anchor, top));
            maximum = Vector3.Max(maximum, Vector3.Max(anchor, top));
        }

        var margin = new Vector3(PlacedReach);
        return new Bounds3(minimum - margin, maximum + margin);
    }
}
