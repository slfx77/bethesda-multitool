using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The game's automap layer of the Arena map document (<see cref="ArenaWorldMapBuilder.AutomapLayerId" />, owner
///     decision 2026-10-14): drawn through AUTOMAP.IMG's palette in ACD.EXE's colors, one pixel per voxel with column 0
///     (east) on the right, transparent where the game draws nothing, checkable and hidden at first, outside the plane
///     group, between the planes and the markers; only with a palette and the level's .INF; and the world source reads the
///     palette from the install.
/// </summary>
public sealed class ArenaWorldAutomapLayerTests
{
    /// <summary>The layers of a level with all three planes, its .INF and the palette, in drawing order.</summary>
    private static readonly string[] LayersWithAutomap =
    [
        ArenaWorldMapBuilder.FloorLayerId, ArenaWorldMapBuilder.WallsLayerId, ArenaWorldMapBuilder.UpperLayerId,
        ArenaWorldMapBuilder.AutomapLayerId, ArenaWorldMapBuilder.MarkersLayerId
    ];

    /// <summary>
    ///     A 4 x 2 interior through TEST.INF (*LEVELUP is slot 2, id 3): row 0 holds the *LEVELUP wall 0x0303 (column 0), a
    ///     plain wall 0x0202, a door 0xB001 and air over a wet chasm (column 3); row 1 is air over a floor. Image column x
    ///     shows voxel column 3 - x, so x 3 is 0x95, x 2 gray 0x35, x 1 the door's 0x4A, x 0 the wet band 0xB4, and row 1
    ///     is transparent (near miss: column 0 on the left would put 0x95 at x 0).
    /// </summary>
    [Fact]
    public void Build_AddsTheGamesAutomapLayer_HiddenBetweenThePlanesAndTheMarkers()
    {
        var planes = ArenaWorldTestData.Planes(4, 2);
        ArenaWorldTestData.Set(planes.Map1, 4, 0, 0, 0x0303);
        ArenaWorldTestData.Set(planes.Map1, 4, 1, 0, 0x0202);
        ArenaWorldTestData.Set(planes.Map1, 4, 2, 0, 0xB001);
        ArenaWorldTestData.Set(planes.Floor, 4, 3, 0, 0x0D00);
        var palette = ArenaAutomapPalette.FromImage(ArenaAutomapTestData.Image());

        var document = ArenaWorldMapBuilder.Build(ArenaWorldTestData.Level(planes), new object(), 0, null, palette)
            .Document;

        Assert.Equal(LayersWithAutomap, document.Layers.Select(static layer => layer.Id));
        var layer = document.Layers[3];
        Assert.Equal(ArenaWorldMapBuilder.AutomapLabel, layer.Label);
        Assert.False(layer.Visible);
        Assert.Null(layer.ExclusiveGroupId);
        Assert.True(document.Layers[0].Visible);
        var raster = Assert.Single(layer.Rasters);
        Assert.Equal(new MapRectangle(0, 0, 512, 256), raster.Bounds);
        Assert.Equal((4, 2), (raster.Image.Width, raster.Image.Height));
        Assert.Equal(Opaque(ArenaAutomapColors.LevelUpColor), Pixel(raster, 3, 0));
        Assert.Equal(Opaque(0x35), Pixel(raster, 2, 0));
        Assert.Equal(Opaque(ArenaAutomapColors.DoorColor), Pixel(raster, 1, 0));
        Assert.Equal(Opaque(ArenaAutomapColors.WetChasmBand), Pixel(raster, 0, 0));
        for (var x = 0; x < 4; x++)
        {
            Assert.Equal(0, Pixel(raster, x, 1).A);
        }
    }

