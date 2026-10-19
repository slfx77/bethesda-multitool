using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) that <c>render classic-world</c> detects Fallout: Brotherhood of Steel
///     from either retail disc, Oblivion PSP from a retail UMD and Arena from the v1.07 CD, as Explore detects them, with
///     no <c>--profile</c>: handed the corpus's stored disc (the CHD under <c>../Media</c>, read natively, or a raw image
///     where one is staged), the capture resolves the game and the install root that the session Explore opens for the
///     same path carries (<see cref="ExploreSourcePlanner" />, then <see cref="BethesdaBrowseSource.Open" />): the disc
///     itself, by the one rule (<see cref="AssetBrowseSession.DetectInstallFile" />). The two retail discs that rule
///     refused before (the June 2006 UMD and the Arena CD) are detected now, so its refusal keeps only its synthetic test
///     (an image with Daggerfall's markers, <c>ClassicWorldNativeCaptureCommandTests</c>).
/// </summary>
/// <remarks>
///     Detection only, and cheap: the probe mounts the image and lists its entries, and the Explore session mounts it
///     again to build its tree; no level is read. What the adapter makes of that game and root (the 54 levels of each
///     disc, Xbox LAB_2b refused when it opens; each UMD's zones; the Arena CD's catalog) is
///     <c>BosLevelWorldRetailTests</c>', <c>OblivionPspDiscRetailTests</c>' and <c>ArenaDiscInstallRetailTests</c>' to
///     check, over the same images.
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
    ///     game, the image itself as the install root, 3D views with the adapter's editor layer (the placed objects the game
    ///     hides at load, scene.editor) turned off, and the same game and root on the session Explore opens for it. Before
    ///     the PSP readers read an image, the shared rule refused this disc.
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
            Assert.Equal("scene.editor", Assert.Single(install.Source.HiddenLayerSets));

            await using var browse = BethesdaBrowseSource.Open(
                ExploreSourcePlanner.Create(disc, TestContext.Current.CancellationToken));
            Assert.Equal(install.Source.Profile.Game, browse.Session.Profile?.Game);
            Assert.Equal(install.Source.InstallRoot, browse.Session.SourcePath);
        }
    }

    /// <summary>
    ///     ⚑ The Arena v1.07 CD (<c>GLOBAL.BSA</c> and <c>TEMPLATE.DAT</c> at its root), as the CD-shaped CHD the corpus
    ///     stores, is detected as Explore detects it: the probe names Arena, and the capture resolves the game, the image
    ///     itself as the install root, 3D views and no layer turned off, the same game and root as the session Explore
    ///     opens for it. Before Arena's readers read an image, the shared rule refused this disc; what the adapter reads
    ///     from it (the build tree's catalog) is <c>ArenaDiscInstallRetailTests</c>' to check.
    /// </summary>
    [Fact]
    public async Task ArenaCd_IsDetectedAsExploreDetectsIt()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string build = "The Elder Scrolls - Arena (1994-10-18, PC - Final)";
        var disc = RealAssetPaths.DiscMedia(build, "Elder Scrolls, The - Chapter One - Arena (USA).chd");
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage(build + " disc image"));
        Assert.Equal(BethesdaGame.Arena, ClassicSourceProbe.TryDetectDiscImage(disc)?.Game);
        var install = ClassicWorldNativeCaptureSelection.ResolveInstall(
            new ClassicWorldNativeCaptureOptions(disc, null, null, null, true, null, null));
        await using (install.Source)
        {
            Assert.True(install.Detected);
            Assert.Equal(BethesdaGame.Arena, install.Source.Profile.Game);
            Assert.Equal(Path.GetFullPath(disc), install.Source.InstallRoot);
            Assert.True(install.Source.OffersScenes);
            Assert.Empty(install.Source.HiddenLayerSets);

            await using var browse = BethesdaBrowseSource.Open(
                ExploreSourcePlanner.Create(disc, TestContext.Current.CancellationToken));
            Assert.Equal(install.Source.Profile.Game, browse.Session.Profile?.Game);
            Assert.Equal(install.Source.InstallRoot, browse.Session.SourcePath);
        }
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
