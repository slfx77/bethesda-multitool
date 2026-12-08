using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Caching;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     The actor tile disk cache on the installed New Vegas master (plan slice A4, opt-in with <c>RUN_BUCKET_B=1</c>),
///     through the Actors tab's own service route (<see cref="AssetSourceDiscovery" /> with loose files mounted, then
///     <see cref="NpcBrowserService.TryCreateFromAnalyzedEsm" />) for Craig Boone at the gallery's recipe.
///     <list type="bullet">
///         <item>A stated composition draws exactly the pixels RenderSprite draws.</item>
///         <item>
///             Its statement names the head mesh, its EGM and EGT, the head-shape proof's bounded TRI read (the read
///             that leaves no receipt) and the face textures, and a second stated composition states the same set.
///         </item>
///         <item>
///             Must-differ control for the cache drop: a plain RenderSprite after a stated one reads no EGM (its parsed
///             copy is reused), while the next stated composition reads it again. Without the drop a statement would
///             silently omit every input an earlier actor had parsed.
///         </item>
///         <item>Every stated input verifies against the same open, and a disk round trip serves the tile composing nothing.</item>
///     </list>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ActorTileDependencyRetailTests
{
    private const uint Boone = 0x00092BD2;

    [Fact]
    public async Task FalloutNewVegas_Boone_StatesEveryInputAndIsServedFromDisk()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));
        var cancellationToken = TestContext.Current.CancellationToken;
        var recipe = ActorThumbnailRecipe.ActorsTabHead(96, 1.0);

        var discovery = AssetSourceDiscovery.Discover(master, includeLooseFiles: true,
            cancellationToken: cancellationToken);
        var loaded = await RealAssetEsmCache.LoadAsync(master, cancellationToken);
        var accessor = loaded.Accessor ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        using var service = NpcBrowserService.TryCreateFromAnalyzedEsm(new MmfMemoryAccessor(accessor),
            loaded.RawResult.FileSize, scan, scan.BigEndianRecords > 0, master, discovery,
            cancellationToken: cancellationToken);
        Assert.NotNull(service);
        Assert.Equal(ActorTileRefusal.None, service.TileDependencyRefusal);
        var boone = Assert.Single(service.GetNpcList(), static actor => actor.FormId == Boone);
        Assert.Equal("CraigBoone", boone.EditorId);

        var stated = service.RenderSpriteWithDependencies(Boone, recipe, cancellationToken);
        var plain = service.RenderSprite(Boone, recipe.HeadOnly, recipe.NoEquip, recipe.NoWeapon, recipe.CellPixels,
            recipe.Azimuth, recipe.Elevation, previewPlayerLevel: null, generation: null, cancellationToken);
        Assert.NotNull(stated.Sprite);
        Assert.NotNull(plain);
        Assert.NotNull(stated.Dependencies);
        RgbaImageAssert.Equal(plain, stated.Sprite, "Boone: RenderSprite (expected) against the stated composition");

        var items = stated.Dependencies.Items;
        AssertStates(items, ActorTileDependencyKind.MeshRead, ".nif");
        AssertStates(items, ActorTileDependencyKind.MeshRead, ".egm");
        // FalloutNV.esm owns Boone, so the game draws his face from its facemod instead of regenerating it from the
        // head EGT (FalloutFaceModPathResolver); the head-only tile reads no EGT at all.
        AssertStates(items, ActorTileDependencyKind.TextureRead, @"facemods\falloutnv.esm\00092bd2_0.dds");
        Assert.DoesNotContain(items, static item =>
            item.RequestedPath.EndsWith(".egt", StringComparison.OrdinalIgnoreCase));
        AssertStates(items, ActorTileDependencyKind.MeshBoundedRead, ".tri");
        AssertStates(items, ActorTileDependencyKind.TextureRead, ".dds");

        // Must-differ control: a plain composition reuses the parsed EGM and leaves no receipt for it.
        var egm = items.First(static item => item.Kind == ActorTileDependencyKind.MeshRead &&
                                             item.RequestedPath.EndsWith(".egm", StringComparison.OrdinalIgnoreCase))
            .RequestedPath;
        var again = service.RenderSpriteWithDependencies(Boone, recipe, cancellationToken);
        Assert.NotNull(again.Dependencies);
        Assert.Equal(items, again.Dependencies.Items);
        var afterStated = LastRead(service, egm);
        service.RenderSprite(Boone, recipe.HeadOnly, recipe.NoEquip, recipe.NoWeapon, recipe.CellPixels,
            recipe.Azimuth, recipe.Elevation, previewPlayerLevel: null, generation: null, cancellationToken);
        Assert.Equal(afterStated, LastRead(service, egm));
        service.RenderSpriteWithDependencies(Boone, recipe, cancellationToken);
        Assert.True(LastRead(service, egm) > afterStated, "The stated composition did not read the EGM again.");

        var reader = service.CreateTileDependencyReader();
        Assert.NotNull(reader);
        Assert.All(items, item =>
            Assert.True(item.Matches(reader.Observe(item, cancellationToken)), item.ToString()));

        await AssertDiskRoundTripAsync(service, boone, master, recipe, stated.Sprite, cancellationToken);
    }

    /// <summary>Stores through one persistence and serves through a second over a fresh records identity.</summary>
    private static async Task AssertDiskRoundTripAsync(NpcBrowserService service, NpcListItem boone, string master,
        ActorThumbnailRecipe recipe, SpriteResult expected, CancellationToken cancellationToken)
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-actor-tile-retail-" + Guid.NewGuid().ToString("N"));
        try
        {
            var thumbnails = new ApplicationThumbnailCache("BmtActorTileRetailTests", Path.Combine(root, "pixels"));
            var manifests = new ActorTileManifestStore(Path.Combine(root, "manifests"));
            using (var first = ActorTilePersistence.Begin(
                       ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin, [master]), ActorTileRefusal.None,
                       recipe, thumbnails, manifests))
            {
                await first.ContentSettled.WaitAsync(cancellationToken);
                Assert.Equal(ActorTileRefusal.None, first.CurrentRefusal);
                var drawn = new NpcSpriteActorTileProducer(new NpcBrowserSpriteComposer(service), recipe, first)
                    .Render(boone, cancellationToken);
                Assert.NotNull(drawn.Image);
                Assert.Equal(1, first.Stores);
            }

            var counting = new CountingComposer(new NpcBrowserSpriteComposer(service));
            using var second = ActorTilePersistence.Begin(
                ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin, [master]), ActorTileRefusal.None, recipe,
                thumbnails, manifests);
            await second.ContentSettled.WaitAsync(cancellationToken);
            var served = new NpcSpriteActorTileProducer(counting, recipe, second).Render(boone, cancellationToken);

            Assert.Equal(0, counting.Compositions);
            Assert.Equal(1, second.Hits);
            Assert.NotNull(served.Image);
            RgbaImageAssert.Equal(expected.Width, expected.Height, expected.Pixels, served.Image.Width,
                served.Image.Height, served.Image.Pixels.Span, "Boone: the composed tile against the tile served from disk");
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    private static void AssertStates(IReadOnlyList<ActorTileDependency> items, ActorTileDependencyKind kind,
        string extension)
    {
        Assert.Contains(items, item => item.Kind == kind && item.Outcome == ActorTileDependencyOutcome.Read &&
                                       item.RequestedPath.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The newest mesh read receipt of a path in the service's own source plan, or zero.</summary>
    private static long LastRead(NpcBrowserService service, string path)
    {
        return service.AssetReceipts
            .Where(receipt => string.Equals(receipt.RequestedPath, path, StringComparison.OrdinalIgnoreCase))
            .Select(static receipt => receipt.Sequence)
            .DefaultIfEmpty(0)
            .Max();
    }

    /// <summary>Delegates to the real composer and counts every composition it is asked for.</summary>
    private sealed class CountingComposer(IActorSpriteComposer inner) : IActorSpriteComposer
    {
        private int _compositions;

        internal int Compositions => _compositions;

        public IActorTileDependencyReader? DependencyReader => inner.DependencyReader;

        public SpriteResult? RenderNpc(uint formId, ActorThumbnailRecipe recipe, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _compositions);
            return inner.RenderNpc(formId, recipe, cancellationToken);
        }

        public ActorSpriteComposition RenderNpcWithDependencies(uint formId, ActorThumbnailRecipe recipe,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _compositions);
            return inner.RenderNpcWithDependencies(formId, recipe, cancellationToken);
        }

        public SpriteResult? RenderCreature(uint formId, ActorThumbnailRecipe recipe,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _compositions);
            return inner.RenderCreature(formId, recipe, cancellationToken);
        }

        public ActorSpriteComposition RenderCreatureWithDependencies(uint formId, ActorThumbnailRecipe recipe,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _compositions);
            return inner.RenderCreatureWithDependencies(formId, recipe, cancellationToken);
        }
    }
}
