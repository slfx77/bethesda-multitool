using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Rasterization;

/// <summary>
///     DESIGN-2 test (j): the CPU sprite draws FO3/FNV hair with no Blinn term (SM3002 and SM3003 have no pow(N.H,
///     gloss), DESIGN-2 B4 and B5; the AnisoMap lobe is GPU-only, OPEN 8) and without vertex red and blue (only COLOR0.g
///     is declared; the untinted tint is 1, OPEN 4). Retail hair specular is black (B9), so these use a synthetic
///     eyebrow whose NiMaterial specular is white.
/// </summary>
[Collection(CpuSpriteRendererStateGroup.Name)]
public sealed class FalloutHairCpuSpriteTests
{
    // Vertex normals along the sprite's fixed half vector put N.H at 1 over the whole triangle.
    private static readonly (float X, float Y, float Z) HighlightNormal =
        (RenderLightingConstants.HalfVec.X, RenderLightingConstants.HalfVec.Y, RenderLightingConstants.HalfVec.Z);

    [Fact]
    public void Eyebrow_TrianglesStoreABlackSpecularColor()
    {
        var eyebrow = FalloutHairTestData.Eyebrow(specularColor: (1f, 1f, 1f));
        var ordinary = FalloutHairTestData.Eyebrow(FalloutHairTestData.NonHairShaderFlags, specularColor: (1f, 1f, 1f));

        Assert.Equal((0f, 0f, 0f), NifSpriteRenderer.ResolveSpecularColor(eyebrow));
        Assert.Equal((1f, 1f, 1f), NifSpriteRenderer.ResolveSpecularColor(ordinary));
    }

    /// <summary>
    ///     With the normal alpha at 255 (no normal map: the rasterizer's mask stays 255) and N.H = 1, the eyebrow
    ///     renders exactly as with its material specular zeroed; the same shape without Hair still gets its highlight.
    /// </summary>
    [Fact]
    public void Eyebrow_WhiteMaterialSpecularAddsNoHighlight()
    {
        using var textures = Textures();

        var lit = Render(Shape(FalloutHairTestData.EyebrowShaderFlags, (1f, 1f, 1f)), textures);
        var dark = Render(Shape(FalloutHairTestData.EyebrowShaderFlags, (0f, 0f, 0f)), textures);
        Assert.Contains(Enumerable.Range(0, lit.Pixels.Length / 4), pixel => lit.Pixels[pixel * 4 + 3] == 255);
        Assert.Equal(dark.Pixels, lit.Pixels);

        var ordinaryLit = Render(Shape(FalloutHairTestData.NonHairShaderFlags, (1f, 1f, 1f)), textures);
        var ordinaryDark = Render(Shape(FalloutHairTestData.NonHairShaderFlags, (0f, 0f, 0f)), textures);
        // pow(1, 38) * (255 / 255) * 0.06 * 255 adds about 15 to each channel of a covered pixel.
        Assert.Contains(Enumerable.Range(0, ordinaryLit.Pixels.Length / 4), pixel =>
            ordinaryLit.Pixels[pixel * 4 + 3] == 255 &&
            ordinaryLit.Pixels[pixel * 4] >= ordinaryDark.Pixels[pixel * 4] + 10);
    }

    /// <summary>Untinted, the eyebrow with vertex RGB (0.2, 1, 1) draws as with white; a non-hair shape not.</summary>
    [Fact]
    public void UntintedEyebrow_IgnoresVertexRedAndBlue()
    {
        using var textures = Textures();
        byte[] reddened = [51, 255, 255, 255, 51, 255, 255, 255, 51, 255, 255, 255];
        byte[] white = [255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255];

        var hairReddened = Render(Shape(FalloutHairTestData.EyebrowShaderFlags, null, reddened), textures);
        var hairWhite = Render(Shape(FalloutHairTestData.EyebrowShaderFlags, null, white), textures);
        Assert.Contains(Enumerable.Range(0, hairWhite.Pixels.Length / 4),
            pixel => hairWhite.Pixels[pixel * 4 + 3] == 255);
        Assert.Equal(hairWhite.Pixels, hairReddened.Pixels);

        var ordinaryReddened = Render(Shape(FalloutHairTestData.NonHairShaderFlags, null, reddened), textures);
        var ordinaryWhite = Render(Shape(FalloutHairTestData.NonHairShaderFlags, null, white), textures);
        Assert.Contains(Enumerable.Range(0, ordinaryWhite.Pixels.Length / 4), pixel =>
            ordinaryWhite.Pixels[pixel * 4 + 3] == 255 &&
            ordinaryReddened.Pixels[pixel * 4] + 20 < ordinaryWhite.Pixels[pixel * 4]);
    }

