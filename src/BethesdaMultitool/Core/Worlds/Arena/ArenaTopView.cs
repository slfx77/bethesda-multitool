using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>What an Arena top view shows in each voxel, counted at the voxel centers (design sections 2.2 to 2.4, 13).</summary>
internal sealed record ArenaTopViewCensus
{
    /// <summary>Voxels where no surface faces up: the map background (non-fog interior walls over a floor).</summary>
    public int Background { get; init; }

    /// <summary>Voxels showing a floor (any FLOR id that is not a chasm, 0x0F to 0x1F included).</summary>
    public int Floors { get; init; }

    /// <summary>Voxels showing a raised platform's top, the game's own <c>*BOXCAP</c>.</summary>
    public int PlatformTops { get; init; }

    /// <summary>Voxels showing open water (not under a wall).</summary>
    public int Water { get; init; }

    /// <summary>Voxels showing open lava.</summary>
    public int Lava { get; init; }

    /// <summary>Voxels showing an open dry pit's fill.</summary>
    public int DryFills { get; init; }

    /// <summary>Non-fog interior walls standing over water, which the walker swims under (M2D-1).</summary>
    public int PassageWater { get; init; }

    /// <summary>Non-fog interior walls standing over lava.</summary>
    public int PassageLava { get; init; }

    /// <summary>Non-fog interior walls standing over a dry pit.</summary>
    public int PassageDry { get; init; }

    /// <summary>City walls whose cap is BMT's stand-in (the wall's own texture; play never shows it, finding 10).</summary>
    public int CityWallCaps { get; init; }

    /// <summary>Fog-interior walls whose cap is the stand-in (play never shows it).</summary>
    public int FogInteriorWallCaps { get; init; }

    /// <summary>
    ///     Wilderness walls whose cap is the stand-in: the only caps the game draws in play, where the eye rises above the
    ///     walls, from a texture page nobody has traced (finding 10, M2D-Q4).
    /// </summary>
    public int WildernessWallCaps { get; init; }

    /// <summary>MAP2 story caps, the stand-in at 99 (stories + 1) (play never shows one).</summary>
    public int StoryCaps { get; init; }

    /// <summary>
    ///     Voxels whose top surface paints white because its material binds no image (a slot that resolved to nothing, a
    ///     platform or chasm the .INF names no texture for: <c>arena.missing-texture</c>), by material name.
    /// </summary>
    public IReadOnlyDictionary<string, int> WhiteTops { get; init; } = new Dictionary<string, int>();

    /// <summary>Every voxel of the level.</summary>
    public int Voxels { get; init; }

    /// <summary>The voxels over a passage (water, lava and dry together).</summary>
    public int Passages => PassageWater + PassageLava + PassageDry;

    /// <summary>
    ///     The voxels whose top is water or lava, open or under a passage wall: surfaces mapped in world space at one texel a
    ///     native unit, so texel-exact only at <see cref="ArenaTopView.FinestPixelsPerVoxel" /> (a dry fill is one color at
    ///     every scale).
    /// </summary>
    public int WorldSpaceSurfaces => Water + Lava + PassageWater + PassageLava;

    /// <summary>The voxels whose top is a stand-in cap, every kind together.</summary>
    public int StandInCaps => CityWallCaps + FogInteriorWallCaps + WildernessWallCaps + StoryCaps;

    /// <summary>The stand-in caps by kind, the kinds that occur only.</summary>
    /// <returns>The counts.</returns>
    public IReadOnlyDictionary<string, int> StandInsByKind()
    {
        var kinds = new Dictionary<string, int>(StringComparer.Ordinal);
        Add(kinds, "city wall caps", CityWallCaps);
        Add(kinds, "fog-interior wall caps", FogInteriorWallCaps);
        Add(kinds, "wilderness wall caps", WildernessWallCaps);
        Add(kinds, "story caps", StoryCaps);
        return kinds;
    }

