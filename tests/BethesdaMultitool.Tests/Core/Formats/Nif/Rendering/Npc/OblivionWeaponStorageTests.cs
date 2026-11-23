using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.OblivionSheathedWeaponAttachmentTests;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class OblivionWeaponStorageTests
{
    [Theory]
    [InlineData(WeaponType.OneHandMelee, "SideWeapon", "Weapon")]
    [InlineData(WeaponType.TwoHandMelee, "BackWeapon", "Weapon")]
    [InlineData(WeaponType.TwoHandHandle, "BackWeapon", "Weapon")]
    [InlineData(WeaponType.TwoHandRifle, "BackWeapon", "Torch")]
    internal void DrawnRootKeepsAuthoredScaleAndUsesTheAnimatedHand(WeaponType type, string sheath, string hand)
    {
        var (data, info) = CreateWeapon(sheath);
        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(type), Bones(), data, info);
        var stored = Assert.IsType<OblivionWeaponStorageBinding>(plan.OblivionWeaponStorage);
        Assert.Equal(sheath, plan.FollowBoneName);
        Assert.Equal(hand, stored.DrawnBoneName);

        // The fixture NIF root has scale 2, a quarter turn about Z and translation (1,2,3).
        var authoredRoot = new Matrix4x4(
            0, 2, 0, 0, -2, 0, 0, 0, 0, 0, 2, 0, 1, 2, 3, 1);
        var animatedHand = Matrix4x4.CreateRotationZ(-.7f) * Matrix4x4.CreateTranslation(71, -32, 6);
        MatrixAssert.Equal(Matrix4x4.CreateScale(2) * animatedHand,
            authoredRoot * plan.MainAttachmentTransform!.Value * stored.StoredToDrawnBone * animatedHand);
    }

    [Theory]
    [InlineData("SideWeapon", "Weapon")]
    [InlineData("BackWeapon", null)]
    internal void MissingHandOrUnexpectedPrnHasNoDrawnBinding(string prn, string? removeBone)
    {
        var bones = Bones();
        if (removeBone is not null) bones.Remove(removeBone);
        var (data, info) = CreateWeapon(prn);
        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.OneHandMelee), bones, data, info);
        Assert.Null(plan.OblivionWeaponStorage);
        Assert.Equal(prn, plan.FollowBoneName);
    }

    [Fact]
    public void WholeModelFallbackKeepsEmbeddedScabbardShapesOnTheirStoredBone()
    {
        var (data, info) = CreateWeapon("SideWeapon", extraName: "UPB", scabbard: true);
        var plan = OblivionSheathedWeaponAttachment.CreatePlan(Weapon(WeaponType.OneHandMelee), Bones(), data, info);
        var scene = new GlbScene();
        var model = new NifRenderableModel();
        foreach (var block in new[] { 2, 4, -1 })
        {
            model.Submeshes.Add(new RenderableSubmesh { Positions = [1, 2, 3], Triangles = [], SourceBlockIndex = block });
        }

        NpcExportSceneBuilder.AddRigidModel(scene, "fork.nif", model, plan.FollowBoneName, plan);
        Assert.Equal("Weapon", scene.MeshParts[0].OblivionWeaponStorage?.DrawnBoneName);
        Assert.Null(scene.MeshParts[1].OblivionWeaponStorage);
        Assert.Null(scene.MeshParts[2].OblivionWeaponStorage);
        Assert.All(scene.MeshParts, part => Assert.Equal("SideWeapon", part.FollowBoneName));
    }
}
