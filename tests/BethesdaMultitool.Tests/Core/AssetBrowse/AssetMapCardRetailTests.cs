using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in pins (<c>RUN_BUCKET_B=1</c>) of the Assets card rule outside an installed game on retail files (the owner's
///     rule of 2026-10-27): each source is opened as Explore opens a folder or an archive that is not an install (no
///     profile, so no world adapter); each map file goes through the classic 2D pane's own load
///     (<see cref="AssetLevel2DSource.TryOpenForPane" />), whose outcome, through the real store, decides its target and
///     its surface. The Map Viewer pane's drawing itself is WinUI and not run here.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class AssetMapCardRetailTests
{
    /// <summary>Daggerfall's three world map files, named by the game.</summary>
    private static readonly string[] DaggerfallWorldMaps = ["WOODS.WLD", "CLIMATE.PAK", "POLITIC.PAK"];

    /// <summary>The target of a file whose load has not finished.</summary>
    private static readonly AssetMapTarget ProvisionalTarget = new(AssetMapTargetKind.Classic2D, null, true, null, true);

    /// <summary>The target of a file the pane opened.</summary>
    private static readonly AssetMapTarget OpenedTarget = new(AssetMapTargetKind.Classic2D, null, true, null, false);

    /// <summary>
    ///     Daggerfall's world maps in an ARENA2 folder opened by itself: the Steam build's (below its install root,
    ///     <c>DF\DAGGER</c>) and the 1.0 CD's (its ARENA2 folder, opened by itself). The pane opens all three in each,
    ///     with no fault, so each shows the card. ⛔ Control: each is provisional before its load finishes and goes to
    ///     the probes without a target.
    /// </summary>
    [Fact]
    public void DaggerfallWorldMaps_OutsideAnInstall_ShowTheCard()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var folders = new[]
        {
            RealAssetPaths.SampleDirectory(
                @"Builds\The Elder Scrolls II - Daggerfall (2026-8-31, Steam - Final)\DF\DAGGER\ARENA2")
            ?? RealAssetPaths.Classics.Daggerfall(),
            RealAssetPaths.Classics.DaggerfallCdArena2()
        }.OfType<string>().ToArray();
        Assert.SkipWhen(folders.Length == 0, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));

        foreach (var folder in folders)
        {
            // Explore opens such a folder as a plain folder: it is no install root, so no game claims it.
            using var asInstall = AssetBrowseSession.TryOpenGameRoot(folder,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Null(asInstall);
            using var session = AssetBrowseSession.OpenFolder(folder);
            Assert.Null(session.Profile);
            var states = new AssetLevel2DOpenStates();
            var faults = new List<Exception>();
            foreach (var name in DaggerfallWorldMaps)
            {
                var node = Assert.Single(session.Root.Children,
                    child => child.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                Assert.Equal(ProvisionalTarget, AssetMapTarget.Resolve(node, true, null, null, states.StateOf));

                var source = AssetLevel2DSource.TryOpenForPane(session, node, faults.Add,
                    TestContext.Current.CancellationToken);
                Assert.True(source is { Layers.Count: > 0 }, $"{folder}: {name} did not open in the 2D pane.");
                (source as IDisposable)?.Dispose();
                states.Record(node, true);

                var target = AssetMapTarget.Resolve(node, true, null, null, states.StateOf);
                Assert.Equal(OpenedTarget, target);
                Assert.Equal(AssetPreviewSurface.MapCard, AssetPreviewRouting.Select(null, node, false, target));
                Assert.Equal(AssetPreviewSurface.ContentProbe, AssetPreviewRouting.Select(null, node, false));
            }

            Assert.Empty(faults);
        }
    }

    /// <summary>
    ///     The Oblivion mobile JAR opened as a plain archive (no profile, standing in for a copy nothing recognizes):
    ///     l01_r.jtm, which no script names, does not open in the 2D pane, so it has no target and keeps its own preview;
    ///     a level a script pairs with its atlas opens and shows the card. Neither outcome is a reader fault. ⛔ Control:
    ///     both come from the same source, store and calls.
    /// </summary>
    [Fact]
    public void OblivionMobileLevels_OutsideAnInstall_TakeTheCardOnlyWhenThePaneOpensThem()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.OblivionMobileJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion mobile"));
        using var session = AssetBrowseSession.OpenArchive(jar,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Null(session.Profile);
        var states = new AssetLevel2DOpenStates();
        var faults = new List<Exception>();
        var levels = AssetTreeWalk.Leaves(session.Root)
            .Where(static leaf => leaf.Name.EndsWith(".jtm", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        foreach (var level in levels)
        {
            var source = AssetLevel2DSource.TryOpenForPane(session, level, faults.Add,
                TestContext.Current.CancellationToken);
            states.Record(level, source is { Layers.Count: > 0 });
            (source as IDisposable)?.Dispose();
        }

        Assert.Empty(faults);
        var orphan = Assert.Single(levels,
            static leaf => leaf.Name.Equals("l01_r.jtm", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(AssetLevel2DOpenState.Refused, states.StateOf(orphan));
        Assert.Null(AssetMapTarget.Resolve(orphan, true, null, null, states.StateOf));
        Assert.Equal(AssetPreviewSurface.ContentProbe, AssetPreviewRouting.Select(null, orphan, false));

        var opened = levels.Where(level => states.StateOf(level) == AssetLevel2DOpenState.Opens).ToArray();
        Assert.NotEmpty(opened);
        foreach (var level in opened)
        {
            var target = AssetMapTarget.Resolve(level, true, null, null, states.StateOf);
            Assert.Equal(OpenedTarget, target);
            Assert.Equal(AssetPreviewSurface.MapCard, AssetPreviewRouting.Select(null, level, false, target));
        }

        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{opened.Length} of {levels.Length} levels open in the 2D pane and show the card; l01_r keeps its preview.");
    }
}
