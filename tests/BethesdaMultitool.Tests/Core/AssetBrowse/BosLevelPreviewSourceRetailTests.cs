using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Brotherhood of Steel level preview (BoS level plan, slice S6) on every
///     opening Explore makes of the two discs: the PS2 build folder, the PS2 disc image (the staged .iso, else the corpus
///     .chd, read natively), the Xbox <c>extracted</c> folder and the Xbox disc image (XDVDFS). Each opens the source the way
///     Explore does (<see cref="ExploreSourcePlanner" />, then <see cref="BethesdaBrowseSource.Open" />) and selects BAR in
///     the tree. The figures are the scene reader's own retail pins (BosLevelSceneRetailTests,
///     BosLevelSceneXboxRetailTests and BosLevelSceneGroundRetailTests), never read back from the preview.
/// </summary>
/// <param name="output">The run's log, which records each level's preview figures.</param>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelPreviewSourceRetailTests(ITestOutputHelper output)
{
    private const string Ps2Bar = "DATA/C1/BAR/BAR.DDF";
    private const string XboxBar = "resx/c1/BAR/BAR.ddf";
    private const string XboxLab2b = "resx/c3/LAB_2b/LAB_2b.ddf";

    /// <summary>The PS2 BAR's drawn element nodes and their kept triangles (S4 census).</summary>
    private static readonly (int Elements, long Triangles) Ps2BarElements = (425, 90404L);

    /// <summary>The Xbox BAR's: 524 elements over the same 90,404 triangles (S5 census).</summary>
    private static readonly (int Elements, long Triangles) XboxBarElements = (524, 90404L);

    /// <summary>
    ///     The nodes the preview hides in BAR on either disc: the markers node and its 246 markers, and the collision root
    ///     and its 358 drawn ground records (S7: the Xbox ground tables are the PS2's), 247 + 359.
    /// </summary>
    private const int BarHiddenNodes = 606;

    /// <summary>
    ///     ⚑ The PS2 build folder: BAR.DDF and BAR.CLP are candidates; BAR previews on the PS2 with its 425 elements and
    ///     90,404 triangles, the default-off markers and collision sets hidden (no ground record keeps a mesh), its textures
    ///     within the presenter's pixel allowance. ⛔ Controls: BAR_T.CLP and ALL.DDF are not candidates, and ALL.DDF is
    ///     declined by content as the 85-record master table.
    /// </summary>
    [Fact]
    public async Task Ps2BuildFolder_PreviewsBar()
    {
        var build = RequireDirectory(RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(),
            "Fallout: Brotherhood of Steel PS2 build tree");
        var token = TestContext.Current.CancellationToken;
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(build, token));
        var session = source.Session;

        Assert.True(BosLevelPreviewSource.IsCandidate(Leaf(session, "DATA/C1/BAR/BAR.CLP")));
        Assert.False(BosLevelPreviewSource.IsCandidate(Leaf(session, "DATA/C1/BAR/BAR_T.CLP")));
        var master = Leaf(session, "DATA/ALL.DDF");
        Assert.False(BosLevelPreviewSource.IsCandidate(master));
        var declined = await BosLevelPreviewSource.PrepareAsync(session, master, token);
        Assert.Equal("ALL.DDF: master table, not a level (85 level records: open a level's own .DDF).", declined.Reason);

        var bar = await PrepareBarAsync(session, Ps2Bar, "PS2");
        Assert.Equal(Ps2BarElements, ElementTotals(bar.Document!));
    }

    /// <summary>⚑ The PS2 disc image: BAR previews out of the image with the build folder's figures.</summary>
    [Fact]
    public async Task Ps2DiscImage_PreviewsBar()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.Consoles.BrotherhoodOfSteelIso();
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 disc image"));
        var token = TestContext.Current.CancellationToken;
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(disc, token));

        var bar = await PrepareBarAsync(source.Session, Ps2Bar, "PS2");

        Assert.Equal(Ps2BarElements, ElementTotals(bar.Document!));
    }

    /// <summary>
    ///     ⚑ The Xbox <c>extracted</c> folder: BAR previews on the Xbox with its 524 elements over 90,404 triangles.
    ///     ⛔ Control: LAB_2b, whose world the Xbox disc does not ship, passes the name gate and is declined by content.
    /// </summary>
    [Fact]
    public async Task XboxExtractedFolder_PreviewsBarAndDeclinesLab2b()
    {
        var root = RequireDirectory(RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted(),
            "Fallout: Brotherhood of Steel Xbox extracted tree");
        var token = TestContext.Current.CancellationToken;
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(root, token));
        var session = source.Session;

        var bar = await PrepareBarAsync(session, XboxBar, "Xbox");
        Assert.Equal(XboxBarElements, ElementTotals(bar.Document!));

        var lab2b = Leaf(session, XboxLab2b);
        Assert.True(BosLevelPreviewSource.IsCandidate(lab2b));
        Assert.False(BosLevelPreviewSource.CanPreview(session, lab2b, token));
        var declined = await BosLevelPreviewSource.PrepareAsync(session, lab2b, token);
        Assert.Null(declined.Presentation);
        Assert.Contains("is not a section of LAB_2b.clp", declined.Reason, StringComparison.Ordinal);
    }

    /// <summary>⚑ The Xbox disc image (XDVDFS): BAR previews out of the image with the extracted folder's figures.</summary>
    [Fact]
    public async Task XboxDiscImage_PreviewsBar()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxIso();
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox disc image"));
        var token = TestContext.Current.CancellationToken;
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(disc, token));

        var bar = await PrepareBarAsync(source.Session, XboxBar, "Xbox");

        Assert.Equal(XboxBarElements, ElementTotals(bar.Document!));
    }

    /// <summary>
    ///     ⚑ Every one of the 54 PS2 levels prepares from the build folder: the content gate claims it, the reader reads it,
    ///     the presenter's pose stage admits the lowered document, and its textures stay within the presenter's pixel
    ///     allowance; each level's figures are logged. ⛔ Control: ALL.DDF, the one other level file, is not claimed.
    /// </summary>
    [Fact]
    public async Task EveryPs2Level_PreparesWithinThePresentersLimits()
    {
        var build = RequireDirectory(RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build(),
            "Fallout: Brotherhood of Steel PS2 build tree");
        var token = TestContext.Current.CancellationToken;
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(build, token));
        var session = source.Session;

        var levels = new BosLevelLocator(build).Levels;
        Assert.Equal(54, levels.Count);
        long largest = 0;
        foreach (var level in levels)
        {
            var node = Leaf(session, level.DataFilePath);
            Assert.True(BosLevelPreviewSource.IsCandidate(node), level.DataFilePath);
            var preview = await BosLevelPreviewSource.PrepareAsync(session, node, token);
            Assert.True(preview.Presentation is not null, level.DataFilePath + ": " + preview.Reason);
            var presentation = preview.Presentation;
            Assert.InRange(presentation.PixelBytes, 1, NativeDocumentLowering.MaximumPixelBytes);
            largest = Math.Max(largest, presentation.PixelBytes);
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{level.DataFilePath}: {preview.LevelName} {preview.Platform}, {presentation.DrawnNodes} drawn nodes, " +
                $"{presentation.Triangles} triangles, {presentation.Images} images, {presentation.PixelBytes} pixel bytes, " +
                $"{presentation.HiddenNodes} hidden nodes, {preview.Diagnostics.Count} diagnostics"));
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"largest pixel payload: {largest} bytes"));
        Assert.False(BosLevelPreviewSource.IsCandidate(Leaf(session, "DATA/ALL.DDF")));
    }

    /// <summary>Prepares BAR and checks what holds on every opening: claimed, presented, hidden layers, pixel budget.</summary>
    private async Task<BosLevelPreview> PrepareBarAsync(AssetBrowseSession session, string path, string platform)
    {
        var token = TestContext.Current.CancellationToken;
        var node = Leaf(session, path);
        Assert.True(BosLevelPreviewSource.IsCandidate(node));
        Assert.True(BosLevelPreviewSource.CanPreview(session, node, token));

        var preview = await BosLevelPreviewSource.PrepareAsync(session, node, token);

        Assert.True(preview.Presentation is not null, preview.Reason);
        var presentation = preview.Presentation;
        Assert.Equal(platform, preview.Platform);
        Assert.Equal(["scene.markers", "scene.collision"], presentation.HiddenLayerSets);
        Assert.Equal(BarHiddenNodes, presentation.HiddenNodes);
        var ground = presentation.Document.Nodes.Where(static candidate =>
            candidate.Name.StartsWith("ground:", StringComparison.Ordinal)).ToList();
        Assert.Equal(358, ground.Count);
        Assert.All(ground, static candidate => Assert.Null(candidate.MeshIndex));
        Assert.InRange(presentation.PixelBytes, 1, NativeDocumentLowering.MaximumPixelBytes);
        Assert.Null(presentation.Document.SourceBasis);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{path}: {presentation.DrawnNodes} drawn nodes, {presentation.Triangles} triangles, {presentation.Images} images, " +
            $"{presentation.PixelBytes} pixel bytes, bounds {presentation.Bounds.Minimum} to {presentation.Bounds.Maximum}"));
        return preview;
    }

    /// <summary>The drawn element nodes and the triangles their meshes index.</summary>
    private static (int Elements, long Triangles) ElementTotals(ModelDocument document)
    {
        var elements = document.Nodes.Where(static node => node.Visible && node.MeshIndex is not null &&
                                                            node.Name.StartsWith("element:", StringComparison.Ordinal))
            .ToList();
        return (elements.Count, elements.Sum(node => document.Meshes[node.MeshIndex!.Value].Primitives
            .Sum(static primitive => (long)primitive.Indices.Count / 3)));
    }

    /// <summary>The tree's node for a <c>/</c>-separated path, matched without regard to case as the discs are.</summary>
    private static AssetNode Leaf(AssetBrowseSession session, string path)
    {
        var node = session.Root;
        foreach (var segment in path.Split('/'))
        {
            node = Assert.Single(node.Children, child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        return node;
    }

    private static string RequireDirectory(string? directory, string what)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(what));
        Assert.SkipWhen(!Directory.Exists(directory), RealAssetPaths.SkipMessage(what));
        return directory;
    }
}
