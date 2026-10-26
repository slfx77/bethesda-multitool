using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Independent authored endpoint, material and partition controls for the actual Skyrim actor route.</summary>
public sealed class SkyrimLydiaCompositionTests
{
    [Theory]
    [InlineData(0f, "body_0.nif", "body_1.nif")]
    [InlineData(100f, "body_1.nif", "body_0.nif")]
    public void EffectiveFemaleFallbackKeepsMaleMaterialOwnerAndExactWeightEndpoint(float weight,
        string endpoint, string companion)
    {
        var index = Scan(
            Record("NPC_", 0x800, ("ACBS", U32(1)), ("RNAM", U32(0x801)),
                ("WNAM", U32(0x802)), ("NAM7", F32(weight)),
                ("QNAM", Convert.FromHexString("D0CE4E3FCFCD4D3FCECC4C3F"))),
            Record("ARMO", 0x802, ("BOD2", U32(4)), ("MODL", U32(0x803))),
            Record("ARMA", 0x803, ("BOD2", U32(4)), ("RNAM", U32(0x801)),
                ("MOD2", Text(@"actors\body_1.nif")), ("DNAM", new byte[] { 2, 9, 2, 1 }),
                ("NAM0", U32(0x804)), ("NAM1", U32(0xBAD))),
            Record("TXST", 0x804, ("TX00", Text("skin_d.dds")), ("TX01", Text("skin_msn.dds")),
                ("TX03", Text("skin_sk.dds")), ("TX07", Text("skin_s.dds")), ("DNAM", new byte[] { 6, 0 })));
        var npc = index.Npcs[0x800];
        Assert.Equal(new Vector3(0.8078432083129883f, 0.803921639919281f, 0.8000000715255737f), npc.BodyTint);
        var issues = new List<string>();
        var selected = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(index, npc, null, issues));
        Assert.Empty(issues);
        Assert.Equal("meshes\\actors\\" + endpoint, selected.MeshPath);
        Assert.Equal("MaleModelPath", Assert.Single(selected.AssetOwners).Field);
        var armature = Assert.IsType<OriginalSkyrimArmature>(selected.SkyrimArmature);
        Assert.False(armature.EffectiveFemale);
        Assert.Equal((byte)2, armature.Priority);
        Assert.Equal((byte)2, armature.ModelCount);
        Assert.Equal("meshes\\actors\\" + companion, armature.RequiredCompanionPath);
        Assert.Equal(0x804u, armature.TextureSet!.FormId);
        Assert.Equal("skin_sk.dds", armature.TextureSet.GlowTexture);
        Assert.Equal("skin_s.dds", armature.TextureSet.Texture07);
        var rebased = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        NpcAppearanceSelection.Append(rebased, index, id => id + 0x01000000);
        Assert.Equal(0x01000804u, rebased.TextureSets[0x01000804].FormId);
        Assert.Equal(npc.BodyTint, rebased.Npcs[0x01000800].BodyTint);
    }

    /// <summary>Interior weights always retain the low endpoint first, regardless of the authored suffix.</summary>
    [Theory]
    [InlineData(25f, 0.25f, "body_0.nif")]
    [InlineData(25f, 0.25f, "body_1.nif")]
    [InlineData(50f, 0.5f, "body_0.nif")]
    [InlineData(50f, 0.5f, "body_1.nif")]
    [InlineData(75f, 0.75f, "body_0.nif")]
    [InlineData(75f, 0.75f, "body_1.nif")]
    public void IntermediateWeightSelectsOrderedEndpoints(float weight, float expectedWeight, string model)
    {
        var index = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        index.Armors[1] = new ArmoScanEntry { AddonFormIds = [2], BipedFlags = 4 };
        index.ArmorAddons[2] = new ArmaAddonScanEntry
        {
            RaceFormId = 3, BipedFlags = 4, MaleModelPath = model, MaleModelCount = 2
        };
        var issues = new List<string>();
        var selected = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(index,
            new NpcScanEntry { RaceFormId = 3, SkinFormId = 1, Weight = weight }, null, issues));
        Assert.Empty(issues);
        Assert.Equal(@"meshes\body_0.nif", selected.MeshPath);
        var armature = Assert.IsType<OriginalSkyrimArmature>(selected.SkyrimArmature);
        Assert.Equal(@"meshes\body_1.nif", armature.RequiredCompanionPath);
        Assert.Equal(expectedWeight, armature.NormalizedWeight);
        Assert.Equal(@"meshes\" + model, armature.AuthoredModelPath);
    }

    /// <summary>Invalid weights and a missing endpoint suffix remain explicit source-selection failures.</summary>
    [Theory]
    [InlineData(-1f, "body_1.nif")]
    [InlineData(101f, "body_1.nif")]
    [InlineData(float.NaN, "body_1.nif")]
    [InlineData(float.PositiveInfinity, "body_1.nif")]
    [InlineData(50f, "unpaired.nif")]
    [InlineData(100f, "unpaired.nif")]
    public void InvalidWeightSelectionsRemainAnExplicitFailure(float weight, string model)
    {
        var index = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        index.Armors[1] = new ArmoScanEntry { AddonFormIds = [2], BipedFlags = 4 };
        index.ArmorAddons[2] = new ArmaAddonScanEntry
        {
            RaceFormId = 3, BipedFlags = 4, MaleModelPath = model, MaleModelCount = 2
        };
        var issues = new List<string>();
        SkyrimNpcSourceResolver.ResolveSkin(index, new NpcScanEntry { RaceFormId = 3, SkinFormId = 1, Weight = weight }, null, issues);
        Assert.Contains(issues, issue => issue.Contains("weight", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void QnamQuantizationAndExactTxstSlotsReachOnlyTheSkinCarrier()
    {
        var material = new TextureSetRecord
        {
            FormId = 0x3EDE7, Flags = 6, DiffuseTexture = "skin_d.dds", NormalTexture = "skin_msn.dds",
            GlowTexture = "skin_sk.dds", Texture07 = "skin_s.dds", EnvironmentTexture = "wrong_tx02.dds"
        };
        var tint = new Vector3(0.8078432083129883f, 0.803921639919281f, 0.8000000715255737f);
        var skin = Mesh((1u << 10) | 1u, 1u << 25);
        OriginalSkyrimSkinMaterialPolicy.Apply(skin, material, tint);
        var retained = Assert.IsType<BethesdaMultitool.Core.Formats.Nif.Rendering.Materials.OriginalSkyrimSkinMaterial>(skin.OriginalSkyrimSkin);
        Assert.Equal(new Vector3(0.8078432083129883f, 0.803921639919281f, 0.8000000715255737f), retained.TintColor);
        Assert.True(retained.ModelSpaceNormals);
        Assert.True(retained.SoftLightingEnabled);
        Assert.Equal(0.5f, retained.SoftLightingRolloff);
        Assert.Equal(1f, retained.Specular.W); // MakeValid repairs authored zero gloss under Specular.
        Assert.Equal(@"textures\skin_d.dds", retained.DiffuseTexturePath);
        Assert.Equal(@"textures\skin_msn.dds", retained.NormalTexturePath);
        Assert.Equal(@"textures\skin_sk.dds", retained.SubsurfaceTexturePath);
        Assert.Equal(@"textures\skin_s.dds", retained.SpecularTexturePath);
        Assert.Null(skin.NormalMapTexturePath); // Never advertise model-space normals as generic TBN.
        Assert.Null(skin.TintColor);
        var armor = Mesh(0);
        OriginalSkyrimSkinMaterialPolicy.Apply(armor, material, tint);
        Assert.Null(armor.OriginalSkyrimSkin);
        Assert.Equal("original.dds", armor.DiffuseTexturePath);
        Assert.Equal(new Vector3(0.49803924560546875f), OriginalSkyrimSkinMaterialPolicy.QuantizeBodyTint(new Vector3(0.5f)));
        Assert.Throws<NotSupportedException>(() => OriginalSkyrimSkinMaterialPolicy.QuantizeBodyTint(new Vector3(float.NaN)));
    }

    [Theory]
    [InlineData(1u << 23, 0u)]
    [InlineData(0u, 1u << 21)]
    [InlineData(0u, 1u << 26)]
    [InlineData(0u, 1u << 27)]
    public void UnsupportedAdditionalSkinProgramsDoNotEnterTheDirectionalProfile(uint flags1, uint flags2)
    {
        var mesh = Mesh((1u << 21) | flags1, flags2);
        Assert.Throws<NotSupportedException>(() => OriginalSkyrimSkinMaterialPolicy.Apply(mesh, null, Vector3.One));
        Assert.Null(mesh.OriginalSkyrimSkin);
        Assert.Equal("original.dds", mesh.DiffuseTexturePath);
    }

    [Fact]
    public void OccupiedModelsAndAliasPartitionsUseModelIdentityRatherThanWholeArmorMasks()
    {
        var body = Part("meshes/body.nif", 0x0D, 0, 2, true);
        var coat = Part("meshes/coat.nif", 0x0C, 1, 2, false, armorSlots: 4);
        var sameModel = Part("MESHES/BODY.NIF", 8, 2, 2, false);
        var state = new OriginalSkyrimBipedState([body, coat, sameModel]);
        Assert.True(state.IsVisible(body, 30));
        Assert.True(state.IsVisible(body, 130));
        Assert.True(state.IsVisible(body, 230));
        Assert.False(state.IsVisible(body, 32));
        Assert.False(state.IsVisible(body, 132));
        Assert.False(state.IsVisible(body, 232));
        Assert.True(state.IsVisible(body, 33)); // Different owner, exact same selected model.
        Assert.True(state.IsVisible(coat, 32));
        Assert.False(state.IsVisible(coat, 33));
        var lowerPriority = Part("lower.nif", 8, 0, 2, false);
        state = new OriginalSkyrimBipedState([body, coat, lowerPriority]);
        Assert.True(state.IsVisible(coat, 33)); // Higher-priority ARMA extension retains this slot.
        Assert.False(state.IsVisible(lowerPriority, 33));
        var zeroCount = Part("first.nif", 8, 1, 0, false, armorSlots: 0, addonFormId: 5);
        var equalPriority = Part("later.nif", 8, 1, 1, false, armorSlots: 0, addonFormId: 6);
        state = new OriginalSkyrimBipedState([zeroCount, equalPriority]);
        Assert.True(state.IsVisible(zeroCount, 33));
        Assert.False(state.IsVisible(equalPriority, 33));
        var sameAddon = Part("same-addon.nif", 8, 1, 1, false, armorSlots: 0, addonFormId: 5);
        state = new OriginalSkyrimBipedState([zeroCount, sameAddon]);
        Assert.False(state.IsVisible(zeroCount, 33));
        Assert.True(state.IsVisible(sameAddon, 33)); // The same ARMA is replaced, not a distinct-owner conflict.
    }

    /// <summary>The owning ARMO mask, not the skin's wider ARMA coverage, determines extension-slot priority.</summary>
    [Theory]
    [InlineData(4u, true)]
    [InlineData(12u, false)]
    public void ScannedSkinArmorMaskControlsOccupiedExtensionPriority(uint skinArmorSlots, bool retainsSkin)
    {
        var index = Scan(
            Record("NPC_", 0x800, ("ACBS", U32(0)), ("RNAM", U32(0x801)),
                ("WNAM", U32(0x802)), ("DOFT", U32(0x806))),
            Record("ARMO", 0x802, ("BOD2", U32(skinArmorSlots)), ("MODL", U32(0x803))),
            Record("ARMA", 0x803, ("BOD2", U32(12)), ("RNAM", U32(0x801)),
                ("MOD2", Text("body.nif")), ("DNAM", new byte[] { 2, 2, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0 })),
            Record("ARMO", 0x804, ("BOD2", U32(4)), ("MODL", U32(0x805))),
            Record("ARMA", 0x805, ("BOD2", U32(12)), ("RNAM", U32(0x801)),
                ("MOD2", Text("coat.nif")), ("DNAM", new byte[] { 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0 })),
            Record("OTFT", 0x806, ("INAM", U32(0x804))));
        var rebased = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        NpcAppearanceSelection.Append(rebased, index, id => id + 0x01000000);
        var npc = rebased.Npcs[0x01000800];
        var issues = new List<string>();
        var skin = Assert.Single(SkyrimNpcSourceResolver.ResolveSkin(rebased, npc, null, issues));
        var coat = Assert.Single(SkyrimNpcSourceResolver.ResolveOutfit(rebased, npc, issues)!);
        Assert.Empty(issues);
        Assert.Equal(12u, skin.BipedFlags); // Preserve geometry coverage independently of the owning ARMO mask.
        Assert.Equal(4u, coat.BipedFlags);
        Assert.Equal(skinArmorSlots, skin.SkyrimArmature!.OwningArmorFlags);
        Assert.Equal(4u, coat.SkyrimArmature!.OwningArmorFlags);
        Assert.Equal(0x01000802u, skin.SkyrimArmature.ArmorFormId);
        var state = new OriginalSkyrimBipedState([skin, coat]);
        Assert.False(state.IsVisible(skin, 32));
        Assert.True(state.IsVisible(coat, 32));
        Assert.Equal(retainsSkin, state.IsVisible(skin, 33));
        Assert.Equal(!retainsSkin, state.IsVisible(coat, 33));
    }

    [Fact]
    public void ClothingWithoutATextureSetPreservesTheActualOccupiedSkinMaterial()
    {
        var bodyMaterial = new TextureSetRecord { FormId = 0x3EDE7 };
        var handsMaterial = new TextureSetRecord { FormId = 0x3EDE9 };
        var body = Part("body.nif", 4, 0, 2, true, textureSet: bodyMaterial);
        var hands = Part("hands.nif", 8, 0, 2, true, textureSet: handsMaterial);
        var clothing = Part("clothing.nif", 12, 1, 2, false);
        var state = new OriginalSkyrimBipedState([body, hands, clothing]);
        Assert.True(state.IsVisible(clothing, 32));
        Assert.True(state.IsVisible(clothing, 33));
        Assert.Same(bodyMaterial, state.MaterialAt(132));
        Assert.Same(handsMaterial, state.MaterialAt(233));
        var replacement = new TextureSetRecord { FormId = 0x900 };
        var overrideClothing = Part("override.nif", 12, 2, 2, false, textureSet: replacement);
        state = new OriginalSkyrimBipedState([body, hands, clothing, overrideClothing]);
        Assert.Same(replacement, state.MaterialAt(32));
        Assert.Same(replacement, state.MaterialAt(33));
    }

    [Fact]
    public void PartitionSelectionPreservesOriginalOrderWindingAndProvesCompleteCoverage()
    {
        ushort[] source = [0, 1, 2, 2, 1, 3];
        ushort[][] groups = [[1, 3, 2], [1, 2, 0]]; // Cyclic forms, partition order differs from draw order.
        var selected = OriginalSkyrimBipedState.SelectTriangles(source, 4, groups, [false, true]);
        ushort[] expectedSelected = [0, 1, 2];
        ushort[] expectedSource = [0, 1, 2, 2, 1, 3];
        Assert.Equal(expectedSelected, selected);
        Assert.Equal(expectedSource, source);
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBipedState.SelectTriangles(source, 4, [[0, 2, 1], [2, 1, 3]], [true, true]));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBipedState.SelectTriangles(source, 4, [[0, 1, 2]], [true]));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBipedState.SelectTriangles(source, 3, groups, [true, true]));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBipedState.SelectTriangles(source, 4, [.. groups, [0, 1, 2]], [true, true, true]));
    }

    [Fact]
    public void ActualRigidShieldSourceKeepsLocalGeometryAndComposesTheExactParentOnce()
    {
        var folder = Path.Combine(Path.GetTempPath(), "bmt-shield-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "meshes"));
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "meshes", "shield.nif"), NifK4SkyrimFixtures.RigidShieldScene());
            using var archives = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([folder]));
            var scene = new GlbScene();
            // Literal row-vector Y+90, uniform scale3, translation(10,20,30).
            var shieldWorld = new Matrix4x4(0, 0, -3, 0, 0, 3, 0, 0, 3, 0, 0, 0, 10, 20, 30, 1);
            var shield = scene.AddNode("Shield", 0, shieldWorld, shieldWorld, GlbNodeKind.Skeleton);
            var source = Part("meshes/shield.nif", 1u << 9, 1, 1, false);
            NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(scene, source.MeshPath, archives,
                new Dictionary<string, int> { ["Shield"] = shield }, source, new OriginalSkyrimBipedState([source]));
            var mesh = Assert.Single(scene.MeshParts);
            Assert.Null(mesh.Skin);
            Assert.Equal(NifK4SkyrimFixtures.Vertices, mesh.Submesh.Positions);
            var attached = scene.Nodes[mesh.NodeIndex!.Value];
            Assert.Equal(shield, attached.ParentIndex);
            Assert.Equal(new Vector3(43, 38, 33), Vector3.Transform(Vector3.Zero, attached.WorldTransform));
            Assert.Equal(new Vector3(43, 50, 33), Vector3.Transform(new Vector3(2, 0, 0), attached.WorldTransform));
            Assert.Equal(new Vector3(61, 38, 33), Vector3.Transform(new Vector3(0, 3, 0), attached.WorldTransform));
            Assert.Equal(@"meshes/shield.nif", mesh.Submesh.SourceNifPath);
            var preferred = Part("meshes/preferred-shield.nif", 1u << 9, 2, 1, false, armorSlots: 0);
            var occupied = new OriginalSkyrimBipedState([preferred, source]);
            Assert.True(occupied.IsModelSelected(preferred));
            Assert.False(occupied.IsModelSelected(source));
            NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(scene, source.MeshPath, archives,
                new Dictionary<string, int> { ["Shield"] = shield }, source, occupied);
            Assert.Same(mesh, Assert.Single(scene.MeshParts));
            var absent = Part("meshes/absent-shield.nif", 1u << 9, 1, 1, false);
            NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(scene, absent.MeshPath, archives,
                new Dictionary<string, int> { ["Shield"] = shield }, absent,
                new OriginalSkyrimBipedState([preferred, absent]));
            Assert.Same(mesh, Assert.Single(scene.MeshParts)); // Hidden source is not opened.
            var secondarySlot = Part(source.MeshPath, (1u << 9) | (1u << 10), 1, 1, false);
            occupied = new OriginalSkyrimBipedState([preferred, secondarySlot]);
            Assert.False(occupied.IsVisible(secondarySlot, 39));
            Assert.True(occupied.IsVisible(secondarySlot, 40));
            NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(scene, secondarySlot.MeshPath, archives,
                new Dictionary<string, int> { ["Shield"] = shield }, secondarySlot, occupied);
            Assert.Equal(2, scene.MeshParts.Count); // A different winning slot still admits this model.
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [Theory]
    [InlineData(false, 0x0Eu)]
    [InlineData(true, 0x20Eu)]
    public void RigidShieldDoesNotGuessAnUnprovenAttachment(bool parentMetadata, uint flags)
    {
        var folder = Path.Combine(Path.GetTempPath(), "bmt-shield-refuse-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(folder, "meshes"));
        try
        {
            File.WriteAllBytes(Path.Combine(folder, "meshes", "shield.nif"), NifK4SkyrimFixtures.RigidShieldScene(parentMetadata, flags));
            using var archives = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([folder]));
            var scene = new GlbScene();
            var shield = scene.AddNode("Shield", 0, Matrix4x4.Identity, Matrix4x4.Identity, GlbNodeKind.Skeleton);
            var source = Part("meshes/shield.nif", 1u << 9, 1, 1, false);
            Assert.Throws<NotSupportedException>(() => NpcExportSceneBuilder.AddOriginalSkyrimSkinnedNif(scene,
                source.MeshPath, archives, new Dictionary<string, int> { ["Shield"] = shield }, source));
            Assert.Empty(scene.MeshParts);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private static EquippedItem Part(string path, uint slots, byte priority, byte count, bool skin, uint? armorSlots = null,
        TextureSetRecord? textureSet = null, uint? addonFormId = null) => new()
    {
        MeshPath = path, BipedFlags = armorSlots ?? slots,
        SkyrimArmature = new OriginalSkyrimArmature(skin ? 1u : 2u, addonFormId ?? (skin ? 3u : 4u),
            slots, armorSlots ?? slots, priority, count, path, null, skin, false, textureSet)
    };

    private static RenderableSubmesh Mesh(uint flags, uint flags2 = 0) => new()
    {
        Positions = [0, 0, 0, 1, 0, 0, 0, 1, 0], Triangles = [0, 1, 2], DiffuseTexturePath = "original.dds",
        ShaderMetadata = new NifShaderTextureMetadata { PropertyType = "BSLightingShaderProperty", ShaderFlags = flags, ShaderFlags2 = flags2,
            OriginalSkyrimLighting = new BethesdaMultitool.Core.Formats.Nif.Rendering.Materials.OriginalSkyrimLightingParameters(
                0f, Vector3.One, 1f, 0.5f) }
    };

    private static NpcAppearanceIndex Scan(params byte[][] records)
    {
        var descriptors = new List<DetectedMainRecord>();
        var offset = 0;
        foreach (var record in records)
        {
            descriptors.Add(new DetectedMainRecord(Encoding.ASCII.GetString(record, 0, 4),
                BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(4)), 0,
                BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(12)), offset, false) { HeaderSize = 24 });
            offset += record.Length;
        }
        var bytes = records.SelectMany(record => record).ToArray();
        return NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(bytes), bytes.LongLength,
            descriptors, false, BethesdaGame.Skyrim, cancellationToken: TestContext.Current.CancellationToken);
    }
    private static byte[] Record(string type, uint id, params (string, byte[])[] fields) =>
        EsmTestRecordBuilder.BuildRecordWithSubrecordsLE(type, id, fields);
    private static byte[] Text(string value) => EsmTestRecordBuilder.NullTermString(value);
    private static byte[] U32(uint value) { var result = new byte[4]; BinaryPrimitives.WriteUInt32LittleEndian(result, value); return result; }
    private static byte[] F32(float value) { var result = new byte[4]; BinaryPrimitives.WriteSingleLittleEndian(result, value); return result; }
}
