using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>Which picture of a Brotherhood of Steel level's top view a surface set or a tile source draws.</summary>
internal enum BosLevelWorldTopViewPaint
{
    /// <summary>The textured top view: the Preview scene document the 3D view draws, its surfaces' colors.</summary>
    Textured,

    /// <summary>The S11 vertex lighting alone: the world's lighting surface (<c>BosLevelSceneSurface.Lighting</c>).</summary>
    Lighting,

    /// <summary>
    ///     The height of the highest drawn OPAQUE or MASK surface of the textured top view, a ramp per level, gray by
    ///     default.
    /// </summary>
    Height
}

/// <summary>
///     The 2D raster layers of a Brotherhood of Steel level (bos-map-layers, design 3.A.5): the textured top view of the very
///     scene document the 3D view draws, the S11 vertex lighting, the highest drawn surface's height and the game's own
///     automap, one exclusive group, the first three streamed through <see cref="TopDownTileSource" /> over one ladder.
/// </summary>
/// <remarks>
///     <para>
///         <b>Rule</b> (R1 to R5; verifier tv-1, tv-3, tv-10, tv-11 CONFIRMED). The top view is the up-facing front of every
///         triangle of the scene the 3D view draws (<see cref="WorldTopDown" />: the scene's world, ground and placed-object
///         instances, <see cref="Scene" />, each at its transform and lowered as the 3D view lowers it, front only, the
///         placement's determinant keeping a mirrored element's authored front), highest wins, in the scene's frame (<see cref="BosLevelWorldFrame" />: map x = world
///         x, map y = -world y). It hides <c>scene.collision</c> (the ground terraces, which lie above the drawn top on 10.6%
///         to 17.4% of covered texels: tv-2) and <c>scene.markers</c> (mesh-less, no pixel). The ladder is the automap's
///         rectangle (<see cref="BosLevelWorldFrame.AutomapBounds" />, which holds every kept vertex on the seven measured
///         runs, tv-11) at <see cref="FinestPixelsPerUnit" /> pixels a world unit (Assumed, owner call O-9), each coarser
///         level the 2 x 2 reduction of the one below, bounded at <see cref="ReductionSteps" /> (a stated approximation:
///         levels 3 and up are 4 x 4 boxes over a raster sampled at their own base level).
///     </para>
///     <para>
///         <b>Layers.</b> <see cref="TopLayerId" /> (visible by default, owner call O-1), <see cref="LightingLayerId" />
///         (the world's lighting surface, Cf itself: 0x80 the unlit 1.0 as code 128, cutout holes filled, water left
///         out, objects and actors not lit by S11 left out), <see cref="HeightLayerId" /> (the Preview set's highest OPAQUE
///         or MASK surface on a ramp over its corners' range, gray by default (<see cref="TopDownHeightLook" />), owner
///         calls O-3 and O-5; not the ground tables'
///         walkable height, which agrees with it within 0.5 on only 8% to 49% of covered texels, V-2) and the automap, all
///         in <see cref="RasterGroupId" />. An Xbox level's textured top view is shown through the Xbox's display gamma
///         ramp (<see cref="DisplayRamp" />, <see cref="BosXboxDisplayGamma" />): a display transform of the finished
///         picture, never of a surface; the lighting and height layers are data and stay unramped, and the PS2 has none.
///         Actors and their held weapons are left out of the top view and shown as markers
///         instead (bos-level-instances, owner call O-4, <see cref="ActorsNote" />): the scene places each as its own
///         instance, and <see cref="Scene" /> keeps the world, the ground and the placed objects (classes 1, 2, 3 and 13),
///         which stay in the picture.
///     </para>
/// </remarks>
internal static class BosLevelWorldTopView
{
    /// <summary>The textured top view layer.</summary>
    public const string TopLayerId = "bos.top";

    /// <summary>The textured top view layer's label.</summary>
    public const string TopLayerLabel = "Top view (textures and baked lighting)";

    /// <summary>The textured top view layer's label on an Xbox level, which the map shows through the display gamma ramp.</summary>
    public const string XboxTopLayerLabel = "Top view (textures and baked lighting, through the Xbox display gamma ramp)";

    /// <summary>The vertex lighting layer.</summary>
    public const string LightingLayerId = "bos.lighting";

    /// <summary>The vertex lighting layer's label.</summary>
    public const string LightingLayerLabel = "Vertex lighting (S11 vertex color, 0x80 = unlit)";

    /// <summary>The height layer.</summary>
    public const string HeightLayerId = "bos.height";

    /// <summary>
    ///     The height layer's label. Its ramp's range is known only once the surfaces are built (the first tile), and the
    ///     map load reads no model, so the label names the rule and the CLI prints the range. The layer is colored by the
    ///     look chosen in Explore &gt; Maps (<see cref="TopDownHeightLook" />, gray by default), so the label names no color.
    /// </summary>
    public const string HeightLayerLabel = "Height, highest drawn surface (low to high, per level)";

