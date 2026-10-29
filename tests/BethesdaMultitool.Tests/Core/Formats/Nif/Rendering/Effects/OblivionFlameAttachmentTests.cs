using System.Numerics;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Effects;

/// <summary>
///     Load3D's FlameNode walk and attachment (design OB-FIRE2 R1 to R5) on the synthetic <see cref="Tes4FlameHostTestData" />
///     host and the <see cref="Tes4FlameCardTestData" /> flame. Expected positions are written out by hand from the stored
///     rows (<see cref="Tes4FlameHostTestData.TorchNodePoint" />), not from BMT's transform code; every test scores a near
///     miss on the same data.
/// </summary>
public sealed class OblivionFlameAttachmentTests
{
    private const string CandlePath = @"meshes\Fire\FireCandleFlame.nif";
    private const string TorchPath = @"meshes\Fire\FireTorchSmall.nif";

    private static readonly OblivionFlameForms Forms = new(new Dictionary<uint, string>
    {
        [0x1E] = @"Fire\FireCandleFlame.nif",
        [0x1F] = @"Fire\FireTorchSmall.nif"
    });

    [Fact]
    public void Plan_VisitsExactNiNodeChildrenInPreOrder()
    {
        var host = new Tes4FlameHostTestData();
        var plan = Assert.IsType<OblivionFlameAttachmentPlan>(
            OblivionFlameAttachment.Plan(host.Data, host.Info, Forms, OblivionFlameMode.Attach));

        Assert.Equal(3, plan.FlameNodesReached);
        Assert.Equal(
            [
                (Tes4FlameHostTestData.TorchFlameNodeBlock, 0, 0x1Fu, TorchPath),
                (Tes4FlameHostTestData.RotatedFlameNodeBlock, 1, 0x1Fu, TorchPath),
                (Tes4FlameHostTestData.CandleFlameNodeBlock, 2, 0x1Eu, CandlePath)
            ],
            plan.Attachments.Select(static site => (site.NodeBlock, site.Ordinal, site.FormId, site.ModelPath)));
        Assert.Equal([Tes4FlameHostTestData.UpperBaseShapeBlock], plan.DroppedShapeBlocks.Order());
    }

    // Near miss: an IsKindOf recursion would also reach the FlameNode below the NiBillboardNode (block 7).
    [Fact]
    public void Walk_SkipsFlameNodesBelowNonNiNodeParents()
    {
        var host = new Tes4FlameHostTestData();
        var plan = OblivionFlameAttachment.Plan(host.Data, host.Info, Forms, OblivionFlameMode.Attach)!;

        Assert.DoesNotContain(plan.Attachments, static site => site.NodeBlock == Tes4FlameHostTestData.HiddenFlameNodeBlock);
        var anyNodeType = host.Info.Blocks.Count(block =>
            NifSceneGraphWalker.NodeTypes.Contains(block.TypeName) &&
            OblivionFlameNodeName.IsFlameNode(host.Info.BlockNames.GetValueOrDefault(block.Index)));
        Assert.Equal(4, anyNodeType);
        Assert.NotEqual(anyNodeType, plan.FlameNodesReached);
    }

    // Near miss: an exact "FlameNode<d>" compare rejects "FlameNode1@#3" (block 5), which the prefix accepts.
    [Fact]
    public void Walk_AcceptsTheNineCharacterPrefix()
    {
        var host = new Tes4FlameHostTestData();
        var plan = OblivionFlameAttachment.Plan(host.Data, host.Info, Forms, OblivionFlameMode.Attach)!;
        var exact = plan.Attachments.Count(static site => Regex.IsMatch(site.NodeName, "^FlameNode[0-9]$"));

        Assert.Contains(plan.Attachments, static site => site.NodeName == "FlameNode1@#3");
        Assert.Equal(2, exact);
        Assert.Equal(3, plan.Attachments.Count);
    }

