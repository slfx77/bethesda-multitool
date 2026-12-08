using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class WorldMapOverlayBuilderOblivionMoonTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData(64, 0.125f)]
    public void BuildFromRecords_ResolvesTheTwoMoonSizesIndependently(int? secundaSize, float? expectedSecunda)
    {
        var settings = new List<GameSettingRecord>
        {
            new() { EditorId = "iMasserSize", IntValue = 100 },
            new() { EditorId = "fSunXExtreme", FloatValue = 2000f }
        };
        if (secundaSize.HasValue)
        {
            settings.Add(new GameSettingRecord { EditorId = "iSecundaSize", IntValue = secundaSize });
        }

        var world = WorldMapOverlayBuilder.BuildFromRecords(
            new RecordCollection { Game = BethesdaGame.Oblivion, GameSettings = settings }, null);

        Assert.Equal(0.1953125f, world.MoonPrimaryHalfSizeFraction);
        Assert.Equal(expectedSecunda, world.MoonSecondaryHalfSizeFraction);
    }
}
