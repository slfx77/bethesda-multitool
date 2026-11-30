// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     NESTED-ARCHIVE-PREVIEW, opt-in (<c>RUN_BUCKET_B=1</c>): the three models look 111 opens from the original
///     installer sets (the 2002 CD's guar, Tribunal 2002's goblin01, Bloodmoon's horker) prepare through the tile's own
///     route from the set's data1.hdr, read in place (no install, nothing extracted), and every diffuse texture their
///     scenes name is read through the scene's container plan, as the preview and the tile capture read it. The texture
///     names were counted beforehand by NESTED-ARCHIVE-PREVIEW/tools/nested_textures.py: 15, 3 and 1, each served by
///     the model's own BSA.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class NestedArchivePreviewRetailTests
{
    /// <summary>
    ///     Near miss: the descriptor the route used before (the winning label opened as an archive file) reads none of
    ///     those textures, which is the "Could not find file '...data1.hdr!Data Files\Morrowind.bsa'" look 111 read.
    ///     <paramref name="storable" /> is whether the tile has an identity (may be stored). goblin01.nif and
    ///     horker.nif each hold one NiGeomMorpherController beside the keyframe controllers of their embedded idle, so
    ///     the preparation ignores the embedded geometry morph (BethesdaViewerGeometryMorphPolicy), states no
    ///     preparation hash, and the tile is drawn every time and never stored; their Steam copies are byte-identical
    ///     (1,029,989 and 1,024,231 bytes, build 71 fix round) and take the same refusal on the archive route. The guar
    ///     holds no morph.
    /// </summary>
    [Theory]
    [InlineData("The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)", @"meshes\r\guar.nif", "Morrowind.bsa",
        true)]
    [InlineData("The Elder Scrolls III - Tribunal (2002-10-30, PC - Final)", @"meshes\r\goblin01.nif", "Tribunal.bsa",
        false)]
    [InlineData("The Elder Scrolls III - Bloodmoon (2003-5-1, PC - Final)", @"meshes\r\horker.nif", "Bloodmoon.bsa",
        false)]
    public void InstallerModelPreparesWithTexturesReadThroughItsContainer(string build, string model, string archive,
        bool storable)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile($@"Builds\{build}\data1.hdr");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(build));
        var token = TestContext.Current.CancellationToken;

        using var session = AssetBrowseSession.OpenArchive(path, cancellationToken: token);
        var node = NativeModelCaptureCommand.SelectAsset(session.Root, model, token);
        var prepared = AssetNifPreviewSource.Load(session, node, token, out var primaryHash, out var source);
        Assert.Equal(AssetNifModelSourceKind.MountedContainer, AssetNifModelSource.Classify(source, out var container));
        Assert.Equal(Path.GetFullPath(path), container);
        Assert.EndsWith(@"Data Files\" + archive, source.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);
        var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
        Assert.NotEmpty(scene.MeshParts);
        Assert.Empty(scene.TextureSourcePaths);
        var plan = Assert.IsType<AssetSourcePlan>(scene.TexturePlan);
        Assert.Equal(AssetMountKind.MountedContainer, Assert.Single(plan.Mounts).Kind);
        var identity = AssetModelThumbnailPersistence.Identity(prepared, source, node.VirtualPath, primaryHash, 256, 1,
            ActorTilePersistentKeys.CodeIdentity);
        // A missing identity must be the preparation's own refusal, never the plan block (the identity limit).
        Assert.Equal(storable, prepared.PreparationSha256 is not null);
        Assert.Equal(storable, identity is not null);

        var textures = scene.MeshParts.Select(static part => part.Submesh.DiffuseTexturePath).OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Assert.NotEmpty(textures);
        using (var gpu = new NifGpuTextureResolver(plan))
        {
            foreach (var texture in textures)
            {
                Assert.NotNull(gpu.GetTexture(texture));
            }

            Assert.True(gpu.HasCompleteReadReceipts);
            Assert.All(gpu.AssetSelection!.Receipts(), receipt =>
            {
                Assert.Equal(AssetSelectionStatus.Selected, receipt.Status);
                Assert.StartsWith(Path.GetFullPath(path) + "!", receipt.Selected!.SourcePath,
                    StringComparison.OrdinalIgnoreCase);
            });
        }

        using var before = new NifGpuTextureResolver(AssetSourcePlan.FromPaths([source]));
        Assert.All(textures, texture => Assert.Null(before.GetTexture(texture)));
    }

    /// <summary>
    ///     The 2002 CD's guar keeps the embedded idle the Steam guar shows (look 67, build 46: "Embedded Idle"), so its
    ///     preview has the clip to play. Near miss: a scene prepared without its own file's controllers lists none.
    /// </summary>
    [Fact]
    public void CdGuarKeepsItsEmbeddedIdle()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string build = "The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)";
        var path = RealAssetPaths.SampleFile($@"Builds\{build}\data1.hdr");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(build));
        var token = TestContext.Current.CancellationToken;

        using var session = AssetBrowseSession.OpenArchive(path, cancellationToken: token);
        var node = NativeModelCaptureCommand.SelectAsset(session.Root, @"meshes\r\guar.nif", token);
        var scene = Assert.IsType<BethesdaViewerScene>(AssetNifPreviewSource.Load(session, node, token).Scene);
        Assert.NotEmpty(scene.AnimationClips);
        Assert.Equal("Embedded Idle", scene.AnimationClips[0].Name);
    }
}