    [Theory]
    [InlineData(0x21u, "BSX", "BSXFlags")] // bit 4 clear (the flame NIFs' own BSX)
    [InlineData(0x13u, "BSXFlags", "BSXFlags")] // the gate reads the extra data NAMED BSX, not the type
    [InlineData(0x13u, "BSX", "NiStringExtraData")] // named BSX but not an integer extra data
    public void Gate_WithoutBsxBitFourAttachesNothing(uint bsx, string name, string type)
    {
        var host = new Tes4FlameHostTestData(bsx, name, type);

        Assert.Null(OblivionFlameAttachment.Plan(host.Data, host.Info, Forms, OblivionFlameMode.Attach));
        // Near miss: the same host with BSX 0x13 attaches (an ungated walk would attach here too).
        var gated = new Tes4FlameHostTestData();
        Assert.Equal(3, OblivionFlameAttachment.Plan(gated.Data, gated.Info, Forms, OblivionFlameMode.Attach)!
            .Attachments.Count);
    }

    [Fact]
    public void Gate_AcceptsAPlainNiIntegerExtraDataNamedBsx()
    {
        var host = new Tes4FlameHostTestData(0x10, "BSX", "NiIntegerExtraData");

        Assert.NotNull(OblivionFlameAttachment.Plan(host.Data, host.Info, Forms, OblivionFlameMode.Attach));
    }

    [Fact]
    public void Attach_PlacesTheFlameAtTheFlameNodeWithItsScale()
    {
        var (host, result) = AttachAll(new Tes4FlameCardTestData(0, 0, Vector3.One));

        var torch = Assert.Single(result.Flames, static flame => flame.Ordinal == 0);
        Assert.Equal(0x1Fu, torch.FormId);
        var expected = Tes4FlameHostTestData.TorchNodePoint(new Vector3(-1f, 0f, 0f));
        VectorAssert.Equal(expected, Position(torch.Submesh, 0), 1e-5f);
        VectorAssert.Equal(Tes4FlameHostTestData.TorchNodePoint(new Vector3(1f, 2f, 0f)), Position(torch.Submesh, 2), 1e-5f);
        // Near miss: attached at the model root the vertex stays at (-1, 0, 0), 23.69 lower and unscaled.
        Assert.False(VectorAssert.NearlyEqual(new Vector3(-1f, 0f, 0f), Position(torch.Submesh, 0), 1e-3f));
        Assert.True(host.Submeshes.Count > 0);
    }

    // DR-05: the rotated FlameNode separates v x C from v x Transpose(C); the node frame is carried by the same F.
    [Fact]
    public void Attach_CarriesARotatedFlameNodeAndItsBillboardFrame()
    {
        var (_, result) = AttachAll(new Tes4FlameCardTestData(0, 0, Vector3.One));

        var rotated = Assert.Single(result.Flames, static flame => flame.Ordinal == 1);
        var local = new Vector3(1f, 2f, 0f);
        VectorAssert.Equal(Tes4FlameHostTestData.RotatedNodePoint(local), Position(rotated.Submesh, 2), 1e-4f);
        Assert.False(VectorAssert.NearlyEqual(
            Tes4FlameHostTestData.RotatedNodePointTransposed(local), Position(rotated.Submesh, 2), 1e-2f));

        Assert.True(rotated.Submesh.BillboardNodeFrame.HasValue);
        var frame = rotated.Submesh.BillboardNodeFrame.Value;
        var probe = new Vector3(1f, 2f, 3f);
        VectorAssert.Equal(Tes4FlameHostTestData.RotatedNodePoint(probe), Vector3.Transform(probe, frame), 1e-4f);
        // The normal (front +Z) turns with the node: R (0, 0, 1) = (0, -1, 0).
        VectorAssert.Equal(-Vector3.UnitY, Normal(rotated.Submesh, 0), 1e-5f);
    }

