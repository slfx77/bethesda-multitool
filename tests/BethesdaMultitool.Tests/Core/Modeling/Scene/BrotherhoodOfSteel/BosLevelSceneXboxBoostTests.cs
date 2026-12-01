using System.Buffers.Binary;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneXboxFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The Xbox palette saturation boost in the scene reader (<see cref="BosLevelSceneFormat.XboxSaturationRuleId" />,
///     applied by default since 2026-10-14: default.xbe read and emulated, TestOutput/bos-xbox-boost-re-20261014,
///     independently verified by bos-xbox-boost-re-20261014-verify) on the S5 synthetic Xbox level
///     (<see cref="BosLevelSceneXboxFixture" />) and on an Xbox object texture bound directly: every world texture entry
///     boosted BEFORE the vertex color and the alpha rule, the water's and an object's PLTE boosted over their STORED
///     alpha, the header's bit 0x08 keeping the stored colors, the palette rows as stored, the diagnostics and rules, and
///     the level unit, an Assumed inch. The boost's arithmetic is pinned to the executable's own output by
///     <see cref="BosXboxTextureTests" />, so these tests pin where it applies and in which order; each checks the reading
///     it rules out. Literal colors come from the executable's run (the package's receipts/vectors.py and world_af0.py).
/// </summary>
public sealed class BosLevelSceneXboxBoostTests
{
    /// <summary>
    ///     The vertex color under the test's level record: B = (168, 169, 190) with A = 0, so the Xbox chain's B and the PS2
    ///     chain's min(255, B + A) agree (the S10 record's (40 + 0x80, 40 + 0x81, 60 + 0x82) before BOS-XBOX-LIGHT, when the
    ///     Xbox drew the PS2 rule).
    /// </summary>
    private static readonly int[] RecordCf = [168, 169, 190];

    /// <summary>
    ///     ⚑ Every logical entry of an Xbox world texture is boosted FIRST, then modulated by the vertex color, then lowered
    ///     by the alpha rule: at the record's Af of 0 the plain element's PLTE is min(255, (b x Cf) &gt;&gt; 7) per channel of
    ///     the boosted entry b, so entry 100, stored (100, 155, 62) and boosted (98, 170, 49), is (128, 224, 72), and entry
    ///     40, stored (40, 215, 114), is (19, 255, 164). The truecolor bake reads the same boosted palette
    ///     (<see cref="BosLevelSceneBakeSource.Of" />); the image names the boost in its details and reason; the palette row
    ///     keeps the stored entry.
    ///     ⛔ Controls: boosting the lit palette instead gives (128, 223, 77) for entry 100 and differs on 217 of the 256
    ///     entries; no boost gives (131, 204, 92) and differs on all 256.
    /// </summary>
    [Fact]
    public void WorldTextures_BoostEveryEntryBeforeTheVertexColorAndTheAlphaRule()
    {
        var codec = new Spy();
        var files = Fixture.Files();
        files[Fixture.DataFilePath] = BosLevelFixture.DataFile(BosLevelFixture.Record(
            BosLevelSceneAlphaFixture.LevelRecord(Fixture.LongName, 0, (168, 169, 190), (0, 0, 0))));
        var document = Read(files, Fixture.DataFilePath, codec: codec).Document;

        var image = codec.WorldImages[0];
        var stored = image.Palette;
        var plte = codec.Indexed.First(static call => call.Width == Fixture.FirstWidth).Rgb;
        var expected = new byte[3 * stored.Length];
        var litFirst = new byte[3 * stored.Length];
        var unboosted = new byte[3 * stored.Length];
        for (var i = 0; i < stored.Length; i++)
        {
            var boosted = BosXboxTexture.BoostPaletteEntry(stored[i]);
            var lit = stored[i] & 0xFF000000u;
            for (var c = 0; c < 3; c++)
            {
                expected[3 * i + c] = (byte)Modulate(Channel(boosted, c), RecordCf[c]);
                unboosted[3 * i + c] = (byte)Modulate(Channel(stored[i], c), RecordCf[c]);
                lit |= (uint)unboosted[3 * i + c] << (8 * c);
            }

            var late = BosXboxTexture.BoostPaletteEntry(lit);
            for (var c = 0; c < 3; c++)
            {
                litFirst[3 * i + c] = (byte)Channel(late, c);
            }
        }

        Assert.Equal(expected, plte);
        Assert.Equal((128, 224, 72), Entry(plte, 100));
        Assert.Equal((19, 255, 164), Entry(plte, 40));
        Assert.Equal(BosXboxTexture.BoostPalette(stored), BosLevelSceneBakeSource.Of(image).Palette);
        var source = ImageOf(document, "element:0");
        var derivation = source.Derivation!;
        var details = JsonNode.Parse(derivation.DetailsJson!)!;
        int[] vertexColor = [RecordCf[0], RecordCf[1], RecordCf[2], 0];
        Assert.Equal(0, details["vertexAlpha"]!.GetValue<int>());
        Assert.Equal(vertexColor, details["vertexColor"]!.AsArray().Select(static value => value!.GetValue<int>()));
        Assert.True(details["saturationBoosted"]!.GetValue<bool>());
        Assert.Equal(BosLevelSceneFormat.XboxSaturationRuleId, details["saturationRuleId"]!.GetValue<string>());
        Assert.Equal(BosLevelSceneTextures.DecodeRecipe, derivation.Recipe);
        Assert.Contains(BosLevelSceneTextures.XboxBoostLowering + ", then ", derivation.Reason!, StringComparison.Ordinal);
        Assert.Equal(new ScenePaletteEntry(100, 155, 62, 0xFE), document.Palettes[source.PaletteIndex!.Value].Entries[100]);

        // ⛔ Controls: the lit palette boosted afterwards, and no boost at all.
        Assert.Equal((128, 223, 77), Entry(litFirst, 100));
        Assert.Equal(217, Differing(expected, litFirst));
        Assert.Equal((131, 204, 92), Entry(unboosted, 100));
        Assert.Equal(256, Differing(expected, unboosted));
    }

    /// <summary>
    ///     ⚑ The bake reads the palette the console draws: on the Xbox every entry boosted (a new array; the stored palette is
    ///     untouched), on the PS2 the palette itself, which has no boost.
    /// </summary>
    [Fact]
    public void DrawnPalette_BoostsTheXboxAndLeavesThePs2Alone()
    {
        uint[] palette = [Pack(10, 20, 30, 0xFE), Pack(200, 100, 50, 0x80)];
        uint[] boosted = [Pack(7, 20, 33, 0xFE), Pack(225, 95, 30, 0x80)];

        var xbox = BosLevelSceneTextures.DrawnPalette(palette, BosPlatform.Xbox);

        Assert.Equal(boosted, xbox);
        Assert.Equal(Pack(10, 20, 30, 0xFE), palette[0]);
        Assert.Same(palette, BosLevelSceneTextures.DrawnPalette(palette, BosPlatform.Ps2));
    }

    /// <summary>
    ///     ⚑ The slot-7 water's PNG has the palette's RGB through the loader's boost and its STORED alpha as the tRNS: entry
    ///     0, stored (10, 20, 30) at alpha 240, is (7, 20, 33) over 240; entry i, stored (i, 0, 0) at 0xFE, is (4, 0, 0) for
    ///     3, (120, 0, 0) for 100 and saturates at 213. The image says so (recipe 2, details), its palette row keeps the
    ///     stored colors.
    ///     ⛔ Control: the stored RGB, (10, 20, 30), is not the PLTE.
    /// </summary>
    [Fact]
    public void Water_DrawsTheBoostedPaletteOverTheStoredAlpha()
    {
        var codec = new Spy();
        var document = Read(Fixture.Files(), Fixture.DataFilePath, codec: codec).Document;

        var water = Assert.Single(codec.Indexed, static call => call.Transparency.Length > 0);
        Assert.Equal((7, 20, 33), Entry(water.Rgb, 0));
        Assert.Equal((4, 0, 0), Entry(water.Rgb, 3));
        Assert.Equal((120, 0, 0), Entry(water.Rgb, 100));
        Assert.Equal((254, 0, 0), Entry(water.Rgb, 212));
        Assert.Equal((255, 0, 0), Entry(water.Rgb, 213));
        Assert.Equal(Fixture.WaterAlpha, water.Transparency[0]);
        Assert.Equal(0xFE, water.Transparency[3]);
        var source = ImageOf(document, "water:" + Fixture.WaterElement);
        var derivation = source.Derivation!;
        Assert.Equal(BosLevelSceneTextures.XboxWaterRecipe, derivation.Recipe);
        Assert.Contains("\"saturationBoosted\":true", derivation.DetailsJson!, StringComparison.Ordinal);
        Assert.StartsWith("indices as stored; PLTE the palette's RGB through the loader's saturation boost",
            derivation.Reason!, StringComparison.Ordinal);
        Assert.Equal(new ScenePaletteEntry(10, 20, 30, Fixture.WaterAlpha),
            document.Palettes[source.PaletteIndex!.Value].Entries[0]);

        // ⛔ Control: the stored colors.
        Assert.NotEqual((10, 20, 30), Entry(water.Rgb, 0));
    }

    /// <summary>
    ///     ⚑ A water texture whose header sets bit 0x08 keeps its stored colors, as the clump upload skips the boost
    ///     (0x00085083): entry 0 stays (10, 20, 30), the details say so, and the saturation note counts it apart: "2 of 3
    ///     image(s)", "1 keep the stored colors". ⛔ Control: the same level with the bit clear boosts all three.
    /// </summary>
    [Fact]
    public void Water_WithTheHeadersBit08_KeepsItsStoredColors()
    {
        var codec = new Spy();
        var document = Read(Fixture.Files(waterFlags: Fixture.WaterFlags | BosXboxTexture.SaturationSuppressedFlag),
            Fixture.DataFilePath, codec: codec).Document;

        var water = Assert.Single(codec.Indexed, static call => call.Transparency.Length > 0);
        Assert.Equal((10, 20, 30), Entry(water.Rgb, 0));
        var source = ImageOf(document, "water:" + Fixture.WaterElement);
        Assert.Contains("\"saturationBoosted\":false", source.Derivation!.DetailsJson!, StringComparison.Ordinal);
        var note = Diagnostic(document, BosLevelSceneDiagnostics.Saturation);
        Assert.StartsWith("2 of 3 image(s): Xbox saturation boost 1.3", note,
            StringComparison.Ordinal);
        Assert.Contains("; 1 keep the stored colors (the texture header sets bit 0x08)", note, StringComparison.Ordinal);

        // ⛔ Control: the bit clear.
        Assert.StartsWith("3 of 3 image(s)",
            Diagnostic(Read(Fixture.Files(), Fixture.DataFilePath).Document, BosLevelSceneDiagnostics.Saturation),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ An Xbox object texture's PLTE is the palette's RGB through the clump upload's boost and its tRNS comes from the
    ///     STORED alpha (the Xbox's own draw, rule object-xbox-alpha/2): a 2 x 2 texture of entries (10, 20, 30) at a' 254,
    ///     (200, 100, 50) at a' 128 and (0, 1, 13) at a' 0 under a mesh of flags 0 (no 0x88) draws MASK under ALPHA_REF 0x40
    ///     (min(255, 2 a') &gt; 0x40 keeps 254 and 128, discards 0) with PLTE (7, 20, 33), (225, 95, 30), (0, 0, 15) and tRNS
    ///     255, 255, 0; the recipe, the details and the reason name the boost; the palette row keeps the stored colors.
    ///     ⛔ Controls: the stored RGB, which the header's bit 0x08 keeps (same tRNS); the PS2 look (/1) drew it BLEND with
    ///     tRNS 255, 128, 0.
    /// </summary>
    [Fact]
    public void ObjectTexture_BindsTheBoostedPaletteOverTheStoredAlpha()
    {
        var codec = new Spy();
        var boosted = Bind(codec, ObjectTexture(0x4014));
        var kept = Bind(codec, ObjectTexture(0x4014 | BosXboxTexture.SaturationSuppressedFlag));

        Assert.Equal(BosObjectAlphaMode.Mask, boosted.Alpha!.Mode);
        var drawn = codec.Indexed[0];
        Assert.Equal((7, 20, 33), Entry(drawn.Rgb, 0));
        Assert.Equal((225, 95, 30), Entry(drawn.Rgb, 1));
        Assert.Equal((0, 0, 15), Entry(drawn.Rgb, 2));
        byte[] alphas = [255, 255, 0];
        Assert.Equal(alphas, drawn.Transparency[..3]);
        Assert.Equal(BosLevelSceneFormat.ObjectXboxAlphaRuleId, boosted.Alpha.RuleId);
        var derivation = boosted.Image!.Source!.Derivation!;
        Assert.Equal(BosLevelSceneObjectTextures.XboxRecipe, derivation.Recipe);
        Assert.Contains("\"saturationBoosted\":true", derivation.DetailsJson!, StringComparison.Ordinal);
        Assert.StartsWith("the palette's RGB through the Xbox loader's saturation boost first", derivation.Reason!,
            StringComparison.Ordinal);
        Assert.Equal(new ScenePaletteEntry(10, 20, 30, 254), boosted.Palette!.Entries[0]);

        // ⛔ Controls: the opt-out keeps the stored RGB over the same tRNS.
        var stored = codec.Indexed[1];
        Assert.Equal((10, 20, 30), Entry(stored.Rgb, 0));
        Assert.Equal((200, 100, 50), Entry(stored.Rgb, 1));
        Assert.Equal(drawn.Transparency, stored.Transparency);
        Assert.Contains("\"saturationBoosted\":false", kept.Image!.Source!.Derivation!.DetailsJson!,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The Xbox's own draw follows the mesh's +0x10 render flags (rule object-xbox-alpha/2, default.xbe 0x00077EA0):
    ///     one texture of entries at a' 254, 100 and 20 under a mesh whose flags carry 0x08 draws ADDITIVE with tRNS
    ///     min(255, 2 a') = 255, 200, 40 (SRC_ALPHA / ONE over twice the stored alpha, normal.xpu's x 2); under flags 0 it
    ///     draws MASK with tRNS 255, 255, 0 (a' 20 gives 40, not above ALPHA_REF 0x40); a texture whose texels all keep (a'
    ///     254, 100, 33) draws OPAQUE without a tRNS. The derivation's reason names the rule. Under flags 0x10 (reflect.xpu,
    ///     the environment class, no 0x88) the texture with a' 20 draws OPAQUE without a tRNS: reflect.xpu's alpha output is
    ///     not read, so no alpha test is drawn (Unverified), and the reason says so.
    ///     ⛔ Controls: a' 32, whose 2 a' is exactly 0x40, is discarded and a' 33 kept (GREATER, not GEQUAL); flag 0x80
    ///     alone also selects the additive draw, and 0x18 (0x10 with 0x08) stays additive; the PS2 look (rule /1) decides
    ///     the same Translucent texture BLEND (its read-back alpha is graded); the same texture under flags 0 draws MASK,
    ///     which testing normal.xpu's alpha on the environment mesh would give.
    /// </summary>
    [Fact]
    public void ObjectTexture_DrawsByTheXboxRenderFlags()
    {
        var additiveCodec = new Spy();
        var maskCodec = new Spy();
        var opaqueCodec = new Spy();
        var environmentCodec = new Spy();

        var additive = Bind(additiveCodec, ObjectTexture(0x4014, 254, 100, 20), 0x08);
        var mask = Bind(maskCodec, ObjectTexture(0x4014, 254, 100, 20), 0);
        var opaque = Bind(opaqueCodec, ObjectTexture(0x4014, 254, 100, 33), 0);
        var environment = Bind(environmentCodec, ObjectTexture(0x4014, 254, 100, 20), 0x10);

        Assert.Equal(BosObjectAlphaMode.Additive, additive.Alpha!.Mode);
        byte[] additiveAlphas = [255, 200, 40];
        Assert.Equal(additiveAlphas, additiveCodec.Indexed[0].Transparency[..3]);
        Assert.Contains(BosLevelSceneFormat.ObjectXboxAlphaRuleId, additive.Image!.Source!.Derivation!.Reason!,
            StringComparison.Ordinal);
        Assert.Equal(BosObjectAlphaMode.Mask, mask.Alpha!.Mode);
        byte[] maskAlphas = [255, 255, 0];
        Assert.Equal(maskAlphas, maskCodec.Indexed[0].Transparency[..3]);
        Assert.Equal(BosObjectAlphaMode.Opaque, opaque.Alpha!.Mode);
        Assert.Empty(opaqueCodec.Indexed[0].Transparency);
        Assert.Equal(BosObjectAlphaMode.Opaque, environment.Alpha!.Mode);
        Assert.Empty(environmentCodec.Indexed[0].Transparency);
        Assert.Contains("an environment-mapped mesh drawn opaque without the 0x40 test",
            environment.Image!.Source!.Derivation!.Reason!, StringComparison.Ordinal);

        // ⛔ Controls: the test's boundary, flags 0x80 and 0x18, the PS2 look of the same texture, and the same texture
        // under flags 0 (the alpha test the environment mesh does not draw).
        Assert.False(BosObjectAlpha.XboxKeeps(32));
        Assert.True(BosObjectAlpha.XboxKeeps(33));
        Assert.Equal(BosObjectAlphaMode.Additive, BosObjectAlpha.XboxDecide(0x80, 0));
        Assert.Equal(BosObjectAlphaMode.Additive, BosObjectAlpha.XboxDecide(0x18, 1));
        Assert.Equal(BosObjectAlphaMode.Blend,
            BosObjectAlpha.Decide(BosObjectAlphaClass.Translucent, false, mask.Alpha.Counts));
        Assert.Equal(1, environment.Alpha.XboxDiscarded);
        Assert.Equal(BosObjectAlphaMode.Mask, BosObjectAlpha.XboxDecide(0, environment.Alpha.XboxDiscarded!.Value));
    }

    /// <summary>
    ///     ⚑ The Xbox notes and rules say the boost is applied: the saturation note counts the three images it reaches and
    ///     names rule /2, whose text states the arithmetic, the two loops and the opt-out; the object textures rule and the
    ///     textures admission rule name it too. ⛔ Control: the PS2 level raises no saturation note and its world images
    ///     state no boost.
    /// </summary>
    [Fact]
    public void Diagnostics_AndRules_StateTheBoostAppliedOnTheXboxOnly()
    {
        var document = Read(Fixture.Files(), Fixture.DataFilePath).Document;

        var note = Diagnostic(document, BosLevelSceneDiagnostics.Saturation);
        Assert.StartsWith("3 of 3 image(s): Xbox saturation boost 1.3, before vertex color and alpha processing. " +
                          "Source palette rows retain stored colors.",
            note, StringComparison.Ordinal);
        Assert.Equal("bmt.bos.level.xbox-saturation/2", BosLevelSceneFormat.XboxSaturationRuleId);
        var rule = Assert.Single(BosLevelSceneFormat.Metadata.AdmissionRules,
            static candidate => candidate.Id == BosLevelSceneFormat.XboxSaturationRuleId);
        Assert.StartsWith("applied:", rule.Handling, StringComparison.Ordinal);
        Assert.Contains("0x0008486B..0x0008494E", rule.Handling, StringComparison.Ordinal);
        Assert.Contains("0x00085083", rule.Handling, StringComparison.Ordinal);
        Assert.Contains(BosLevelSceneFormat.XboxSaturationRuleId, BosLevelSceneFormat.ObjectTextureRule,
            StringComparison.Ordinal);

        // ⛔ Control: the PS2 level.
        var ps2 = Read(BosLevelSceneFixture.Files()).Document;
        Assert.DoesNotContain(ps2.Diagnostics, static row => row.Code == BosLevelSceneDiagnostics.Saturation);
        Assert.All(ps2.Images.Select(static image => image.Source!.Derivation)
                .Where(static derivation => derivation?.Recipe == BosLevelSceneTextures.DecodeRecipe),
            static derivation => Assert.DoesNotContain("saturation", derivation!.DetailsJson!, StringComparison.Ordinal));
    }

    /// <summary>
    ///     ⚑ The level and object mesh documents declare one inch a unit, Assumed (the owner's 2026-10-14 decision), with
    ///     evidence for both readings the data allow: the sizes at the inch, the gravity's 1 g at the half inch. The frame
    ///     note states it. ⛔ Control: the half inch, 0.0127, is not the declared factor, and the factor is not the old
    ///     factor-one fallback.
    /// </summary>
    [Fact]
    public void Units_AreTheAssumedInchWithTheEvidenceForBothReadings()
    {
        var document = Read(Fixture.Files(), Fixture.DataFilePath).Document;

        var units = Assert.IsType<SceneUnits>(document.Units);
        Assert.Same(BosLevelSceneUnits.Units, units);
        Assert.Equal(0.0254, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, units.Provenance);
        Assert.Contains("Assumed 1 inch", units.Evidence!, StringComparison.Ordinal);
        Assert.Contains("10 of 10 size checks", units.Evidence!, StringComparison.Ordinal);
        Assert.Contains("32.1522 ft/s^2 x 24", units.Evidence!, StringComparison.Ordinal);
        Assert.Contains("1 g there and 2 g at the inch", units.Evidence!, StringComparison.Ordinal);
        Assert.Equal(units.MetersPerUnit, BosMeshModelFormat.Units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, BosMeshModelFormat.Units.Provenance);
        Assert.Contains("scene scale 0.0254 m/unit.", Diagnostic(document, BosLevelSceneDiagnostics.Frame),
            StringComparison.Ordinal);

        // ⛔ Controls: the half inch and the old fallback.
        Assert.NotEqual(0.0127, units.MetersPerUnit);
        Assert.NotEqual(1.0, units.MetersPerUnit);
    }

    /// <summary>The source of the image the first material of a node's primitive binds.</summary>
    private static SceneImageSource ImageOf(ModelDocument document, string node)
    {
        var mesh = document.Meshes[Node(document, node).MeshIndex!.Value];
        var material = document.Materials[mesh.Primitives[0].MaterialIndex!.Value];
        return document.Images[material.Texture!.Value.ImageIndex].Source!;
    }

    /// <summary>
    ///     Binds one Xbox object texture (tag 0x12345678, no additive-only texture) under a blended 0x01 mesh with the given
    ///     render flags.
    /// </summary>
    private static BosLevelSceneObjectTexture Bind(Spy codec, byte[] section, int meshFlags = 0)
    {
        var textures = new BosLevelSceneObjectTextures(BosPlatform.Xbox, ModelReadPurpose.Conversion, codec, 0,
            TestContext.Current.CancellationToken);
        var context = new BosLevelSceneObjectAlphaContext
        {
            Class = BosObjectAlphaClass.Translucent,
            ClassSource = BosLevelSceneObjectAlphaContext.XboxFlagsClassSource,
            MeshFlags = meshFlags,
            Unblended = false
        };
        return textures.Bind(0x12345678, section, new BosLevelSceneObjectSource("test.clp", "#12345678", 0, null),
            context);
    }

    /// <summary>
    ///     A 2 x 2 Xbox P8 texture (BosXboxTexture's layout: u16 width and height, u32 flags, u32 data offset 0x38, the
    ///     1,024-byte RGBA palette, the indices 0, 1, 2, 0): entry 0 (10, 20, 30) at a' 254, entry 1 (200, 100, 50) at a'
    ///     128, entry 2 (0, 1, 13) at a' 0, every other entry zero.
    /// </summary>
    private static byte[] ObjectTexture(uint flags)
    {
        return ObjectTexture(flags, 254, 128, 0);
    }

    /// <summary>The same 2 x 2 texture with the three used entries' stored alpha a' given.</summary>
    private static byte[] ObjectTexture(uint flags, int alpha0, int alpha1, int alpha2)
    {
        var bytes = new byte[BosXboxTexture.StandardDataOffset + BosXboxTexture.PaletteLength + 4];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), BosXboxTexture.StandardDataOffset);
        var palette = bytes.AsSpan(BosXboxTexture.StandardDataOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(palette, Pack(10, 20, 30, alpha0));
        BinaryPrimitives.WriteUInt32LittleEndian(palette[4..], Pack(200, 100, 50, alpha1));
        BinaryPrimitives.WriteUInt32LittleEndian(palette[8..], Pack(0, 1, 13, alpha2));
        var indices = bytes.AsSpan(BosXboxTexture.StandardDataOffset + BosXboxTexture.PaletteLength);
        indices[1] = 1;
        indices[2] = 2;
        return bytes;
    }

    /// <summary>A packed palette entry, R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24.</summary>
    private static uint Pack(int r, int g, int b, int a)
    {
        return (uint)r | ((uint)g << 8) | ((uint)b << 16) | ((uint)a << 24);
    }

    /// <summary>Channel <paramref name="channel" /> (0 R, 1 G, 2 B) of a packed entry.</summary>
    private static int Channel(uint packed, int channel)
    {
        return (int)((packed >> (8 * channel)) & 0xFF);
    }

    /// <summary>TFX MODULATE written out: min(255, (texel x vertex) &gt;&gt; 7).</summary>
    private static int Modulate(int texel, int vertex)
    {
        return Math.Min(255, (texel * vertex) >> 7);
    }

    /// <summary>Entry <paramref name="index" /> of PLTE bytes as (R, G, B).</summary>
    private static (int R, int G, int B) Entry(byte[] rgb, int index)
    {
        return (rgb[3 * index], rgb[3 * index + 1], rgb[3 * index + 2]);
    }

    /// <summary>How many entries of two PLTE byte arrays differ.</summary>
    private static int Differing(byte[] left, byte[] right)
    {
        var count = 0;
        for (var i = 0; i < left.Length; i += 3)
        {
            if (left[i] != right[i] || left[i + 1] != right[i + 1] || left[i + 2] != right[i + 2])
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    ///     The production codec, recording each decoded world texture and each indexed PNG's size, PLTE and tRNS in call
    ///     order.
    /// </summary>
    private sealed class Spy : IBosLevelSceneTextureCodec
    {
        public List<BosWorldTextureImage> WorldImages { get; } = [];

        public List<IndexedCall> Indexed { get; } = [];

        public bool TryDecodeWorldTexture(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor,
            out BosWorldTextureImage image, out string error)
        {
            var decoded = BosLevelSceneTextureCodec.Instance.TryDecodeWorldTexture(chunk, descriptor, out image, out error);
            if (decoded)
            {
                WorldImages.Add(image);
            }

            return decoded;
        }

        public bool TryDecodeTexture(byte[] section, string name, out BosTexture texture, out string error)
        {
            return BosLevelSceneTextureCodec.Instance.TryDecodeTexture(section, name, out texture, out error);
        }

        public bool TryDecodeXboxTexture(byte[] section, string name, out BosXboxTexture texture, out string error)
        {
            return BosLevelSceneTextureCodec.Instance.TryDecodeXboxTexture(section, name, out texture, out error);
        }

        public byte[] EncodeIndexedPng(int width, int height, byte[] indices, byte[] paletteRgb, byte[] transparency)
        {
            Indexed.Add(new IndexedCall(width, height, paletteRgb, transparency));
            return BosLevelSceneTextureCodec.Instance.EncodeIndexedPng(width, height, indices, paletteRgb, transparency);
        }

        public byte[] EncodeTruecolorPng(int width, int height, byte[] pixels, bool alpha)
        {
            return BosLevelSceneTextureCodec.Instance.EncodeTruecolorPng(width, height, pixels, alpha);
        }
    }

    /// <summary>One indexed PNG the reader wrote.</summary>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    /// <param name="Rgb">The PLTE bytes.</param>
    /// <param name="Transparency">The tRNS bytes (empty for none).</param>
    private sealed record IndexedCall(int Width, int Height, byte[] Rgb, byte[] Transparency);
}
