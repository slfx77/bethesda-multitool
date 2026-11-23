using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class OblivionWeaponAnimationRetailTests
{
    [Fact]
    public async Task BaurusDrawsHisKatanaAtTheSelectedEquipClipsAttachKey()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Oblivion() ?? RealAssetPaths.SampleFile(
            "Builds/The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data/Oblivion.esm");
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Oblivion.esm and its meshes"));
        var data = new FileInfo(master!).Directory!;
        var install = data.Name.Equals("Data", StringComparison.OrdinalIgnoreCase) && data.Parent is { } parent
            ? parent.FullName : data.FullName;
        // Open the normal windowless actor service; only appearance record headers are indexed.
        var opened = await ActorThumbnailInstall.OpenAsync(new(install, Path.GetTempPath()), token);
        using var service = opened.Service;
        var scene = Assert.IsType<BethesdaViewerScene>(service.BuildViewerScene(0x00023F2A, headOnly: false,
            noEquip: false, noWeapon: false, cancellationToken: token, includeModelFamilyAnimations: true));
        var idle = service.AttachAuthoredIdleAnimation(scene, token);
        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, idle.Outcome);

        Assert.Null(scene.ModelFamilyAnimations);
        var catalog = service.DiscoverModelFamilyAnimations(scene, token);
        Assert.NotNull(catalog);
        scene.SetModelFamilyAnimations(catalog);
        var equip = Assert.Single(catalog.Animations,
            asset => asset.RelativePath.Equals("onehandequip.kf", StringComparison.OrdinalIgnoreCase));
        var binding = service.LoadModelFamilyAnimation(scene, equip, token);
        var clip = Assert.Single(binding.AcceptedClips);
        Assert.Equal("Equip", clip.Name, ignoreCase: true);
        var marker = Assert.Single(clip.TextKeys, static key => key.Label == "Attach");
        Assert.InRange(marker.Time, 0.2999f, 0.3001f);

        var scabbards = scene.MeshParts.Where(static part =>
            part.Submesh.SourceNifPath?.EndsWith(":Scb", StringComparison.Ordinal) == true).ToArray();
        Assert.NotEmpty(scabbards);
        var model = scabbards[0].Submesh.SourceNifPath![..^4];
        var blades = scene.MeshParts.Where(part =>
            string.Equals(part.Submesh.SourceNifPath, model, StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.NotEmpty(blades);
        Assert.True(scene.TryGetNodeIndex("SideWeapon", out var hip));
        Assert.True(scene.TryGetNodeIndex("Weapon", out var hand));
        Assert.True(Matrix4x4.Invert(scene.Nodes[hip].WorldTransform, out var inverseStoredHip));
        var evaluator = new BethesdaViewerAnimationPoseEvaluator(
            scene.Nodes.Select(static node => node.LocalTransform).ToArray(),
            scene.Nodes.Select(static node => node.ParentIndex).ToArray(), clip);
        var worlds = new Matrix4x4[scene.Nodes.Count];

        // The shipped katana's root and Scb have identity local transforms. Its vertices arrive in
        // the assembled hip frame, so undo that frame before placing them on the sampled socket.
        foreach (var (time, drawn) in new[] { (marker.Time - 0.04f, false), (marker.Time + 0.08f, true), (0f, false) })
        {
            evaluator.EvaluateNodeWorlds(time, worlds);
            foreach (var piece in scabbards)
                AssertVerticesAtSocket(piece, worlds, inverseStoredHip * worlds[hip]);
            foreach (var piece in blades)
                AssertVerticesAtSocket(piece, worlds, inverseStoredHip * worlds[drawn ? hand : hip]);
            if (drawn)
                Assert.True(Vector3.Distance(worlds[hand].Translation, worlds[hip].Translation) > 0.1f);
        }
    }

    private static void AssertVerticesAtSocket(BethesdaViewerMeshPart piece, Matrix4x4[] worlds, Matrix4x4 expected)
    {
        var positions = piece.Submesh.Positions;
        Assert.NotEmpty(positions);
        var actual = worlds[Assert.IsType<int>(piece.NodeIndex)];
        var largestError = 0f;
        for (var i = 0; i < positions.Length; i += 3)
        {
            var vertex = new Vector3(positions[i], positions[i + 1], positions[i + 2]);
            largestError = MathF.Max(largestError,
                Vector3.Distance(Vector3.Transform(vertex, expected), Vector3.Transform(vertex, actual)));
        }
        Assert.InRange(largestError, 0f, 0.01f);
    }
}