    /// <summary>
    ///     A wilderness level is drawn by the wilderness reader: a wall is 0x30, the road 0x30 and water 0xB4 (near miss: the
    ///     interior reader would draw the wall gray and leave the road empty).
    /// </summary>
    [Fact]
    public void Build_DrawsAWildernessLevelThroughTheWildernessReader()
    {
        var planes = ArenaWorldTestData.Planes(3, 1);
        ArenaWorldTestData.Set(planes.Map1, 3, 0, 0, 0x0202);
        ArenaWorldTestData.Set(planes.Floor, 3, 1, 0, 0x0100);
        ArenaWorldTestData.Set(planes.Floor, 3, 2, 0, 0x0D00);
        var palette = ArenaAutomapPalette.FromImage(ArenaAutomapTestData.Image());

        var raster = Assert.Single(ArenaWorldMapBuilder.Build(
                ArenaWorldTestData.Level(planes, ArenaMapKind.Wilderness), new object(), 0, null, palette).Document
            .Layers.Single(static layer => layer.Id == ArenaWorldMapBuilder.AutomapLayerId).Rasters);

        Assert.Equal(Opaque(ArenaAutomapColors.WildernessGround), Pixel(raster, 2, 0));
        Assert.Equal(Opaque(ArenaAutomapColors.WildernessGround), Pixel(raster, 1, 0));
        Assert.Equal(Opaque(ArenaAutomapColors.WildernessWater), Pixel(raster, 0, 0));
    }

    /// <summary>
    ///     No palette, or no .INF to name the transitions and menu walls (the game never draws a level without it): no
    ///     automap layer.
    /// </summary>
    [Fact]
    public void Build_WithoutAPaletteOrTheInf_AddsNoAutomapLayer()
    {
        var planes = ArenaWorldTestData.Planes(2, 1);
        var palette = ArenaAutomapPalette.FromImage(ArenaAutomapTestData.Image());

        var withoutPalette = ArenaWorldMapBuilder.Build(ArenaWorldTestData.Level(planes), new object(), 0).Document;
        var withoutInf = ArenaWorldMapBuilder.Build(ArenaWorldTestData.Level(planes, withInf: false), new object(), 0,
            null, palette).Document;

        Assert.DoesNotContain(withoutPalette.Layers, static layer => layer.Id == ArenaWorldMapBuilder.AutomapLayerId);
        Assert.DoesNotContain(withoutInf.Layers, static layer => layer.Id == ArenaWorldMapBuilder.AutomapLayerId);
    }

    /// <summary>
    ///     The world source reads AUTOMAP.IMG from the install: with a loose one, START.MIF's map carries the layer and its
    ///     wall (column 0, row 0) is gray at image column 3; without one the map has no such layer and the source says why.
    /// </summary>
    [Fact]
    public async Task WorldSource_ReadsThePaletteFromTheInstall()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = ArenaWorldTestData.CreateInstall();
        using var bare = ArenaWorldTestData.CreateInstall();
        install.Write(ArenaAutomapPalette.FileName, ArenaAutomapTestData.Image());

        var map = await LoadStartMapAsync(install.Root, token);
        await using (var source = ArenaWorldSource.Open(bare.Root))
        {
            var catalog = await source.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry(ArenaWorldIds.Mif("START.MIF"), out var entry));
            var plain = await source.LoadMapAsync(entry, token);
            Assert.NotNull(plain);
            Assert.DoesNotContain(plain.Document.Layers,
                static layer => layer.Id == ArenaWorldMapBuilder.AutomapLayerId);
            Assert.Contains(ArenaAutomapPalette.FileName, source.AutomapUnavailableReason, StringComparison.Ordinal);
        }

        var raster = Assert.Single(map.Document.Layers.Single(static layer =>
            layer.Id == ArenaWorldMapBuilder.AutomapLayerId).Rasters);
        Assert.Equal(Opaque(0x35), Pixel(raster, 3, 0));
        Assert.Equal(0, Pixel(raster, 2, 0).A);
    }

    private static async Task<ArenaWorldMapResult> LoadStartMapAsync(string root, CancellationToken token)
    {
        await using var source = ArenaWorldSource.Open(root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.Mif("START.MIF"), out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);
        Assert.Null(source.AutomapUnavailableReason);
        return map;
    }

    /// <summary>A palette index of the test image, opaque.</summary>
    private static (byte R, byte G, byte B, byte A) Opaque(byte index)
    {
        var (red, green, blue) = ArenaAutomapTestData.Rgb(index);
        return (red, green, blue, byte.MaxValue);
    }

    private static (byte R, byte G, byte B, byte A) Pixel(MapRaster raster, int x, int y)
    {
        var pixels = raster.Image.Pixels.Span;
        var offset = (y * raster.Image.Width + x) * 4;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
    }
}