    /// <summary>The census in the CLI report's words.</summary>
    /// <returns>The text.</returns>
    public string Describe()
    {
        var culture = CultureInfo.InvariantCulture;
        var text = string.Create(culture,
            $"{Background:N0} background, {Passages:N0} passage voxel(s), {StandInCaps:N0} stand-in cap(s)");
        var kinds = StandInsByKind();
        if (kinds.Count > 0)
        {
            text += " (" + string.Join(", ", kinds.Select(static pair =>
                pair.Value.ToString("N0", CultureInfo.InvariantCulture) + " " + pair.Key)) + ")";
        }

        if (WildernessWallCaps > 0)
        {
            text += "; the game draws its wilderness wall caps in play, from a page not yet traced (M2D-Q4)";
        }

        return text;
    }

    private static void Add(Dictionary<string, int> kinds, string kind, int count)
    {
        if (count > 0)
        {
            kinds.Add(kind, count);
        }
    }
}

/// <summary>
///     Arena's top view (owner ruling 2026-10-13, design sections 2 and 4): the one top-down rasterizer
///     (<see cref="WorldTopDown" />, <see cref="TopDownRasterizer" />) over the very scene document the 3D view draws, with
///     Arena's hooks: the ladder, the tie priority read from the cap orientation, <c>scene.ceilings</c> hidden and the
///     128-unit voxel grid of the direct path. Its layer identities and labels, its scale rules and its voxel census live
///     here too.
/// </summary>
/// <remarks>
///     <para>
///         <b>What it shows</b> (design section 2): per map point the up-facing FRONT of the highest surface (ACD.EXE draws a
///         top only from above, VERDICT.md:69), painted from the document's own images and UVs, so floors lay texel
///         (col, row) = (py, 63 - px) and caps and platform tops (63 - py, 63 - px) at 64 pixels a voxel, exactly as the
///         assembler lays them for the 3D view. Water (0x0D anywhere, 0x0E outdoors) and lava (0x0E indoors) are mapped in
///         world space at map (x, y) = document (X, Z), col = M(floor x, 320), row = M(floor y, 37), mirrored; a dry pit is
///         PAL.COL 0x70. A non-fog interior wall has no cap: the background shows, except over a chasm, where the passage
///         the walker swims through shows. Wall and MAP2 caps (the roofs) are BMT's stand-ins (owner decision M2D-8).
///     </para>
///     <para>
///         <b>Ties</b> (F7, FR3): at an equal height a MAP1 or MAP2 surface beats a FLOR surface; the assembler lays every
///         such top in the cap orientation (u running north), which <see cref="TiePriority" /> reads, so no Arena-specific
///         list of faces is kept.
///     </para>
///     <para>
///         <b>Ladder</b> (design section 4.1, owner decision M2D-4): the finest level is <see cref="FinestPixelsPerVoxel" />
///         pixels a voxel, one pixel per native unit, where the world-space water and lava are texel-exact; every voxel
///         texture is texel-exact at 64 pixels a voxel (each texel a 2 x 2 block at 128); from 32 down every level is a box
///         reduction. The levels run to 1 pixel a voxel, from the level's north-west corner, so tile edges fall on voxel
///         edges at every level. Exports pick their scale by <see cref="AutomaticScale" /> (M2D-10).
///     </para>
/// </remarks>
internal static class ArenaTopView
{
    /// <summary>The finest level: 128 pixels a voxel, one pixel per native unit (owner decision M2D-4).</summary>
    public const int FinestPixelsPerVoxel = 128;

    /// <summary>The largest scale the export picks by itself, in pixels a voxel (owner decision M2D-10).</summary>
    public const int MaximumAutomaticPixelsPerVoxel = 64;

    /// <summary>The top view layer.</summary>
    public const string TopLayerId = "arena.top";

    /// <summary>The top view layer's label.</summary>
    public const string TopLayerLabel = "Top view (textures)";

    /// <summary>The thin walls layer (doors, see-through walls, edges and diagonals).</summary>
    public const string ThinWallsLayerId = "arena.thin-walls";

    /// <summary>The thin walls layer's label.</summary>
    public const string ThinWallsLayerLabel = "Thin walls";

