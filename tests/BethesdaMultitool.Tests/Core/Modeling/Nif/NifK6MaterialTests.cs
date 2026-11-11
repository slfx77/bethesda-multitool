using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K6 materials: a Fallout 4 shader is typed by Assumed rules (Fallout4.exe has not been read), from
///     the .bgsm or .bgem its Name names when that file resolves through the read's companion resolver and BMT's
///     BgsmMaterial parses it, else from the block's own values with a diagnostic. Every material-file test's control
///     is the same scene read without the file.
/// </summary>
public sealed class NifK6MaterialTests
{
    private const uint GlowMap = 1u << 6;
    private const uint EnvironmentMapping = 1u << 7;
    private const uint DoubleSided = 1u << 4;
    private const uint ModelSpaceNormals = 1u << 12;

    /// <summary>The .bgem fixture's falloff: start and stop cosine, start and stop opacity.</summary>
    private static readonly double[] EffectFileFalloff = [0.5, 0.125, 0.75, 0.25];

    /// <summary>
    ///     Without a material file the block's texture set is bound (slot 0 BaseColor, slot 1 Normal), every rule is an
    ///     assumption carrying the Fallout 4 prefix, one assumed-rules diagnostic names the block, the engineRules fact
    ///     says Fallout4.exe was not read, and the material-file facts say no file was named. Control: the Skyrim SE
    ///     lighting shader raises no Fallout 4 diagnostic.
    /// </summary>
    [Fact]
    public void BlockValuesWithoutAMaterialFileAreAssumed()
    {
        var document = Read(NifK6Fallout4Fixtures.Scene()).Document;
        var material = MaterialOf(document);
        Assert.Equal(NifK6Lighting.BasePath, ImageOf(document, Layer(material, SceneTextureLayerRole.BaseColor)).Name);
        Assert.Equal(NifK6Lighting.NormalPath, ImageOf(document, Layer(material, SceneTextureLayerRole.Normal)).Name);
        var payload = MaterialPayload(document, material);
        Assert.Contains(payload["assumptions"]!.AsArray(), row => row!.GetValue<string>().StartsWith(
            NifFallout4ShaderMaterial.AssumedPrefix + "BSLightingShaderProperty at BS 130", StringComparison.Ordinal));
        Assert.Contains("Fallout4.exe not read", payload["engineRules"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal("none", payload["shade"]!["materialFile"]!["outcome"]!.GetValue<string>());
        Assert.Single(document.Diagnostics, row => row.Code == NifFallout4ShaderMaterial.AssumedDiagnostic);
        Assert.DoesNotContain(document.Diagnostics, row => row.Code == NifFallout4ShaderMaterial.MaterialFileDiagnostic);

        var se = Read(NifK5SkyrimSeFixtures.Scene()).Document;
        Assert.DoesNotContain(se.Diagnostics, row => row.Code == NifFallout4ShaderMaterial.AssumedDiagnostic);
    }

    /// <summary>
    ///     A .bgsm Name that resolves supplies the textures (stored path 0 diffuse BaseColor, 1 Normal, 2 smooth/spec
    ///     as the red-channel Specular layer because the file's specular is on), the opacity and the specular color and
    ///     multiplier, each taken as stored, and the facts record the resolved file. Control: the same scene with no
    ///     companion raises one material-file diagnostic and binds the block's own texture set, opacity and specular.
    /// </summary>
    [Fact]
    public async Task MaterialFileSuppliesTexturesAndScalars()
    {
        var shader = new NifK6Lighting { Name = NifK6MaterialFiles.LightingPath, Alpha = 0.5f };
        var bytes = NifK6Fallout4Fixtures.Scene(shader: shader);
        var file = NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader { Alpha = 0.25f },
            specularColor: (0.125f, 0.25f, 0.375f), specularMult: 3f);
        await using var companions = Companions(("materials/k6/shape.bgsm", file));
        var document = ReadWith(bytes, companions.ResolveAsync).Document;
        var material = MaterialOf(document);
        Assert.Equal(NifK6MaterialFiles.Diffuse, ImageOf(document, Layer(material, SceneTextureLayerRole.BaseColor)).Name);
        Assert.Equal(NifK6MaterialFiles.Normal, ImageOf(document, Layer(material, SceneTextureLayerRole.Normal)).Name);
        Assert.Equal(NifK6MaterialFiles.SmoothSpec,
            ImageOf(document, Layer(material, SceneTextureLayerRole.Specular)).Name);
        var source = Assert.IsType<SceneMaterialSource>(material.Source);
        Assert.Equal(0.25f, source.BaseColor.W);
        Assert.Equal(new Vector3(0.125f, 0.25f, 0.375f), source.SpecularColor);
        Assert.Equal(3f, source.SpecularFactor);
        var facts = MaterialPayload(document, material)["shade"]!["materialFile"]!.AsObject();
        Assert.Equal("resolved", facts["outcome"]!.GetValue<string>());
        Assert.Equal("BGSM", facts["kind"]!.GetValue<string>());
        Assert.DoesNotContain(document.Diagnostics, row => row.Code == NifFallout4ShaderMaterial.MaterialFileDiagnostic);

        var control = Read(bytes).Document;
        var fallback = MaterialOf(control);
        Assert.Equal(NifK6Lighting.BasePath, ImageOf(control, Layer(fallback, SceneTextureLayerRole.BaseColor)).Name);
        var fallbackSource = Assert.IsType<SceneMaterialSource>(fallback.Source);
        Assert.Equal(0.5f, fallbackSource.BaseColor.W);
        Assert.Equal(new Vector3(0.5f, 0.25f, 1f), fallbackSource.SpecularColor);
        Assert.Single(control.Diagnostics, row => row.Code == NifFallout4ShaderMaterial.MaterialFileDiagnostic);
        Assert.Equal("missing",
            MaterialPayload(control, fallback)["shade"]!["materialFile"]!["outcome"]!.GetValue<string>());
    }

    /// <summary>
    ///     A resolved material file's alpha block replaces the NiAlphaProperty's: blend enabled with SRC_ALPHA and
    ///     INV_SRC_ALPHA, the test enabled at its threshold (100) compared GreaterEqual against the shaders' float
    ///     threshold (FO4-MATERIALS R3, C24: f32(f32(100 x 1/255) + 0.0039215292)), drawn back to front, and its
    ///     two-sided flag disables culling. Near miss: HEAD's Greater against 100/255. Control: without the file the
    ///     NiAlphaProperty (no blend, test at 128) and the block's flags (no Double_Sided) decide, the test compared
    ///     GreaterEqual against t(128) as the renderer draws every Fallout 4 lighting shape (C24, review PB-3; near miss:
    ///     the stored Greater against 128/255).
    /// </summary>
    [Fact]
    public async Task MaterialFileAlphaAndTwoSidedWin()
    {
        var shader = new NifK6Lighting { Name = NifK6MaterialFiles.LightingPath };
        var flags = NifTestBlockLayouts.AlphaFlags(false, 6, 7, test: true);
        var bytes = NifK6Fallout4Fixtures.Scene(shader: shader, alphaFlags: flags);
        var file = NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader
        {
            Blend = true, Test = true, TestThreshold = 100, TwoSided = true
        });
        await using var companions = Companions(("materials/k6/shape.bgsm", file));
        var state = MaterialOf(ReadWith(bytes, companions.ResolveAsync).Document).RenderState!;
        Assert.True(state.Blend!.Enabled);
        Assert.True(state.AlphaTest!.Enabled);
        Assert.Equal(SceneCompareFunction.GreaterEqual, state.AlphaTest.Compare);
        Assert.Equal((double)Fallout4MaterialPrecedence.AlphaTestThreshold(100), state.AlphaTest.Reference);
        Assert.NotEqual(100 / 255.0, state.AlphaTest.Reference);
        Assert.Equal(100ul, state.AlphaTest.RawReference);
        Assert.Equal(SceneCullMode.None, state.Cull);
        Assert.NotNull(state.DrawOrder);

        var control = MaterialOf(Read(bytes).Document).RenderState!;
        Assert.False(control.Blend?.Enabled ?? false);
        Assert.Equal(SceneCompareFunction.GreaterEqual, control.AlphaTest!.Compare);
        Assert.Equal((double)Fallout4MaterialPrecedence.AlphaTestThreshold(128), control.AlphaTest.Reference);
        Assert.NotEqual(128 / 255.0, control.AlphaTest.Reference);
        Assert.Equal(128ul, control.AlphaTest.RawReference);
        Assert.NotEqual(SceneCullMode.None, control.Cull);
    }