    /// <summary>The exclusive group of the four raster layers (the automap's included).</summary>
    public const string RasterGroupId = "bos.raster";

    /// <summary>Level 0's density: 4 pixels a world unit (Assumed, owner call O-9).</summary>
    public const double FinestPixelsPerUnit = 4;

    /// <summary>The reduction bound (owner call O-9): a coarse level is at most a 4 x 4 box of its base level.</summary>
    public const int ReductionSteps = 2;

    /// <summary>The finest scale in <c>classic map export</c> units: 4 pixels a unit is 64 pixels per 16 units.</summary>
    public const int FinestPixelsPer16Units = 64;

    /// <summary>What the top view shows of actors (owner call O-4, bos-level-instances).</summary>
    public const string ActorsNote =
        "actors and their held weapons are left out of it and shown as markers (the actors layer); the placed objects " +
        "(classes 1, 2, 3 and 13, the objects layer's markers) stay in the picture";

    /// <summary>What an Xbox level's textured top view is shown through (the export's report and the rows).</summary>
    public const string XboxDisplayNote =
        "shown through the Xbox's display gamma ramp (g = 1.44 at the default Brightness; " +
        BosLevelSceneFormat.XboxDisplayGammaRuleId + "), a display transform of the finished picture";

    /// <summary>What the lighting layer leaves out.</summary>
    public const string LightingNote =
        "the S11 vertex color Cf of the world elements alone (0x80, the unlit 1.0, as code 128; overbright above): " +
        "placed objects, actors and water carry no S11 color and are left out, and a cutout's holes are filled";

    private static readonly TopDownDisplayRamp XboxDisplay =
        new(BosXboxDisplayGamma.Default, BosLevelSceneFormat.XboxDisplayGammaRuleId);

    /// <summary>
    ///     The display ramp a level's textured top view is shown through: the Xbox's DAC gamma ramp at the default
    ///     Brightness (<see cref="BosXboxDisplayGamma.Default" />), none on the PS2, whose brightness copy is the identity.
    /// </summary>
    /// <param name="platform">The level's console.</param>
    /// <returns>The ramp, or null.</returns>
    public static TopDownDisplayRamp? DisplayRamp(BosPlatform platform)
    {
        return platform == BosPlatform.Xbox ? XboxDisplay : null;
    }

    /// <summary>
    ///     The textured top view layer's label in the map: an Xbox level's says the layer is shown through the display gamma
    ///     ramp (<see cref="DisplayRamp" />), as the export's report does (<see cref="XboxDisplayNote" />); the PS2's is
    ///     <see cref="TopLayerLabel" />.
    /// </summary>
    /// <param name="platform">The level's console.</param>
    /// <returns>The label.</returns>
    public static string TopLayerLabelFor(BosPlatform platform)
    {
        return platform == BosPlatform.Xbox ? XboxTopLayerLabel : TopLayerLabel;
    }

    /// <summary>The ladder of a level: the automap's rectangle at <see cref="FinestPixelsPerUnit" />.</summary>
    /// <param name="placement">Where the automap lies.</param>
    /// <returns>The ladder.</returns>
    public static TopDownLevelLadder Ladder(BosAutomapPlacement placement)
    {
        return TopDownLevelLadder.ForExtent(BosLevelWorldFrame.AutomapBounds(placement), FinestPixelsPerUnit);
    }

