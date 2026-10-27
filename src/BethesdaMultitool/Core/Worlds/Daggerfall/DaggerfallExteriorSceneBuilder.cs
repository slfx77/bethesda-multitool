using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>Which rule chose an exterior's start (<see cref="DaggerfallExteriorSceneBuilder.Start" />).</summary>
internal enum DaggerfallExteriorStartKind
{
    /// <summary>The automap pixel of code 0 (no building drawn) nearest the grid's center.</summary>
    OpenGround,

    /// <summary>The grid's center, when no resolved block has a pixel of code 0.</summary>
    GridCenter
}

/// <summary>Where an exterior's scene opens: the rule, the map point and the eye height.</summary>
/// <param name="Kind">The rule that chose it.</param>
/// <param name="Position">The map point (block units).</param>
/// <param name="EyeHeight">The eye's height above the document's ground plane y = 0, in block units.</param>
internal readonly record struct DaggerfallExteriorStart(DaggerfallExteriorStartKind Kind, MapPoint Position,
    double EyeHeight)
{
    /// <summary>A short description for the Inspection panel.</summary>
    public string Describe()
    {
        var where = Kind == DaggerfallExteriorStartKind.OpenGround
            ? "the open automap pixel (code 0) nearest the grid's center"
            : "the grid's center (no open automap pixel)";
        return string.Create(CultureInfo.InvariantCulture,
            $"{where}, map ({Position.X:0.###}, {Position.Y:0.###}), the eye {EyeHeight:0.###} block units above y = 0, facing north (a presentation choice, not read from FALL.EXE)");
    }
}

/// <summary>An exterior's scene, the level it was built from, where it opens and its sky.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Level">The loaded exterior.</param>
/// <param name="Start">The start the pose was taken from.</param>
/// <param name="Sky">The exterior's sky as FALL.EXE draws it (<see cref="DaggerfallWorldSky" />), or null.</param>
/// <param name="SkyReason">Why the scene shows no FALL.EXE sky, or null.</param>
internal sealed record DaggerfallExteriorSceneResult(WorldSceneDocument Document, DaggerfallExteriorLevel Level,
    DaggerfallExteriorStart Start, DaggerfallSkyRenderer? Sky = null, string? SkyReason = null);

