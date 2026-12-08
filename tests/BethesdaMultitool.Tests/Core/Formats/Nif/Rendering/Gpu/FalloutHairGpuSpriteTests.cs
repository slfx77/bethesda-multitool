using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     The GPU sprite (the default CLI and portrait sprite on a D3D12 machine) draws FO3/FNV hair as the CPU sprite
///     does: the diffuse with its LayerMap baked in (SM3003.pso:249-251) and vertex RGB 1, since hair declares only
///     COLOR0.g, its tint weight (SM3002.pso:12, SM3003.pso:14). Neither sprite draws the AnisoMap lobe
///     (DESIGN-2 OPEN 8).
/// </summary>
public sealed class FalloutHairGpuSpriteTests
{
    private static readonly byte[] AuthoredColors = [51, 200, 90, 128, 51, 200, 90, 64, 51, 200, 90, 255];

    [Fact]
    public void HairVertices_TakeWhiteRgbAndKeepTheirAlpha()
    {
        var hair = FalloutHairTestData.Eyebrow(vertexColors: AuthoredColors);
        Assert.NotNull(hair.FalloutHair);
        var vertices = GpuMeshUploader.BuildVertices(hair);
        var uploaded = vertices.Select(vertex => vertex.VertexColor).ToArray();
        Assert.Contains(uploaded, color => color.X < 0.5f);

        GpuSpriteRenderer12.ApplyFalloutHairVertexColor(hair, vertices);

        Assert.Equal(uploaded.Length, vertices.Length);
        for (var i = 0; i < vertices.Length; i++)
        {
            var color = vertices[i].VertexColor;
            Assert.Equal(1f, color.X);
            Assert.Equal(1f, color.Y);
            Assert.Equal(1f, color.Z);
            Assert.Equal(uploaded[i].W, color.W);
        }
    }

    /// <summary>Near miss: the same shape without the Hair flag keeps its uploaded vertex color bit for bit.</summary>
    [Fact]
    public void OtherVertices_KeepTheirUploadedColor()
    {
        var ordinary = FalloutHairTestData.Eyebrow(
            FalloutHairTestData.NonHairShaderFlags, vertexColors: AuthoredColors);
        Assert.Null(ordinary.FalloutHair);
        var vertices = GpuMeshUploader.BuildVertices(ordinary);
        var uploaded = vertices.Select(vertex => vertex.VertexColorRgba).ToArray();

        GpuSpriteRenderer12.ApplyFalloutHairVertexColor(ordinary, vertices);

        Assert.Equal(uploaded, vertices.Select(vertex => vertex.VertexColorRgba).ToArray());
        Assert.Contains(vertices, vertex => vertex.VertexColor.X < 0.5f);
    }

    [Fact]
    public void Sprite_UploadsTheBakedHairDiffuseAndWhiteHairVertices()
    {
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Gpu", "D3D12",
            "GpuSpriteRenderer12.cs");

        SourceContract.AssertOrderIgnoringWhitespace(
            renderer,
            "var vertices = GpuMeshUploader.BuildVertices(sub);",
            "ApplyFalloutHairVertexColor(sub, vertices);",
            "var vb = GpuMeshBufferFactory12.CreateUploadBuffer(_gpu, vertices);");
        SourceContract.AssertOrderIgnoringWhitespace(
            renderer,
            "var diffuse = FalloutHairLayerBaker.Bake(" +
            "sub, textureResolver.GetTexture(sub.DiffuseTexturePath), textureResolver);",
            "var upload = UploadTextureOn(cmd, diffuse, pendingResources);");
        Assert.DoesNotContain("UploadTextureOn(cmd, textureResolver, sub.DiffuseTexturePath", renderer,
            StringComparison.Ordinal);
    }
}
