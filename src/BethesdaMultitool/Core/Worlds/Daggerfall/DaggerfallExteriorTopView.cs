using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The textured top view of a Daggerfall exterior (owner decision 2026-10-14: a 2D map shows the picture the 3D view
///     draws, painted from its textures, with the game's own automap colors as another layer): the up-facing front of every
///     surface of the very scene document the exterior's 3D view opens (<see cref="WorldTopDown" />), its ground tiles and
///     its roofs, rendered as lazily built tiles. FALL.EXE draws no such picture; its town automap stays a layer of the
///     map (<see cref="DaggerfallExteriorMapBuilder.GameColorsLayerId" />), hidden under this one (owner call O-1).
/// </summary>
/// <remarks>
///     <para>
///         <b>Scene.</b> <see cref="Scene" /> is <see cref="DaggerfallExteriorSceneBuilder.Build" />'s own document, so the
///         top view walks the 3D view's instances (one per resolved slot, keyed by the block, the location's climate set at
///         the default moment and the slot's ground shift, placed at its grid cell), never a copy of them (design review
///         DR-S9). The block keys are read whole: the ground in the moment's set (winter for climate classes 1, 3 and 5,
///         owner decision O-W4), the scenery roots and the models; FALL.EXE's north-row stamp reaches the top view through
///         the key (map row 14 of a stamped wall block is left to the terrain, as in the game, verifier V-2). The sky is the
///         document's screen background, which a top view never reads.
///     </para>
///     <para>
///         <b>What is drawn.</b> The hidden sets are the adapter's
///         (<see cref="DaggerfallWorldDocumentSource.HiddenLayerSets" />, the editor set; the RMB reader fills only
///         <c>scene.terrain</c>, which stays drawn). Fronts only: every placed plane stores its corners right-handed
///         about its authored normal (verifier towns-9: 0 against on 89,180 town planes). Approximations, each stated:
///         A-T1 flats, persons and scenery sprites (every billboard the scene places) are drawn as their sprites laid
///         flat, as FALL.EXE's flat matrix lays them under a camera looking straight down, north up, at the game's size
///         and at the height of their top (<see cref="DaggerfallTopViewFlats" />; until DF-FLATS-TOP-VIEWS they were
///         not drawn at all); A-T2 at 0.25 pixel a block unit model textures are box-averaged where a pixel spans more
///         than one texel (<see cref="TopDownCensus.MinifiedTriangles" /> counts them; owner call O-4); A-T3 the ground
///         FALL.EXE leaves to the terrain (tile 0xFF, or record (t &amp; 0x3F) &gt;= 0x38) is transparent, because the
///         exterior entry has no terrain (its wilderness entry draws it); A-T4 the ground's tile edges lie one block
///         unit south of the ladder's pixel edges (the ground's corners lie one unit south of the block square), so
///         every tile owns exactly 64 finest rows and samples exactly, but its edges are not pixel-aligned.
///     </para>
///     <para>
///         <b>Ladder.</b> <see cref="Ladder" /> is the map's default frame
///         (<see cref="DaggerfallExteriorMapBuilder.DefaultFrame" />, the grid padded by 256 block units), in 256-unit
///         ground tiles at 64 pixels a tile down to 1: the padding holds the ground's one-unit spill south of row 0 and
///         the largest retail model spill past the grid (Arkbridge, 16 units), so
///         <see cref="TopDownCensus.TrianglesOutsideLadder" /> is 0 on retail (Bucket-B pin; a laid flat that reaches
///         past the ladder, as the retail sub-block flats stored block-absolute can, is counted apart in
///         <see cref="TopDownCensus.LaidBillboardTrianglesOutsideLadder" /> and drawn where it lies inside). No cell
///         grid: a sloped roof breaks the direct path's precondition, so every coarse level renders by reduction.
///     </para>
///     <para>
///         <b>Failure.</b> A block whose model does not load leaves the set without it and a census entry; the tile source
///         refuses such a set (<see cref="TopDownTileSource" />), so the whole layer shows as failed with the reasons, and
///         the CLI refuses it the same way (design review DR-M1).
///     </para>
/// </remarks>
internal static class DaggerfallExteriorTopView
{
    /// <summary>The top view layer.</summary>
    public const string TopLayerId = "daggerfall.exterior.top";

    /// <summary>The top view layer's label.</summary>
    public const string TopLayerLabel = "Top view (textures)";

    /// <summary>A ground tile's side in block units, the ladder's cell.</summary>
    public const int TileUnits = 256;

    /// <summary>The finest level: 64 pixels a ground tile, 0.25 pixel a block unit (approximation A-T2, owner call O-4).</summary>
    public const int FinestPixelsPerTile = 64;

    /// <summary>Whether an exterior offers a top view: at least one slot's block resolved.</summary>
    /// <param name="level">The level.</param>
    /// <returns>True when the scene places at least one block.</returns>
    public static bool Offers(DaggerfallExteriorLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return level.ResolvedCount > 0;
    }

    /// <summary>The ladder: the map's default frame in ground tiles, 64 pixels a tile down to 1 (see the type remarks).</summary>
    /// <param name="layout">The location's layout, with at least one slot.</param>
    /// <returns>The ladder.</returns>
    public static TopDownLevelLadder Ladder(DaggerfallExteriorLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var frame = DaggerfallExteriorMapBuilder.DefaultFrame(layout);
        return TopDownLevelLadder.ForCells(new MapPoint(frame.X, frame.Y), TileUnits,
            (int)Math.Round(frame.Width / TileUnits), (int)Math.Round(frame.Height / TileUnits), FinestPixelsPerTile);
    }

    /// <summary>
    ///     The options: the ladder, the adapter's hidden sets and the flats laid flat
    ///     (<see cref="DaggerfallTopViewFlats.Lay" />); fronts only, no cell grid, no tie priority.
    /// </summary>
    /// <param name="layout">The location's layout.</param>
    /// <returns>The options.</returns>
    public static TopDownBuildOptions Options(DaggerfallExteriorLayout layout)
    {
        return new TopDownBuildOptions(Ladder(layout))
        {
            LayBillboard = DaggerfallTopViewFlats.Lay,
            HiddenLayerSets = new HashSet<string>(DaggerfallWorldDocumentSource.HiddenLayerSets, StringComparer.Ordinal)
        };
    }

    /// <summary>The scene the top view walks: the exterior's 3D scene document itself (see the type remarks).</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The source's content provider (the document carries it; the top view never calls it).</param>
    /// <returns>The scene.</returns>
    public static WorldSceneDocument Scene(DaggerfallExteriorLevel level, IWorldSceneContentProvider content)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        return DaggerfallExteriorSceneBuilder.Build(level, content).Document;
    }

    /// <summary>Builds the level's surface set through the adapter's own gate-free model read (never the content provider).</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The source's content provider, which the scene document carries.</param>
    /// <param name="loadModel">The adapter's gate-free model read by key.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The surface set.</returns>
    /// <exception cref="InvalidDataException">Unresolved assets left the exterior without any drawable surfaces.</exception>
    public static async Task<TopDownSurfaceSet> BuildAsync(DaggerfallExteriorLevel level, IWorldSceneContentProvider content,
        Func<string, CancellationToken, ValueTask<ModelDocument?>> loadModel, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(loadModel);
        var missingAssets = new List<DocumentText>();
        var surface = await WorldTopDown.BuildAsync(Scene(level, content), ReadBlockAsync, Options(level.Layout),
            cancellationToken).ConfigureAwait(false);
        if (surface.Census.TrianglesKept == 0 && missingAssets.Count > 0)
        {
            var catalog = SharedStrings.Create();
            var reasons = missingAssets.Select(message => message.Resolve(catalog)).Distinct(StringComparer.Ordinal);
            throw new InvalidDataException("The textured exterior could not be drawn. " + string.Join("; ", reasons));
        }

        return surface;

        async ValueTask<ModelDocument?> ReadBlockAsync(string key, CancellationToken token)
        {
            var model = await loadModel(key, token).ConfigureAwait(false);
            if (model is not null)
            {
                missingAssets.AddRange(model.Diagnostics.Where(static diagnostic => diagnostic.Code is
                        DaggerfallRmbSceneDiagnostics.GroundUnresolved or DaggerfallSceneDiagnostics.MeshUnresolved or
                        DaggerfallSceneDiagnostics.FlatUnresolved or DaggerfallSceneDiagnostics.SlotUnresolved)
                    .Select(static diagnostic => diagnostic.Message));
            }

            return model;
        }
    }
}