/// <summary>
///     Builds the scene document of one Daggerfall exterior: its frame (shared with its map), one instance per resolved
///     block and the start pose. Each instance's model is the RMB scene reader's document of that one block
///     (<c>bmt.daggerfall.rmb</c>, read as <c>scene info BLOCKS.BSA -e NAME.RMB</c> reads it, under the location's climate
///     set, <see cref="DaggerfallExteriorLevel.Climate" />, and with the slot's ground shift, <see cref="GroundShifted" />),
///     keyed by that set, that shift and the block's entry name (<see cref="DaggerfallWorldIds.BlockModel" />), which the
///     content provider loads when a view first needs it, and placed by <see cref="DaggerfallExteriorFrame.BlockTransform" />
///     at its grid cell.
/// </summary>
/// <remarks>
///     <para>
///         <b>Why one instance per block, not <c>ReadLocation</c>.</b> The reader's location composition would fit every
///         retail location (Wayrest, the largest, places 1,778 models and flats against the composer's 4,096; receipt
///         <c>exterior_census.json</c>), but per-block instances (a) key a block by its name, so a block a location repeats
///         (Daggerfall's 64 slots use 45 distinct blocks) and a block many locations share are one model key, which the
///         shared renderer loads once per composition and a host cache can keep across locations, (b) give each block its
///         own element, whose identity is its 2D block marker's, and (c) keep the composition of a city to at most 64
///         placements, whatever the blocks hold. Both place every object at the same document point: the reader's location
///         frame is the block frame translated by <c>BlockOffset(column, row)</c>. A block document depends on its
///         location only through the climate set its ground and scenery draw from and, for the northmost row of a location
///         with 8 block rows, through FALL.EXE's one-tile ground shift (RE-31, sub_88551; <see cref="GroundShifted" />),
///         both part of the key.
///     </para>
///     <para>
///         <b>Frame.</b> <see cref="DaggerfallExteriorFrame" />. Units: the RMB reader's own,
///         <see cref="DaggerfallRmbSceneUnits.Units" /> (1/10,240 m a native unit, Assumed, RE-2).
///     </para>
///     <para>
///         <b>Start.</b> Not read from the game (FALL.EXE's arrival point for an exterior was not read): the automap pixel of
///         code 0 nearest the grid's center (ties keep the first in the composed image's row order), a spot no building
///         covers on the automap, else the grid's center; the eye <see cref="EyeHeight" /> block units above the
///         document's y = 0, the ground plane H = 0 the reader places every block on (RE-31: FALL.EXE flattens the terrain
///         under a location to one height, so relative heights are exact and the absolute one is not modeled), facing north
///         (the map's top). <see cref="EyeHeight" /> is the World tab's 1.6 m eye at the Assumed 0.025 m a block unit.
///     </para>
///     <para>
///         <b>Walk.</b> No document collision and no <c>MotionOptions</c>: no walk rule of FALL.EXE has been read, so the
///         shared presenter walks on the shown geometry with its defaults. The ground is each block document's flat ground at
///         y = 0, its tiles textured from the location's ground set and oriented as FALL.EXE orients them, with the scenery
///         flats on it (RE-31; both in the documents' default-off <c>scene.terrain</c> layer set, which the shared viewer
///         draws); tiles FALL.EXE leaves to the generated terrain are holes, and there is no terrain beyond the grid. Models
///         and flats follow RE-31's rotation and height rules, and editor markers are not drawn.
///     </para>
///     <para>
///         <b>Bounds.</b> The grid's square at height 0, widened by <see cref="BoundsMargin" /> block units on every side:
///         approximate, for framing and the far plane only.
///     </para>
///     <para>
///         <b>Background.</b> The document's screen background is the exterior's sky as FALL.EXE paints it before every
///         exterior frame (<see cref="DaggerfallSkyBackground" />; docs/formats/daggerfall-fall-exe-exterior-sky-20261026.md):
///         its sky pass sub_3478D writes every byte of the 3D view and the scene renders with gap-fill mode 2, so the sky
///         is the exterior's frame clear. The source draws the steady state of the default moment
///         (<see cref="DaggerfallSkyState.Recommended" />, owner decision O1, 2026-10-26) under the location's climate.
///         Without a sky (<see cref="DaggerfallWorldSky" /> declined it) the view keeps its own clear color, and the
///         Inspection panel's Background line says why.
///     </para>
/// </remarks>
internal static class DaggerfallExteriorSceneBuilder
{
    /// <summary>The start eye's height above y = 0, in block units (see the type remarks).</summary>
    public const double EyeHeight = 64;

    /// <summary>Block units the bounds extend past the grid on every side.</summary>
    public const double BoundsMargin = 1024;

    /// <summary>Builds the scene of a loaded exterior.</summary>
    /// <param name="level">The level, whose layout has at least one slot.</param>
    /// <param name="content">The provider that resolves the instances' model keys.</param>
    /// <param name="sky">The exterior's sky (see the type remarks), or null to declare no screen background.</param>
    /// <param name="skyReason">Why there is no sky, or null.</param>
    /// <returns>The scene, its start and its sky.</returns>
    public static DaggerfallExteriorSceneResult Build(DaggerfallExteriorLevel level, IWorldSceneContentProvider content,
        DaggerfallSkyRenderer? sky = null, string? skyReason = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        var start = Start(level);
        var document = new WorldSceneDocument(DaggerfallExteriorFrame.Coordinates(level.Document.Id),
            DaggerfallWorldFrame.WorldUp, DaggerfallRmbSceneUnits.Units, Bounds(level))
        {
            Instances = Instances(level),
            StartPose = StartPose(start),
            Content = content,
            ScreenBackground = sky is { } renderer ? new DaggerfallSkyBackground(renderer) : null
        };
        return new DaggerfallExteriorSceneResult(document, level, start, sky, sky is null ? skyReason : null);
    }