    // DR-03: a billboard root's translation and uniform scale are undone exactly (the engine resets the root).
    [Fact]
    public void Attach_DiscardsTheFlameRootTransform()
    {
        var (_, plain) = AttachAll(new Tes4FlameCardTestData(0, 0, Vector3.One));
        var (_, moved) = AttachAll(new Tes4FlameCardTestData(
            0, 0, Vector3.One, rootTranslation: new Vector3(5f, 0f, 0f), rootScale: 2f));

        var expected = Position(Assert.Single(plain.Flames, static flame => flame.Ordinal == 0).Submesh, 0);
        var actual = Position(Assert.Single(moved.Flames, static flame => flame.Ordinal == 0).Submesh, 0);
        VectorAssert.Equal(expected, actual, 1e-5f);
        // Near miss: keeping R0 puts the vertex at (2 v + (5, 0, 0)) x F.
        var keptRoot = Tes4FlameHostTestData.TorchNodePoint(new Vector3(-2f, 0f, 0f) + new Vector3(5f, 0f, 0f));
        Assert.False(VectorAssert.NearlyEqual(keptRoot, actual, 1e-2f));
    }

    [Fact]
    public void Attach_RefusesABillboardRootTurnedOffTheIdentity()
    {
        var (_, result) = AttachAll(new Tes4FlameCardTestData(0, 0, Vector3.One, rootTurnedAboutX: true));

        Assert.Empty(result.Flames);
        Assert.Equal(3, result.Diagnostics.Count(static line =>
            line.Contains("non-identity rotation", StringComparison.Ordinal)));
    }

    // DR-04: attached flames stay out of the host's list with no source block, so no host skin, sway, rigid track or
    // MODS shape override keyed by block or name can reach them; the flame's own block is kept for diagnostics only.
    [Fact]
    public void Attach_KeepsFlamesApartFromTheHostWithNoSourceBlock()
    {
        var (host, result) = AttachAll(new Tes4FlameCardTestData(0, 0, Vector3.One));

        Assert.Equal(3, result.Flames.Count);
        Assert.All(result.Flames, static flame => Assert.Equal(-1, flame.Submesh.SourceBlockIndex));
        Assert.All(result.Flames, static flame => Assert.Equal(Tes4FlameCardTestData.ShapeBlock, flame.FlameShapeBlock));
        Assert.All(result.Flames, flame => Assert.DoesNotContain(flame.Submesh, host.Submeshes));
    }

    [Fact]
    public void Attach_DropsBaseChildrenCaseSensitivelyAndKeepsTheCap()
    {
        var (host, result) = AttachAll(new Tes4FlameCardTestData(0, 0, Vector3.One));
        var blocks = host.Submeshes.Select(static sub => sub.SourceBlockIndex).Order().ToArray();

        Assert.Equal(1, result.DroppedHostSubmeshes);
        Assert.Equal(
            [
                Tes4FlameHostTestData.BodyBlock, Tes4FlameHostTestData.CapShapeBlock,
                Tes4FlameHostTestData.MixedBaseShapeBlock
            ],
            blocks);
    }

    [Fact]
    public void Detach_DropsCapsAndFlameNodeChildrenAndAttachesNothing()
    {
        var host = new Tes4FlameHostTestData();
        var model = Extract(host.Data, host.Info);
        var plan = OblivionFlameAttachment.Plan(host.Data, host.Info, Forms, OblivionFlameMode.Detach)!;
        var result = OblivionFlameAttachment.Apply(model, plan, static _ => throw new InvalidOperationException());

        Assert.Empty(plan.Attachments);
        Assert.Empty(result.Flames);
        Assert.Equal([Tes4FlameHostTestData.BodyBlock], model.Submeshes.Select(static sub => sub.SourceBlockIndex));
        // Near miss: detaching with no flame form (an empty table) keeps every FlameNode's children.
        var emptyForms = new OblivionFlameForms(new Dictionary<uint, string> { [0x30] = @"Fire\Unused.nif" });
        var bare = OblivionFlameAttachment.Plan(host.Data, host.Info, emptyForms, OblivionFlameMode.Detach)!;
        Assert.Equal([Tes4FlameHostTestData.CapShapeBlock], bare.DroppedShapeBlocks.Order());
    }

    [Fact]
    public void Attach_MissingFlameModelIsADiagnosticNotAnError()
    {
        var host = new Tes4FlameHostTestData();
        var model = Extract(host.Data, host.Info);
        var plan = OblivionFlameAttachment.Plan(host.Data, host.Info, Forms, OblivionFlameMode.Attach)!;
        var result = OblivionFlameAttachment.Apply(model, plan, static _ => null);

        Assert.Empty(result.Flames);
        Assert.Equal(3, result.Diagnostics.Count(static line => line.Contains("missing", StringComparison.Ordinal)));
    }

