using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;
using Flags = BethesdaMultitool.Core.Modeling.Nif.NifFallout76ShaderFlags;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K7 materials: a Fallout 76 shader is typed by Assumed rules (Fallout76.exe has not been read). A
///     shader whose Name holds a string stores no data and takes everything from the .bgsm or .bgem the Name names; a
///     shader whose Name holds no string stores its data (BSShaderCRC32 flag lists, texture set or inline paths,
///     scalars). Every material-file test's control is the same scene read without the file, and every flag test's
///     control is the same block without the flag.
/// </summary>
public sealed class NifK7MaterialTests
{
    private static readonly uint[] TwoSidedColorsAlpha =
        [Flags.ZBufferWrite, Flags.TwoSided, Flags.VertexColors, Flags.VertexAlpha];

    private static readonly uint[] NoDepthTest = [Flags.CastShadows];

    private static readonly uint[] ModelSpaceFlags1 = [Flags.ZBufferTest, Flags.CastShadows, Flags.ModelSpaceNormals];

    private static readonly uint[] EffectFlags1Lit = [Flags.ZBufferTest, Flags.Falloff, Flags.EffectLighting];

    private static readonly uint[] EffectFlags1NoFalloff = [Flags.ZBufferTest];

    private static readonly uint[] EmitFlags2 = [Flags.ZBufferWrite, Flags.EmitEnabled];

    private static readonly double[] BgemFalloff = [0.5, 0.125, 0.75, 0.25];

    private static readonly uint[] GlowFlags1 = [Flags.ZBufferTest, Flags.CastShadows, Flags.GlowMap];

    private static readonly string[] AllSlots =
    [
        NifK7Lighting.BasePath, NifK7Lighting.NormalPath, @"textures\k7\base_g.dds", @"textures\k7\base_lgrad.dds",
        @"textures\k7\cube_e.dds", "", @"textures\k7\base_s.dds", "", "", @"textures\k7\base_r.dds",
        @"textures\k7\base_l.dds", "", "", "", ""
    ];

    private static readonly string[] SmoothSpecOnly =
    [
        NifK7Lighting.BasePath, NifK7Lighting.NormalPath, @"textures\k7\base_g.dds", "", "", "",
        @"textures\k7\base_s.dds", "", "", "", "", "", "", "", ""
    ];

