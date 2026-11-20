using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The textured top view of a Daggerfall wilderness (owner rulings 2026-10-13 and 2026-10-26: 2D follows 3D): the
///     up-facing front of every surface of the very scene the 3D view draws (<see cref="WorldTopDown" />), the ground and
///     the city's roofs, and its scenery and the city's flats as their sprites laid flat
///     (<see cref="DaggerfallTopViewFlats" />), rendered as lazily built tiles.
/// </summary>
/// <remarks>
///     The ladder runs from 64 pixels a terrain tile (approximation A8: a tile shows texels 1 to 63 of its 64 x 64
///     record, 62 across, so a pixel is within one texel) down to 1, over the 255 x 255 drawn tiles from the block's
///     north-west corner. The scene it walks is the 3D scene, its scenery chunks included (<see cref="Scene" />): every
///     nature flat is drawn as its sprite laid flat at the game's size and at the height of its top
///     (<see cref="DaggerfallTopViewFlats" />; until DF-FLATS-TOP-VIEWS the chunks were left out, their billboards
///     standing upright). A flat on the block's north rows reaches past the ladder's north edge and is drawn where it
///     lies inside (<see cref="TopDownCensus.LaidBillboardTrianglesOutsideLadder" /> counts it). The hidden sets are
///     the adapter's (<see cref="DaggerfallWorldDocumentSource.HiddenLayerSets" />).
/// </remarks>
internal static class DaggerfallWildernessTopView
{
    /// <summary>The top view layer.</summary>
    public const string TopLayerId = "daggerfall.wilderness.top";

    /// <summary>The top view layer's label.</summary>
    public const string TopLayerLabel = "Top view (textures)";

    /// <summary>The finest level: 64 pixels a terrain tile (approximation A8).</summary>
    public const int FinestPixelsPerTile = 64;

    /// <summary>The drawn tiles on each axis.</summary>
    public const int Tiles = DaggerfallTerrainMaps.Side - 1;

    /// <summary>The ladder: 64 pixels a tile down to 1, from the block's north-west corner (map (0, 0)).</summary>
    /// <returns>The ladder.</returns>
    public static TopDownLevelLadder Ladder()
    {
        return TopDownLevelLadder.ForCells(new MapPoint(0, 0), DaggerfallTerrainTables.TileUnits, Tiles, Tiles,
            FinestPixelsPerTile);
    }

    /// <summary>
    ///     The options: the ladder, the adapter's hidden sets and the flats laid flat
    ///     (<see cref="DaggerfallTopViewFlats.Lay" />).
    /// </summary>
    /// <returns>The options.</returns>
    public static TopDownBuildOptions Options()
    {
        return new TopDownBuildOptions(Ladder())
        {
            LayBillboard = DaggerfallTopViewFlats.Lay,
            HiddenLayerSets = new HashSet<string>(DaggerfallWorldDocumentSource.HiddenLayerSets, StringComparer.Ordinal)
        };
    }

    /// <summary>The scene the top view walks: the 3D scene's ground, its scenery chunks and its city blocks.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The scene.</returns>
    public static WorldSceneDocument Scene(DaggerfallWildernessLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return new WorldSceneDocument(DaggerfallWildernessFrame.Coordinates(level.Document.Id),
            DaggerfallWorldFrame.WorldUp, DaggerfallWildernessUnits.Units,
            DaggerfallWildernessSceneBuilder.Bounds())
        {
            Instances = DaggerfallWildernessSceneBuilder.Instances(level, true)
        };
    }

    /// <summary>Builds the level's surface set through the adapter's own model read (never the content provider).</summary>
    /// <param name="level">The level.</param>
    /// <param name="loadModel">The adapter's gate-free model read by key.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The surface set.</returns>
    public static Task<TopDownSurfaceSet> BuildAsync(DaggerfallWildernessLevel level,
        Func<string, CancellationToken, ValueTask<ModelDocument?>> loadModel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(loadModel);
        return WorldTopDown.BuildAsync(Scene(level), loadModel, Options(), cancellationToken);
    }
}
