using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The 2D map's water appearance per cell (<see cref="WorldRenderCache.GetWaterAppearance" />), replacing the
///     Shallow/Deep-only palette: the whole WATR the 3D view binds (WaterAppearance.FromWaterRecord), so the zenith
///     formulas get the reflection colour, ANAM opacity and the FNAM reflective flag. The game determines whether a
///     missing authored WATR has an engine default. Byte order and endpoint mirroring are pinned in WaterAppearanceTests.
/// </summary>
public sealed class WorldRenderCacheWaterAppearanceTests
{
    [Fact]
    public void TheCellsWaterKeepsWhatThePaletteDropped()
    {
        var world = new WorldspaceRecord { FormId = 0x100, DefaultWaterHeight = 0f, WaterFormId = 0x300 };
        var record = new WaterRecord
        {
            FormId = 0x300,
            Opacity = 60,
            WaterFlags = [0x00], // FNAM: not reflective
            VisualProperties = new Dictionary<string, object?>
            {
                ["ShallowColor"] = 0x00_33_55_77u, ["DeepColor"] = 0x00_11_22_44u, ["ReflectionColor"] = 0x00_99_88_77u
            }
        };
        var cache = new WorldRenderCache
        {
            WaterCatalog = WorldWaterCatalog.Create([world], BethesdaGame.Oblivion),
            WaterRecords = new Dictionary<uint, WaterRecord> { [record.FormId] = record },
            Game = BethesdaGame.Oblivion
        };
        var cell = new CellRecord { FormId = 0x500, WorldspaceFormId = world.FormId, GridX = 0, GridY = 0 };

        var water = Assert.IsType<WaterAppearance>(cache.GetWaterAppearance(cell));

        Assert.Equal(((byte)0x77, (byte)0x55, (byte)0x33), water.Shallow);
        Assert.Equal(((byte)0x44, (byte)0x22, (byte)0x11), water.Deep);
        Assert.Equal(((byte)0x77, (byte)0x88, (byte)0x99), water.Reflection);
        Assert.Equal(0.6f, water.Surface.Opacity);
        Assert.False(water.IsReflective);
        Assert.False(water.IsLava);
    }

    [Fact]
    public void MissingWaterCatalogGivesNoAppearance()
    {
        var cell = new CellRecord { FormId = 0x500, WorldspaceFormId = 0x100, GridX = 0, GridY = 0 };
        Assert.Null(new WorldRenderCache().GetWaterAppearance(cell));
    }

    [Theory]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Oblivion)]
    public void MissingWaterRecordUsesTheGamesDefaultWhenAvailable(BethesdaGame game)
    {
        var world = new WorldspaceRecord { FormId = 0x100, DefaultWaterHeight = 0f, WaterFormId = 0x300 };
        var cell = new CellRecord { FormId = 0x500, WorldspaceFormId = world.FormId, GridX = 0, GridY = 0 };
        var cache = new WorldRenderCache
        {
            WaterCatalog = WorldWaterCatalog.Create([world], game),
            WaterRecords = new Dictionary<uint, WaterRecord>(),
            Game = game
        };
        var appearance = cache.GetWaterAppearance(cell);

        if (game == BethesdaGame.Oblivion)
        {
            // Missing authored water and missing form 0x18 select TES4's built-in water.
            var water = Assert.IsType<WaterAppearance>(appearance);
            Assert.Equal(((byte)0, (byte)128, (byte)128), water.Shallow);
            Assert.Equal(((byte)0, (byte)0, (byte)25), water.Deep);
            Assert.Equal(0.75f, water.Surface.Opacity);
        }
        else
        {
            Assert.Null(appearance);
        }
    }
}
