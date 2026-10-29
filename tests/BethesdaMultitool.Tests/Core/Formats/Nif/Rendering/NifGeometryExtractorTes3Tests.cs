using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering;

/// <summary>
///     The legacy renderer's extraction of a NetImmerse 4.0.0.2 shape (the K8 fixture, <see cref="NifK8MorrowindFixtures" />)
///     under Morrowind.exe's fixed-function rules (MW-K8 R1 to R3, <see cref="NifTes3FixedFunctionPolicy" />): the
///     NiVertexColorProperty routes, the NiZBufferProperty flags and the specular gate reach the submesh.
/// </summary>
public sealed class NifGeometryExtractorTes3Tests
{
    /// <summary>
    ///     (0, 1) ignores the stored vertex colors (red, green, blue, one of them half transparent) and their alpha.
    ///     Near miss: under the TES4 policy the same pair routes nothing and the colors would modulate, as they did at
    ///     HEAD for every Morrowind shape (the route itself is asserted in NifTes3FixedFunctionPolicyTests).
    /// </summary>
    [Fact]
    public void IgnoredVertexColorsDoNotModulate()
    {
        var shape = Extract(new NifK8SceneOptions { VertexColor = (0, 0, 1) });
        Assert.False(shape.UseVertexColors);
        Assert.False(shape.UseVertexAlphaForOpacity);
        Assert.False(shape.IsEmissive);
        Assert.True(shape.EngineSpecularOff);
    }

    /// <summary>(1, 0) draws the vertex colors unlit: emissive on the legacy vertex-color route, RGB and alpha kept.</summary>
    [Fact]
    public void UnlitVertexColorsTakeTheVertexColorRoute()
    {
        var shape = Extract(new NifK8SceneOptions { VertexColor = (0, 1, 0) });
        Assert.True(shape.IsEmissive);
        Assert.Equal(NifLegacyEmissiveSource.VertexColors, shape.LegacyEmissiveSource);
        Assert.True(shape.UseVertexColors);
        Assert.True(shape.UseVertexAlphaForOpacity);
    }

    /// <summary>Without the property the shape keeps the world root's draw: colors modulate, lit.</summary>
    [Fact]
    public void NoPropertyKeepsTheDraw()
    {
        var shape = Extract(new NifK8SceneOptions());
        Assert.True(shape.UseVertexColors);
        Assert.False(shape.IsEmissive);
        Assert.Equal(NifLegacyEmissiveSource.None, shape.LegacyEmissiveSource);
        Assert.Null(shape.Tes3ZBufferFlags);
    }

    /// <summary>
    ///     R3: the fixture's material stores Specular (0.5, 0.5, 0.5) and glossiness 17, yet the shape never enters the
    ///     specular branch. Control: the same submesh with the gate cleared is enabled, so the gate decides.
    /// </summary>
    [Fact]
    public void SpecularIsGatedOff()
    {
        var shape = Extract(new NifK8SceneOptions());
        Assert.True(shape.EngineSpecularOff);
        Assert.Equal((0.5f, 0.5f, 0.5f), shape.SpecularColor);
        Assert.False(NifSpecularPolicy.IsEnabled(shape));
        shape.EngineSpecularOff = false;
        Assert.True(NifSpecularPolicy.IsEnabled(shape));
    }

    /// <summary>R1: the effective NiZBufferProperty's Flags reach the submesh as stored.</summary>
    [Theory]
    [InlineData((ushort)1)]
    [InlineData((ushort)3)]
    [InlineData((ushort)0)]
    public void ZBufferFlagsReachTheSubmesh(ushort flags)
    {
        Assert.Equal(flags, Extract(new NifK8SceneOptions { ZBufferFlags = flags }).Tes3ZBufferFlags);
    }

    /// <summary>
    ///     Owner call 7.1 (the design's recommendation): an AvoidNode's shape is extracted and drawn; a RootCollisionNode's
    ///     hull stays out. Near miss: until MW-K8 both node types were excluded, so "Avoid" was missing.
    /// </summary>
    [Fact]
    public void AvoidNodeShapeDrawsAndTheCollisionHullDoesNot()
    {
        var bytes = NifK8MorrowindFixtures.Scene(new NifK8SceneOptions { AvoidNode = true, Collision = true });
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(bytes, nif));
        Assert.Contains(model.Submeshes, submesh => submesh.ShapeName == "Avoid");
        Assert.Contains(model.Submeshes, submesh => submesh.ShapeName == "Shape");
        Assert.Equal(2, model.Submeshes.Count);
    }

    private static RenderableSubmesh Extract(NifK8SceneOptions options)
    {
        var bytes = NifK8MorrowindFixtures.Scene(options);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(bytes, nif));
        return Assert.Single(model.Submeshes, submesh => submesh.ShapeName == "Shape");
    }
}
