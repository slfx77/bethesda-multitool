using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export.Map;

public class NewVegasMarkerSymbolsTests
{
    private const BethesdaGame Game = BethesdaGame.FalloutNewVegas;

    [Fact]
    public void BareMapHasDistinctCenteredCutoutsInSolidWhiteSquares()
    {
        using var provider = new ArchiveFirstMapMarkerIconProvider(Game, Array.Empty<string>());
        var icons = provider.LoadMapIcons(icon => icon.Bytes, out var fromArchive);
        Assert.Equal(0, fromArchive);
        Assert.Equal(15, icons.Count);
        var silhouettes = new HashSet<string>();
        foreach (var entry in MapMarkerCatalog.For(Game))
        {
            var tile = PngImageDecoder.Decode(icons[entry.BitmapKey(Game)]);
            Assert.Equal(tile.Width, tile.Height);
            var side = tile.Width;
            int left = side, top = side, right = -1, bottom = -1;
            for (var y = 0; y < side; y++)
            for (var x = 0; x < side; x++)
            {
                var p = (y * side + x) * 4;
                var alpha = tile.Pixels[p + 3];
                if (x == 0 || y == 0 || x == side - 1 || y == side - 1)
                    Assert.Equal(byte.MaxValue, alpha);
                if (alpha > 0)
                    Assert.True(tile.Pixels[p] == 255 && tile.Pixels[p + 1] == 255 && tile.Pixels[p + 2] == 255);
                if (alpha >= 128) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
            Assert.True(right > left && bottom > top, entry.DisplayName);
            Assert.InRange(Math.Abs(left - (side - 1 - right)), 0, 2);
            Assert.InRange(Math.Abs(top - (side - 1 - bottom)), 0, 2);
            Assert.True(silhouettes.Add(Convert.ToBase64String(tile.Pixels)), entry.DisplayName);
        }
        Assert.Equal(0, MapMarkerCatalog.Resolve(Game, null).BitmapKey(Game));
        Assert.Equal(0, MapMarkerCatalog.Resolve(Game, 600).BitmapKey(Game));
    }

    [Fact]
    public void AReadableArchiveIconWinsAndOnlyMissingTypesUseTheVector()
    {
        var cityDds = new byte[] { 1, 2, 3 };
        using var provider = new ArchiveFirstMapMarkerIconProvider(Game,
            path => path.EndsWith(@"\icon_map_city.dds", StringComparison.OrdinalIgnoreCase) ? cityDds : null);
        var icons = provider.LoadMapIcons(icon => icon, out var fromArchive);
        Assert.Equal(1, fromArchive);
        Assert.Same(cityDds, icons[1].Bytes);
        Assert.Equal(MapMarkerIconPayloadFormat.Png, icons[2].Format);

        using var fallout3 = new ArchiveFirstMapMarkerIconProvider(BethesdaGame.Fallout3, Array.Empty<string>());
        Assert.Empty(fallout3.LoadMapIcons(icon => icon, out _));
    }
}
