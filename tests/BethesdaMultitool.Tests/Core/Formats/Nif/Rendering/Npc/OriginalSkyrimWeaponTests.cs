using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Original TES5 field offsets and rigid attachment behavior, independent of Fallout categories and poses.</summary>
public sealed class OriginalSkyrimWeaponTests
{
    /// <summary>Checks independent TES5 offsets and ensures unrelated Fallout interpretations stay empty.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SkyrimFieldsRetainSubtypeUnsignedDamageAndSpeed(bool bigEndian)
    {
        var data = new byte[10];
        var dnam = new byte[100];
        data[0] = 0xFE;
        dnam[0] = 4;
        dnam[12] = 0x20; // TES5 unused embedded-weapon flag must not become a Fallout attachment.
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(8), 50000);
            BinaryPrimitives.WriteSingleBigEndian(dnam.AsSpan(4), 1.25f);
            BinaryPrimitives.WriteUInt32BigEndian(dnam.AsSpan(40), 0x2040);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), 50000);
            BinaryPrimitives.WriteSingleLittleEndian(dnam.AsSpan(4), 1.25f);
            BinaryPrimitives.WriteUInt32LittleEndian(dnam.AsSpan(40), 0x2040);
        }
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(0x13989, "WEAP", bigEndian,
            ("MODL", EsmTestRecordBuilder.NullTermString(@"weapons\steel\steelsword.nif")),
            ("NNAM", EsmTestRecordBuilder.NullTermString("not-an-embedded-node")),
            ("ENAM", new byte[] { 1, 2, 3, 4 }), ("DATA", data), ("DNAM", dnam));
        var weapon = Assert.IsType<WeapScanEntry>(WeaponRecordScanner.Process(bytes, bigEndian, record, BethesdaGame.Skyrim));
        var original = Assert.IsType<OriginalSkyrimWeaponScanData>(weapon.SkyrimWeapon);
        Assert.Equal(OriginalSkyrimWeaponType.OneHandMace, original.AnimationType);
        Assert.Equal((ushort)50000, original.Damage);
        Assert.Equal(1.25f, original.Speed);
        Assert.Equal(0x2040u, original.Flags2);
        Assert.Null(weapon.AmmoFormId);
        Assert.Null(weapon.EmbeddedWeaponNode);
        Assert.Null(weapon.AttachmentPoseKfPath);
        Assert.Equal(0, weapon.Flags);
        Assert.Equal(0, weapon.Health);
        Assert.Equal(WeaponType.HandToHandMelee, weapon.WeaponType); // Never reinterpret TES5 subtype 4 as an energy pistol.
        var rebased = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        var source = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        source.Weapons.Add(0x13989, weapon);
        NpcAppearanceSelection.Append(rebased, source, id => id + 0x01000000);
        Assert.Same(original, rebased.Weapons[0x01013989].SkyrimWeapon);
    }

    /// <summary>Truncated TES5 fields must not enter the more permissive Fallout decoder.</summary>
    [Theory]
    [InlineData(9, 100)]
    [InlineData(10, 99)]
    public void TruncatedSkyrimFieldsDoNotFallThrough(int dataLength, int dnamLength)
    {
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "WEAP", false,
            ("MODL", EsmTestRecordBuilder.NullTermString("weapon.nif")),
            ("DATA", new byte[dataLength]), ("DNAM", new byte[dnamLength]));
        Assert.Null(WeaponRecordScanner.Process(bytes, false, record, BethesdaGame.Skyrim));
    }

    /// <summary>The same raw type byte still uses the existing Fallout enum for a Fallout input.</summary>
    [Fact]
    public void FalloutWeaponRetainsItsExistingInterpretation()
    {
        var dnam = new byte[204];
        dnam[0] = 4;
        dnam[12] = 0x20;
        var (bytes, record) = EsmTestRecordBuilder.BuildAnalyzerRecord(1, "WEAP", false,
            ("MODL", EsmTestRecordBuilder.NullTermString("weapon.nif")),
            ("NNAM", EsmTestRecordBuilder.NullTermString("Bip01 Spine2")), ("DNAM", dnam));
        var weapon = Assert.IsType<WeapScanEntry>(WeaponRecordScanner.Process(bytes, false, record, BethesdaGame.FalloutNewVegas));
        Assert.Null(weapon.SkyrimWeapon);
        Assert.Equal(WeaponType.OneHandPistolEnergy, weapon.WeaponType);
        Assert.Equal("Bip01 Spine2", weapon.EmbeddedWeaponNode);
        Assert.Equal(0x20, weapon.Flags);
    }

    /// <summary>Skyrim preview selection uses authored damage/speed and never requests a Fallout pose or ammo interpretation.</summary>
    [Fact]
    public void SkyrimSelectionAndPlanUseOriginalSubtypeWithoutHolsterKf()
    {
        var resolver = new NpcWeaponResolver(new Dictionary<uint, PackageScanEntry>(),
            new Dictionary<uint, WeapScanEntry>
            {
                [1] = new() { ModelPath = "sword.nif", SkyrimWeapon = new(OriginalSkyrimWeaponType.OneHandSword, 8, 1, 0) },
                [2] = new() { ModelPath = "bow.nif", SkyrimWeapon = new(OriginalSkyrimWeaponType.Bow, 7, 0.9375f, 0) },
                [3] = new() { ModelPath = "unused.nif", SkyrimWeapon = new(OriginalSkyrimWeaponType.OneHandAxe, 100, 1, 0x40) }
            }, new Dictionary<uint, ArmaAddonScanEntry>(), new Dictionary<uint, List<uint>>(),
            new Dictionary<uint, IdleScanEntry>(), game: BethesdaGame.Skyrim);
        var visual = resolver.Resolve(new NpcScanEntry { IsFemale = true },
            [new InventoryItem(1, 1), new InventoryItem(2, 1), new InventoryItem(3, 1)], concreteInventoryOnly: true);
        Assert.Equal(1u, visual.WeaponFormId);
        Assert.Equal(OriginalSkyrimWeaponType.OneHandSword, visual.SkyrimWeaponType);
        Assert.Equal(WeaponAttachmentMode.HolsterPose, visual.AttachmentMode);
        Assert.Null(visual.HolsterProfileKey);
        Assert.Null(visual.EquippedPoseKfPath);
        Assert.Null(visual.AmmoFormId);
        var mount = Matrix4x4.CreateTranslation(9, 8, 7);
        var plan = OriginalSkyrimWeaponAttachment.CreatePlan(visual, new NpcSkeletonComposition
        {
            SkeletonNifPath = "skeleton.nif",
            WeaponAttachmentBones = new Dictionary<string, Matrix4x4> { ["WeaponSword"] = mount }
        });
        Assert.Equal("WeaponSword", plan.AttachmentNodeName);
        Assert.Equal(mount, plan.MainAttachmentTransform);
        Assert.Null(plan.HolsterPose);
        Assert.Null(plan.AttachmentOmitReason);
        Assert.NotNull(OriginalSkyrimWeaponAttachment.CreatePlan(visual, null).AttachmentOmitReason);
    }

    /// <summary>A crossbow has no place at rest yet: the whole person is planned without it, and the plan says why.</summary>
    [Fact]
    public void AWeaponWithoutAPlaceAtRestIsLeftOutOfTheWholePerson()
    {
        using var meshes = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([]));
        using var textures = new NifTextureResolver();
        var appearance = new NpcAppearance
        {
            Game = BethesdaGame.Skyrim,
            WeaponVisual = new WeaponVisual
            {
                IsVisible = true,
                MeshPath = "crossbow.nif",
                SkyrimWeaponType = OriginalSkyrimWeaponType.Crossbow,
                AttachmentMode = WeaponAttachmentMode.HolsterPose
            }
        };
        var options = new NpcCompositionOptions { HeadOnly = true };
        Assert.True(options.IncludeWeapon);
        var plan = NpcCompositionPlanner.CreatePlan(appearance, meshes, textures,
            new NpcCompositionCaches(), options);
        Assert.Null(plan.Weapon);
        Assert.Null(plan.Skeleton);
        Assert.Empty(plan.BodyParts);
        var whole = NpcCompositionPlanner.CreatePlan(appearance, meshes, textures,
            new NpcCompositionCaches(), new NpcCompositionOptions());
        Assert.NotNull(Assert.IsType<NpcWeaponCompositionPlan>(whole.Weapon).AttachmentOmitReason);
    }

    /// <summary>Noncommuting authored transforms distinguish blade ancestry from the independently reparented Scb shape.</summary>
    [Fact]
    public void SwordAndScabbardRetainTheirDifferentAuthoredTransformChains()
    {
        var bytes = OriginalSkyrimWeaponTestFixture.Create();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var extracted = NifExportExtractor.Extract(bytes, info);
        Assert.Equal(new[] { "Blade", "Scb" }, extracted.MeshParts.Select(part => part.Name));
        Assert.All(extracted.MeshParts, part =>
        {
            Assert.Equal(new float[] { 0, 0, 0, 2, 0, 0, 0, 3, 0 }, part.Submesh.Positions);
            Assert.Equal(new ushort[] { 0, 1, 2 }, part.Submesh.Triangles);
            Assert.Equal(@"textures\weapon-test.dds", part.Submesh.DiffuseTexturePath);
            Assert.Null(part.Skin);
        });
        var scene = new GlbScene();
        var mountWorld = Matrix4x4.CreateRotationX(0.6f) * Matrix4x4.CreateTranslation(20, 30, 40);
        var mount = scene.AddNode("WeaponSword", 0, mountWorld, mountWorld, GlbNodeKind.Skeleton);
        OriginalSkyrimWeaponAttachment.Add(scene, bytes, info, extracted, "sword.nif",
            OriginalSkyrimWeaponType.OneHandSword, new Dictionary<string, int> { ["WeaponSword"] = mount });
        var blade = Assert.Single(scene.MeshParts, part => part.Name == "Blade");
        var scabbard = Assert.Single(scene.MeshParts, part => part.Name == "Scb");
        var bladeNode = scene.Nodes[blade.NodeIndex!.Value];
        var scabbardNode = scene.Nodes[scabbard.NodeIndex!.Value];
        Assert.Equal(mount, scabbardNode.ParentIndex);
        Assert.Equal(mount, scene.Nodes[bladeNode.ParentIndex!.Value].ParentIndex);
        Assert.Equal(0, scene.Nodes[bladeNode.ParentIndex.Value].SourceBlockIndex);
        Assert.Equal(1, blade.Submesh.SourceBlockIndex);
        Assert.Equal(2, scabbard.Submesh.SourceBlockIndex);
        Assert.Equal(Matrix4x4.CreateTranslation(7, 8, 9), scabbardNode.LocalTransform);
        AssertNear(Vector3.Transform(new Vector3(-1, 6, 11), mountWorld), bladeNode.WorldTransform.Translation);
        AssertNear(Vector3.Transform(new Vector3(7, 8, 9), mountWorld), scabbardNode.WorldTransform.Translation);
        Assert.Equal("sword.nif", blade.Submesh.SourceNifPath);
        Assert.Equal(extracted.MeshParts.Single(part => part.Name == "Blade").Submesh.Positions, blade.Submesh.Positions);
        Assert.All(scene.MeshParts, part => Assert.Null(part.Skin));
    }

    /// <summary>Qualified physical weapons retain their exact sheathed mount and rigid source transforms instead of using the sword mount.</summary>
    /// <param name="subtype">The original physical WEAP subtype.</param>
    /// <param name="mountName">Its independently established skeleton mount.</param>
    [Theory]
    [InlineData(3, "WeaponAxe")]
    [InlineData(4, "WeaponMace")]
    [InlineData(5, "WeaponBack")]
    [InlineData(6, "WeaponBack")]
    public void PhysicalWeaponsRetainTheirExactMountAndSourceGeometry(int subtype, string mountName)
    {
        var type = (OriginalSkyrimWeaponType)subtype;
        var mountWorld = Matrix4x4.CreateRotationX(0.6f) * Matrix4x4.CreateTranslation(20, 30, 40);
        var swordWorld = Matrix4x4.CreateTranslation(-100, -200, -300);
        var visual = new WeaponVisual
        {
            IsVisible = true, MeshPath = "weapon.nif", SkyrimWeaponType = type,
            AttachmentMode = WeaponAttachmentMode.HolsterPose
        };
        var plan = OriginalSkyrimWeaponAttachment.CreatePlan(visual, new NpcSkeletonComposition
        {
            SkeletonNifPath = "skeleton.nif",
            WeaponAttachmentBones = new Dictionary<string, Matrix4x4>
                { [mountName] = mountWorld, ["WeaponSword"] = swordWorld }
        });
        Assert.Equal(mountName, plan.AttachmentNodeName);
        Assert.Equal(mountWorld, plan.MainAttachmentTransform);
        Assert.Null(plan.AttachmentOmitReason);
        Assert.Null(plan.HolsterPose);
        Assert.NotNull(OriginalSkyrimWeaponAttachment.CreatePlan(visual, new NpcSkeletonComposition
        {
            SkeletonNifPath = "skeleton.nif",
            WeaponAttachmentBones = new Dictionary<string, Matrix4x4> { ["WeaponSword"] = swordWorld }
        }).AttachmentOmitReason);

        var bytes = OriginalSkyrimWeaponTestFixture.Create(mountName);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var scene = new GlbScene();
        var mount = scene.AddNode(mountName, 0, mountWorld, mountWorld, GlbNodeKind.Skeleton);
        var sword = scene.AddNode("WeaponSword", 0, swordWorld, swordWorld, GlbNodeKind.Skeleton);
        OriginalSkyrimWeaponAttachment.Add(scene, bytes, info, NifExportExtractor.Extract(bytes, info),
            "weapon.nif", type, new Dictionary<string, int> { [mountName] = mount, ["WeaponSword"] = sword });
        var blade = Assert.Single(scene.MeshParts, part => part.Name == "Blade");
        var bladeNode = scene.Nodes[blade.NodeIndex!.Value];
        Assert.Equal(mount, scene.Nodes[bladeNode.ParentIndex!.Value].ParentIndex);
        AssertNear(Vector3.Transform(new Vector3(-1, 6, 11), mountWorld), bladeNode.WorldTransform.Translation);
        Assert.Equal(new float[] { 0, 0, 0, 2, 0, 0, 0, 3, 0 }, blade.Submesh.Positions);
        Assert.Equal(new ushort[] { 0, 1, 2 }, blade.Submesh.Triangles);
        Assert.Equal("weapon.nif", blade.Submesh.SourceNifPath);
        Assert.Equal(1, blade.Submesh.SourceBlockIndex);
        Assert.Null(blade.Skin);
    }

    /// <summary>Unsupported authored metadata fails before any attachment nodes are published.</summary>
    [Theory]
    [InlineData("WeaponDagger", 0x0Eu)]
    [InlineData(null, 0x0Eu)]
    [InlineData("WeaponSword", 0x20Eu)]
    public void UnprovenParentOrAlternateTransformDoesNotPartiallyMutateScene(string? parent, uint flags)
    {
        var bytes = OriginalSkyrimWeaponTestFixture.Create(parent, flags);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var scene = new GlbScene();
        var mount = scene.AddNode("WeaponSword", 0, Matrix4x4.Identity, Matrix4x4.Identity, GlbNodeKind.Skeleton);
        Assert.Throws<NotSupportedException>(() => OriginalSkyrimWeaponAttachment.Add(scene, bytes, info,
            NifExportExtractor.Extract(bytes, info), "sword.nif", OriginalSkyrimWeaponType.OneHandSword,
            new Dictionary<string, int> { ["WeaponSword"] = mount }));
        Assert.Equal(2, scene.Nodes.Count);
        Assert.Empty(scene.MeshParts);
    }

    /// <summary>Policies absent from the original rigid sheathed adapter remain explicit.</summary>
    [Theory]
    [InlineData((byte)8)]
    [InlineData((byte)9)]
    [InlineData((byte)255)]
    public void UnsupportedSubtypesCannotBecomeFalloutMounts(byte subtype) =>
        Assert.Throws<NotSupportedException>(() => OriginalSkyrimWeaponAttachment.ResolveSheathedNode((OriginalSkyrimWeaponType)subtype));

    /// <summary>Compares independently calculated world positions with only float-composition rounding allowance.</summary>
    private static void AssertNear(Vector3 expected, Vector3 actual) => Assert.InRange(Vector3.Distance(expected, actual), 0, 0.00001f);
}
