// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Native sheathed staff culling still requires the selected original rigid source and records its bytes.</summary>
public sealed class OriginalSkyrimStaffTests
{
    private const string ModelPath = "meshes/weapons/staff.nif";

    /// <summary>The selected staff remains in the plan even when neither the runtime nor authored parent exists.</summary>
    [Fact]
    public void HiddenStaffPlanRetainsSelectionWithoutInventingAMount()
    {
        var visual = Staff();
        var plan = OriginalSkyrimWeaponAttachment.CreatePlan(visual, null);
        Assert.Same(visual, plan.WeaponVisual);
        Assert.Equal(8, (int)plan.WeaponVisual.SkyrimWeaponType!.Value);
        Assert.Equal(0x123u, plan.WeaponVisual.WeaponFormId);
        Assert.Equal(ModelPath, plan.WeaponVisual.MeshPath);
        Assert.Null(plan.AttachmentNodeName);
        Assert.Null(plan.MainAttachmentTransform);
        Assert.Null(plan.AttachmentOmitReason);
        Assert.Null(plan.HolsterPose);
        Assert.Null(plan.WeaponVisual.AmmoFormId);
    }

    /// <summary>The hidden sheathed result cannot be reused for a drawn staff.</summary>
    [Fact]
    public void DrawnStaffRemainsUnqualified()
    {
        var staff = new WeaponVisual
        {
            IsVisible = true, MeshPath = ModelPath, SkyrimWeaponType = OriginalSkyrimWeaponType.Staff,
            AttachmentMode = WeaponAttachmentMode.EquippedHandMounted
        };
        Assert.Throws<NotSupportedException>(() => OriginalSkyrimWeaponAttachment.CreatePlan(staff, null));
    }

    /// <summary>Source visibility and a runtime Weapon parent do not override the proven sheathed root cull.</summary>
    /// <param name="sourceHidden">Whether the source shape already has APP_CULLED.</param>
    /// <param name="hasWeapon">Whether a runtime Weapon node exists.</param>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ValidStaffPublishesNothingAndPreservesBorrowedSource(bool sourceHidden, bool hasWeapon)
    {
        var bytes = Model(sourceHidden ? "hidden" : "valid");
        var original = bytes.ToArray();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var extracted = NifExportExtractor.Extract(bytes, info);
        Assert.Equal(sourceHidden ? 0 : 1, extracted.MeshParts.Count);
        var positions = extracted.MeshParts.Select(part => part.Submesh.Positions.ToArray()).ToArray();
        var scene = new GlbScene();
        var actor = scene.AddNode(hasWeapon ? "Weapon" : "Actor", 0, Matrix4x4.Identity,
            Matrix4x4.Identity, GlbNodeKind.Skeleton);
        var bones = new Dictionary<string, int>();
        if (hasWeapon) bones.Add("Weapon", actor);
        OriginalSkyrimWeaponAttachment.Add(scene, bytes, info, extracted, ModelPath,
            OriginalSkyrimWeaponType.Staff, bones);
        Assert.Equal(2, scene.Nodes.Count);
        Assert.Empty(scene.MeshParts);
        Assert.Equal(original, bytes);
        for (var index = 0; index < positions.Length; index++)
            Assert.Equal(positions[index], extracted.MeshParts[index].Submesh.Positions);
    }

