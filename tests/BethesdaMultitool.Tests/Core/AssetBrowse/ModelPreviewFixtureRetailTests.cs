// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     MODEL-PREVIEWS (design 6.3), opt-in (<c>RUN_BUCKET_B=1</c>): the two evidence models, prepared through the
///     tile's own route (the archive, the exact occurrence, <see cref="AssetNifPreviewSource" />), are what the design
///     says they are: Fallout 3's antrefusepile05 multiplies (ZERO/SRC_COLOR, the pair the matrix names) and
///     Morrowind's storm atronach shows its embedded idle as clip 0, the frame its saved tile shows. Both have a
///     complete preparation, so both tiles can be stored.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ModelPreviewFixtureRetailTests
{
    private const string Fallout3Meshes = @"Builds\Fallout 3 (2026-2-15, Steam - Final)\Data\Fallout - Meshes.bsa";

    private const string MorrowindBsaInCorpus =
        @"Sample\Builds\The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)\Data Files\Morrowind.bsa";

    /// <summary>
    ///     Some part of antrefusepile05 blends with source factor 1 (ZERO) and destination factor 2 (SRC_COLOR), so its
    ///     tile is drawn over the stated backdrop. Near miss: a model whose only blend is SRC_ALPHA/INV_SRC_ALPHA would
    ///     never reach the backdrop mode and would prove nothing.
    /// </summary>
    [Fact]
    public void AntRefusePile05Multiplies()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archive = RealAssetPaths.SampleFile(Fallout3Meshes);
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage("Fallout 3 (2026-2-15) Fallout - Meshes.bsa"));
        var token = TestContext.Current.CancellationToken;

        using var session = AssetBrowseSession.OpenArchive(archive, cancellationToken: token);
        var node = NativeModelCaptureCommand.SelectAsset(session.Root, @"meshes\clutter\antrefusepile05.nif", token);
        var prepared = AssetNifPreviewSource.Load(session, node, token, out var primaryHash, out var source);
        var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);

        Assert.Contains(scene.MeshParts, static part =>
            part.Submesh.HasAlphaBlend && part.Submesh.SrcBlendMode == 1 && part.Submesh.DstBlendMode == 2);
        Assert.NotNull(AssetModelThumbnailPersistence.Identity(prepared, source, node.VirtualPath, primaryHash, 256, 1,
            ActorTilePersistentKeys.CodeIdentity, statedBackdrop: true));
    }

    /// <summary>
    ///     The storm atronach's clip 0 is "Embedded Idle", starting at 47.4 s, so its saved tile shows the idle's first
    ///     frame. Near miss: the full controller cycle (start 0) ordered first would change which frame every saved
    ///     tile of the model shows.
    /// </summary>
    [Fact]
    public void StormAtronachClipZeroIsTheEmbeddedIdle()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archive = RealAssetPaths.SteamGameFile("Morrowind", @"Data Files\Morrowind.bsa", MorrowindBsaInCorpus);
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage("Morrowind.bsa"));
        var token = TestContext.Current.CancellationToken;

        using var session = AssetBrowseSession.OpenArchive(archive, cancellationToken: token);
        var node = NativeModelCaptureCommand.SelectAsset(session.Root, @"meshes\r\atronach_storm.nif", token);
        var prepared = AssetNifPreviewSource.Load(session, node, token, out var primaryHash, out var source);
        var scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);

        Assert.NotEmpty(scene.AnimationClips);
        Assert.Equal("Embedded Idle", scene.AnimationClips[0].Name);
        Assert.Equal(47.4f, scene.AnimationClips[0].StartTime, 3);
        Assert.NotNull(AssetModelThumbnailPersistence.Identity(prepared, source, node.VirtualPath, primaryHash, 256, 1,
            ActorTilePersistentKeys.CodeIdentity));
    }
}
