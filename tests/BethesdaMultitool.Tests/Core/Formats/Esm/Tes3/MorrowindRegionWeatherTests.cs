using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;

public sealed class MorrowindRegionWeatherTests
{
    [Theory]
    [InlineData("Red Mountain Region", "0000000000000064", 7)]
    [InlineData("Bitter Coast Region", "0A3C0A000A0A0000", 1)]
    [InlineData("Ascadian Isles Region", "2D2D000005050000", 0)]
    [InlineData("Mournhold Region", "192305140A0500000000", 1)]
    [InlineData("Moesring Mountains Region", "0A0A0014000000001428", 9)]
    public void WorldPreviewUsesRawRegionalWeightAndEarliestTiedSlot(string region, string raw, int slot)
    {
        var id = 0xFF00D000u + (uint)slot;
        var weather = new WeatherRecord { FormId = id };
        var semantic = new RecordCollection
        {
            Game = BethesdaGame.Morrowind, GenericRecords = [Definition(1, region, raw)], Weather = [weather]
        };
        var view = WorldMapOverlayBuilder.BuildFromRecords(semantic, null);
        var cell = new CellRecord { Tes3WeatherRegion = region.ToLowerInvariant() };
        Assert.Same(weather, MorrowindRegionWeather.Resolve(cell, view.Tes3WeatherByRegion, view.WeathersByFormId));
        Assert.Same(weather, MorrowindRegionWeather.Resolve(cell with { Flags = 0x81 }, view.Tes3WeatherByRegion, view.WeathersByFormId));
        Assert.Null(MorrowindRegionWeather.Resolve(cell with { Flags = 1 }, view.Tes3WeatherByRegion, view.WeathersByFormId));
    }

    [Fact]
    public void ADeletedOrMalformedWinningRegionNeverFallsThroughToTheOlderDefinition()
    {
        var first = Definition(1, "Region", "0000000000000064");
        var overrideRecord = Definition(0x02000001, "REGION", "6400000000000000");
        var updated = MorrowindRegionWeather.BuildIndex([overrideRecord, first], BethesdaGame.Morrowind);
        Assert.Equal(0xFF00D000u, updated["region"]);
        foreach (var bad in new[]
        {
            overrideRecord with { Tes3 = Tes3RecordDataReader.Read("REGN", [new RawSubrecord("DELE", [])]) },
            Definition(0x02000001, "Region", "000000000000006300"),
            Definition(0x02000001, "Region", "0000000000000063"),
            Definition(0x02000001, "Region", "FF00000000000064")
        })
            Assert.Empty(MorrowindRegionWeather.BuildIndex([bad, first], BethesdaGame.Morrowind));
        Assert.Empty(MorrowindRegionWeather.BuildIndex([first], BethesdaGame.Skyrim));
        Assert.Null(MorrowindRegionWeather.Resolve(new CellRecord { Tes3WeatherRegion = "Region" }, updated,
            new Dictionary<uint, WeatherRecord>()));
    }

    private static GenericEsmRecord Definition(uint id, string name, string bytes) => new()
    {
        FormId = id, EditorId = name, RecordType = "REGN",
        Tes3 = Tes3RecordDataReader.Read("REGN", [new RawSubrecord("WEAT", Convert.FromHexString(bytes))])
    };
}