    /// <summary>A hidden result cannot conceal an unqualified Prn, controller, skin, special child or broken raw hierarchy.</summary>
    /// <param name="scenario">One independently authored source defect or unsupported native branch.</param>
    [Theory]
    [InlineData("missing-prn")]
    [InlineData("nonstring-prn")]
    [InlineData("empty-prn")]
    [InlineData("duplicate-prn")]
    [InlineData("repeated-extra")]
    [InlineData("root-controller")]
    [InlineData("shape-controller")]
    [InlineData("shader-controller")]
    [InlineData("skin")]
    [InlineData("scabbard")]
    [InlineData("round")]
    [InlineData("light")]
    [InlineData("alternate-parent")]
    [InlineData("repeated-child")]
    [InlineData("cycle")]
    [InlineData("missing-child")]
    [InlineData("no-geometry")]
    [InlineData("nonfinite-transform")]
    [InlineData("nonfinite-vertex")]
    [InlineData("hidden-nonfinite-vertex")]
    [InlineData("node-effects")]
    [InlineData("wrong-version")]
    public void UnqualifiedSourceRefusesBeforePublishingAnything(string scenario)
    {
        var bytes = Model(scenario);
        var original = bytes.ToArray();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var scene = new GlbScene();
        // Deliberately empty extracted data cannot hide a raw source defect or substitute a fabricated model.
        var extracted = new NifExportExtractor.ExtractedScene
            { Nodes = [], MeshParts = [], NamedNodeWorldTransforms = [] };
        var error = Record.Exception(() => OriginalSkyrimWeaponAttachment.Add(scene, bytes, info, extracted,
            ModelPath, OriginalSkyrimWeaponType.Staff, new Dictionary<string, int>()));
        Assert.True(error is InvalidDataException or NotSupportedException, error?.ToString() ?? "Source was accepted.");
        Assert.Single(scene.Nodes);
        Assert.Empty(scene.MeshParts);
        Assert.Equal(original, bytes);
    }

