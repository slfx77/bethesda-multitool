// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
/// Original Skyrim's native preparation through the retained GUI service and native texture resolver. Marker pixels
/// exercise storage only: this test does not create a GPU or claim rendered-image parity. Native capture/reopen is a
/// separate GUI gate. No retail input is modified; the invalidation control uses an isolated higher-priority mount.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class SkyrimActorTileDependencyRetailTests
{
    private const uint Brelyna = 0x0001C196;
    private const string HiddenStaff = @"meshes\Weapons\DragonPriest\DragonPriestStaff3rd.nif";
    private const string StaffClip = @"meshes\actors\character\Animations\StaffRight_Idle.hkx";
    private static readonly byte[] MarkerPixels = [23, 47, 71, 255];

    /// <summary>Cold and warm equipped Brelyna retain every native input, including the hidden staff and authored pose.</summary>
    [Fact]
    public async Task BrelynaNativePreparationStatesColdAndWarmInputsAndInvalidatesChangedSources()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        var discovery = AssetSourceDiscovery.Discover(master, includeLooseFiles: true, cancellationToken: token);
        var meshPlan = Assert.IsType<AssetSourcePlan>(discovery.MeshPlan);
        var texturePlan = Assert.IsType<AssetSourcePlan>(discovery.TexturePlan);
        var loaded = await RealAssetEsmCache.LoadAsync(master, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        using var service = NpcBrowserService.TryCreateFromAnalyzedEsm(new MmfMemoryAccessor(loaded.Accessor),
            loaded.RawResult.FileSize, scan, scan.BigEndianRecords > 0, master, discovery,
            cancellationToken: token, selectedSources: NpcOriginalSkyrimSources.FromParsedSource(loaded, token));
        Assert.NotNull(service);
        Assert.Equal(ActorTileRefusal.None, service.TileDependencyRefusal);
        var legacySprite = new NpcBrowserSpriteComposer(service);
        Assert.Equal(ActorTileRefusal.UnreviewedGame, legacySprite.DependencyRefusal);
        Assert.Null(legacySprite.DependencyReader);
        var actor = Assert.Single(service.GetNpcList(), row => row.FormId == Brelyna);
        Assert.Equal("BrelynaMaryon", actor.EditorId);

        var cold = Prepare(service, token, out var scene);
        var warm = Prepare(service, token, out _);
        Assert.Equal(ActorTileRefusal.None, cold.Refusal);
        Assert.Equal(ActorTileRefusal.None, warm.Refusal);
        Assert.NotNull(cold.Dependencies);
        Assert.NotNull(warm.Dependencies);
        var items = cold.Dependencies.Items;
        Assert.Equal(items, warm.Dependencies.Items);
        Assert.NotNull(scene.InitialHavokPose);
        Assert.NotEmpty(scene.InitialHavokPose.BoundNodeIndices);
        Assert.NotEmpty(scene.MeshParts);
        AssertRead(items, ActorTileDependencyKind.MeshRead,
            @"meshes\actors\character\facegendata\facegeom\Skyrim.esm\0001C196.nif");
        AssertRead(items, ActorTileDependencyKind.MeshRead, HiddenStaff);
        // Independently retained female-project/pose hashes from OriginalSkyrimInitialPoseRetailTests, plus
        // the staff overlay from OriginalSkyrimStaffRetailTests. The character path was also read from the BSA directory.
        var expectedHavok = ExpectedHavokInputs();
        foreach (var (path, digest) in expectedHavok)
            Assert.Equal(digest, AssertRead(items, ActorTileDependencyKind.MeshRead, path).PayloadSha256);
        Assert.Equal(expectedHavok.Count, items.Count(item => item.Kind == ActorTileDependencyKind.MeshRead &&
            item.RequestedPath.EndsWith(".hkx", StringComparison.OrdinalIgnoreCase)));
        AssertRead(items, ActorTileDependencyKind.TextureRead,
            @"textures\actors\character\facegendata\facetint\Skyrim.esm\0001C196.dds");
        // Independently pinned ARMA identities: the templated robe and one race/sex-selected hood.
        foreach (var addonIds in new uint[][] { [0x0010D690], [0x0010D69C, 0x0010D69E] })
        {
            var meshes = scene.AssetUses.Nodes.Where(node => node.Component == "equipment-mesh" &&
                node.Owner is { Signature: "ARMA", FileLocalFormId: { } formId } && addonIds.Contains(formId)).ToArray();
            Assert.NotEmpty(meshes);
            foreach (var mesh in meshes)
                AssertRead(items, ActorTileDependencyKind.MeshRead, mesh.RequestedPath!);
        }
        foreach (var path in scene.MeshParts.Select(part => part.Submesh.SourceNifPath)
                     .Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase))
            AssertRead(items, ActorTileDependencyKind.MeshRead, path!);
        Assert.DoesNotContain(scene.MeshParts, part => SamePath(part.Submesh.SourceNifPath, HiddenStaff));

        var reader = Assert.IsAssignableFrom<IActorTileDependencyReader>(service.CreateTileDependencyReader());
        Assert.All(items, item => Assert.True(item.Matches(reader.Observe(item, token)), item.ToString()));
        await CheckStorageAsync(service, actor, master, cold, meshPlan, texturePlan, token);
    }

    /// <summary>Runs the actual native scene preparation; only the unavailable GPU pixel callback is a marker.</summary>
    private static ActorSpriteComposition Prepare(NpcBrowserService service, CancellationToken token,
        out BethesdaViewerScene scene)
    {
        BethesdaViewerScene? prepared = null;
        var composition = service.ComposeNativeTileWithDependencies(() =>
        {
            prepared = service.BuildViewerScene(Brelyna, headOnly: false, noEquip: false, noWeapon: false,
                cancellationToken: token);
            Assert.NotNull(prepared);
            var decoded = BethesdaViewerSceneDecoder12.Decode(prepared);
            var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
            Assert.Empty(posed.UnsupportedMeshParts);
            var paths = decoded.Mesh.Submeshes.SelectMany(TexturePaths).Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path => path!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            Assert.NotEmpty(paths);
            using var textures = new NifGpuTextureResolver(Assert.IsType<AssetSourcePlan>(prepared.TexturePlan),
                prepared.GeneratedTextures);
            var first = ReadTextures(textures, paths);
            // The first read discovers dependencies and can change its cache key. Prime that key, then prove a hit.
            ReadTextures(textures, paths);
            var hits = textures.CacheHits;
            var again = ReadTextures(textures, paths);
            Assert.True(textures.CacheHits > hits);
            Assert.True(textures.HasCompleteReadReceipts);
            var coldTextures = ActorTileDependencySet.TryCreate([], first, [], out var coldRefusal);
            var warmTextures = ActorTileDependencySet.TryCreate([], again, [], out var warmRefusal);
            Assert.Equal(ActorTileRefusal.None, coldRefusal);
            Assert.Equal(ActorTileRefusal.None, warmRefusal);
            Assert.Equal(coldTextures!.Items, warmTextures!.Items);
            return (new SpriteResult { Pixels = MarkerPixels, Width = 1, Height = 1, BoundsWidth = 1, BoundsHeight = 1 },
                first, true);
        });
        scene = Assert.IsType<BethesdaViewerScene>(prepared);
        return composition;
    }

    /// <summary>All texture lanes of a decoded native part, including original Skyrim's additional skin/FaceGen slots.</summary>
    private static IEnumerable<string?> TexturePaths(DecodedSubmesh12 part) =>
    [
        part.DiffuseTexturePath, part.NormalMapTexturePath, part.SpecularMapTexturePath, part.GradientMapTexturePath,
        part.EnvironmentMapTexturePath, part.Lighting30GlowMapTexturePath, part.ClassicEnvironmentMapTexturePath,
        part.ClassicEnvironmentMaskTexturePath, part.ClassicParallaxHeightMapTexturePath, part.BgsmGlowMapTexturePath,
        part.OblivionHairLayerTexturePath, part.OriginalSkyrimSkin?.SubsurfaceTexturePath,
        part.OriginalSkyrimSkin?.SpecularTexturePath, part.OriginalSkyrimSkin?.DetailTexturePath,
        part.OriginalSkyrimSkin?.TintTexturePath
    ];

    private static IReadOnlyList<AssetSelectionReceipt> ReadTextures(NifGpuTextureResolver resolver, string[] paths)
    {
        using var reads = resolver.AssetSelection!.CaptureReads();
        foreach (var path in paths) resolver.GetTexture(path);
        return reads.Receipts;
    }

    /// <summary>A fresh open verifies actual dependencies; hidden staff and HKX overrides each invalidate the stored marker.</summary>
    private static async Task CheckStorageAsync(NpcBrowserService service, NpcListItem actor, string master,
        ActorSpriteComposition composition, AssetSourcePlan meshPlan, AssetSourcePlan texturePlan, CancellationToken token)
    {
        var root = Directory.CreateTempSubdirectory("bmt-skyrim-tile-dependencies-").FullName;
        try
        {
            var recipe = ActorThumbnailRecipe.ActorsTabFullNative(96, 1);
            var thumbnails = new ApplicationThumbnailCache("BmtSkyrimTileDependencies", Path.Combine(root, "pixels"));
            var manifests = new ActorTileManifestStore(Path.Combine(root, "manifests"));
            using (var first = ActorTilePersistence.Begin(ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin,
                       [master]), service.TileDependencyRefusal, recipe, thumbnails, manifests))
            {
                await first.ContentSettled.WaitAsync(token);
                Assert.True(first.TryStore(actor, composition, new DecodedImage(1, 1, MarkerPixels), token));
                Assert.Equal(1, first.Stores);
            }
            using (var reopened = ActorTilePersistence.Begin(ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin,
                       [master]), service.TileDependencyRefusal, recipe, thumbnails, manifests))
            {
                await reopened.ContentSettled.WaitAsync(token);
                using var meshes = MeshArchiveSet.Open(meshPlan);
                using var textures = new AssetSelectionSession(texturePlan);
                var image = reopened.TryLoad(actor, new SelectionActorTileDependencyReader(meshes, textures), token);
                Assert.NotNull(image);
                Assert.Equal(MarkerPixels, image.Pixels.ToArray());
                Assert.Equal(1, reopened.Hits);
            }

            foreach (var changedPath in new[] { HiddenStaff, StaffClip })
            {
                var overlay = Path.Combine(root, Path.GetFileNameWithoutExtension(changedPath));
                var replacement = Path.Combine(overlay, changedPath.Replace('\\', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(replacement)!);
                File.WriteAllBytes(replacement, [1, 2, 3]);
                using var changedMeshes = MeshArchiveSet.Open(new AssetSourcePlan(
                    [new AssetMount(overlay, AssetMountKind.LooseDirectory, "test override"), .. meshPlan.Mounts]));
                using var unchangedTextures = new AssetSelectionSession(texturePlan);
                using var changed = ActorTilePersistence.Begin(ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin,
                    [master]), service.TileDependencyRefusal, recipe, thumbnails, manifests);
                await changed.ContentSettled.WaitAsync(token);
                Assert.Null(changed.TryLoad(actor, new SelectionActorTileDependencyReader(changedMeshes, unchangedTextures), token));
                Assert.Equal(1, changed.VerificationMisses);
                Assert.Equal(0, changed.Hits);
            }
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static ActorTileDependency AssertRead(IReadOnlyList<ActorTileDependency> items,
        ActorTileDependencyKind kind, string path) => Assert.Single(items, item => item.Kind == kind &&
            item.Outcome == ActorTileDependencyOutcome.Read && SamePath(item.RequestedPath, path));

    private static Dictionary<string, string> ExpectedHavokInputs() => new(StringComparer.OrdinalIgnoreCase)
    {
        [@"meshes\actors\character\defaultfemale.hkx"] = "4c36179ca05005706bf99e9fc1a746d6f585d2795847a7c7267c97d4d9cf5096",
        [@"meshes\actors\character\characters female\defaultfemale.hkx"] = "600315c753c49b60023cb21038d3ca0f810889d31a33727d30fc8592a7da31f3",
        [@"meshes\actors\character\Behaviors\0_Master.hkx"] = "e8fc804e5ab87ba83b3aafbeaca3b7b71b14be2718145333f177448839b2a269",
        [@"meshes\actors\character\Behaviors\MT_Behavior.hkx"] = "f4e0e6b856ec66d8232a866723c7dc087040c0a27610437e918b62de20635449",
        [@"meshes\actors\character\Behaviors\IdleBehavior.hkx"] = "8be23ddabb59ddda520ff10495d7aa6e3f3b6f26294d006ca8036b5c96d1a54d",
        [@"meshes\actors\character\Character Assets Female\skeleton_female.hkx"] = "4478577f9cf8f02904b8d3538bf872f0251c1d0d81d38ae2b3d18a739af904f8",
        [@"meshes\actors\character\Animations\female\MT_Idle.hkx"] = "348e928bc36a4410f61157d8110666ab8d7e4d684fa49c5ced22954c8b4ff835",
        [@"meshes\actors\character\Animations\female\weaponAdjustment.hkx"] = "6aa573ba1c6a65dae6e577833db08fe66e6417ec25d56d77fad865b86d3ead7f",
        [StaffClip] = "a44966394361e33b4125b8580731e83deac3bd44e29ec6185fd0ba23c6b45cf5"
    };

    private static bool SamePath(string? left, string? right) => left is not null && right is not null &&
        string.Equals(left.Replace('/', '\\'), right.Replace('/', '\\'), StringComparison.OrdinalIgnoreCase);
}
