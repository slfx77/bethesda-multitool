using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Export.Map;

public class MapMarkerIconProviderTests
{
    [Fact]
    public void TheProductContainsNoBundledMarkerPngs()
    {
        var resources = typeof(MapMarkerIconProvider).Assembly.GetManifestResourceNames();
        Assert.DoesNotContain(resources, name => name.Contains(".MapMarkers.", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(BethesdaGame.Skyrim, 52)]
    [InlineData(BethesdaGame.Fallout4, 81)]
    [InlineData(BethesdaGame.Fallout76, 96)]
    public void MapTypesNameDistinctInstalledSymbols(BethesdaGame game, int count)
    {
        var symbols = MapMarkerCatalog.For(game).Select(entry => entry.MovieSymbol).OfType<string>().ToArray();
        Assert.Equal(count, symbols.Length);
        Assert.Equal(count, symbols.Distinct(StringComparer.Ordinal).Count());
    }
}
