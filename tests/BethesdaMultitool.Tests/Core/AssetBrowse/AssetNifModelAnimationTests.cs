// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Actual archive/loose reads, transactional binding and catalog identity for Assets animations.</summary>
public sealed class AssetNifModelAnimationTests : IDisposable
{
    // A directory source discovers the archives of its root and of the root's parent: the root sits one level
    // below a folder of this test's own, so the parent is never the machine's temporary folder, where other tests
    // create and delete archives. Deleting the outer folder removes both.
    private readonly string _outer;
    private readonly string _root;

    public AssetNifModelAnimationTests()
    {
        _outer = Directory.CreateTempSubdirectory("bmt-assets-animation-").FullName;
        _root = Directory.CreateDirectory(Path.Combine(_outer, "root")).FullName;
    }

    public void Dispose() => Directory.Delete(_outer, recursive: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChosenAnimationReadsOriginalSourceAndLeavesSceneUnmodified(bool archived)
    {
        var bytes = Kf(5);
        var source = _root;
        if (archived)
        {
            source = Path.Combine(_root, "Meshes.bsa");
            using var writer = new BsaWriter();
            writer.AddFile("idle.kf", bytes);
            writer.Write(source);
        }
        else File.WriteAllBytes(Path.Combine(_root, "idle.kf"), bytes);
        using var files = archived ? AssetBrowseSession.OpenArchive(source) : AssetBrowseSession.OpenFolder(source);
        var entry = files.FileSystem.TryStat("idle.kf")!;
        var asset = new NifModelFamilyAnimationAsset("idle.kf", "idle.kf", entry.Size, entry.Source);
        var scene = Scene(asset);
        var binding = AssetNifModelAnimation.Load(scene, source, asset, TestContext.Current.CancellationToken);
        Assert.True(binding.HasAcceptedClips, binding.Summary);
        var clip = Assert.Single(binding.AcceptedClips);
        Assert.Equal("Idle", clip.Name);
        Assert.Equal(new Vector3(5, 0, 0), Assert.Single(clip.NodeTracks).TranslationKeys[^1].Value);
        Assert.Empty(scene.AnimationClips);
    }

    [Fact]
    public void OriginalSkyrimCatalogRetainsEachWinningMemberAndSelectionIsRepeatable()
    {
        var token = TestContext.Current.CancellationToken;
        const string family = @"meshes\actors\bear";
        const string skeleton = family + @"\character assets\skeleton.nif";
        const string rig = family + @"\character assets\skeleton.hkx";
        const string clip = family + @"\animations\run.hkx";
        var looseSkeleton = Path.Combine(_root, "meshes", "actors", "bear", "character assets", "skeleton.nif");
        Directory.CreateDirectory(Path.GetDirectoryName(looseSkeleton)!);
        File.WriteAllBytes(looseSkeleton, [1]);
        var archive = Path.Combine(_root, "Skyrim - Animations.bsa");
        using (var writer = new BsaWriter())
        {
            writer.AddFile(rig, [2, 3]);
            writer.AddFile(clip, [4, 5, 6]);
            writer.Write(archive, token);
        }
        var scene = Scene(new NifModelFamilyAnimationAsset("rest.kf", "rest.kf", 8, _root));
        var original = scene.ModelFamilyAnimations! with
        {
            Skeleton = new NifModelFamilySkeletonAsset(skeleton, 1, _root),
            HasOriginalSkyrimRig = true
        };
        scene.SetModelFamilyAnimations(original);
        var installed = scene.ModelFamilyAnimations;
        var discovered = Assert.IsType<NifModelFamilyAnimationCatalog>(AssetNifModelAnimation.Discover(scene, _root, token));
        Assert.Same(installed, scene.ModelFamilyAnimations);
        scene.SetModelFamilyAnimations(discovered);
        var selected = AssetNifModelAnimation.Select(scene, "animations/run.hkx");
        Assert.Equal(archive, selected.Source, ignoreCase: true);
        Assert.Equal(archive, selected.HavokRig!.Source, ignoreCase: true);
        Assert.Same(scene.ModelFamilyAnimations, AssetNifModelAnimation.Discover(scene, _root, token));
        scene.SetModelFamilyAnimations(original with { Skeleton = original.Skeleton! with { Source = archive } });
        Assert.Single(AssetNifModelAnimation.Discover(scene, _root, token)!.Animations);
    }

    [Fact]
    public void SameSizeReplacementIsReadFreshAndSizeChangeIsRefused()
    {
        var path = Path.Combine(_root, "idle.kf");
        File.WriteAllBytes(path, Kf(5));
        var asset = new NifModelFamilyAnimationAsset("idle.kf", "idle.kf", new FileInfo(path).Length, _root);
        var scene = Scene(asset);
        File.WriteAllBytes(path, Kf(9));
        var binding = AssetNifModelAnimation.Load(scene, _root, asset, TestContext.Current.CancellationToken);
        Assert.Equal(9, Assert.Single(Assert.Single(binding.AcceptedClips).NodeTracks).TranslationKeys[^1].Value.X);
        File.WriteAllBytes(path, [1]);
        Assert.Throws<InvalidDataException>(() => AssetNifModelAnimation.Load(scene, _root, asset,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ChangedWinningSourceCannotFallBackToSameNamedFile()
    {
        File.WriteAllBytes(Path.Combine(_root, "idle.kf"), Kf(5));
        var asset = new NifModelFamilyAnimationAsset("idle.kf", "idle.kf", Kf(5).Length,
            Path.Combine(_root, "other"));
        Assert.Throws<InvalidDataException>(() => AssetNifModelAnimation.Load(Scene(asset), _root, asset,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ForeignCatalogEntryIsRefusedBeforeSourceAccess()
    {
        var asset = new NifModelFamilyAnimationAsset("idle.kf", "idle.kf", 20, _root);
        Assert.Throws<ArgumentException>(() => AssetNifModelAnimation.Load(Scene(asset), "does-not-exist",
            asset with { Source = "different-source" }, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void CancellationPrecedesSourceAccess()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var asset = new NifModelFamilyAnimationAsset("idle.kf", "idle.kf", 20, _root);
        Assert.Throws<OperationCanceledException>(() => AssetNifModelAnimation.Load(Scene(asset), "missing",
            asset, cancellation.Token));
    }

    [Fact]
    public void OversizedAnimationIsRefusedWithoutReadingPayload()
    {
        var asset = new NifModelFamilyAnimationAsset("idle.kf", "idle.kf",
            BethesdaViewerKfAnimationBinder.MaximumPayloadBytes + 1, _root);
        Assert.Throws<InvalidDataException>(() => AssetNifModelAnimation.Load(Scene(asset), _root, asset,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ExactSelectionDoesNotGuessLeafNamesOrAcceptDuplicateIdentity()
    {
        var asset = new NifModelFamilyAnimationAsset("meshes\\bear\\walk\\idle.kf", "walk\\idle.kf", 20, _root);
        var scene = Scene(asset);
        Assert.Equal(asset, AssetNifModelAnimation.Select(scene, "WALK/IDLE.KF"));
        Assert.Equal(asset, AssetNifModelAnimation.Select(scene, "meshes/bear/walk/idle.kf"));
        Assert.Throws<InvalidDataException>(() => AssetNifModelAnimation.Select(scene, "idle.kf"));
        scene.SetModelFamilyAnimations(scene.ModelFamilyAnimations! with { Animations = [asset, asset] });
        Assert.Throws<InvalidDataException>(() => AssetNifModelAnimation.Select(scene, "walk/idle.kf"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("../idle.kf")]
    [InlineData("C:/idle.kf")]
    [InlineData("/idle.kf")]
    [InlineData("walk//idle.kf")]
    [InlineData("walk/./idle.kf")]
    [InlineData("idle.nif")]
    public void UnsafeSelectorsAreRefused(string selector) =>
        Assert.ThrowsAny<ArgumentException>(() => AssetNifModelAnimation.ValidateSelector(selector));

    private static BethesdaViewerScene Scene(NifModelFamilyAnimationAsset asset)
    {
        var scene = new BethesdaViewerScene("body.nif", BethesdaViewerScenePurpose.RawNif);
        scene.AddNode("Root", BethesdaViewerScene.RootNodeIndex, Matrix4x4.Identity, Matrix4x4.Identity,
            BethesdaViewerNodeRole.Skeleton, "Root");
        scene.SetModelFamilyAnimations(new NifModelFamilyAnimationCatalog("body.nif",
            NifModelFamilyAnimationResolutionStatus.Resolved, "", null, [asset], false, null));
        return scene;
    }

    /// <summary>Independent BS34 KF layout: one root translation, from zero to the specified X in one second.</summary>
    private static byte[] Kf(float x)
    {
        var builder = new NifTestFileBuilder(false, 34);
        var idle = builder.AddString("Idle");
        var root = builder.AddString("Root");
        var controller = builder.AddString("NiTransformController");
        builder.AddBlock("NiControllerSequence", writer => writer
            .I32(idle).U32(1).U32(1)
            .I32(1).I32(-1).U8(0).I32(root).I32(-1).I32(controller).I32(-1).I32(-1)
            .F32(1).I32(-1).U32(0).F32(1).F32(0).F32(1).I32(-1).I32(-1).U16(0));
        builder.AddBlock("NiTransformInterpolator", writer => writer
            .F32s(0, 0, 0, 1, 0, 0, 0, 1).I32(2));
        builder.AddBlock("NiTransformData", writer => writer
            .U32(0).U32(2).U32(1).F32s(0, 0, 0, 0, 1, x, 0, 0).U32(0));
        return builder.Build();
    }
}
