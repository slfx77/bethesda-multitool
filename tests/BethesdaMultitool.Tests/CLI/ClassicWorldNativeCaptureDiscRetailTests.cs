using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) that <c>render classic-world</c> detects Fallout: Brotherhood of Steel
///     from either retail disc, and Oblivion PSP from a retail UMD, as Explore detects them, with no <c>--profile</c>:
///     handed the corpus's stored disc (the CHD under <c>../Media</c>, read natively, or a raw image where one is
///     staged), the capture resolves the game and the install root that the session Explore opens for the same path
///     carries (<see cref="ExploreSourcePlanner" />, then <see cref="BethesdaBrowseSource.Open" />): the disc itself. And
///     that a retail disc Explore opens as a plain archive (the Arena CD) is refused, by the same rule
///     (<see cref="AssetBrowseSession.DetectInstallFile" />).
/// </summary>
/// <remarks>
///     Detection only, and cheap: the probe mounts the image and lists its entries, and the Explore session mounts it
///     again to build its tree; no level is read. What the adapter makes of that game and root (the 54 levels of each
///     disc, Xbox LAB_2b refused when it opens; each UMD's zones) is <c>BosLevelWorldRetailTests</c>' and
///     <c>OblivionPspDiscRetailTests</c>' to check, over the same images.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ClassicWorldNativeCaptureDiscRetailTests
{
    /// <summary>⚑ The PS2 disc (ISO 9660, <c>SYSTEM.CNF</c> and <c>DATA\ALL.DDF</c>).</summary>
    [Fact]
    public async Task Ps2Disc_IsDetectedAsExploreDetectsIt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.Consoles.BrotherhoodOfSteelIso();
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 disc image"));
        await AssertDetectedAsExploreDetectsItAsync(disc);
    }

    /// <summary>⚑ The Xbox disc (trimmed XDVDFS, <c>default.xbe</c> and <c>resx\all.ddf</c>).</summary>
    [Fact]
    public async Task XboxDisc_IsDetectedAsExploreDetectsIt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxIso();
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox disc image"));
        await AssertDetectedAsExploreDetectsItAsync(disc);
    }

    /// <summary>
    ///     ⚑ The June 2006 Oblivion PSP UMD (the DVD-shaped CHD the corpus stores) is detected as Explore detects it: the
    ///     game, the image itself as the install root, 3D views and no layer turned off, and the same game and root on the
    ///     session Explore opens for it. Before the PSP readers read an image, the shared rule refused this disc.
    /// </summary>
    [Fact]
    public async Task OblivionPspUmd_IsDetectedAsExploreDetectsIt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string build = "The Elder Scrolls Travels - Oblivion (2006-6-9, PSP - Prototype)";
        var disc = RealAssetPaths.DiscMedia(build, "iND-TESTO090606.chd");
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage(build + " disc image"));
        var install = ClassicWorldNativeCaptureSelection.ResolveInstall(
            new ClassicWorldNativeCaptureOptions(disc, null, null, null, true, null, null));
        await using (install.Source)
        {
            Assert.True(install.Detected);
            Assert.Equal(BethesdaGame.OblivionPsp, install.Source.Profile.Game);
            Assert.Equal(Path.GetFullPath(disc), install.Source.InstallRoot);
            Assert.True(install.Source.OffersScenes);
            Assert.Empty(install.Source.HiddenLayerSets);

            await using var browse = BethesdaBrowseSource.Open(
                ExploreSourcePlanner.Create(disc, TestContext.Current.CancellationToken));
            Assert.Equal(install.Source.Profile.Game, browse.Session.Profile?.Game);
            Assert.Equal(install.Source.InstallRoot, browse.Session.SourcePath);
        }
    }

    /// <summary>
    ///     ⚑ A retail disc whose entries carry a game's install markers but whose game's readers need a directory is
    ///     refused as Explore refuses it: the disc probe names the game (the near miss; the command's former direct call
    ///     to it detected the game and opened the directory-only adapter on the image), the usage error names the game
    ///     and the shared rule's reason, and Explore's session for the same path carries no game. The Arena v1.07 CD
    ///     (<c>GLOBAL.BSA</c> and <c>TEMPLATE.DAT</c> at its root), as the CHD the corpus stores.
    /// </summary>
    /// <param name="game">The game the disc probe names.</param>
    /// <param name="build">The build whose original media holds the disc.</param>
    /// <param name="image">The disc's file name under <c>../Media/&lt;build&gt;</c>.</param>
    [Theory]
    [InlineData(BethesdaGame.Arena, "The Elder Scrolls - Arena (1994-10-18, PC - Final)",
        "Elder Scrolls, The - Chapter One - Arena (USA).chd")]
    public async Task DiscOfAGameWhoseReadersNeedADirectory_IsRefusedAsExploreRefusesIt(BethesdaGame game,
        string build, string image)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.DiscMedia(build, image);
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage(build + " disc image"));
        var probed = ClassicSourceProbe.TryDetectDiscImage(disc);
        Assert.NotNull(probed);
        Assert.Equal(game, probed.Game);

        var failure = Assert.Throws<ArgumentException>(() => ClassicWorldNativeCaptureSelection.ResolveInstall(
            new ClassicWorldNativeCaptureOptions(disc, null, null, null, true, null, null)));
        Assert.Contains("disc image of " + game, failure.Message, StringComparison.Ordinal);

        await using var browse = BethesdaBrowseSource.Open(
            ExploreSourcePlanner.Create(disc, TestContext.Current.CancellationToken));
        Assert.Null(browse.Session.Profile);
        Assert.Equal(Path.GetFullPath(disc), browse.Session.SourcePath);
    }

    /// <summary>Resolves the disc as <c>render classic-world &lt;disc&gt; --list</c> and Explore do.</summary>
    /// <param name="disc">The disc image or its CHD.</param>
    private static async Task AssertDetectedAsExploreDetectsItAsync(string disc)
    {
        var token = TestContext.Current.CancellationToken;
        var install = ClassicWorldNativeCaptureSelection.ResolveInstall(
            new ClassicWorldNativeCaptureOptions(disc, null, null, null, true, null, null));
        await using (install.Source)
        {
            Assert.True(install.Detected);
            Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel, install.Source.Profile.Game);
            Assert.Equal(Path.GetFullPath(disc), install.Source.InstallRoot);
            Assert.True(install.Source.OffersScenes);
            Assert.Equal(["scene.collision"], install.Source.HiddenLayerSets);

            await using var browse = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(disc, token));
            Assert.Equal(install.Source.Profile.Game, browse.Session.Profile?.Game);
            Assert.Equal(install.Source.InstallRoot, browse.Session.SourcePath);
        }
    }
}