    /// <summary>
    ///     With no texture resolved the sprite takes its untextured arm: the eyebrow with vertex RGB (0.2, 1, 1) draws
    ///     as a non-hair shape with white vertex colors does (255 * shade), not with the legacy curve
    ///     (shade * 220 + 35) of a shape without vertex colors, which is brighter in shadow.
    /// </summary>
    [Fact]
    public void UntexturedEyebrow_DrawsItsVertexColorArmWithWhiteRgb()
    {
        using var none = new NifTextureResolver(_ => null);
        byte[] reddened = [51, 255, 255, 255, 51, 255, 255, 255, 51, 255, 255, 255];
        byte[] white = [255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255, 255];
        // A normal facing away from the light leaves the ambient term (about 0.41), where 255 * shade and the legacy
        // curve differ by about 20.
        (float X, float Y, float Z) shadowNormal = (-HighlightNormal.X, -HighlightNormal.Y, -HighlightNormal.Z);

        var hair = Render(Untextured(FalloutHairTestData.EyebrowShaderFlags, reddened, shadowNormal), none);
        var ordinaryWhite = Render(Untextured(FalloutHairTestData.NonHairShaderFlags, white, shadowNormal), none);
        var hairWithoutColors = Render(Untextured(FalloutHairTestData.EyebrowShaderFlags, null, shadowNormal), none);

        Assert.False(hair.HasTexture);
        Assert.Equal(ordinaryWhite.Pixels.Length, hair.Pixels.Length);
        Assert.Equal(hairWithoutColors.Pixels.Length, hair.Pixels.Length);
        var covered = Enumerable.Range(0, hair.Pixels.Length / 4)
            .Where(pixel => hair.Pixels[pixel * 4 + 3] == 255 && ordinaryWhite.Pixels[pixel * 4 + 3] == 255)
            .ToArray();
        Assert.NotEmpty(covered);
        foreach (var pixel in covered)
        {
            for (var channel = 0; channel < 3; channel++)
            {
                int drawn = hair.Pixels[pixel * 4 + channel];
                int expected = ordinaryWhite.Pixels[pixel * 4 + channel];
                Assert.InRange(drawn, expected - 1, expected + 1);
            }
        }

        // Near miss: without vertex colors the eyebrow keeps the legacy curve, so the hair arm is not that curve.
        Assert.Contains(covered, pixel =>
            hairWithoutColors.Pixels[pixel * 4 + 3] == 255 &&
            hairWithoutColors.Pixels[pixel * 4] >= hair.Pixels[pixel * 4] + 10);
    }

    private static RenderableSubmesh Untextured(uint shaderFlags, byte[]? vertexColors,
        (float X, float Y, float Z) normal)
    {
        var shape = FalloutHairTestData.Eyebrow(shaderFlags, specularColor: (0f, 0f, 0f),
            vertexColors: vertexColors, normal: normal, frontFacingOnSprite: true);
        Assert.Equal(shaderFlags == FalloutHairTestData.EyebrowShaderFlags, shape.FalloutHair is not null);
        Assert.Null(shape.TintColor);
        return shape;
    }

    private static RenderableSubmesh Shape(uint shaderFlags, (float R, float G, float B)? specular,
        byte[]? vertexColors = null)
    {
        var shape = FalloutHairTestData.Eyebrow(shaderFlags, specularColor: specular ?? (0f, 0f, 0f),
            vertexColors: vertexColors, normal: vertexColors is null ? HighlightNormal : null,
            frontFacingOnSprite: true);
        Assert.Equal(shaderFlags == FalloutHairTestData.EyebrowShaderFlags, shape.FalloutHair is not null);
        Assert.Null(shape.TintColor);
        return shape;
    }

    /// <summary>
    ///     A mid-grey opaque base map and a LayerMap whose alpha is 0, so the layer bake leaves the base unchanged and
    ///     the two shapes compare on lighting alone. The normal map is not resolved.
    /// </summary>
    private static NifTextureResolver Textures()
    {
        var baseMap = TestTextures.Uniform(4, 4, 100, 100, 100);
        var layerMap = TestTextures.Uniform(4, 4, 200, 40, 40, 0);
        var diffuse = NifTexturePathUtility.Normalize(FalloutHairTestData.Diffuse);
        var layer = NifTexturePathUtility.Normalize(FalloutHairTestData.Layer);
        return new NifTextureResolver(path =>
            string.Equals(path, diffuse, StringComparison.OrdinalIgnoreCase) ? baseMap :
            string.Equals(path, layer, StringComparison.OrdinalIgnoreCase) ? layerMap : (DecodedTexture?)null);
    }

    private static SpriteResult Render(RenderableSubmesh shape, NifTextureResolver textures)
    {
        var model = new NifRenderableModel();
        model.Submeshes.Add(shape);
        model.ExpandBounds(shape.Positions);
        return Assert.IsType<SpriteResult>(NifSpriteRenderer.Render(model, textures, fixedSize: 32));
    }
}
