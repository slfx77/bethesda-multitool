using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ClassicTextShadowkeyRetailTests
{
    [Fact]
    public async Task ThePackagedCliFindsTheSameItemInAllSixTables()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Shadowkey"));
        var result = await CliExeRunner.RunAsync(["classic", "text", root, "-f", "String1613"],
            TestContext.Current.CancellationToken, TimeSpan.FromMinutes(1));
        Assert.True(result.ExitCode == 0, result.Describe());
        Assert.Contains("stringtable.eng String1613  Bread", result.StandardOutput);
        Assert.Contains("stringtable.fre String1613  Pain", result.StandardOutput);
        Assert.Contains("stringtable.ger String1613  Brot", result.StandardOutput);
        Assert.Contains("stringtable.ita String1613  Pane", result.StandardOutput);
        Assert.Contains("stringtable.spa String1613  Pan", result.StandardOutput);
        Assert.Contains("stringtable.euk String1613  Bread", result.StandardOutput);
        Assert.Contains("6 entries shown.", result.StandardOutput);
    }
}
