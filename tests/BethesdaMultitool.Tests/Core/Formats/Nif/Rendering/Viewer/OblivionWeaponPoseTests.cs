using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class OblivionWeaponPoseTests
{
    [Fact]
    public void EquipFollowsTheMovingHandFromAttachAndRestoresTheBladeOnSeekAndLoop()
    {
        var scene = new BethesdaViewerScene("actor", BethesdaViewerScenePurpose.NpcAppearance,
            game: BethesdaGame.Oblivion);
        var hip = Matrix4x4.CreateTranslation(3, 0, 0);
        var hand = Matrix4x4.CreateTranslation(10, 0, 0);
        scene.AddNode("SideWeapon", 0, hip, hip, BethesdaViewerNodeRole.Skeleton);
        scene.AddNode("Weapon", 0, hand, hand, BethesdaViewerNodeRole.Skeleton);
        Matrix4x4.Invert(hip, out var inverseHip);
        var blade = AddPart(scene, "Blade", new OblivionWeaponStorageBinding("Weapon", inverseHip));
        var scabbard = AddPart(scene, "Scb", null);
        var track = new NifNodeTrack("Weapon", 1, 0, NifKeyInterpolation.Linear, [],
            NifKeyInterpolation.Linear, [new NifVec3Key(0, new Vector3(10, 0, 0)),
                new NifVec3Key(1, new Vector3(12, 0, 0))], NifKeyInterpolation.Linear, []);
        var sequence = new NifNameTargetedAnimationClip("Equip", 1, 0, 1, NifCycleType.Loop, null,
            [track], [new NifAnimTextKey(0.25f, "Attach")], 0);
        var idle = BethesdaViewerKfAnimationBinder.Bind(scene, [sequence with { Name = "Idle", TextKeys = [] }],
            "idle.kf");
        Assert.Null(Assert.Single(idle.AcceptedClips).WeaponPose);
        var binding = BethesdaViewerKfAnimationBinder.Bind(scene, [sequence], @"characters\_male\OneHandEquip.kf");
        BethesdaViewerActorIdleAnimation.ApplyRigidFollow(scene);
        scene.AnimationClips.Add(Assert.Single(binding.AcceptedClips) with { Name = "Equip (2)" });
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var clip = Assert.Single(decoded.AnimationClips);
        var affected = BethesdaViewerAnimatedParts12.ResolveAffectedNodes(decoded, clip, null);
        Assert.True(affected[blade]);
        Assert.False(affected[scabbard]);

        var evaluator = new BethesdaViewerAnimationPoseEvaluator(
            decoded.Nodes.Select(n => n.LocalTransform).ToArray(), decoded.Nodes.Select(n => n.ParentIndex).ToArray(),
            clip);
        var worlds = new Matrix4x4[decoded.Nodes.Count];
        foreach (var (time, expectedBladeX) in new[] { (0f, 3f), (.25f, 10.5f), (.75f, 11.5f),
                     (.125f, 3f), (1f, 3f), (1.5f, 11f) })
        {
            evaluator.EvaluateNodeWorlds(time, worlds);
            // Both meshes' vertices were originally assembled in actor space at the hip.
            Assert.Equal(expectedBladeX, Vector3.Transform(hip.Translation, worlds[blade]).X, 5);
            Assert.Equal(3f, Vector3.Transform(hip.Translation, worlds[scabbard]).X, 5);
        }
    }

    private static int AddPart(BethesdaViewerScene scene, string name, OblivionWeaponStorageBinding? storage)
    {
        var index = scene.AddNode(name, 0, Matrix4x4.Identity, Matrix4x4.Identity, BethesdaViewerNodeRole.Attachment);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = name, NodeIndex = index, FollowBoneName = "SideWeapon", OblivionWeaponStorage = storage,
            Submesh = new RenderableSubmesh { Positions = [3, 0, 0, 4, 0, 0, 3, 1, 0], Triangles = [0, 1, 2] }
        });
        return index;
    }
}