    /// <summary>One instance per resolved slot, in slot order (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <returns>The instances.</returns>
    public static WorldSceneInstance[] Instances(DaggerfallExteriorLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return level.Blocks.Where(static block => block.IsResolved)
            .Select(block => new WorldSceneInstance(
                DaggerfallExteriorLegend.Element(DaggerfallExteriorLegend.Block, block.Slot.Slot, 0),
                DaggerfallWorldIds.BlockModel(block.Slot.EntryName!, level.Climate,
                    GroundShifted(level.Layout, block.Slot)),
                DaggerfallExteriorFrame.BlockTransform(block.Slot.Column, block.Slot.Row)))
            .ToArray();
    }

    /// <summary>
    ///     Whether FALL.EXE stamps a slot's ground and scenery one tile row south: the stamp's test on the block's far edge,
    ///     <see cref="DaggerfallRmbSceneGround.ShiftsGround" /> of Z0 = Z + 4,096 (row + 1)
    ///     (<see cref="DaggerfallExteriorLayout.BlockOrigin" />); on retail the northmost row of the 47 locations with 8
    ///     block rows, 288 of the 45,425 slots (RE-31).
    /// </summary>
    /// <param name="layout">The location's layout.</param>
    /// <param name="slot">One of its slots.</param>
    /// <returns>True when the slot's block document is read with its ground shifted.</returns>
    public static bool GroundShifted(DaggerfallExteriorLayout layout, DaggerfallExteriorSlot slot)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(slot);
        return DaggerfallRmbSceneGround.ShiftsGround(layout.BlockOrigin(slot.Column, slot.Row).Z);
    }

    /// <summary>Where an exterior's scene opens (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <returns>The start.</returns>
    public static DaggerfallExteriorStart Start(DaggerfallExteriorLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var layout = level.Layout;
        double side = DaggerfallExteriorFrame.BlockSide;
        var center = new MapPoint(side * layout.Width / 2, side - side * layout.Height / 2);
        var size = DaggerfallExteriorFrame.AutomapSize;
        double pixel = DaggerfallExteriorFrame.UnitsPerAutomapPixel;
        var top = side - side * layout.Height;
        var best = double.PositiveInfinity;
        MapPoint? found = null;
        for (var y = 0; y < layout.Height * size; y++)
        {
            for (var x = 0; x < layout.Width * size; x++)
            {
                if (DaggerfallExteriorAutomap.ValueAt(level, x, y) != 0)
                {
                    continue;
                }

                var point = new MapPoint(pixel * x + pixel / 2, top + pixel * y + pixel / 2);
                var dx = point.X - center.X;
                var dy = point.Y - center.Y;
                var distance = dx * dx + dy * dy;
                if (distance < best)
                {
                    best = distance;
                    found = point;
                }
            }
        }

        return found is { } open
            ? new DaggerfallExteriorStart(DaggerfallExteriorStartKind.OpenGround, open, EyeHeight)
            : new DaggerfallExteriorStart(DaggerfallExteriorStartKind.GridCenter, center, EyeHeight);
    }

    /// <summary>The start pose: the eye at the start's point and height, facing north (the map's top), +Y up.</summary>
    /// <param name="start">The start.</param>
    /// <returns>The pose.</returns>
    public static CameraPose StartPose(DaggerfallExteriorStart start)
    {
        return new CameraPose(DaggerfallExteriorFrame.ToDocument(start.Position, start.EyeHeight),
            DaggerfallWorldFrame.MapUp, DaggerfallWorldFrame.WorldUp);
    }

    /// <summary>The scene's bounds (see the type remarks), in document units.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The bounds.</returns>
    public static Bounds3 Bounds(DaggerfallExteriorLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var grid = DaggerfallExteriorFrame.AutomapBounds(level.Layout.Width, level.Layout.Height);
        var first = DaggerfallExteriorFrame.ToDocument(new MapPoint(grid.X, grid.Y), 0);
        var second = DaggerfallExteriorFrame.ToDocument(new MapPoint(grid.X + grid.Width, grid.Y + grid.Height), 0);
        var margin = new Vector3((float)(BoundsMargin * DaggerfallExteriorFrame.NativeUnitsPerBlockUnit));
        return new Bounds3(Vector3.Min(first, second) - margin, Vector3.Max(first, second) + margin);
    }
}