    /// <summary>
    ///     FO4-MATERIALS R5 (SetupShaderFlags 0x1427be3af): a lighting material file's two-sided byte REPLACES the
    ///     block's Double_Sided, so a block that is two-sided with a one-sided file culls. Near miss: HEAD's OR (84 retail
    ///     shapes). Control: without the file the block's flag disables culling.
    /// </summary>
    [Fact]
    public async Task LightingMaterialFileTwoSidedReplacesTheBlocksBit()
    {
        var shader = new NifK6Lighting
        {
            Name = NifK6MaterialFiles.LightingPath,
            Flags2 = NifK6Lighting.DefaultFlags2 | DoubleSided
        };
        var bytes = NifK6Fallout4Fixtures.Scene(shader: shader);
        var file = NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader { TwoSided = false });
        await using var companions = Companions(("materials/k6/shape.bgsm", file));

        Assert.NotEqual(SceneCullMode.None, MaterialOf(ReadWith(bytes, companions.ResolveAsync).Document).RenderState!.Cull);
        Assert.Equal(SceneCullMode.None, MaterialOf(Read(bytes).Document).RenderState!.Cull);
    }

    /// <summary>
    ///     FO4-MATERIALS R3 (C6): a lighting material file with neither blend nor test removes a non-blending
    ///     NiAlphaProperty, so the shape keeps no alpha test; the facts say so. Near miss: keeping the block's test at
    ///     128. Control: without the file the property's test stays.
    /// </summary>
    [Fact]
    public async Task LightingMaterialFileWithoutAlphaRemovesANonBlendingProperty()
    {
        var shader = new NifK6Lighting { Name = NifK6MaterialFiles.LightingPath };
        var flags = NifTestBlockLayouts.AlphaFlags(false, 6, 7, test: true);
        var bytes = NifK6Fallout4Fixtures.Scene(shader: shader, alphaFlags: flags);
        var file = NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader());
        await using var companions = Companions(("materials/k6/shape.bgsm", file));

        var document = ReadWith(bytes, companions.ResolveAsync).Document;
        var material = MaterialOf(document);
        Assert.Null(material.RenderState?.AlphaTest);
        Assert.Equal("removed",
            MaterialPayload(document, material)["materialFileAlpha"]!["outcome"]!.GetValue<string>());

        var control = MaterialOf(Read(bytes).Document).RenderState!;
        Assert.True(control.AlphaTest!.Enabled);
    }

    /// <summary>
    ///     FO4-MATERIALS R3 and C24 (integrator review): a lighting material file with neither blend nor test KEEPS a
    ///     blending NiAlphaProperty, and the shaders still decide its enabled test, so the retained test compares
    ///     GreaterEqual against t of its raw reference 4 (float bits 0x3CC0C0AC), its enable bit, blend and raw reference
    ///     staying the property's, as Fallout4MaterialPrecedence.ResolveAlpha hands it to the renderer. Near miss: the
    ///     code before the correction, which kept the stored compare (Greater) against 4/255. Control: the same blending
    ///     property with its test disabled is kept with the test still disabled (the renderer draws no test).
    /// </summary>
    [Fact]
    public async Task LightingMaterialFileWithoutAlphaKeepsABlendingPropertyTestedAtTheShaderThreshold()
    {
        var shader = new NifK6Lighting { Name = NifK6MaterialFiles.LightingPath };
        var bytes = WithAlphaThreshold(NifK6Fallout4Fixtures.Scene(shader: shader,
            alphaFlags: NifTestBlockLayouts.AlphaFlags(true, 6, 7, test: true)), 4);
        var file = NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader());
        await using var companions = Companions(("materials/k6/shape.bgsm", file));

        var document = ReadWith(bytes, companions.ResolveAsync).Document;
        var material = MaterialOf(document);
        var state = material.RenderState!;
        Assert.True(state.Blend!.Enabled);
        Assert.True(state.AlphaTest!.Enabled);
        Assert.Equal(4ul, state.AlphaTest.RawReference);
        Assert.Equal(SceneCompareFunction.GreaterEqual, state.AlphaTest.Compare);
        Assert.Equal(0x3CC0C0AC, BitConverter.SingleToInt32Bits((float)state.AlphaTest.Reference));
        Assert.NotEqual(4 / 255.0, state.AlphaTest.Reference);
        Assert.Equal("kept (the property blends)",
            MaterialPayload(document, material)["materialFileAlpha"]!["outcome"]!.GetValue<string>());

        var untested = WithAlphaThreshold(NifK6Fallout4Fixtures.Scene(shader: shader,
            alphaFlags: NifTestBlockLayouts.AlphaFlags(true, 6, 7)), 4);
        await using var untestedCompanions = Companions(("materials/k6/shape.bgsm", file));
        var control = MaterialOf(ReadWith(untested, untestedCompanions.ResolveAsync).Document).RenderState!;
        Assert.True(control.Blend!.Enabled);
        Assert.False(control.AlphaTest!.Enabled);
        Assert.Equal(4ul, control.AlphaTest.RawReference);
    }

    /// <summary>
    ///     FO4-MATERIALS R3 (review F1): the kept-or-removed choice follows the property's STORED blend bit, as
    ///     Fallout4MaterialPrecedence.ResolveAlpha tests it, so a blending property whose source factor is undefined (11)
    ///     is kept under a file with neither blend nor test, its test converted (GreaterEqual against t of 4), and the
    ///     document carries no blend (stated difference: the renderer draws the raw factor codes). Near miss: keying on
    ///     the typed blend, which is null for undefined factors and REMOVES the property (no alpha test).
    /// </summary>
    [Fact]
    public async Task LightingMaterialFileWithoutAlphaKeepsABlendingPropertyWithUndefinedFactors()
    {
        var shader = new NifK6Lighting { Name = NifK6MaterialFiles.LightingPath };
        var bytes = WithAlphaThreshold(NifK6Fallout4Fixtures.Scene(shader: shader,
            alphaFlags: NifTestBlockLayouts.AlphaFlags(true, 11, 7, test: true)), 4);
        await using var companions = Companions(("materials/k6/shape.bgsm",
            NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader())));

        var document = ReadWith(bytes, companions.ResolveAsync).Document;
        var material = MaterialOf(document);
        var state = material.RenderState!;
        Assert.Null(state.Blend);
        Assert.True(state.AlphaTest!.Enabled);
        Assert.Equal(SceneCompareFunction.GreaterEqual, state.AlphaTest.Compare);
        Assert.Equal(0x3CC0C0AC, BitConverter.SingleToInt32Bits((float)state.AlphaTest.Reference));
        Assert.Equal("kept (the property blends)",
            MaterialPayload(document, material)["materialFileAlpha"]!["outcome"]!.GetValue<string>());
    }

    /// <summary>
    ///     A lighting shader whose Name resolves to a .bgem effect file does not read it (the kind must match): the
    ///     block's values are used and the diagnostic gives the kind outcome. Control: the matching .bgsm reads.
    /// </summary>
    [Fact]
    public async Task MaterialFileKindMustMatchTheShader()
    {
        var shader = new NifK6Lighting { Name = @"materials\k6\wrong.bgem" };
        await using var companions = Companions(("materials/k6/wrong.bgem",
            NifK6MaterialFiles.Bgem(new NifK6MaterialHeader())));
        var document = ReadWith(NifK6Fallout4Fixtures.Scene(shader: shader), companions.ResolveAsync).Document;
        var material = MaterialOf(document);
        Assert.Equal("kind", MaterialPayload(document, material)["shade"]!["materialFile"]!["outcome"]!.GetValue<string>());
        Assert.Equal(NifK6Lighting.BasePath, ImageOf(document, Layer(material, SceneTextureLayerRole.BaseColor)).Name);
        Assert.Single(document.Diagnostics, row => row.Code == NifFallout4ShaderMaterial.MaterialFileDiagnostic);

        await using var matching = Companions(("materials/k6/shape.bgsm",
            NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader())));
        var read = ReadWith(NifK6Fallout4Fixtures.Scene(shader: new NifK6Lighting { Name = NifK6MaterialFiles.LightingPath }),
            matching.ResolveAsync).Document;
        Assert.Equal("resolved",
            MaterialPayload(read, MaterialOf(read))["shade"]!["materialFile"]!["outcome"]!.GetValue<string>());
    }

    /// <summary>
    ///     Without a material file the texture-set slots take the roles measured against the material files: slot 2
    ///     Glow under Glow_Map, slot 4 Environment under Environment_Mapping, slot 7 smooth/spec Specular under
    ///     Specular; slot 5 (wrinkles) is omitted. Control: with those flags clear, slots 2, 4 and 7 are omitted too.
    /// </summary>
    [Fact]
    public void TextureSetSlotRolesFollowTheFlags()
    {
        string[] slots =
        [
            NifK6Lighting.BasePath, NifK6Lighting.NormalPath, @"textures\k6\glow.dds", "", @"textures\k6\cube.dds",
            @"textures\k6\wrinkle.dds", "", @"textures\k6\spec.dds", "", ""
        ];
        var on = new NifK6Lighting
        {
            Slots = slots, Flags1 = NifK6Lighting.DefaultFlags1 | EnvironmentMapping,
            Flags2 = NifK6Lighting.DefaultFlags2 | GlowMap
        };
        var document = Read(NifK6Fallout4Fixtures.Scene(shader: on)).Document;
        var material = MaterialOf(document);
        Assert.Equal(@"textures\k6\glow.dds", ImageOf(document, Layer(material, SceneTextureLayerRole.Glow)).Name);
        Assert.Equal(@"textures\k6\cube.dds", ImageOf(document, Layer(material, SceneTextureLayerRole.Environment)).Name);
        Assert.Equal(@"textures\k6\spec.dds", ImageOf(document, Layer(material, SceneTextureLayerRole.Specular)).Name);
        Assert.Contains(MaterialPayload(document, material)["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "texture set slot 5");

        var off = new NifK6Lighting { Slots = slots, Flags1 = NifK6Lighting.DefaultFlags1 & ~1u };
        var control = MaterialOf(Read(NifK6Fallout4Fixtures.Scene(shader: off)).Document);
        Assert.DoesNotContain(control.Layers, layer => layer.Role is SceneTextureLayerRole.Glow or
            SceneTextureLayerRole.Environment or SceneTextureLayerRole.Specular);
    }

    /// <summary>
    ///     A model-space normal map (F4SF1 12 Model_Space_Normals) is omitted, as K4 and K5 omit Skyrim's, until Shared
    ///     declares object-space normal maps (Shared proposal P1): no Normal layer, an omittedLayers row whose reason
    ///     gives the decode, the normalSpace fact and the per-block shader diagnostic. Control: the default flags bind
    ///     slot 1 as the tangent-space Normal layer.
    /// </summary>
    [Fact]
    public void ModelSpaceNormalMapIsOmitted()
    {
        var shader = new NifK6Lighting { Flags1 = NifK6Lighting.DefaultFlags1 | ModelSpaceNormals };
        var document = Read(NifK6Fallout4Fixtures.Scene(shader: shader)).Document;
        var material = MaterialOf(document);
        Assert.DoesNotContain(material.Layers, layer => layer.Role == SceneTextureLayerRole.Normal);
        var payload = MaterialPayload(document, material);
        var omitted = Assert.Single(payload["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "texture set slot 1")!["reason"]!.GetValue<string>();
        Assert.Equal(NifFallout4ShaderMaterial.ModelSpaceNormalReason, omitted);
        Assert.Contains("(R, B, front face ? G : -G) x 2 - 1", omitted, StringComparison.Ordinal);
        Assert.StartsWith("model", payload["normalSpace"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Single(document.Diagnostics, row => row.Code == NifFallout4ShaderMaterial.UncarriedDiagnostic);

        var control = Read(NifK6Fallout4Fixtures.Scene()).Document;
        var tangent = MaterialOf(control);
        Assert.Equal(NifK6Lighting.NormalPath, ImageOf(control, Layer(tangent, SceneTextureLayerRole.Normal)).Name);
        Assert.Equal("tangent", MaterialPayload(control, tangent)["normalSpace"]!.GetValue<string>());
    }

    /// <summary>
    ///     The material file's model-space byte (after the emittance block) omits its normal map the same way. Control:
    ///     the same file with the byte clear binds stored path 1 as the Normal layer.
    /// </summary>
    [Fact]
    public async Task MaterialFileModelSpaceNormalMapIsOmitted()
    {
        var bytes = NifK6Fallout4Fixtures.Scene(shader: new NifK6Lighting { Name = NifK6MaterialFiles.LightingPath });
        await using var modelSpace = Companions(("materials/k6/shape.bgsm",
            NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader(), modelSpace: true)));
        var document = ReadWith(bytes, modelSpace.ResolveAsync).Document;
        var material = MaterialOf(document);
        Assert.DoesNotContain(material.Layers, layer => layer.Role == SceneTextureLayerRole.Normal);
        Assert.Contains(MaterialPayload(document, material)["omittedLayers"]!.AsArray(),
            row => row!["source"]!.GetValue<string>() == "material file slot 1" &&
                   row["reason"]!.GetValue<string>() == NifFallout4ShaderMaterial.ModelSpaceNormalReason);

        await using var tangentSpace = Companions(("materials/k6/shape.bgsm",
            NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader())));
        var control = ReadWith(bytes, tangentSpace.ResolveAsync).Document;
        Assert.Equal(NifK6MaterialFiles.Normal,
            ImageOf(control, Layer(MaterialOf(control), SceneTextureLayerRole.Normal)).Name);
    }

    /// <summary>
    ///     Double_Sided (F4SF2 4) disables culling without a material file. Control: the default flags cull.
    /// </summary>
    [Fact]
    public void DoubleSidedFlagDisablesCulling()
    {
        var shader = new NifK6Lighting { Flags2 = NifK6Lighting.DefaultFlags2 | DoubleSided };
        Assert.Equal(SceneCullMode.None, MaterialOf(Read(NifK6Fallout4Fixtures.Scene(shader: shader)).Document)
            .RenderState!.Cull);
        Assert.NotEqual(SceneCullMode.None, MaterialOf(Read(NifK6Fallout4Fixtures.Scene()).Document).RenderState!.Cull);
    }

    /// <summary>
    ///     A block whose Rimlight Power is not float32 max stores no Backlight Power and reads; the default block
    ///     stores it and keeps it in the shade facts. (The decoder's float comparison is pinned by
    ///     NifAbstractFieldAndFloatConditionTests.)
    /// </summary>
    [Fact]
    public void BacklightPowerIsStoredOnlyAfterAFloatMaxRimlight()
    {
        var stored = MaterialPayload(Read(NifK6Fallout4Fixtures.Scene()).Document)["shade"]!.AsObject();
        Assert.True(stored.ContainsKey("Backlight Power"));

        var shader = new NifK6Lighting { RimlightPower = 2f };
        var absent = MaterialPayload(Read(NifK6Fallout4Fixtures.Scene(shader: shader)).Document)["shade"]!.AsObject();
        Assert.False(absent.ContainsKey("Backlight Power"));
    }

    /// <summary>
    ///     A .bgem Name that resolves supplies the effect's textures (stored path 0 BaseColor, 3 Normal), its base
    ///     color times its scale, the block's Base Color alpha times the file's Alpha, its falloff endpoints and
    ///     switch, and its lighting switch (off: unlit). Control: without the file the block's Source Texture, Base
    ///     Color times Base Color Scale and falloff are used.
    /// </summary>
    [Fact]
    public async Task EffectMaterialFileSuppliesColorAndFalloff()
    {
        var effect = new NifK6Effect { Name = NifK6MaterialFiles.EffectPath };
        var bytes = NifK6Fallout4Fixtures.EffectScene(effect);
        var file = NifK6MaterialFiles.Bgem(new NifK6MaterialHeader { Alpha = 0.5f });
        await using var companions = Companions(("materials/k6/fx.bgem", file));
        var document = ReadWith(bytes, companions.ResolveAsync).Document;
        var material = MaterialOf(document);
        Assert.Equal(@"k6\fxmat_d.dds", ImageOf(document, Layer(material, SceneTextureLayerRole.BaseColor)).Name);
        Assert.Equal(@"k6\fxmat_n.dds", ImageOf(document, Layer(material, SceneTextureLayerRole.Normal)).Name);
        var source = Assert.IsType<SceneMaterialSource>(material.Source);
        Assert.Equal(new Vector4(2f, 1f, 4f, 0.375f), source.BaseColor);
        Assert.True(source.Unlit);
        var ramp = material.RenderState!.ViewAngleOpacity!;
        Assert.Equal(EffectFileFalloff,
            new[] { ramp.StartCosine, ramp.StopCosine, ramp.StartOpacity, ramp.StopOpacity });
        Assert.Equal(SceneValueProvenance.Assumed, ramp.Provenance);

        var control = Read(bytes).Document;
        var fallback = MaterialOf(control);
        Assert.Equal(NifK6Effect.SourcePath, ImageOf(control, Layer(fallback, SceneTextureLayerRole.BaseColor)).Name);
        Assert.Equal(new Vector4(2f, 1f, 0.5f, 0.75f), fallback.Source!.BaseColor);
        var controlRamp = fallback.RenderState!.ViewAngleOpacity!;
        Assert.Equal(0.875, controlRamp.StartCosine);
    }

    /// <summary>
    ///     Rewrites the NiAlphaProperty's threshold byte of a K6 scene, which the fixture stores as 128 in its last block:
    ///     the byte just before the footer (Num Roots 1, root 0).
    /// </summary>
    private static byte[] WithAlphaThreshold(byte[] scene, byte threshold)
    {
        Assert.Equal(128, scene[^9]);
        Assert.Equal(1u, BitConverter.ToUInt32(scene, scene.Length - 8));
        Assert.Equal(0, BitConverter.ToInt32(scene, scene.Length - 4));
        scene[^9] = threshold;
        return scene;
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
