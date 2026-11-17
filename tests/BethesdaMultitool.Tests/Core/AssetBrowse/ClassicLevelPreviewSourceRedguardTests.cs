using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Redguard maps through the calls Explore makes when a folder is opened (<c>ExploreSourcePlanner.Create</c>, then
///     <c>BethesdaBrowseSource.Open</c>), from BOTH folders the Steam install offers, writing what each step returns to
///     the test output.
///     <para>
///         The Steam install nests the game: the folder Steam names (<c>The Elder Scrolls Adventures Redguard</c>) holds
///         DOSBox, the manuals and <c>Redguard</c>, and only <c>Redguard</c> carries <c>WORLD.INI</c> and
///         <c>ENGLISH.RTX</c>, the profile's install markers. Explore opens the inner folder as the game (Data
///         gets the synthesized records), and since OPEN-RESOLVER the wrapper too, through the layout table's declared
///         <c>Redguard</c> wrapper (<c>GameSourceResolver.ResolveFolder</c>); before, it opened the wrapper as a plain
///         folder (no profile, no records, Assets first).
///         ⛔ From the wrapper opened as a plain folder every map resolved no geometry, because the Redguard preview
///         walked UP from the opened directory to find <c>WORLD.INI</c>, which sits one level down there;
///         <see cref="TheWrapperFolderBuildsTheSameIslandAsTheInstallFolder" /> still opens it that way, explicitly.
///     </para>
///     <para>
///         Written against API that exists before the fix, so it compiles on 9630ad44 alone and runs there as a probe:
///         before the fix the two wrapper cases of <see cref="EachMapAssemblesThroughExploresOpeningOfEitherFolder" />
///         and <see cref="TheWrapperFolderBuildsTheSameIslandAsTheInstallFolder" /> fail, and the other four pass.
///     </para>
///     <para>
///         What this cannot see is whether the GUI draws the scene: that needs the render session the Assets viewer
///         attaches when it is realized (<c>AssetPaneSceneViewerSourceContractTests</c>), and no headless test can
///         create one. It does run the session's CPU half (decode and pose, before any GPU upload), so a scene the
///         session would reject fails here rather than on screen.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ClassicLevelPreviewSourceRedguardTests(ITestOutputHelper output)
{
    /// <summary>The inner folder: the install root <c>ClassicGameLocator</c> recognises.</summary>
    private static string RequireInstall()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
    }

    /// <summary>The wrapper Steam names, holding the install one level down.</summary>
    private static string RequireWrapper()
    {
        var wrapper = Path.GetDirectoryName(RequireInstall());
        Assert.SkipWhen(wrapper is null, RealAssetPaths.SkipMessage("Redguard (Steam wrapper folder)"));
        return wrapper;
    }

    private static string FolderFor(string folder)
    {
        return folder switch
        {
            "install" => RequireInstall(),
            "wrapper" => RequireWrapper(),
            _ => throw new ArgumentOutOfRangeException(nameof(folder), folder, "expected install or wrapper")
        };
    }

    private static AssetNode? FindNode(AssetNode node, string name)
    {
        if (node.Kind != AssetNodeKind.Folder && node.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        {
            return node;
        }

        foreach (var child in node.Children)
        {
            if (FindNode(child, name) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static int TerrainParts(BethesdaViewerScene scene)
    {
        return scene.MeshParts.Count(p => p.Name.StartsWith("terrain_", StringComparison.Ordinal));
    }

    private static string Describe(BethesdaViewerScene? scene)
    {
        return scene is null
            ? "null"
            : $"{scene.MeshParts.Count:N0} parts, {scene.Nodes.Count:N0} nodes, {scene.GeneratedTextures.Count:N0} " +
              $"generated textures, {TerrainParts(scene):N0} terrain parts, notes [{string.Join("; ", scene.SourceNotes)}]";
    }

    [Fact]
    public async Task ExploreOpensTheInnerFolderAsTheGameFromEitherFolder()
    {
        var install = RequireInstall();
        var wrapper = RequireWrapper();
        var token = TestContext.Current.CancellationToken;

        var installPlan = ExploreSourcePlanner.Create(install, token);
        var wrapperPlan = ExploreSourcePlanner.Create(wrapper, token);
        output.WriteLine(
            $"install plan: assets {installPlan.AssetKind}, records {installPlan.AnalysisType} {installPlan.AnalysisPath ?? "(none)"}");
        output.WriteLine(
            $"wrapper plan: assets {wrapperPlan.AssetKind}, records {wrapperPlan.AnalysisType} {wrapperPlan.AnalysisPath ?? "(none)"}");

        Assert.Equal(ExploreAssetSourceKind.Folder, installPlan.AssetKind);
        Assert.Equal(AnalysisFileType.ClassicGameData, installPlan.AnalysisType);
        Assert.Equal(install, installPlan.AnalysisPath, ignoreCase: true);
        // The wrapper keeps its own path as the reload identity; assets and records come from the inner install.
        Assert.Equal(wrapper, wrapperPlan.SourcePath, ignoreCase: true);
        Assert.Equal(ExploreAssetSourceKind.Folder, wrapperPlan.AssetKind);
        Assert.Equal(install, wrapperPlan.AssetPath, ignoreCase: true);
        Assert.Equal(AnalysisFileType.ClassicGameData, wrapperPlan.AnalysisType);
        Assert.Equal(install, wrapperPlan.AnalysisPath, ignoreCase: true);

        await using var installSource = BethesdaBrowseSource.Open(installPlan);
        await using var wrapperSource = BethesdaBrowseSource.Open(wrapperPlan);
        output.WriteLine($"install session: profile {installSource.Session.Profile?.Game.ToString() ?? "none"}");
        output.WriteLine($"wrapper session: profile {wrapperSource.Session.Profile?.Game.ToString() ?? "none"}");
        Assert.Equal(BethesdaGame.Redguard, installSource.Session.Profile?.Game);
        Assert.Equal(BethesdaGame.Redguard, wrapperSource.Session.Profile?.Game);

        using var claimed = AssetBrowseSession.TryOpenGameRoot(wrapper);
        Assert.Null(claimed);
    }

    [Theory]
    [InlineData("install", "ISLAND.RGM", true)]
    [InlineData("install", "CATACOMB.RGM", false)]
    [InlineData("wrapper", "ISLAND.RGM", true)]
    [InlineData("wrapper", "CATACOMB.RGM", false)]
    public async Task EachMapAssemblesThroughExploresOpeningOfEitherFolder(string folder, string map, bool outdoor)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(FolderFor(folder), token));
        var session = source.Session;

        var node = FindNode(session.Root, map);
        Assert.NotNull(node);
        var surface = AssetPreviewRouting.Select(null, node, nativeDocumentAvailable: false);
        var claimed = ClassicLevelPreviewSource.CanPreview(session, node);
        var scene = ClassicLevelPreviewSource.TryLoad(session, node, token);
        output.WriteLine(
            $"{folder} {node.VirtualPath}: kind {node.Kind}, surface {surface}, level claimed {claimed}, scene {Describe(scene)}");

        Assert.Equal(AssetPreviewSurface.ContentProbe, surface);
        Assert.True(claimed);
        Assert.NotNull(scene);
        if (outdoor)
        {
            // ISLAND from the install root places at least 2,700 parts over its terrain (RedguardSceneRetailTests).
            Assert.True(scene.MeshParts.Count >= 2_700, $"{map} placed {scene.MeshParts.Count} parts");
            Assert.True(TerrainParts(scene) > 0, $"{map} carries no terrain part");
        }
        else
        {
            // CATACOMB is one of the 22 interiors WORLD.INI registers with no terrain.
            Assert.NotEmpty(scene.MeshParts);
            Assert.Equal(0, TerrainParts(scene));
        }

        // The CPU half of what the render session does with the scene once the Assets viewer has one
        // (BethesdaViewerRenderSession12.SetScene, before any GPU upload): a throw here, or a rejected part, is what the
        // viewer would show as "Native scene validation failed" or as missing geometry.
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        output.WriteLine($"{folder} {node.VirtualPath}: session validation decoded {decoded.MeshParts.Count:N0} parts, " +
                         $"{posed.UnsupportedMeshParts.Count:N0} rejected " +
                         $"[{string.Join("; ", posed.UnsupportedMeshParts.Take(5).Select(p => $"{p.Name}: {p.Reason}"))}], " +
                         $"{posed.Warnings.Count:N0} warning(s), bounds {posed.Bounds}");
        Assert.Equal(scene.MeshParts.Count, decoded.MeshParts.Count);
        Assert.Empty(posed.UnsupportedMeshParts);
        Assert.NotNull(posed.Bounds);
    }

    [Fact]
    public async Task TheWrapperFolderBuildsTheSameIslandAsTheInstallFolder()
    {
        var install = RequireInstall();
        var wrapper = RequireWrapper();
        var token = TestContext.Current.CancellationToken;

        // ⛔ The control: the walk the preview made before started at the opened wrapper (and at the wrapper joined to
        // the bare map name, the same directory) and meets no WORLD.INI; from the map's own file the root is one step up.
        var fromWrapper = RedguardLevelLoader.FindDataRoot(wrapper);
        var fromName = RedguardLevelLoader.FindDataRoot(Path.Combine(wrapper, "ISLAND.RGM"));
        var fromMap = RedguardLevelLoader.FindDataRoot(Path.Combine(install, "maps", "ISLAND.RGM"));
        output.WriteLine($"data root walking from the wrapper: {fromWrapper ?? "null"}; from wrapper + name: " +
                         $"{fromName ?? "null"}; from the map's own file: {fromMap ?? "null"}");
        Assert.Null(fromWrapper);
        Assert.Null(fromName);
        Assert.Equal(install, fromMap, ignoreCase: true);

        int parts;
        int textures;
        List<string> notes;
        await using (var installSource = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(install, token)))
        {
            var node = FindNode(installSource.Session.Root, "ISLAND.RGM");
            Assert.NotNull(node);
            Assert.Equal(@"maps\ISLAND.RGM", node.VirtualPath, ignoreCase: true);
            var scene = ClassicLevelPreviewSource.TryLoad(installSource.Session, node, token);
            output.WriteLine($"install {node.VirtualPath}: {Describe(scene)}");
            Assert.NotNull(scene);
            parts = scene.MeshParts.Count;
            textures = scene.GeneratedTextures.Count;
            notes = [.. scene.SourceNotes];
        }

        // The wrapper opened as a plain folder, as Explore opened it before OPEN-RESOLVER: the preview must still find
        // the data root from the map's own file.
        await using var wrapperSource = BethesdaBrowseSource.Open(new ExploreSourcePlan(wrapper, wrapper,
            ExploreAssetSourceKind.Folder, null, AnalysisFileType.Unknown, []));
        Assert.Null(wrapperSource.Session.Profile);
        var wrapperNode = FindNode(wrapperSource.Session.Root, "ISLAND.RGM");
        Assert.NotNull(wrapperNode);
        Assert.Equal(Path.GetFileName(install) + @"\maps\ISLAND.RGM", wrapperNode.VirtualPath, ignoreCase: true);
        var wrapperScene = ClassicLevelPreviewSource.TryLoad(wrapperSource.Session, wrapperNode, token);
        output.WriteLine($"wrapper {wrapperNode.VirtualPath}: {Describe(wrapperScene)}");

        // The same install read from either folder builds the same scene.
        Assert.NotNull(wrapperScene);
        Assert.Equal(parts, wrapperScene.MeshParts.Count);
        Assert.Equal(textures, wrapperScene.GeneratedTextures.Count);
        Assert.Equal(notes, wrapperScene.SourceNotes);
    }

    [Fact]
    public async Task TheMapsPaneDrawsNoRedguardFile_AndAWldAloneHasNoPreview()
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(RequireInstall(), token));
        var session = source.Session;

        foreach (var (name, isLevel) in new[] { ("ISLAND.RGM", true), ("CATACOMB.RGM", true), ("ISLAND.WLD", false) })
        {
            var node = FindNode(session.Root, name);
            Assert.NotNull(node);
            var canOpen = AssetLevel2DSource.CanOpen(node);
            var opened = AssetLevel2DSource.TryOpen(session, node, token);
            var level = ClassicLevelPreviewSource.CanPreview(session, node);
            var mesh = ClassicMeshPreviewSource.CanPreview(session, node);
            output.WriteLine($"{node.VirtualPath}: kind {node.Kind}, Maps CanOpen {canOpen}, Maps TryOpen " +
                             $"{(opened is null ? "null" : opened.GetType().Name)}, level pane {level}, mesh pane {mesh}");
            (opened as IDisposable)?.Dispose();

            // The Maps pane draws grid-authored levels only. A Redguard map is placed objects over a terrain, and a
            // Redguard .WLD is refused by name (Level2DViewPolicy) so Daggerfall's WOODS reader never sees one; the
            // terrain is drawn inside its map's 3D scene instead.
            Assert.False(canOpen);
            Assert.Null(opened);
            Assert.Equal(isLevel, level);
            Assert.False(mesh);
        }
    }
}
