using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in pin (<c>RUN_BUCKET_B=1</c>) of the PS3 archive twin rule (<see cref="AssetArchiveTwins" />) on the New
///     Vegas PlayStation 3 final's second texture archive, which holds the build's two twins (docs/formats/reference/
///     console-builds.md, TWINS): pipboyarm01 and pipboyarm01_n, each a 3PZO .ddx beside a .dds of the same name.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class AssetArchiveTwinsRetailTests
{
    private const string Archive = "FALLOUT - TEXTURES2.BSA";

    /// <summary>
    ///     Every file of the archive checked: exactly the two .ddx are kept, each with its own .dds. Near miss: a 3PZO
    ///     .ddx without a twin kept, or a pair missed because its names differ in case.
    /// </summary>
    [Fact]
    public void TheArchivesTwoPairsAreKept()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.NewVegasBuilds.Ps3Final2010(Archive);
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("The PlayStation 3 New Vegas " + Archive));
        using var session = AssetBrowseSession.OpenArchive(path);
        var leaves = AssetTreeWalk.Leaves(session.Root).ToArray();

        var kept = AssetArchiveTwins.Find(leaves, AssetArchiveTwins.HeadReader(session.FileSystem));

        Assert.Equal(["pipboyarm01.ddx", "pipboyarm01_n.ddx"],
            kept.Keys.Select(node => node.Name).Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        Assert.All(kept, pair => Assert.Equal(Path.ChangeExtension(pair.Key.VirtualPath, ".dds"),
            pair.Value.VirtualPath, ignoreCase: true));
    }
}
