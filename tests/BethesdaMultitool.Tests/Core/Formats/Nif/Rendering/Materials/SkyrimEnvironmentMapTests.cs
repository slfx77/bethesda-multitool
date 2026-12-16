using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>Skyrim's environment mapping (shader type 1), read from blocks written field by field.</summary>
public sealed class SkyrimEnvironmentMapTests
{
    private const string Cube = @"textures\cubemaps\steel_e.dds";
    private const string Mask = @"textures\armor\steel_m.dds";

    [Theory]
    [InlineData(Mask, Mask)]
    [InlineData("", null)]
    public void ASurfaceKeepsItsCubeMaskAndScale(string mask, string? expected)
    {
        var mesh = Extract(1, mask, [0.75f]);

        Assert.Equal(Cube, mesh.ClassicEnvironmentMapTexturePath);
        Assert.Equal(expected, mesh.ClassicEnvironmentMaskTexturePath);
        Assert.Equal(0.75f, mesh.ClassicEnvironmentMapScale);
        Assert.True(mesh.ClassicEnvironmentMapTakesLight);
        Assert.False(mesh.ClassicEnvironmentMapUsesWindowReflection);
        Assert.Null(mesh.EnvironmentMapTexturePath);
    }

    /// <summary>
    ///     Near misses: a plain surface with the same textures, an eye (type 16, whose own program BMT does not draw), and
    ///     a reflection turned down to nothing.
    /// </summary>
    [Theory]
    [InlineData(0u, 1f)]
    [InlineData(16u, 1f)]
    [InlineData(1u, 0f)]
    [InlineData(1u, float.NaN)]
    public void OtherSurfacesReflectNothing(uint shaderType, float scale)
    {
        // An eye stores its scale in the same place, then the centers of the left and the right eye.
        float[] fields = shaderType switch
        {
            0 => [],
            16 => [scale, -3f, 7f, 119f, 3f, 7f, 119f],
            _ => [scale]
        };
        var mesh = Extract(shaderType, Mask, fields);

        Assert.Null(mesh.ClassicEnvironmentMapTexturePath);
        Assert.Null(mesh.ClassicEnvironmentMaskTexturePath);
        Assert.False(mesh.ClassicEnvironmentMapTakesLight);
    }

    private static RenderableSubmesh Extract(uint shaderType, string mask, float[] typeFields)
    {
        var bytes = NifK4SkyrimFixtures.Scene(new NifK4Lighting
        {
            ShaderType = shaderType,
            Slots = [NifK4SkyrimFixtures.BasePath, NifK4SkyrimFixtures.NormalPath, "", "", Cube, mask, "", "", ""],
            TypeFields = typeFields
        });
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(bytes, info));
        return Assert.Single(model.Submeshes);
    }
}
