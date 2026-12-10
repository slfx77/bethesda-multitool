using BethesdaMultitool.Core.Formats.Travels.Saves;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Saves;

/// <summary>
///     The names a Stormhold save's numbers take from the shipping JAR. The pairings were settled by reading the game's
///     save and load paths: a new Barbarian carries items 1 and 27, map 1 is the camp, race 1 is the Barbarian's.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class TravelsSaveNamesRetailTests
{
    [Fact]
    public void StormholdsTablesNameTheNumbersItsSavesStore()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("Stormhold JAR"));

        var names = Assert.IsType<TravelsSaveNames>(TravelsSaveNames.TryLoad(BethesdaGame.Stormhold, jar));

        Assert.Equal(109, names.Items.Count);
        Assert.Equal("Miner Pick", names.Items[1]);
        Assert.Equal(1, names.ItemTypes[1]);
        Assert.Equal("Padded Cloth", names.Items[27]);
        Assert.Equal(12, names.ItemTypes[86]);
        Assert.Equal(17, names.ItemTypes[109]);
        Assert.Equal("Dungeon Camp", names.Maps[1]);
        Assert.Equal("North Slope", names.Maps[2]);
        Assert.Equal(37, names.Maps.Count);
        Assert.Equal("Barbarian", names.ClassNames[0]);
        Assert.Equal(new[] { "Redguard", "Nord", "Breton", "High Elf", "Wood Elf", "Dark Elf" }, names.RaceNames.ToArray());
        Assert.Equal(25, names.Spells.Count);
        Assert.Equal(41, names.Monsters.Count);
    }
}
