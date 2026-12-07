using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): with Include subfolders, a game's Data root lists every file of the game once
///     (ASSET-RECURSIVE), opened as Explore opens it (<see cref="ExploreSourcePlanner" />, then
///     <see cref="BethesdaBrowseSource.Open" /> with the content sniff).
///     <para>
///         The pinned count, 159,163, is the app's own reading for exactly this fixture, the corpus build
///         <c>Fallout 3 (2026-2-15, Steam - Final)</c>'s <c>Data</c> folder: "Assets presentation prepared: 159,163
///         file(s)" (TestOutput/evidence-20261116/looks/run-01-model-previews-fo3-t3.txt:74, 2026-11-16, the same
///         opening path). A corpus build directory changes only when CorpusTool repopulates it, so the number holds for
///         that fixture; another install of the game would not be read by this test. Should it disagree, the app is
///         measured again before the literal changes. The two equalities beside it are independent of the literal.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class AssetGalleryRecursionRetailTests
{
    private const string Fallout3Data = @"Builds\Fallout 3 (2026-2-15, Steam - Final)\Data";
    private const int MeasuredFallout3DataFiles = 159_163;

    /// <summary>
    ///     The root's recursive listing holds every file once: the measured count, the selection's file count and the
    ///     file system's own count of distinct normalized paths. Near misses: a listing of the root's own files (a few
    ///     dozen), a walk into containers (more than the file system lists) or one that lists a node twice.
    /// </summary>
    [Fact]
    public async Task Fallout3DataRoot_ListsEveryFileOnce()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = RealAssetPaths.SampleDirectory(Fallout3Data);
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("The Fallout 3 2026-2-15 Steam build's Data folder"));
        var cancellationToken = TestContext.Current.CancellationToken;

        // The browser owns the source once published; the source's own disposal after it is harmless.
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(data, cancellationToken),
            sniffContent: true, cancellationToken);
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(source, cancellationToken);
        var selection = new AssetTreeSelection(browser.Current!);
        using var gallery = new AssetGalleryProjection(selection, "", AssetKindFilter.All, recursive: true);
        var timer = Stopwatch.StartNew();

        Assert.True(gallery.TryShowFolder(source.Session.Root));

        var elapsed = timer.Elapsed.TotalMilliseconds;
        var paths = new HashSet<string>(VfsPath.Comparer);
        foreach (var entry in source.Session.FileSystem.EnumerateFiles(string.Empty))
        {
            var path = VfsPath.Normalize(entry.Path);
            if (path.Length > 0)
            {
                paths.Add(path);
            }
        }

        var fileCount = gallery.Items.Count(node => node.Kind != AssetNodeKind.Folder);
        Assert.Equal(paths.Count, fileCount);
        Assert.Equal(selection.FileCount, fileCount);
        Assert.Equal(gallery.Items.Count, gallery.Items.Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.Equal(MeasuredFallout3DataFiles, fileCount);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"Listed {fileCount:N0} files at the Data root in {elapsed:F1} ms."));
    }
}