    [Fact]
    public void Forms_TheWinningStatWithAModelAttaches()
    {
        var records = new RecordCollection
        {
            Statics =
            [
                new StaticRecord { FormId = 0x1F, ModelPath = @"Fire\FireTorchSmall.nif" },
                new StaticRecord { FormId = 0x1F, ModelPath = @"Fire\ModdedTorch.nif" },
                new StaticRecord { FormId = 0x20, ModelPath = @"Fire\FireTorchLarge.nif" },
                new StaticRecord { FormId = 0x20, ModelPath = "" },
                new StaticRecord { FormId = 0x42, ModelPath = @"Fire\OutOfRange.nif" },
                new StaticRecord { FormId = 0x34, ModelPath = @"Markers\MarkerXHeading.nif" }
            ]
        };

        var forms = Assert.IsType<OblivionFlameForms>(OblivionFlameForms.Build(records));

        Assert.True(forms.TryGetModel(0x1F, out var torch));
        Assert.Equal(@"meshes\Fire\ModdedTorch.nif", torch);
        Assert.False(forms.TryGetModel(0x20, out _)); // the winner's MODL is empty
        Assert.False(forms.TryGetModel(0x42, out _)); // no character 9 reaches 0x42
        Assert.False(forms.TryGetModel(0x28, out _)); // a built-in FlameNode10..20 has no model
        Assert.True(forms.TryGetModel(0x34, out _)); // 'm': XMarkerHeading, as the engine resolves it
        Assert.Equal(2, forms.Count);
        Assert.Null(OblivionFlameForms.Build(new RecordCollection()));
    }

    [Fact]
    public void Forms_IdentityFollowsTheSourceOfEveryFlame()
    {
        var first = Forms.Identity(static path => "archive-a|" + path);
        var again = Forms.Identity(static path => "archive-a|" + path);
        var moved = Forms.Identity(static path => path.Contains("torch", StringComparison.OrdinalIgnoreCase)
            ? "loose|" + path
            : "archive-a|" + path);

        Assert.Equal(16, first.Length);
        Assert.Equal(first, again);
        Assert.NotEqual(first, moved);
    }

    private static (NifRenderableModel Host, OblivionFlameAttachmentResult Result) AttachAll(Tes4FlameCardTestData flame)
    {
        var host = new Tes4FlameHostTestData();
        var model = Extract(host.Data, host.Info);
        var plan = Assert.IsType<OblivionFlameAttachmentPlan>(
            OblivionFlameAttachment.Plan(host.Data, host.Info, Forms, OblivionFlameMode.Attach));
        var flameModel = Assert.IsType<OblivionFlameModel>(
            OblivionFlameModel.FromExtracted(flame.Data, flame.Info, Extract(flame.Data, flame.Info)));
        return (model, OblivionFlameAttachment.Apply(model, plan, _ => flameModel));
    }

    /// <summary>The world view's extraction (ReferenceMeshDecoder12's options).</summary>
    private static NifRenderableModel Extract(byte[] data, BethesdaMultitool.Core.Formats.Nif.Parser.NifInfo nif)
    {
        return Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            data,
            nif,
            skipSkinning: true,
            treatRootsAsIdentity: true,
            collectBillboards: true,
            dropBoneAttachedShapes: true));
    }

    private static Vector3 Position(RenderableSubmesh submesh, int vertex)
    {
        return new Vector3(
            submesh.Positions[vertex * 3], submesh.Positions[vertex * 3 + 1], submesh.Positions[vertex * 3 + 2]);
    }

    private static Vector3 Normal(RenderableSubmesh submesh, int vertex)
    {
        var normals = Assert.IsType<float[]>(submesh.Normals);
        return new Vector3(normals[vertex * 3], normals[vertex * 3 + 1], normals[vertex * 3 + 2]);
    }
}