    /// <summary>
    ///     The options of a level's top view: the ladder, the hidden sets (<c>scene.collision</c>, <c>scene.markers</c>),
    ///     front only, no tie priority, no cell grid (the surfaces are not cell-aligned) and the reduction bound.
    /// </summary>
    /// <param name="ladder">The level's ladder.</param>
    /// <returns>The options.</returns>
    public static TopDownBuildOptions Options(TopDownLevelLadder ladder)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        return new TopDownBuildOptions(ladder)
        {
            HiddenLayerSets = new HashSet<string>(StringComparer.Ordinal)
            {
                SceneLayerKinds.LayerId(SceneLayerKinds.Collision),
                SceneLayerKinds.LayerId(SceneLayerKinds.Markers)
            },
            MaximumReductionSteps = ReductionSteps
        };
    }

    /// <summary>
    ///     The scene the textured and height top views read (bos-level-instances, design 3.B.5, owner call O-4): the level's
    ///     scene document with its instances filtered to the world, the ground (hidden by <see cref="Options" />'s
    ///     <c>scene.collision</c>) and the placed objects; actors and their held weapons are left out (they are the map's
    ///     actor markers).
    /// </summary>
    /// <param name="scene">The level's scene.</param>
    /// <returns>The filtered scene document, in the scene's frame.</returns>
    public static WorldSceneDocument Scene(BosLevelWorldSceneResult scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        var document = scene.Document;
        return new WorldSceneDocument(document.Coordinates, document.WorldUp, document.Units, document.Bounds,
            document.Legend)
        {
            Instances = document.Instances.Where(static instance => IsDrawn(instance.Id)).ToArray()
        };
    }

    /// <summary>
    ///     The scene the lighting top view reads: the world part alone, at identity (S11 lights the world elements only;
    ///     its document is the world's lighting surface, resolved by the world part's model key), in the level's frame.
    /// </summary>
    /// <param name="level">The loaded level.</param>
    /// <returns>The scene document.</returns>
    public static WorldSceneDocument LightingScene(BosLevelWorldLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var start = BosLevelWorldSceneBuilder.Start(level.World, level.Placements);
        return new WorldSceneDocument(BosLevelWorldFrame.Coordinates(level.Summary.Id), BosLevelWorldFrame.WorldUp,
            BosLevelSceneUnits.Units, BosLevelWorldSceneBuilder.Bounds(level.World, level.Placements, start))
        {
            Instances =
            [
                new WorldSceneInstance(BosLevelWorldIds.GeometryElement, BosLevelWorldIds.WorldModel(level.Summary.Id),
                    Matrix4x4.Identity)
            ]
        };
    }

    /// <summary>Whether an instance belongs in the textured top view: the world, the ground and the placed objects.</summary>
    /// <param name="elementId">The instance's identity.</param>
    /// <returns>False for an actor, a held weapon and any other identity.</returns>
    public static bool IsDrawn(ulong elementId)
    {
        return BosLevelWorldIds.TryDecode(elementId, out var kind, out _, out _) &&
               kind is BosLevelWorldElementKind.World or BosLevelWorldElementKind.Ground or
                   BosLevelWorldElementKind.Object;
    }

    /// <summary>The height ramp of a level's Preview set (<see cref="TopDownHeightRamp.Of" />).</summary>
    /// <param name="set">The set.</param>
    /// <returns>The ramp.</returns>
    public static TopDownHeightRamp HeightRamp(TopDownSurfaceSet set)
    {
        return TopDownHeightRamp.Of(set);
    }

    /// <summary>
    ///     The ladder level a <c>classic map export</c> scale selects: pixels per 16 world units, a power of two from 1 to
    ///     64 (64 the finest, level 0), or null when the scale is not one the ladder renders.
    /// </summary>
    /// <param name="ladder">The level's ladder.</param>
    /// <param name="pixelsPer16Units">The scale.</param>
    /// <returns>The level, or null.</returns>
    public static int? LevelOfScale(TopDownLevelLadder ladder, int pixelsPer16Units)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        if (!TopDownLevelLadder.IsPowerOfTwo(pixelsPer16Units) || pixelsPer16Units > FinestPixelsPer16Units)
        {
            return null;
        }

        var level = 0;
        for (var scale = FinestPixelsPer16Units; scale > pixelsPer16Units; scale /= 2)
        {
            level++;
        }

        return level < ladder.LevelCount ? level : null;
    }

    /// <summary>The coarsest scale a ladder renders, in pixels per 16 world units.</summary>
    /// <param name="ladder">The ladder.</param>
    /// <returns>64 over 2 to the coarsest level, at least 1.</returns>
    public static int CoarsestScale(TopDownLevelLadder ladder)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        return Math.Max(1, FinestPixelsPer16Units >> Math.Min(ladder.LevelCount - 1, 6));
    }

    /// <summary>
    ///     The export's automatic scale: the largest power of two up to 64 pixels per 16 units keeping the longer side at
    ///     most 4,096 pixels (<see cref="TopDownLevelLadder.LargestCellPixels" />), never coarser than the ladder renders.
    /// </summary>
    /// <param name="ladder">The ladder.</param>
    /// <returns>The scale.</returns>
    public static int AutomaticScale(TopDownLevelLadder ladder)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        var cells = (int)Math.Ceiling(Math.Max(ladder.Width, ladder.Height) / 16.0);
        var automatic = TopDownLevelLadder.LargestCellPixels(Math.Max(1, cells), FinestPixelsPer16Units,
            TopDownLevelLadder.CliMaximumSidePixels);
        return Math.Max(automatic, CoarsestScale(ladder));
    }

    /// <summary>A scale's refusal text: the range the ladder renders.</summary>
    /// <param name="ladder">The ladder.</param>
    /// <param name="pixelsPer16Units">The refused scale.</param>
    /// <returns>The text.</returns>
    public static string ScaleRefusal(TopDownLevelLadder ladder, int pixelsPer16Units)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        return string.Create(CultureInfo.InvariantCulture,
            $"--scale {pixelsPer16Units} is not one this level's top view renders: a power of two from " +
            $"{CoarsestScale(ladder)} to {FinestPixelsPer16Units} pixels per 16 world units ({ladder.LevelCount} levels).");
    }
}
