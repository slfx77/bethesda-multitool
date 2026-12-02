using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The render cache a world hands out knows its game, so the 2D map draws each game's own triangles
///     (TerrainSurfaceTopology.ForGame) even before the 3D view, which sets the same value, has loaded
///     (MW-legacy-vtex-without-game).
/// </summary>
public sealed class WorldViewDataRenderCacheGameTests
{
    [Fact]
    public void TheRenderCacheTakesTheWorldsGame()
    {
        // Near miss: the cache left at Unknown, which drew Morrowind's squares as the VTEX vertex table and the legacy
        // fixed diagonal until the 3D view loaded.
        var data = Data(BethesdaGame.Morrowind);

        Assert.Equal(BethesdaGame.Morrowind, data.RenderCache.Game);
        Assert.Equal(TerrainTriangleTopology.MorrowindTextureSquares,
            TerrainSurfaceTopology.ForRenderCache(data.RenderCache));
    }

    [Fact]
    public void AGameSetOnTheCacheFirstIsKept()
    {
        // The getter fills an unset game only, as it fills WaterGame. Near miss: overwriting on every read.
        var data = Data(BethesdaGame.Skyrim);
        data.RenderCache.Game = BethesdaGame.Oblivion;

        Assert.Equal(BethesdaGame.Oblivion, data.RenderCache.Game);
    }

    private static WorldViewData Data(BethesdaGame game)
    {
        return new WorldViewData
        {
            Game = game,
            Worldspaces = [],
            InteriorCells = [],
            BoundsIndex = [],
            CategoryIndex = [],
            Resolver = FormIdResolver.Empty,
            MapMarkers = [],
            MarkersByWorldspace = new Dictionary<uint, List<PlacedReference>>(),
            AllCells = [],
            CellByFormId = new Dictionary<uint, CellRecord>(),
            PlacedRefs = PlacedRefIndex.Empty,
            UnlinkedExteriorCells = [],
            UnlinkedMapMarkers = []
        };
    }
}
