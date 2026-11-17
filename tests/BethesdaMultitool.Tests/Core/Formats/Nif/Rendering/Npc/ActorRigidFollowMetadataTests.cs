using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>The bone a rigid actor part was placed on is recorded and survives the scene adapters.</summary>
public sealed class ActorRigidFollowMetadataTests
{
    private const string HairPath = @"meshes\characters\hair\h.nif";

    /// <summary>The follow bone is recorded on the part; the node it hangs from keeps the static shape.</summary>
    [Fact]
    public void RigidAddRecordsTheFollowBone()
    {
        var glb = new GlbScene();

        NpcExportSceneBuilder.AddRigidSubmesh(glb, HairPath, Triangle(), "Bip01 Head");
        NpcExportSceneBuilder.AddRigidSubmesh(glb, HairPath, Triangle());

        Assert.Equal("Bip01 Head", glb.MeshParts[0].FollowBoneName);
        Assert.Null(glb.MeshParts[1].FollowBoneName);
        var node = glb.Nodes[glb.MeshParts[0].NodeIndex!.Value];
        Assert.Equal(GlbScene.RootNodeIndex, node.ParentIndex);
        Assert.Equal(Matrix4x4.Identity, node.LocalTransform);
        Assert.Equal(Matrix4x4.Identity, node.WorldTransform);
    }

    /// <summary>Both adapter directions copy the follow bone.</summary>
    [Fact]
    public void AdapterRoundTripKeepsTheFollowBone()
    {
        var glb = new GlbScene();
        NpcExportSceneBuilder.AddRigidSubmesh(glb, HairPath, Triangle(), "Bip01 Head");

        var viewer = BethesdaViewerSceneGlbAdapter.FromGlbScene(glb, "synthetic actor",
            BethesdaViewerScenePurpose.NpcAppearance);
        var back = BethesdaViewerSceneGlbAdapter.ToGlbScene(viewer);

        Assert.Equal("Bip01 Head", Assert.Single(viewer.MeshParts).FollowBoneName);
        Assert.Equal("Bip01 Head", Assert.Single(back.MeshParts).FollowBoneName);
    }

    /// <summary>A holster KF that overrides the attachment node moves the weapon onto its prn: bone.</summary>
    /// <param name="parent">The holster KF's prn: bone.</param>
    /// <param name="overridesWeapon">Whether the holster KF has a key for the attachment node.</param>
    /// <param name="node">The attachment node.</param>
    /// <param name="expected">The follow bone.</param>
    [Theory]
    [InlineData("Bip01 Spine2", true, "Weapon", "Bip01 Spine2")]
    [InlineData("Bip01 Spine2", false, "Weapon", "Weapon")]
    [InlineData(null, true, "Weapon", "Weapon")]
    [InlineData("Bip01 Spine2", true, null, null)]
    public void HolsterFollowBone(string? parent, bool overridesWeapon, string? node, string? expected)
    {
        var overrides = new Dictionary<string, NifAnimationParser.AnimPoseOverride>(StringComparer.OrdinalIgnoreCase);
        if (overridesWeapon)
        {
            overrides["Weapon"] = default;
        }

        Assert.Equal(expected, NpcWeaponAttachmentResolver.ResolveHolsterFollowBoneName(parent, overrides, node));
    }

    private static RenderableSubmesh Triangle() => new()
    {
        Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
        Triangles = [0, 1, 2]
    };
}
