using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     Morrowind's exterior water is one sea at -1 under the whole world (0x51ba20 places it around the player's cell
///     and reads no CELL or LAND record; morrowind-engine.md, "Morrowind exterior sea"), so the catalog gives the world
///     a sea, its exterior cells report that sea and draw no water of their own; interiors keep their own level
///     (Tes3CellWater). The world carries the install's <c>[Water]</c> settings (map-3.md section 4).
/// </summary>
public sealed class MorrowindSeaCatalogTests
{
    private const uint World = WorldspaceRecord.Tes3SyntheticExteriorFormId;

    [Fact]
    public void TheExteriorWorldHasOneSeaThatEveryExteriorCellReports()
    {
        // Every exterior cell lies over the world's sea, so it reports the sea's -1 (the 2D analysis tint, the cell
        // reports and the CLI preview read it), while the views draw the sea once (WorldSpatialIndex adds no per-cell
        // quad under a SeaHeight). Near misses: no water for an exterior cell (the sea vanished from the analysis
        // layers), and a stored exterior level winning over the sea; the engine never reads one (0x51ba6f).
        var catalog = WorldWaterCatalog.Create([MorrowindWorld([])], BethesdaGame.Morrowind);

        Assert.Equal(-1f, catalog.Get(World).SeaHeight);
        Assert.Equal(-1f, catalog.ResolveHeight(Exterior(0x10, 0, null)));
        Assert.Equal(-1f, catalog.ResolveHeight(Exterior(0x11, 1, 25f)));
        Assert.Equal(-1f, catalog.ResolveGrassWaterHeight(Exterior(0x12, 2, null)));
        Assert.Null(catalog.ResolveHeight(Exterior(0x13, 3, null) with { WorldspaceFormId = null }, -1f));
    }

    [Theory]
    [InlineData(0x03, -200f)] // a flooded interior at its INTV or WHGT
    [InlineData(0x83, 0f)] // behaves like an exterior: the sea at 0.0 (0x4e28b0)
    [InlineData(0x01, null)] // no has-water flag: no water
    public void InteriorsKeepTheirOwnLevel(int flags, float? expected)
    {
        var catalog = WorldWaterCatalog.Create([MorrowindWorld([])], BethesdaGame.Morrowind);
        var interior = new CellRecord { FormId = 0x20, Flags = (uint)flags, WaterHeight = -200f };

        Assert.Equal(expected, catalog.ResolveHeight(interior));
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Starfield)]
    public void NoOtherGameHasASea(BethesdaGame game)
    {
        var catalog = WorldWaterCatalog.Create(
            [new WorldspaceRecord { FormId = 0x3C, DefaultWaterHeight = 0, DefaultLandHeight = -2048 }], game);

        Assert.Null(catalog.Get(0x3C).SeaHeight);
    }

    [Fact]
    public void The3DIndexEmitsNoMorrowindExteriorWater()
    {
        // A CELL over the sea and one with a stored level; the 3D view draws the sea instead (MorrowindExteriorSea).
        List<CellRecord> cells = [Exterior(0x10, 0, null), Exterior(0x11, 1, 25f)];
        var data = Data(BethesdaGame.Morrowind, [MorrowindWorld(cells)], cells);

        var index = WorldSpatialIndex.BuildFor3D(data, cells, -1f);

        Assert.Equal(2, index.CellCount);
        Assert.Empty(index.WaterCells);
    }

    [Fact]
    public void TheWorldCarriesTheInstallsWaterSettings()
    {
        // No ini beside the plugin: the shipped [Water] values, as the weather synthesis falls back. Read once.
        var morrowind = Data(BethesdaGame.Morrowind, [], []);
        var settings = morrowind.MorrowindWater;

        Assert.NotNull(settings);
        Assert.Same(settings, morrowind.MorrowindWater);
        Assert.Equal(10, settings.SurfaceTileCount);
        Assert.Equal(4, settings.TileTextureDivisor);
        Assert.Equal(12, settings.SurfaceFps);
        Assert.Equal(0.75f, settings.WorldAlpha);
        Assert.Null(Data(BethesdaGame.Oblivion, [], []).MorrowindWater);
    }

    private static WorldspaceRecord MorrowindWorld(List<CellRecord> cells)
    {
        return new WorldspaceRecord { FormId = World, DefaultWaterHeight = -1f, Cells = cells };
    }

    private static CellRecord Exterior(uint formId, int gridX, float? waterHeight)
    {
        return new CellRecord
        {
            FormId = formId,
            WorldspaceFormId = World,
            GridX = gridX,
            GridY = 0,
            CellWorldSize = 8192,
            Flags = 0x02,
            WaterHeight = waterHeight
        };
    }

    private static WorldViewData Data(BethesdaGame game, List<WorldspaceRecord> worlds, List<CellRecord> cells)
    {
        return new WorldViewData
        {
            Game = game,
            Worldspaces = worlds,
            InteriorCells = [],
            BoundsIndex = [],
            CategoryIndex = [],
            Resolver = FormIdResolver.Empty,
            MapMarkers = [],
            MarkersByWorldspace = [],
            AllCells = cells,
            CellByFormId = cells.ToDictionary(c => c.FormId),
            CellWorldSize = 8192,
            PlacedRefs = PlacedRefIndex.Empty,
            UnlinkedExteriorCells = [],
            UnlinkedMapMarkers = []
        };
    }
}