    /// <summary>Selected bytes remain a cache input even though both valid source versions produce identical empty geometry.</summary>
    [Fact]
    public void ChangedHiddenStaffBytesInvalidateTheRecordedTileDependency()
    {
        var root = Path.Combine(Path.GetTempPath(), "BMT-HiddenStaff-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "meshes", "weapons"));
        var path = Path.Combine(root, "meshes", "weapons", "staff.nif");
        var stamp = new DateTime(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        try
        {
            File.WriteAllBytes(path, Model("valid", 2));
            File.SetLastWriteTimeUtc(path, stamp);
            var sourcePlan = new AssetSourcePlan([new AssetMount(root, AssetMountKind.LooseDirectory, "staff fixture")]);
            var plan = OriginalSkyrimWeaponAttachment.CreatePlan(Staff(), null);
            ActorTileDependency stated;
            using (var meshes = MeshArchiveSet.Open(sourcePlan))
            {
                using var reads = meshes.Selection.CaptureReads();
                using var observations = meshes.CaptureObservations();
                var scene = new GlbScene();
                OriginalSkyrimWeaponAttachment.Add(scene, plan, meshes, new Dictionary<string, int>());
                Assert.Single(scene.Nodes);
                Assert.Empty(scene.MeshParts);
                var dependencies = ActorTileDependencySet.TryCreate(reads.Receipts, [], observations.Observations,
                    out var refusal);
                Assert.Equal(ActorTileRefusal.None, refusal);
                Assert.NotNull(dependencies);
                stated = Assert.Single(dependencies.Items, item => item.Kind == ActorTileDependencyKind.MeshRead);
                Assert.Equal(ActorTileDependencyOutcome.Read, stated.Outcome);
                Assert.False(string.IsNullOrWhiteSpace(stated.PayloadSha256));
            }
            File.WriteAllBytes(path, Model("valid", 7));
            File.SetLastWriteTimeUtc(path, stamp);
            using var changed = MeshArchiveSet.Open(sourcePlan);
            using var textures = new AssetSelectionSession(AssetSourcePlan.FromPaths([]));
            var observed = new SelectionActorTileDependencyReader(changed, textures)
                .Observe(stated, TestContext.Current.CancellationToken);
            Assert.Equal(ActorTileDependencyOutcome.Read, observed.Outcome);
            Assert.NotEqual(stated.PayloadSha256, observed.PayloadSha256);
            Assert.False(stated.Matches(observed));
            var changedScene = new GlbScene();
            OriginalSkyrimWeaponAttachment.Add(changedScene, plan, changed, new Dictionary<string, int>());
            Assert.Single(changedScene.Nodes);
            Assert.Empty(changedScene.MeshParts);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Returns one selected sheathed staff identity without fabricating a runtime mount.</summary>
    private static WeaponVisual Staff() => new()
    {
        IsVisible = true, WeaponFormId = 0x123, MeshPath = ModelPath,
        SkyrimWeaponType = OriginalSkyrimWeaponType.Staff, AttachmentMode = WeaponAttachmentMode.HolsterPose
    };

    /// <summary>Independent original BS83 layout: a nonidentity root, one rigid triangle and a Prn unrelated to Weapon.</summary>
    /// <param name="scenario">The valid layout or one deliberate unsupported or malformed source feature.</param>
    /// <param name="vertexX">One source position used to distinguish same-length cache inputs.</param>
    /// <returns>Owned synthetic bytes laid out without using production decoders or encoders.</returns>
    private static byte[] Model(string scenario, float vertexX = 2)
    {
        var builder = new NifTestFileBuilder(false, scenario == "wrong-version" ? 100u : 83u, 12);
        var root = builder.AddString("StaffSource");
        var shape = builder.AddString(scenario switch
            { "scabbard" => "Scb", "round" => "##NifRound", "light" => "##LightOn", _ => "Staff:0" });
        var prn = builder.AddString("Prn");
        var target = builder.AddString(scenario == "empty-prn" ? "" : "WeaponStaff08");
        builder.AddBlock("NiNode", writer =>
        {
            int[] extras = scenario switch
                { "missing-prn" => [], "duplicate-prn" => [3, 6], "repeated-extra" => [3, 3], _ => [3] };
            NifTestBlockLayouts.ObjectNet(writer, root, extras, scenario == "root-controller" ? 3 : -1);
            writer.U32(0x0E).F32s(scenario == "nonfinite-transform" ? float.NaN : 3, 4, 5)
                .F32s(NifTestBlockLayouts.Identity).F32(2).Ref(-1);
            int[] children = scenario switch
                { "repeated-child" => [1, 1], "cycle" => [0], "missing-child" => [90], "no-geometry" => [], _ => [1] };
            NifTestBlockLayouts.NodeTail(writer, children, scenario == "node-effects" ? [3] : []);
        });
        builder.AddBlock("NiTriShape", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, shape, controller: scenario == "shape-controller" ? 3 : -1);
            writer.U32(scenario == "alternate-parent" ? 0x20Fu : scenario is "hidden" or "hidden-nonfinite-vertex" ? 0x0Fu : 0x0Eu)
                .F32s(1, 2, 3).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
            writer.Ref(2).Ref(scenario == "skin" ? 3 : -1).U32(0).I32(-1).Bool(false).Ref(4).Ref(-1);
        });
        builder.AddBlock("NiTriShapeData", writer =>
        {
            writer.I32(0).U16(3).U8(0).U8(0).Bool(true)
                .F32s(0, 0, 0, scenario is "nonfinite-vertex" or "hidden-nonfinite-vertex" ? float.NaN : vertexX, 0, 0, 0, 3, 0);
            writer.U16(0).U32(0).Bool(true).F32s(0, 0, 1, 0, 0, 1, 0, 0, 1);
            writer.F32s(1, 1, 0, 2).Bool(false).U16(0x4000).Ref(-1);
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock(scenario == "nonstring-prn" ? "NiIntegerExtraData" : "NiStringExtraData",
            writer => writer.StringIndex(prn).StringIndex(target));
        builder.AddBlock("BSLightingShaderProperty", writer =>
        {
            writer.U32(0);
            NifTestBlockLayouts.ObjectNet(writer, -1, controller: scenario == "shader-controller" ? 3 : -1);
            writer.U32(0).U32(0x20).F32s(0, 0, 1, 1).Ref(5);
            writer.F32s(0, 0, 0, 1).U32(3).F32s(1, 0, 1).F32s(1, 1, 1, 1).F32s(0, 0);
        });
        builder.AddBlock("BSShaderTextureSet", writer => NifTestBlockLayouts.TextureSet(writer,
            "textures/staff.dds", "", "", "", "", "", "", "", ""));
        if (scenario == "duplicate-prn")
            builder.AddBlock("NiStringExtraData", writer => writer.StringIndex(prn).StringIndex(target));
        return builder.Build();
    }
}
