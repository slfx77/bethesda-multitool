using BethesdaMultitool.Core.Formats.Travels.Saves;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Saves;

/// <summary>
///     The names an Oblivion mobile save's numbers take from the shipping JARs. Expected English names were read from
///     the 2006-7-14 build's <c>lang_0.txt</c> by id: 12 Archer (class row 4 is text id 8 + 4), 181 Iron Battle Axe
///     (weapon row 1), 108 Leather Bracer (armor row 1), 149 Minor Healing Potion (potion row 1).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class OblivionMobileSaveNamesRetailTests
{
    [Fact]
    public void TheEnglishJarNamesClassesAndItemsThroughStartupScr()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.OblivionMobileJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("Oblivion mobile JAR"));

        var names = Assert.IsType<OblivionMobileSaveNames>(OblivionMobileSaveNames.TryLoad(jar));

        Assert.Equal(OblivionMobileSaveBuild.English, names.Build);
        Assert.Equal("Monk", names.ClassName(1));
        Assert.Equal("Archer", names.ClassName(4));
        Assert.Equal("Battlemage", names.ClassName(8));
        Assert.Null(names.ClassName(9));
        Assert.Equal("Iron Battle Axe", names.ItemName(0, 1));
        Assert.Equal("Leather Bracer", names.ItemName(1, 1));
        Assert.Equal("Minor Healing Potion", names.ItemName(2, 1));
        Assert.Null(names.ItemName(3, 1));
    }

    [Theory]
    [InlineData("2007-9-10")]
    [InlineData("2007-9-20")]
    public void EachChinaJarIsAChinaBuildWithNamedRows(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.OblivionMobileChinaJar(date);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage($"Oblivion mobile China {date} JAR"));

        var names = Assert.IsType<OblivionMobileSaveNames>(OblivionMobileSaveNames.TryLoad(jar));

        Assert.Equal(OblivionMobileSaveBuild.China, names.Build);
        Assert.False(string.IsNullOrEmpty(names.ClassName(1)));
        Assert.False(string.IsNullOrEmpty(names.ItemName(0, 1)));
        Assert.False(string.IsNullOrEmpty(names.ItemName(1, 1)));
        Assert.False(string.IsNullOrEmpty(names.ItemName(2, 1)));
    }
}