    /// <summary>
    ///     A shader whose Name holds no string (index -1, or the empty string) stores its data and the material takes
    ///     it: texture-set slot 0 BaseColor, slot 1 Normal, the data's Alpha as the opacity and its specular color and
    ///     strength, every rule an assumption carrying the Fallout 76 prefix, one assumed-rules diagnostic, and the
    ///     material-file facts saying no file was named. Control: the Fallout 4 scene raises no Fallout 76 diagnostic.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ShaderDataIsTypedByAssumedRules(string? name)
    {
        var document = Read(NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting { Name = name })).Document;
        var material = MaterialOf(document);
        Assert.Equal(NifK7Lighting.BasePath, ImageOf(document, Layer(material, SceneTextureLayerRole.BaseColor)).Name);
        Assert.Equal(NifK7Lighting.NormalPath, ImageOf(document, Layer(material, SceneTextureLayerRole.Normal)).Name);
        var source = Assert.IsType<SceneMaterialSource>(material.Source);
        Assert.Equal(new Vector4(1f, 1f, 1f, 0.75f), source.BaseColor);
        Assert.Equal(new Vector3(0.5f, 0.25f, 1f), source.SpecularColor);
        Assert.Equal(2.5f, source.SpecularFactor);
        var payload = MaterialPayload(document, material);
        Assert.Contains(payload["assumptions"]!.AsArray(), row => row!.GetValue<string>().StartsWith(
            NifFallout76ShaderMaterial.AssumedPrefix + "BSLightingShaderProperty at BS 155", StringComparison.Ordinal));
        Assert.Contains("Fallout76.exe not read", payload["engineRules"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("none", payload["shade"]!["materialFile"]!["outcome"]!.GetValue<string>());
        Assert.Single(document.Diagnostics, row => row.Code == NifFallout76ShaderMaterial.AssumedDiagnostic);
        Assert.DoesNotContain(document.Diagnostics, row => row.Code == NifFallout76ShaderMaterial.MaterialFileDiagnostic);

        var fallout4 = Read(NifK6Fallout4Fixtures.Scene()).Document;
        Assert.DoesNotContain(fallout4.Diagnostics, row => row.Code == NifFallout76ShaderMaterial.AssumedDiagnostic);
    }

    /// <summary>
    ///     A .bgsm Name that resolves supplies the textures (stored path 0 diffuse BaseColor, 1 Normal, the reflectance
    ///     path as the red-channel Specular layer because the file's specular is on), the file's Alpha as the opacity and
    ///     its specular color and multiplier as stored; the lighting map is an omitted layer. Control: the same scene with
    ///     no companion declares nothing from the block (it stores no data): no layers, the default white base color, one
    ///     material-file diagnostic and the outcome missing.
    /// </summary>
    [Fact]
    public async Task MaterialFileSuppliesTexturesAndScalars()
    {
        var bytes = NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting { Name = NifK7MaterialFiles.LightingPath });
        var file = NifK7MaterialFiles.Bgsm(new NifK6MaterialHeader { Alpha = 0.25f },
            specularColor: (0.125f, 0.25f, 0.375f), specularMult: 3f);
        await using var companions = Companions(("materials/k7/shape.bgsm", file));
        var document = ReadWith(bytes, companions.ResolveAsync).Document;
        var material = MaterialOf(document);
        Assert.Equal(NifK7MaterialFiles.Diffuse, ImageOf(document, Layer(material, SceneTextureLayerRole.BaseColor)).Name);
        Assert.Equal(NifK7MaterialFiles.Normal, ImageOf(document, Layer(material, SceneTextureLayerRole.Normal)).Name);
        Assert.Equal(NifK7MaterialFiles.Reflectance,
            ImageOf(document, Layer(material, SceneTextureLayerRole.Specular)).Name);
        var source = Assert.IsType<SceneMaterialSource>(material.Source);
        Assert.Equal(0.25f, source.BaseColor.W);
        Assert.Equal(new Vector3(0.125f, 0.25f, 0.375f), source.SpecularColor);
        Assert.Equal(3f, source.SpecularFactor);
        var payload = MaterialPayload(document, material);
        Assert.Contains(payload["omittedLayers"]!.AsArray(), row =>
            row!["source"]!.GetValue<string>() == "material file slot 9" &&
            row["reason"]!.GetValue<string>() == NifFallout76ShaderMaterial.LightingMapReason);
        var facts = payload["shade"]!["materialFile"]!.AsObject();
        Assert.Equal("resolved", facts["outcome"]!.GetValue<string>());
        Assert.Equal("BGSM", facts["kind"]!.GetValue<string>());
        Assert.DoesNotContain(document.Diagnostics, row => row.Code == NifFallout76ShaderMaterial.MaterialFileDiagnostic);

        var control = Read(bytes).Document;
        var bare = MaterialOf(control);
        Assert.Empty(bare.Layers);
        Assert.Equal(Vector4.One, Assert.IsType<SceneMaterialSource>(bare.Source).BaseColor);
        Assert.Single(control.Diagnostics, row => row.Code == NifFallout76ShaderMaterial.MaterialFileDiagnostic);
        Assert.Equal("missing",
            MaterialPayload(control, bare)["shade"]!["materialFile"]!["outcome"]!.GetValue<string>());
    }

    /// <summary>
    ///     A resolved material file's alpha block replaces the NiAlphaProperty's (blend SRC_ALPHA / INV_SRC_ALPHA, the
    ///     test at its threshold compared Greater, drawn back to front), its two-sided byte disables culling, its z-write
    ///     byte decides the depth write, and the alpha rule is recorded under the Fallout 76 prefix. Control: the same
    ///     file with the z-write byte, the blend and two-sided bytes clear.
    /// </summary>
    [Fact]
    public async Task MaterialFileAlphaDepthAndTwoSidedWin()
    {
        var flags = NifTestBlockLayouts.AlphaFlags(false, 6, 7, test: true);
        var bytes = NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting { Name = NifK7MaterialFiles.LightingPath },
            alphaFlags: flags);
        var file = NifK7MaterialFiles.WithoutDepthWrite(NifK7MaterialFiles.Bgsm(new NifK6MaterialHeader
        {
            Blend = true, Test = true, TestThreshold = 100, TwoSided = true
        }));
        await using var companions = Companions(("materials/k7/shape.bgsm", file));
        var document = ReadWith(bytes, companions.ResolveAsync).Document;
        var material = MaterialOf(document);
        var state = material.RenderState!;
        Assert.True(state.Blend!.Enabled);
        Assert.True(state.AlphaTest!.Enabled);
        Assert.Equal(SceneCompareFunction.Greater, state.AlphaTest.Compare);
        Assert.Equal(100 / 255.0, state.AlphaTest.Reference);
        Assert.Equal(SceneCullMode.None, state.Cull);
        Assert.NotNull(state.DrawOrder);
        Assert.True(state.Depth!.Test);
        Assert.False(state.Depth.Write);
        Assert.Contains(MaterialPayload(document, material)["assumptions"]!.AsArray(), row =>
            row!.GetValue<string>().StartsWith(NifFallout76ShaderMaterial.AssumedPrefix +
                                               "the material file's alpha block", StringComparison.Ordinal));

