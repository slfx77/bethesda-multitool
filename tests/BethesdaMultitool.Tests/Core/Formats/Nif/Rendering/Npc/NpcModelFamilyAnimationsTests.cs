// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class NpcModelFamilyAnimationsTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void FalloutFemaleNpcInheritsOnlyMissingClipsFromTheSharedFamily(BethesdaGame game)
    {
        var root = Directory.CreateTempSubdirectory("bmt-fallout-kf-");
        try
        {
            const string female = @"meshes\characters\_female";
            const string male = @"meshes\characters\_male";
            const string skeleton = female + @"\skeleton.nif";
            const string walk = @"locomotion\walk.kf";
            const string run = @"locomotion\run.kf";
            var archive = Path.Combine(root.FullName, "Meshes.bsa");
            using (var writer = new BsaWriter())
            {
                writer.AddFile(skeleton, [1]);
                writer.AddFile(female + @"\" + walk, [2]);
                writer.AddFile(male + @"\locomotion\WALK.KF", [3]);
                writer.AddFile(male + @"\" + run, [4]);
                writer.AddFile(male + @"\child\skeleton.nif", [5]);
                writer.AddFile(male + @"\child\jump.kf", [6]);
                writer.Write(archive);
            }

            var token = TestContext.Current.CancellationToken;
            using var sources = new AssetSelectionSession(AssetSourcePlan.FromPaths([archive]));
            var discovery = new NpcModelFamilyAnimations();
            var npc = new BethesdaViewerScene("npc", BethesdaViewerScenePurpose.NpcAppearance, game: game);
            var skeletonRead = sources.Read(skeleton, cancellationToken: token).Receipt;
            npc.AssetReadReceipts = [skeletonRead];
            var catalog = Assert.IsType<NifModelFamilyAnimationCatalog>(discovery.Discover(npc, skeleton, sources, token));
            Assert.Equal(skeleton, catalog.Skeleton!.VirtualPath, ignoreCase: true);
            Assert.Collection(catalog.Animations,
                asset => Assert.Equal(female + @"\" + walk, asset.VirtualPath, ignoreCase: true),
                asset => Assert.Equal(male + @"\" + run, asset.VirtualPath, ignoreCase: true));

            var creature = new BethesdaViewerScene("creature", BethesdaViewerScenePurpose.CreatureAppearance, game: game);
            creature.AssetReadReceipts = [skeletonRead];
            var creatureCatalog = discovery.Discover(creature, skeleton, sources, token);
            Assert.Equal(walk, Assert.Single(creatureCatalog!.Animations).RelativePath, ignoreCase: true);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void BeastSkeletonCatalogUsesWinningMountAndRefusesChangedWinner()
    {
        var root = Directory.CreateTempSubdirectory("bmt-npc-kf-");
        try
        {
            var token = TestContext.Current.CancellationToken;
            var archive = Path.Combine(root.FullName, "Meshes.bsa");
            const string family = @"meshes\characters\_male";
            const string skeleton = family + @"\skeletonbeast.nif";
            const string walk = family + @"\walk.kf";
            using (var writer = new BsaWriter())
            {
                writer.AddFile(skeleton, [1]);
                writer.AddFile(walk, [2]);
                writer.AddFile(family + @"\child\skeleton.nif", [1]);
                writer.AddFile(family + @"\child\walk.kf", [2]);
                writer.Write(archive);
            }
            var folder = Directory.CreateDirectory(Path.Combine(root.FullName, "meshes", "characters", "_male"));
            var looseWalk = Path.Combine(folder.FullName, "walk.kf");
            File.WriteAllBytes(looseWalk, [3]);
            using var sources = new AssetSelectionSession(AssetSourcePlan.FromPaths([root.FullName, archive]));
            var discovery = new NpcModelFamilyAnimations();
            var scene = new BethesdaViewerScene("actor", BethesdaViewerScenePurpose.NpcAppearance);
            scene.AssetReadReceipts = [sources.Read(skeleton, cancellationToken: token).Receipt];
            scene.SetModelFamilyAnimations(discovery.Discover(scene, skeleton, sources, token)!);
            Assert.Equal(archive, scene.ModelFamilyAnimations!.Skeleton!.Source);
            var asset = Assert.Single(scene.ModelFamilyAnimations.Animations);
            Assert.Equal(root.FullName, asset.Source);
            Assert.Equal("walk.kf", asset.RelativePath);

            // Same virtual path and size. A pending selection cannot switch to the archive after the loose KF vanishes.
            File.Delete(looseWalk);
            Assert.Throws<InvalidDataException>(() => NpcModelFamilyAnimations.Load(scene, asset, sources, token));
            Assert.Empty(scene.AnimationClips);
            scene.SetModelFamilyAnimations(discovery.Discover(scene, skeleton, sources, token)!);
            var archiveWalk = Assert.Single(scene.ModelFamilyAnimations!.Animations);
            Assert.Equal(archive, archiveWalk.Source);

            // A same-size loose skeleton appeared after composing this actor.
            File.WriteAllBytes(Path.Combine(folder.FullName, "skeletonbeast.nif"), [9]);
            Assert.Null(discovery.Discover(scene, skeleton, sources, token));
            Assert.Throws<InvalidDataException>(() => NpcModelFamilyAnimations.Load(scene, archiveWalk, sources, token));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void CachedCatalogRefusesAnActorComposedFromTheLowerReadableSkeleton()
    {
        var root = Directory.CreateTempSubdirectory("bmt-npc-kf-fallback-");
        try
        {
            const string skeleton = @"meshes\characters\_male\skeleton.nif";
            var high = Path.Combine(root.FullName, "Override.bsa");
            var low = Path.Combine(root.FullName, "Meshes.bsa");
            foreach (var (archive, bytes) in new[] { (high, new byte[] { 1, 2 }), (low, new byte[] { 3 }) })
            {
                using var writer = new BsaWriter(compressFiles: false);
                writer.AddFile(skeleton, bytes);
                writer.AddFile(@"meshes\characters\_male\idle.kf", [4]);
                writer.Write(archive);
            }

            var token = TestContext.Current.CancellationToken;
            using var sources = new AssetSelectionSession(AssetSourcePlan.FromPaths([high, low]));
            var discovery = new NpcModelFamilyAnimations();
            var scene = new BethesdaViewerScene("actor", BethesdaViewerScenePurpose.NpcAppearance);
            Assert.Null(discovery.Discover(scene, skeleton, sources, token));
            scene.AssetReadReceipts = [sources.Read(skeleton, cancellationToken: token).Receipt];
            Assert.Equal(high, discovery.Discover(scene, skeleton, sources, token)?.Skeleton?.Source);

            var fallbackRead = sources.Read(skeleton, maximumBytes: 1, cancellationToken: token);
            Assert.Equal(low, fallbackRead.Receipt.Selected?.SourcePath);
            scene.AssetReadReceipts = [fallbackRead.Receipt];
            Assert.Null(discovery.Discover(scene, skeleton, sources, token));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
