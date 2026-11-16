using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Caching;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     CLASSIC-MESH-TILES (design CLASSIC-PREVIEWS 6.A) against the retail installs: each game's tile prepares the
///     preview's own scene (the same generated textures and notes as <see cref="ClassicMeshPreviewSource.TryLoad" />),
///     two preparations of one record share an identity and two records do not, and a Redguard 3dfx mesh is declined.
///     The records and counts are ClassicMeshPreviewSourceTests' pins: ARCH3D 21818 (one texture), Battlespire 7ARCH.3D
///     (six textures, no note), ISLAND.ROB GSWORD3A (five textures), BWAGA001.3DC.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ClassicMeshThumbnailRetailTests
{
    private static readonly Guid Code = new("00112233-4455-6677-8899-aabbccddeeff");

    [Fact]
    public void ADaggerfallRecordPreparesThePreviewsScene()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        var path = Path.Combine(root, DaggerfallArch3DFile.FileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(DaggerfallArch3DFile.FileName));

        // The content sniff names the numbered records Model, as Explore's gallery opens the archive.
        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true,
            cancellationToken: TestContext.Current.CancellationToken);
        var node = RequireNode(session, "21818");

        var prepared = AssertPreparesThePreview(session, node);
        Assert.NotNull(prepared.Scene);
        Assert.Equal(1, prepared.Scene.GeneratedTextures.Count);
        AssertIdentityFollowsTheRecord(session, node);
    }

    [Fact]
    public void ABattlespireMeshPreparesThePreviewsScene()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("Battlespire"));
        var path = Path.Combine(gameData, "3D.BSA");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("3D.BSA"));

        using var session = AssetBrowseSession.OpenArchive(path);
        var node = RequireNode(session, "7ARCH.3D");

        var prepared = AssertPreparesThePreview(session, node);
        Assert.NotNull(prepared.Scene);
        Assert.Equal(6, prepared.Scene.GeneratedTextures.Count);
        Assert.Empty(prepared.Scene.SourceNotes);
        AssertIdentityFollowsTheRecord(session, node);
    }

    [Fact]
    public void ARedguardRobSegmentAndAFrameStackPrepareThePreviewsScene()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var redguard = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(redguard is null, RealAssetPaths.SkipMessage("Redguard"));
        var art = Path.Combine(redguard, RedguardMeshLibrary.ArtDirectoryName);
        Assert.SkipWhen(!Directory.Exists(art), RealAssetPaths.SkipMessage(@"Redguard\3dart"));
        var robPath = Directory.EnumerateFiles(art)
            .FirstOrDefault(p => Path.GetFileName(p).Equals("ISLAND.ROB", StringComparison.OrdinalIgnoreCase));
        Assert.SkipWhen(robPath is null, RealAssetPaths.SkipMessage(@"Redguard\3dart\ISLAND.ROB"));

        using (var rob = AssetBrowseSession.OpenArchive(robPath))
        {
            var prepared = AssertPreparesThePreview(rob, RequireNode(rob, "GSWORD3A.3D"));
            Assert.NotNull(prepared.Scene);
            Assert.Equal(5, prepared.Scene.GeneratedTextures.Count);
        }

        using var folder = AssetBrowseSession.OpenFolder(art);
        var stack = RequireNode(folder, "BWAGA001.3DC");
        AssertPreparesThePreview(folder, stack);
        AssertIdentityFollowsTheRecord(folder, stack);
    }

    [Fact]
    public void ARedguard3dfxMeshIsDeclined()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var fxart = RealAssetPaths.Classics.RedguardDisc1FxArt();
        Assert.SkipWhen(fxart is null, RealAssetPaths.SkipMessage("Redguard Disc 1 fxart"));
        var first = Directory.EnumerateFiles(fxart)
            .Where(p => Path.GetExtension(p).Equals(".3d", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(IsFxartMesh);
        Assert.SkipWhen(first is null, RealAssetPaths.SkipMessage("a v4.0 or v5.0 .3D in fxart"));

        using var session = AssetBrowseSession.OpenFolder(fxart);
        var prepared = ClassicMeshThumbnailSource.Prepare(session, RequireNode(session, Path.GetFileName(first)),
            TestContext.Current.CancellationToken);

        Assert.Equal(ClassicMeshTileOutcome.Fxart, prepared.Outcome);
        Assert.NotNull(prepared.Detail);
        Assert.Contains(prepared.Detail, XnGineModelProbe.FxartTags);
        Assert.True(ClassicMeshThumbnailSource.Unprepared(prepared).Declined);
    }

    /// <summary>Prepare against TryLoad: Prepared, the same generated texture paths, part count and notes.</summary>
    private static ClassicMeshTilePreparation AssertPreparesThePreview(AssetBrowseSession session, AssetNode node)
    {
        var token = TestContext.Current.CancellationToken;
        var prepared = ClassicMeshThumbnailSource.Prepare(session, node, token);
        var preview = ClassicMeshPreviewSource.TryLoad(session, node, token);

        Assert.Equal(ClassicMeshTileOutcome.Prepared, prepared.Outcome);
        Assert.NotNull(prepared.Scene);
        Assert.NotNull(preview);
        Assert.Equal(preview.GeneratedTextures.Keys.Order(StringComparer.Ordinal),
            prepared.Scene.GeneratedTextures.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(preview.SourceNotes, prepared.Scene.SourceNotes);
        Assert.Equal(preview.MeshParts.Count, prepared.Scene.MeshParts.Count);
        return prepared;
    }

    /// <summary>
    ///     Two preparations of one record share a key; the first other candidate of the session that prepares has
    ///     another key.
    /// </summary>
    private static void AssertIdentityFollowsTheRecord(AssetBrowseSession session, AssetNode node)
    {
        var token = TestContext.Current.CancellationToken;
        var other = session.Root.Children
            .Where(n => ClassicMeshThumbnailSource.IsCandidate(n) && !ReferenceEquals(n, node))
            .Select(n => (Node: n, Prepared: ClassicMeshThumbnailSource.Prepare(session, n, token)))
            .FirstOrDefault(pair => pair.Prepared.Outcome == ClassicMeshTileOutcome.Prepared);
        Assert.SkipWhen(other.Node is null, RealAssetPaths.SkipMessage("a second mesh that prepares"));

        var first = Key(node, ClassicMeshThumbnailSource.Prepare(session, node, token));
        var again = Key(node, ClassicMeshThumbnailSource.Prepare(session, node, token));
        var different = Key(other.Node, other.Prepared);

        Assert.NotNull(first);
        Assert.NotNull(different);
        Assert.Equal(first, again);
        Assert.NotEqual(first, different);

        ThumbnailCacheKey? Key(AssetNode asset, ClassicMeshTilePreparation prepared) =>
            ClassicMeshThumbnailSource.Identity(prepared, session.SourcePath, asset.VirtualPath, 96, 1.0, Code,
                ClassicMeshThumbnailSource.PreviewLight);
    }

    private static bool IsFxartMesh(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> head = stackalloc byte[4];
        return stream.ReadAtLeast(head, 4, throwOnEndOfStream: false) == 4 &&
               XnGineModelProbe.FxartTags.Contains(XnGineModelProbe.Tag(head), StringComparer.Ordinal);
    }

    private static AssetNode RequireNode(AssetBrowseSession session, string name)
    {
        var node = session.Root.Children.FirstOrDefault(n =>
            n.Kind != AssetNodeKind.Folder && n.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        Assert.SkipWhen(node is null, RealAssetPaths.SkipMessage(name));
        return node;
    }
}