        await using var plain = Companions(("materials/k7/shape.bgsm",
            NifK7MaterialFiles.Bgsm(new NifK6MaterialHeader { Test = true, TestThreshold = 100 })));
        var control = MaterialOf(ReadWith(bytes, plain.ResolveAsync).Document).RenderState!;
        Assert.False(control.Blend?.Enabled ?? false);
        Assert.NotEqual(SceneCullMode.None, control.Cull);
        Assert.True(control.Depth!.Write);
    }

    /// <summary>
    ///     A lighting shader whose Name resolves to a .bgem effect file does not read it (the kind must match): nothing
    ///     is declared and the diagnostic gives the kind outcome. Control: the matching .bgsm reads.
    /// </summary>
    [Fact]
    public async Task MaterialFileKindMustMatchTheShader()
    {
        var shader = new NifK7Lighting { Name = @"materials\k7\wrong.bgem" };
        await using var companions = Companions(("materials/k7/wrong.bgem",
            NifK7MaterialFiles.Bgem(new NifK6MaterialHeader())));
        var document = ReadWith(NifK7Fallout76Fixtures.Scene(shader: shader), companions.ResolveAsync).Document;
        var material = MaterialOf(document);
        Assert.Equal("kind", MaterialPayload(document, material)["shade"]!["materialFile"]!["outcome"]!.GetValue<string>());
        Assert.Empty(material.Layers);
        Assert.Single(document.Diagnostics, row => row.Code == NifFallout76ShaderMaterial.MaterialFileDiagnostic);

        await using var matching = Companions(("materials/k7/shape.bgsm",
            NifK7MaterialFiles.Bgsm(new NifK6MaterialHeader())));
        var read = ReadWith(NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting
        {
            Name = NifK7MaterialFiles.LightingPath
        }), matching.ResolveAsync).Document;
        Assert.Equal("resolved",
            MaterialPayload(read, MaterialOf(read))["shade"]!["materialFile"]!["outcome"]!.GetValue<string>());
    }

    /// <summary>
    ///     A Name that holds a string but names no material file still means the block stores no data ('!$Name' tests
    ///     the string, not its extension): the material declares nothing and the diagnostic says the Name names no file.
    ///     Control: the empty Name stores data and binds the texture set.
    /// </summary>
    [Fact]
    public void NameWithoutAMaterialPathStoresNoData()
    {
        var document = Read(NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting { Name = "Shape Material" }))
            .Document;
        var material = MaterialOf(document);
        Assert.Empty(material.Layers);
        var facts = MaterialPayload(document, material)["shade"]!.AsObject();
        Assert.StartsWith("not stored", facts["shaderPropertyData"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("none", facts["materialFile"]!["outcome"]!.GetValue<string>());
        Assert.Single(document.Diagnostics, row => row.Code == NifFallout76ShaderMaterial.MaterialFileDiagnostic);

        var control = Read(NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting { Name = "" })).Document;
        Assert.Equal(NifK7Lighting.BasePath,
            ImageOf(control, Layer(MaterialOf(control), SceneTextureLayerRole.BaseColor)).Name);
    }

    /// <summary>
    ///     The shader data's fifteen texture-set slots take the roles measured against the retail texture names: slot 2
    ///     (_g) Glow under GLOWMAP, slot 9 (_r reflectance) the red-channel Specular layer, slots 3 (palette), 4 (cube
    ///     map), 6 (_s, shadowed by the reflectance map) and 10 (_l lighting) omitted with their reasons. Controls:
    ///     without GLOWMAP slot 2 is omitted, and without a reflectance map slot 6 (_s) is the Specular layer.
    /// </summary>
    [Fact]
    public void TextureSetSlotRolesAreTheMeasuredOnes()
    {
        var shader = new NifK7Lighting { Slots = AllSlots, Flags1 = GlowFlags1 };
        var document = Read(NifK7Fallout76Fixtures.Scene(shader: shader)).Document;
        var material = MaterialOf(document);
        Assert.Equal(@"textures\k7\base_g.dds", ImageOf(document, Layer(material, SceneTextureLayerRole.Glow)).Name);
        Assert.Equal(@"textures\k7\base_r.dds",
            ImageOf(document, Layer(material, SceneTextureLayerRole.Specular)).Name);
        var omitted = MaterialPayload(document, material)["omittedLayers"]!.AsArray()
            .Select(row => row!["source"]!.GetValue<string>()).ToList();
        Assert.Equal(["texture set slot 3", "texture set slot 4", "texture set slot 6", "texture set slot 10"],
            omitted);

        var control = Read(NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting { Slots = SmoothSpecOnly }))
            .Document;
        var plain = MaterialOf(control);
        Assert.DoesNotContain(plain.Layers, layer => layer.Role == SceneTextureLayerRole.Glow);
        Assert.Equal(@"textures\k7\base_s.dds", ImageOf(control, Layer(plain, SceneTextureLayerRole.Specular)).Name);
        Assert.Contains(MaterialPayload(control, plain)["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "texture set slot 2");
    }

    /// <summary>
    ///     The shader data's flag lists decide depth, culling and vertex colors: without ZBUFFER_TEST the depth test is
    ///     off; TWO_SIDED disables culling; VERTEXCOLORS binds the stored colors and VERTEX_ALPHA makes their alpha
    ///     opacity. Control: the default lists (ZBUFFER_TEST and CAST_SHADOWS, ZBUFFER_WRITE) test and write depth, cull,
    ///     and ignore the stored colors.
    /// </summary>
    [Fact]
    public void ShaderDataFlagListsDecideDepthCullingAndColors()
    {
        var shader = new NifK7Lighting { Flags1 = NoDepthTest, Flags2 = TwoSidedColorsAlpha };
        var state = MaterialOf(Read(NifK7Fallout76Fixtures.Scene(shader: shader)).Document).RenderState!;
        Assert.False(state.Depth!.Test);
        Assert.True(state.Depth.Write);
        Assert.Equal(SceneCullMode.None, state.Cull);
        Assert.Equal(SceneVertexColorSource.AmbientDiffuse, state.VertexColorUse!.Source);
        Assert.True(state.VertexColorUse.UseAlphaForOpacity);

        var control = MaterialOf(Read(NifK7Fallout76Fixtures.Scene()).Document).RenderState!;
        Assert.True(control.Depth!.Test);
        Assert.True(control.Depth.Write);
        Assert.NotEqual(SceneCullMode.None, control.Cull);
        Assert.Equal(SceneVertexColorSource.Ignore, control.VertexColorUse!.Source);
    }

    /// <summary>
    ///     A model-space normal map (MODELSPACENORMALS in the shader data) is omitted until Shared declares object-space
    ///     normal maps (Shared proposal P1): no Normal layer, an omittedLayers row with the reason, the normalSpace fact
    ///     and the per-block shader diagnostic. Control: the default lists bind slot 1 as the tangent-space Normal layer.
    /// </summary>
    [Fact]
    public void ModelSpaceNormalMapIsOmitted()
    {
        var shader = new NifK7Lighting { Flags1 = ModelSpaceFlags1 };
        var document = Read(NifK7Fallout76Fixtures.Scene(shader: shader)).Document;
        var material = MaterialOf(document);
        Assert.DoesNotContain(material.Layers, layer => layer.Role == SceneTextureLayerRole.Normal);
        var payload = MaterialPayload(document, material);
        var omitted = Assert.Single(payload["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "texture set slot 1")!["reason"]!.GetValue<string>();
        Assert.Equal(NifFallout76ShaderMaterial.ModelSpaceNormalReason, omitted);
        Assert.StartsWith("model", payload["normalSpace"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Single(document.Diagnostics, row => row.Code == NifFallout76ShaderMaterial.UncarriedDiagnostic);

        var control = Read(NifK7Fallout76Fixtures.Scene()).Document;
        var tangent = MaterialOf(control);
        Assert.Equal(NifK7Lighting.NormalPath, ImageOf(control, Layer(tangent, SceneTextureLayerRole.Normal)).Name);
        Assert.Equal("tangent", MaterialPayload(control, tangent)["normalSpace"]!.GetValue<string>());
    }

    /// <summary>
    ///     With a material file the stored vertex colors multiply the lit diffuse and their alpha is opacity, except
    ///     under a BSLeafAnimNode (the renderer's tree-animation rule: the alpha is wind data). Control: the same scene
    ///     under a BSFadeNode.
    /// </summary>
    [Fact]
    public async Task TreeAnimationAncestryMakesVertexAlphaWindData()
    {
        var shader = new NifK7Lighting { Name = NifK7MaterialFiles.LightingPath };
        await using var companions = Companions(("materials/k7/shape.bgsm",
            NifK7MaterialFiles.Bgsm(new NifK6MaterialHeader())));
        var tree = NifK7Fallout76Fixtures.Scene(shader: shader, rootType: "BSLeafAnimNode");
        var colors = MaterialOf(ReadWith(tree, companions.ResolveAsync).Document).RenderState!.VertexColorUse!;
        Assert.Equal(SceneVertexColorSource.AmbientDiffuse, colors.Source);
        Assert.False(colors.UseAlphaForOpacity);

        var fade = NifK7Fallout76Fixtures.Scene(shader: shader);
        var control = MaterialOf(ReadWith(fade, companions.ResolveAsync).Document).RenderState!.VertexColorUse!;
        Assert.True(control.UseAlphaForOpacity);
    }

    /// <summary>
    ///     The material file's emission: with its emit byte set, its emittance color and multiplier as stored; with the
    ///     emit byte clear but a glow map named, white times the multiplier stored right after the byte; both only when
    ///     the glowmap byte is set, which also binds the glow path as the Glow layer. Control: the glowmap byte clear
    ///     leaves the emission black and the glow path omitted.
    /// </summary>
    [Fact]
    public async Task MaterialFileEmissionFollowsItsGlowmapByte()
    {
        string[] textures = [NifK7MaterialFiles.Diffuse, NifK7MaterialFiles.Normal, "", "", NifK7MaterialFiles.Glow,
            "", "", "", "", ""];
        var bytes = NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting { Name = NifK7MaterialFiles.LightingPath });
        await using var explicitEmit = Companions(("materials/k7/shape.bgsm", NifK7MaterialFiles.Bgsm(
            new NifK6MaterialHeader(), textures, emit: true, emitColor: (0.25f, 0.5f, 1f), emitMult: 2f,
            glowmap: true)));
        var document = ReadWith(bytes, explicitEmit.ResolveAsync).Document;
        var material = MaterialOf(document);
        var source = Assert.IsType<SceneMaterialSource>(material.Source);
        Assert.Equal(new Vector3(0.25f, 0.5f, 1f), source.EmissiveColor);
        Assert.Equal(2f, source.EmissiveMultiplier);
        Assert.Equal(NifK7MaterialFiles.Glow, ImageOf(document, Layer(material, SceneTextureLayerRole.Glow)).Name);

        await using var glowOnly = Companions(("materials/k7/shape.bgsm", NifK7MaterialFiles.Bgsm(
            new NifK6MaterialHeader(), textures, emitMult: 12f, glowmap: true)));
        var white = Assert.IsType<SceneMaterialSource>(MaterialOf(ReadWith(bytes, glowOnly.ResolveAsync).Document)
            .Source);
        Assert.Equal(Vector3.One, white.EmissiveColor);
        Assert.Equal(12f, white.EmissiveMultiplier);

        await using var off = Companions(("materials/k7/shape.bgsm", NifK7MaterialFiles.Bgsm(
            new NifK6MaterialHeader(), textures, emit: true, emitColor: (0.25f, 0.5f, 1f), emitMult: 2f)));
        var control = ReadWith(bytes, off.ResolveAsync).Document;
        var dark = MaterialOf(control);
        Assert.Equal(Vector3.Zero, Assert.IsType<SceneMaterialSource>(dark.Source).EmissiveColor);
        Assert.DoesNotContain(dark.Layers, layer => layer.Role == SceneTextureLayerRole.Glow);
        Assert.Contains(MaterialPayload(control, dark)["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "material file slot 2");
    }

    /// <summary>
    ///     A terrain material's glowmap byte sits 36 bytes before the end (its three terrain floats follow the terrain
    ///     byte), and the reader takes it where the file's own layout puts it: with the byte clear the emission is black
    ///     and the glow path omitted, although the renderer-facing EOF-24 read of the same bytes lands in the hair tint
    ///     color and turns the emission on. Control: the same file without the terrain block, where both reads agree.
    /// </summary>
    [Fact]
    public async Task TerrainMaterialGlowmapIsReadWhereTheLayoutPutsIt()
    {
        string[] textures = [NifK7MaterialFiles.Diffuse, NifK7MaterialFiles.Normal, "", "", NifK7MaterialFiles.Glow,
            "", "", "", "", ""];
        var plain = NifK7MaterialFiles.Bgsm(new NifK6MaterialHeader(), textures, emit: true,
            emitColor: (0.25f, 0.5f, 1f), emitMult: 2f);
        var terrain = NifK7MaterialFiles.WithTerrain(plain);
        var parsed = Assert.IsType<BgsmMaterial>(BgsmMaterial.Parse(terrain));
        Assert.True(parsed.Terrain);
        Assert.False(parsed.StoredGlowmap);
        Assert.False(parsed.StoredEmissiveEnabled);
        Assert.True(parsed.EmissiveEnabled);

        var bytes = NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting { Name = NifK7MaterialFiles.LightingPath });
        await using var companions = Companions(("materials/k7/shape.bgsm", terrain));
        var material = MaterialOf(ReadWith(bytes, companions.ResolveAsync).Document);
        Assert.Equal(Vector3.Zero, Assert.IsType<SceneMaterialSource>(material.Source).EmissiveColor);
        Assert.DoesNotContain(material.Layers, layer => layer.Role == SceneTextureLayerRole.Glow);

        var control = Assert.IsType<BgsmMaterial>(BgsmMaterial.Parse(plain));
        Assert.False(control.Terrain);
        Assert.False(control.StoredGlowmap);
        Assert.False(control.EmissiveEnabled);
    }

    /// <summary>
    ///     The material file's model-space byte (after the emittance multiplier) omits its normal map, as the shader
    ///     data's MODELSPACENORMALS does. Control: the same file with the byte clear binds stored path 1 as the Normal
    ///     layer.
    /// </summary>
    [Fact]
    public async Task MaterialFileModelSpaceNormalMapIsOmitted()
    {
        var bytes = NifK7Fallout76Fixtures.Scene(shader: new NifK7Lighting { Name = NifK7MaterialFiles.LightingPath });
        await using var modelSpace = Companions(("materials/k7/shape.bgsm",
            NifK7MaterialFiles.Bgsm(new NifK6MaterialHeader(), modelSpace: true)));
        var document = ReadWith(bytes, modelSpace.ResolveAsync).Document;
        var material = MaterialOf(document);
        Assert.DoesNotContain(material.Layers, layer => layer.Role == SceneTextureLayerRole.Normal);
        var payload = MaterialPayload(document, material);
        Assert.Contains(payload["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "material file slot 1" &&
                   row["reason"]!.GetValue<string>() == NifFallout76ShaderMaterial.ModelSpaceNormalReason);
        Assert.StartsWith("model", payload["normalSpace"]!.GetValue<string>(), StringComparison.Ordinal);

        await using var tangentSpace = Companions(("materials/k7/shape.bgsm",
            NifK7MaterialFiles.Bgsm(new NifK6MaterialHeader())));
        var control = ReadWith(bytes, tangentSpace.ResolveAsync).Document;
        Assert.Equal(NifK7MaterialFiles.Normal,
            ImageOf(control, Layer(MaterialOf(control), SceneTextureLayerRole.Normal)).Name);
    }

    /// <summary>
    ///     The shader data's emission: Emissive Color and Multiple under EMIT_ENABLED. Control: without the flag the
    ///     emission is black.
    /// </summary>
    [Fact]
    public void ShaderDataEmissionNeedsEmitEnabled()
    {
        var shader = new NifK7Lighting { Flags2 = EmitFlags2 };
        var source = Assert.IsType<SceneMaterialSource>(MaterialOf(Read(NifK7Fallout76Fixtures.Scene(shader: shader))
            .Document).Source);
        Assert.Equal(new Vector3(0.125f, 0.25f, 0.5f), source.EmissiveColor);
        Assert.Equal(1.5f, source.EmissiveMultiplier);

        var control = Assert.IsType<SceneMaterialSource>(MaterialOf(Read(NifK7Fallout76Fixtures.Scene()).Document)
            .Source);
        Assert.Equal(Vector3.Zero, control.EmissiveColor);
    }

    /// <summary>
    ///     An effect shader's data supplies the Source Texture (BaseColor), the Normal Texture, Base Color RGB times Base
    ///     Color Scale with the stored alpha, and the falloff endpoints, enabled by FALLOFF; without EFFECT_LIGHTING the
    ///     material is unlit. Control: FALLOFF absent disables the ramp, and EFFECT_LIGHTING lights the material.
    /// </summary>
    [Fact]
    public void EffectDataSuppliesColorAndFalloff()
    {
        var document = Read(NifK7Fallout76Fixtures.EffectScene()).Document;
        var material = MaterialOf(document);
        Assert.Equal(NifK7Effect.SourcePath, ImageOf(document, Layer(material, SceneTextureLayerRole.BaseColor)).Name);
        Assert.Equal(NifK7Effect.NormalPath, ImageOf(document, Layer(material, SceneTextureLayerRole.Normal)).Name);
        var source = Assert.IsType<SceneMaterialSource>(material.Source);
        Assert.Equal(new Vector4(2f, 1f, 0.5f, 0.75f), source.BaseColor);
        Assert.True(source.Unlit);
        var ramp = material.RenderState!.ViewAngleOpacity!;
        Assert.True(ramp.Enabled);
        Assert.Equal(0.875, ramp.StartCosine);
        Assert.Equal(SceneValueProvenance.Assumed, ramp.Provenance);

        var lit = MaterialOf(Read(NifK7Fallout76Fixtures.EffectScene(new NifK7Effect { Flags1 = EffectFlags1Lit }))
            .Document);
        Assert.False(Assert.IsType<SceneMaterialSource>(lit.Source).Unlit);
        var flat = MaterialOf(Read(NifK7Fallout76Fixtures.EffectScene(
            new NifK7Effect { Flags1 = EffectFlags1NoFalloff })).Document);
        Assert.False(flat.RenderState!.ViewAngleOpacity!.Enabled);
    }

    /// <summary>
    ///     A .bgem Name that resolves supplies the effect's textures (stored path 0 BaseColor, 3 Normal), its base color
    ///     times its scale with the file's Alpha (the block stores no Base Color), its falloff endpoints and switch, and
    ///     its lighting switch (off: unlit). Control: without the file nothing is declared.
    /// </summary>
    [Fact]
    public async Task EffectMaterialFileSuppliesColorAndFalloff()
    {
        var bytes = NifK7Fallout76Fixtures.EffectScene(new NifK7Effect { Name = NifK7MaterialFiles.EffectPath });
        var file = NifK7MaterialFiles.Bgem(new NifK6MaterialHeader { Alpha = 0.5f });
        await using var companions = Companions(("materials/k7/fx.bgem", file));
        var document = ReadWith(bytes, companions.ResolveAsync).Document;
        var material = MaterialOf(document);
        Assert.Equal(@"k7\fxmat_d.dds", ImageOf(document, Layer(material, SceneTextureLayerRole.BaseColor)).Name);
        Assert.Equal(@"k7\fxmat_n.dds", ImageOf(document, Layer(material, SceneTextureLayerRole.Normal)).Name);
        var source = Assert.IsType<SceneMaterialSource>(material.Source);
        Assert.Equal(new Vector4(2f, 1f, 4f, 0.5f), source.BaseColor);
        Assert.True(source.Unlit);
        var ramp = material.RenderState!.ViewAngleOpacity!;
        Assert.Equal(BgemFalloff, new[] { ramp.StartCosine, ramp.StopCosine, ramp.StartOpacity, ramp.StopOpacity });

        var control = Read(bytes).Document;
        Assert.Empty(MaterialOf(control).Layers);
        Assert.Single(control.Diagnostics, row => row.Code == NifFallout76ShaderMaterial.MaterialFileDiagnostic);
    }

    private static SceneTextureLayer Layer(SceneMaterial material, SceneTextureLayerRole role)
    {
        return Assert.Single(material.Layers, layer => layer.Role == role);
    }

    private static JsonObject MaterialPayload(ModelDocument document, SceneMaterial? material = null)
    {
        material ??= MaterialOf(document);
        var index = document.Materials.ToList().IndexOf(material);
        var row = Assert.Single(Rows(document, NifModelMaterialReader.MaterialKind), row => row.Target.Index == index);
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }
}