    /// <summary>The layer outlining the walls that stand over chasm passages (owner decision M2D-1).</summary>
    public const string WallOutlinesLayerId = "arena.wall-outlines";

    /// <summary>The outline layer's label.</summary>
    public const string WallOutlinesLayerLabel = "Walls over passages";

    /// <summary>The height difference within which a voxel's top is taken to be its story cap.</summary>
    private const double CapHeightTolerance = 1e-3;

    /// <summary>The ladder of a level: 128 pixels a voxel down to 1, from its north-west corner (map (0, 0)).</summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="depth">The level's depth in voxels.</param>
    /// <returns>The ladder.</returns>
    public static TopDownLevelLadder Ladder(int width, int depth)
    {
        return TopDownLevelLadder.ForCells(new MapPoint(0, 0), ArenaWorldFrame.UnitsPerVoxel, width, depth,
            FinestPixelsPerVoxel);
    }

    /// <summary>The 128-unit voxel grid of a level, anchored at its north-west corner (map (0, 0)).</summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="depth">The level's depth in voxels.</param>
    /// <returns>The grid.</returns>
    public static TopDownCellGrid CellGrid(int width, int depth)
    {
        return new TopDownCellGrid(new MapPoint(0, 0), ArenaWorldFrame.UnitsPerVoxel, width, depth);
    }

