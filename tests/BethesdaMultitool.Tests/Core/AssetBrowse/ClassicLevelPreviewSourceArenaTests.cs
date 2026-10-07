using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Arena half of Explore's 3D level pane, through the calls Explore makes: the data root opened with
///     <see cref="AssetBrowseSession.TryOpenGameRoot" />, a <c>.MIF</c> found in the merged tree, and
///     <see cref="ClassicLevelPreviewSource.TryLoad" />.
///     <para>
///         The owner saw "Waiting for the native Bethesda renderer session." on every Arena map. That message is
///         shown only after this call returned a scene, so the defect was the viewer's missing render session
///         (<c>SceneViewerSessionAttachmentSourceContractTests</c>), not this half. Until 2026-10-07 no test
///         covered this half for Arena at all (<c>ClassicLevelPreviewSourceTests</c> covers Battlespire and
///         Daggerfall), so this pins that the scene the pane receives carries geometry and the install's art.
///     </para>
///     <para>
///         The two maps cover both residencies: <c>START.MIF</c> ships only loose and <c>MAGE6.MIF</c> only inside
///         <c>GLOBAL.BSA</c>. Structure only, no counts: the Arena install is the Steam root, which Steam's depot
///         updates rewrite.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ClassicLevelPreviewSourceArenaTests
{
    private static string RequireArenaDataRoot()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena"));
        return root;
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

    [Theory]
    [InlineData("START.MIF")]
    [InlineData("MAGE6.MIF")]
    public void ArenaMapsAssembleTexturedFromTheDataRootExploreOpens(string mapName)
    {
        var root = RequireArenaDataRoot();
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Arena, session.Profile?.Game);

        var node = FindNode(session.Root, mapName);
        Assert.NotNull(node);
        Assert.True(ClassicLevelPreviewSource.CanPreview(session, node));

        var scene = ClassicLevelPreviewSource.TryLoad(session, node, CancellationToken.None);
        Assert.NotNull(scene);
        Assert.NotEmpty(scene.MeshParts);

        // Textured from the install: at least one part names an Arena texture, and the scene carries every one
        // it names. A level whose .INF or GLOBAL.BSA did not resolve assembles bare and names none.
        var named = scene.MeshParts
            .Select(part => part.Submesh.DiffuseTexturePath)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        Assert.NotEmpty(named);
        Assert.All(named, path =>
        {
            Assert.StartsWith("arena/texture/", path, StringComparison.OrdinalIgnoreCase);
            Assert.True(scene.TryGetGeneratedTexture(path, out _), $"{path} is named but the scene does not carry it");
        });
    }
}
