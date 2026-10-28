using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Geometry;

/// <summary>
///     FIRE-1 end to end on a synthetic 20.0.0.4 flame card, through the world view's extraction
///     (<c>collectBillboards: true</c>) and the reference decoder: parts A (lighting mode 0), B (the legacy stencil)
///     and C (the node frame) together.
/// </summary>
public sealed class Tes4FlameCardExtractionTests
{
    [Fact]
    public void MaterialEmissiveCard_IsUnlitDoubleSidedAndFacesInItsNodeFrame()
    {
        var card = Extract(new Tes4FlameCardTestData(0, 0, Vector3.One));

        Assert.True(card.IsEmissive);
        Assert.Equal(NifLegacyEmissiveSource.MaterialEmissive, card.LegacyEmissiveSource);
        Assert.False(card.UseVertexColors);
        Assert.False(card.UseVertexAlphaForOpacity);
        Assert.Equal((1f, 1f, 1f), card.EmissiveColor);
        Assert.True(card.IsDoubleSided);
        Assert.True(card.IsBillboard);
        Assert.Equal(NifBillboardMode.RotateAboutUp, card.BillboardMode);
        Assert.True(card.BillboardNodeFrame.HasValue);
        MatrixAssert.Equal(Matrix4x4.Identity, card.BillboardNodeFrame.Value, 1e-6f);

        var decoded = Decode(card);
        Assert.True(decoded.IsEmissive);
        Assert.Equal(Vector3.One, decoded.SpecularColor);
        // The stored vertex colors are neutralized: texture x material emissive, no vertex tint or fade.
        Assert.All(decoded.Vertices, static vertex => VectorAssert.Equal(Vector4.One, vertex.VertexColor));
        Assert.Equal(card.BillboardNodeFrame, decoded.BillboardNodeFrame);
    }

    [Fact]
    public void MaterialEmissiveCard_KeepsABlackEmissiveBlack()
    {
        var decoded = Decode(Extract(new Tes4FlameCardTestData(0, 0, Vector3.Zero)));

        // Near miss: the FNV no-lighting rule would turn this black emissive white.
        Assert.Equal(Vector3.Zero, decoded.SpecularColor);
    }

    [Fact]
    public void VertexColorCard_DrawsTheVertexColorAndAlphaUnlit()
    {
        var card = Extract(new Tes4FlameCardTestData(1, 0, new Vector3(0.5f, 0.5f, 0.5f)));

        Assert.True(card.IsEmissive);
        Assert.Equal(NifLegacyEmissiveSource.VertexColors, card.LegacyEmissiveSource);
        Assert.True(card.UseVertexColors);
        Assert.True(card.UseVertexAlphaForOpacity);

        var decoded = Decode(card);
        Assert.Equal(Vector3.One, decoded.SpecularColor);
        Assert.All(decoded.Vertices, static vertex =>
            VectorAssert.Equal(Tes4FlameCardTestData.CardVertexColor, vertex.VertexColor, 0.005f));
    }

    // Near miss: the ordinary lit case (vertex mode 2, lighting mode 1) keeps today's scene-lit route.
    [Fact]
    public void LitCard_KeepsTheSceneLitRoute()
    {
        var card = Extract(new Tes4FlameCardTestData(2, 1, Vector3.One));

        Assert.False(card.IsEmissive);
        Assert.Equal(NifLegacyEmissiveSource.None, card.LegacyEmissiveSource);
        Assert.True(card.UseVertexColors);
        Assert.Null(card.EmissiveColor);
        var decoded = Decode(card);
        // No glow lane: the decoded submesh is not emissive, and the stored vertex colors stay (lit vm 2).
        Assert.False(decoded.IsEmissive);
        Assert.All(decoded.Vertices, static vertex =>
            VectorAssert.Equal(Tes4FlameCardTestData.CardVertexColor, vertex.VertexColor, 0.005f));
    }

    // Near miss for part B: the stencil property itself decides, Draw Mode 1 stays single-sided and no stencil too.
    [Fact]
    public void StencilDrawModeOneOrNoStencil_StaysSingleSided()
    {
        Assert.False(Extract(new Tes4FlameCardTestData(0, 0, Vector3.One, 1)).IsDoubleSided);
        Assert.False(Extract(new Tes4FlameCardTestData(0, 0, Vector3.One, null)).IsDoubleSided);
    }

    // Stored 13 is mode 5 after & 7 (FireTorchSmall's root stores 5); stored 12 is mode 4, which records no frame.
    [Fact]
    public void BillboardModes_FollowTheMaskedValue()
    {
        var modeFive = Extract(new Tes4FlameCardTestData(0, 0, Vector3.One, billboardMode: 13));
        var modeFour = Extract(new Tes4FlameCardTestData(0, 0, Vector3.One, billboardMode: 12));

        Assert.Equal(NifBillboardMode.BsRotateAboutUp, modeFive.BillboardMode);
        Assert.True(modeFive.BillboardNodeFrame.HasValue);
        Assert.Equal(NifBillboardMode.RigidFaceCenter, modeFour.BillboardMode);
        Assert.Null(modeFour.BillboardNodeFrame);
    }

    private static RenderableSubmesh Extract(Tes4FlameCardTestData fixture)
    {
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            fixture.Data,
            fixture.Info,
            skipSkinning: true,
            treatRootsAsIdentity: true,
            collectBillboards: true,
            dropBoneAttachedShapes: true));
        var card = Assert.Single(model.Submeshes);
        Assert.Equal(Tes4FlameCardTestData.ShapeBlock, card.SourceBlockIndex);
        return card;
    }

    private static DecodedSubmesh12 Decode(RenderableSubmesh card)
    {
        return ReferenceSubmeshDecoder12.Decode(
            card,
            new ReferenceSubmeshDecodeOptions12(card.DiffuseTexturePath, card.NormalMapTexturePath));
    }
}