    /// <summary>The options of an Arena top view: the ladder, the tie priority, the voxel grid and the hidden sets.</summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="depth">The level's depth in voxels.</param>
    /// <param name="adapterHiddenSets">The layer sets the adapter's 3D view opens with turned off, or null for none.</param>
    /// <returns>The options; <c>scene.ceilings</c> is always hidden (F6).</returns>
    public static TopDownBuildOptions Options(int width, int depth, IEnumerable<string>? adapterHiddenSets = null)
    {
        var hidden = new HashSet<string>(adapterHiddenSets ?? [], StringComparer.Ordinal)
        {
            SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings)
        };
        return new TopDownBuildOptions(Ladder(width, depth))
        {
            HiddenLayerSets = hidden,
            TiePriority = TiePriority,
            CellGrid = CellGrid(width, depth)
        };
    }

    /// <summary>
    ///     The tie priority of a kept triangle (F7): 1 for the cap orientation, a horizontal texture whose u runs north (u
    ///     falls as map y grows and does not change along x), which the assembler gives every platform top, wall cap and MAP2
    ///     cap (<c>ArenaSceneAssembler</c>, the cap branch of its corner table); 0 for floors and the chasm surfaces.
    /// </summary>
    /// <param name="traits">The triangle's traits.</param>
    /// <returns>1 or 0.</returns>
    public static int TiePriority(TopDownTriangleTraits traits)
    {
        return traits.Horizontal && Math.Abs(traits.DuDx) <= 1e-12 && traits.DuDy < 0 ? 1 : 0;
    }

    /// <summary>Whether a scale is one the top view renders: a power of two pixels a voxel from 1 to the finest.</summary>
    /// <param name="pixelsPerVoxel">The scale.</param>
    /// <returns>True for 1, 2, 4 and so on up to <see cref="FinestPixelsPerVoxel" />.</returns>
    public static bool IsScale(int pixelsPerVoxel)
    {
        return TopDownLevelLadder.IsPowerOfTwo(pixelsPerVoxel) && pixelsPerVoxel <= FinestPixelsPerVoxel;
    }

    /// <summary>The ladder level of a scale (<see cref="IsScale" />).</summary>
    /// <param name="pixelsPerVoxel">The scale.</param>
    /// <returns>The level, 0 at <see cref="FinestPixelsPerVoxel" />.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The scale is not one the top view renders.</exception>
    public static int LevelOf(int pixelsPerVoxel)
    {
        if (!IsScale(pixelsPerVoxel))
        {
            throw new ArgumentOutOfRangeException(nameof(pixelsPerVoxel), pixelsPerVoxel, string.Create(
                CultureInfo.InvariantCulture,
                $"The Arena top view renders a power of two from 1 to {FinestPixelsPerVoxel} pixels a voxel."));
        }

        return BitOperations.Log2((uint)FinestPixelsPerVoxel) - BitOperations.Log2((uint)pixelsPerVoxel);
    }

    /// <summary>
    ///     The export's automatic scale (owner decision M2D-10): the largest power of two up to 64 pixels a voxel that keeps
    ///     the longer side at most 4,096 pixels, so 64 up to 64 voxels and 32 up to 128.
    /// </summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="depth">The level's depth in voxels.</param>
    /// <returns>The scale in pixels a voxel.</returns>
    public static int AutomaticScale(int width, int depth)
    {
        return TopDownLevelLadder.LargestCellPixels(Math.Max(width, depth), MaximumAutomaticPixelsPerVoxel,
            TopDownLevelLadder.CliMaximumSidePixels);
    }

    /// <summary>
    ///     The interim raster's scale (design section 4.4): the largest power of two up to 64 pixels a voxel that keeps the
    ///     longer side at most 2,048 pixels (64 up to 32 voxels, 32 up to 64, 16 up to 128).
    /// </summary>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="depth">The level's depth in voxels.</param>
    /// <returns>The scale in pixels a voxel.</returns>
    public static int InterimScale(int width, int depth)
    {
        return TopDownLevelLadder.LargestCellPixels(Math.Max(width, depth), MaximumAutomaticPixelsPerVoxel,
            TopDownLevelLadder.InterimMaximumSidePixels);
    }

    /// <summary>
    ///     The scene of one level as the top view reads it: the level's frame (<see cref="ArenaWorldFrame" />) and one instance
    ///     of its geometry at identity, as <c>ArenaWorldSceneBuilder</c> places it.
    /// </summary>
    /// <param name="documentId">The document identity (the map frame's world identity and the instance's model key).</param>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="depth">The level's depth in voxels.</param>
    /// <returns>The scene.</returns>
    public static WorldSceneDocument Scene(string documentId, int width, int depth)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(depth);
        var bounds = new Bounds3(new Vector3(0, -ArenaWorldFrame.UnitsPerVoxel, 0),
            new Vector3(ArenaWorldFrame.UnitsPerVoxel * width, 5 * ArenaSceneAssembler.Map2StoreyHeight,
                ArenaWorldFrame.UnitsPerVoxel * depth));
        return new WorldSceneDocument(ArenaWorldFrame.Coordinates(documentId), ArenaWorldFrame.WorldUp,
            ArenaSceneUnits.Units, bounds)
        {
            Instances = [new WorldSceneInstance(ArenaWorldLegend.GeometryElement, documentId, Matrix4x4.Identity)]
        };
    }

    /// <summary>
    ///     Builds the top view of one level's scene document (the Preview document the 3D view draws) through
    ///     <see cref="WorldTopDown" /> and the Shared lowering.
    /// </summary>
    /// <param name="model">The level's Preview scene document.</param>
    /// <param name="documentId">The document identity.</param>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="depth">The level's depth in voxels.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The surface set.</returns>
    public static Task<TopDownSurfaceSet> BuildAsync(ModelDocument model, string documentId, int width, int depth,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);
        return WorldTopDown.BuildAsync(Scene(documentId, width, depth),
            (_, _) => ValueTask.FromResult<ModelDocument?>(model), Options(width, depth), cancellationToken);
    }

    /// <summary>
    ///     Counts what the top view shows in each voxel, read at the voxel centers (<see cref="TopDownSurfaceSet.TopAt" />)
    ///     and named from the planes (see <see cref="ArenaTopViewCensus" />).
    /// </summary>
    /// <param name="set">The level's top view.</param>
    /// <param name="planes">The level's planes.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <returns>The census.</returns>
    public static ArenaTopViewCensus Classify(TopDownSurfaceSet set, ArenaLevelPlanes planes, ArenaMapKind kind)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(planes);
        var counts = new int[(int)Shown.Count];
        var white = new Dictionary<string, int>(StringComparer.Ordinal);
        var whiteMaterials = new HashSet<string>(StringComparer.Ordinal);
        foreach (var material in set.Materials)
        {
            if (set.Image(material.Image) is null &&
                new Vector3(material.BaseColor.X, material.BaseColor.Y, material.BaseColor.Z).Equals(Vector3.One))
            {
                whiteMaterials.Add(material.Name);
            }
        }

        for (var row = 0; row < planes.Depth; row++)
        {
            for (var column = 0; column < planes.Width; column++)
            {
                var hit = set.TopAt(ArenaWorldFrame.VoxelCenter(planes.Width, column, row));
                counts[(int)ShownAt(hit, planes, kind, column, row)]++;
                if (hit is { } top && whiteMaterials.Contains(top.Material))
                {
                    white[top.Material] = white.GetValueOrDefault(top.Material) + 1;
                }
            }
        }

        return new ArenaTopViewCensus
        {
            Background = counts[(int)Shown.Background],
            Floors = counts[(int)Shown.Floor],
            PlatformTops = counts[(int)Shown.PlatformTop],
            Water = counts[(int)Shown.Water],
            Lava = counts[(int)Shown.Lava],
            DryFills = counts[(int)Shown.DryFill],
            PassageWater = counts[(int)Shown.PassageWater],
            PassageLava = counts[(int)Shown.PassageLava],
            PassageDry = counts[(int)Shown.PassageDry],
            CityWallCaps = counts[(int)Shown.CityWallCap],
            FogInteriorWallCaps = counts[(int)Shown.FogInteriorWallCap],
            WildernessWallCaps = counts[(int)Shown.WildernessWallCap],
            StoryCaps = counts[(int)Shown.StoryCap],
            WhiteTops = white,
            Voxels = planes.Width * planes.Depth
        };
    }

    /// <summary>What one voxel shows at its center.</summary>
    private static Shown ShownAt(TopDownHit? hit, ArenaLevelPlanes planes, ArenaMapKind kind, int column, int row)
    {
        if (hit is not { } top)
        {
            return Shown.Background;
        }

        var map1 = ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row);
        var map2 = ArenaLevelPlanes.At(planes.Map2, planes.Width, planes.Depth, column, row);
        var chasm = Chasm(top.Material);
        if (ArenaSceneAssembler.Map2Span(map2, kind) is { } story && Math.Abs(top.Height - story.Top) <= CapHeightTolerance)
        {
            return Shown.StoryCap;
        }

        switch (ArenaSceneAssembler.Classify(map1))
        {
            case ArenaVoxelKind.Wall when chasm != Shown.Floor:
                return Passage(chasm);
            case ArenaVoxelKind.Wall:
                return WallCap(kind);
            case ArenaVoxelKind.RaisedPlatform when top.TiePriority > 0 || top.Height > CapHeightTolerance:
                return Shown.PlatformTop;
            default:
                return chasm;
        }
    }

    private static Shown Passage(Shown chasm)
    {
        return chasm switch
        {
            Shown.Water => Shown.PassageWater,
            Shown.Lava => Shown.PassageLava,
            _ => Shown.PassageDry
        };
    }

    private static Shown WallCap(ArenaMapKind kind)
    {
        return kind switch
        {
            ArenaMapKind.City => Shown.CityWallCap,
            ArenaMapKind.Wilderness => Shown.WildernessWallCap,
            _ => Shown.FogInteriorWallCap
        };
    }

    /// <summary>The chasm surface a material paints, or <see cref="Shown.Floor" /> for any other material.</summary>
    private static Shown Chasm(string material)
    {
        return material switch
        {
            ArenaSceneTextures.WaterMaterialName => Shown.Water,
            ArenaSceneTextures.LavaMaterialName => Shown.Lava,
            ArenaSceneTextures.DryFillMaterialName => Shown.DryFill,
            _ => Shown.Floor
        };
    }

    /// <summary>What a voxel shows.</summary>
    private enum Shown
    {
        Background,
        Floor,
        PlatformTop,
        Water,
        Lava,
        DryFill,
        PassageWater,
        PassageLava,
        PassageDry,
        CityWallCap,
        FogInteriorWallCap,
        WildernessWallCap,
        StoryCap,
        Count
    }
}
