using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Alpha = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneAlphaFixture;
using XboxFixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneXboxFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S10 alpha rules in the scene reader (V-ALPHA 2026-10-12) on the synthetic level of
///     <see cref="BosLevelSceneAlphaFixture" />: the cutout's MASK material and coverage tRNS, the plain element's darkened
///     palette, the flag-0x10 element's environment primitive and its darkening primitive, the level's Af from its record
///     or its start-up script, the Xbox alpha read back, and the native rows and diagnostics that state them. Each expected
///     value is computed here from the GS arithmetic over the fixture's palette, never read back from the code under test,
///     and each rule is checked against the rival reading it rules out. Since slice S11 every color is first modulated by the
///     element's vertex color (min(255, (Ct x Cf) >> 7)): the fixture places no light, so Cf is min(255, B + A) on every
///     vertex, B the record's (40, 40, 60) (DOCKS_3's start-up (90, 90, 130)) and A BosLevelFixture's +0xC0 pattern
///     (0x80, 0x81, 0x82).
/// </summary>
public sealed class BosLevelSceneAlphaTests
{
    /// <summary>The order the conversion read encodes its PNGs: the three elements' images, then the darkening image.</summary>
    private const int PlainCall = 0;

    private const int CutoutCall = 1;

    private const int EnvironmentCall = 2;

    private const int DarkenedCall = 3;

    /// <summary>The split flag-0x10 element's primitives, in order.</summary>
    private static readonly string[] SplitPrimitives = ["element:2", "element:2" + BosLevelSceneTextures.DarkeningSuffix];

    /// <summary>The vertex color under the record: min(255, B + A) = (40 + 0x80, 40 + 0x81, 60 + 0x82).</summary>
    private static readonly int[] RecordCf = [Math.Min(255, 40 + 0x80), Math.Min(255, 40 + 0x81), Math.Min(255, 60 + 0x82)];

    /// <summary>The vertex color under DOCKS_3's start-up state: (90 + 0x80, 90 + 0x81, min(255, 130 + 0x82)).</summary>
    private static readonly int[] DocksCf = [Math.Min(255, 90 + 0x80), Math.Min(255, 90 + 0x81), Math.Min(255, 130 + 0x82)];

    /// <summary>The neutral vertex color 0x80: S10's lowering, before the vertex color.</summary>
    private static readonly int[] Neutral = [0x80, 0x80, 0x80];

    /// <summary>
    ///     ⚑ The plain element draws OPAQUE through a PNG whose PLTE is every logical entry modulated by the vertex color and
    ///     darkened at Af 0x64: entry i holds stored entry s (bits 3 and 4 swapped), (s, 255 - s, s ^ 0x5A) at alpha
    ///     min(s, 0x80); each channel m = min(255, (c x Cf) >> 7) becomes m + floor(-m x ((At x 0x64) >> 7) / 128); no tRNS;
    ///     the source and PNG declare Opaque; no light reaches the fixture, so every image is an indexed palette bake.
    ///     ⛔ Control: S10's lowering without the vertex color (the neutral 0x80) is another palette.
    /// </summary>
    [Fact]
    public void Plain_DrawsOpaqueWithEveryPaletteEntryDarkened()
    {
        var codec = new PaletteSpy();
        var document = Read(Alpha.Files(), Alpha.DataFilePath, codec: codec).Document;

        var material = MaterialOf(document, "element:0");
        Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
        var image = document.Images[material.Texture!.Value.ImageIndex].Source!;
        Assert.Equal(SceneAlphaMeaning.Opaque, image.Descriptor.AlphaMeaning);
        Assert.Equal(SceneAlphaMeaning.Opaque, image.Derivation!.Descriptor!.AlphaMeaning);
        Assert.Equal(4, codec.Calls.Count);
        Assert.Equal(0, codec.TruecolorCalls);
        var call = codec.Calls[PlainCall];
        Assert.Equal(ExpectedDarkened(Alpha.RecordAlpha, RecordCf), call.Rgb);
        Assert.Empty(call.Transparency);

        // ⛔ Control: S10's palette, before the vertex color.
        Assert.NotEqual(ExpectedDarkened(Alpha.RecordAlpha, Neutral), call.Rgb);
    }

    /// <summary>
    ///     ⚑ The cutout draws with a MASK material, cutoff 0.5, through a PNG whose PLTE is the colors the vertex color
    ///     modulated and whose tRNS
    ///     is 255 where (At x 0x64) >> 7 is below 0x2F and 0 elsewhere: entries of stored alpha 0..60 kept, 61 and above
    ///     holes; the source and PNG declare Coverage.
    ///     ⛔ Control: the rival GEQUAL reading keeps exactly the other entries; the raw alpha passed through would be 60 at
    ///     the kept boundary entry, not 255.
    /// </summary>
    [Fact]
    public void Cutout_DrawsMaskedOverACoverageTransparency()
    {
        var codec = new PaletteSpy();
        var document = Read(Alpha.Files(), Alpha.DataFilePath, codec: codec).Document;

        var material = MaterialOf(document, "element:1");
        Assert.Equal(SceneAlphaMode.Mask, material.AlphaMode);
        Assert.Equal(0.5f, material.AlphaCutoff);
        var image = document.Images[material.Texture!.Value.ImageIndex].Source!;
        Assert.Equal(SceneAlphaMeaning.Coverage, image.Descriptor.AlphaMeaning);
        Assert.Equal(SceneAlphaMeaning.Coverage, image.Derivation!.Descriptor!.AlphaMeaning);
        var call = codec.Calls[CutoutCall];
        Assert.Equal(ExpectedModulated(RecordCf), call.Rgb);
        var expected = ExpectedCoverage(Alpha.RecordAlpha);
        Assert.Equal(expected, call.Transparency);
        Assert.Equal(61, expected.Count(static value => value == 255));
        Assert.Equal(255, call.Transparency[60]);
        Assert.Equal(0, call.Transparency[61]);

        // ⛔ Control: GEQUAL keeps the complement; the raw alpha at the boundary.
        Assert.All(Enumerable.Range(0, 256), i => Assert.NotEqual(
            ((Alpha.StoredAlpha(Swap34(i)) * Alpha.RecordAlpha) >> 7) >= 0x2F, call.Transparency[i] == 255));
        Assert.NotEqual(Alpha.StoredAlpha(Swap34(60)), call.Transparency[60]);
    }

    /// <summary>
    ///     ⚑ DOCKS_3's start script sets Af = 0x80 over its record's 0x64: the same texture under the long name DOCKS_3
    ///     discards the boundary entry (stored alpha 60, (60 x 0x80) >> 7 = 60) that the record's Af keeps ((60 x 0x64) >> 7
    ///     = 46), keeps 47 entries instead of 61, and darkens at 0x80 the plain palette its start-up color (90, 90, 130)
    ///     modulates. The alpha row names the source and the first-visit start-up state the script writes, (90, 90, 130,
    ///     0x80) (V-LIGHT's start state for DCKS_3).
    ///     ⛔ Control: the ordinary long name with the same record keeps the record's 0x64 and its start state is the record.
    /// </summary>
    [Fact]
    public void Af_IsTheStartScriptsWhereTheVerifierReadOne()
    {
        var codec = new PaletteSpy();
        var document = Read(Alpha.Files(Alpha.OverrideName), Alpha.DataFilePath, codec: codec).Document;

        Assert.Equal(0, codec.Calls[CutoutCall].Transparency[60]);
        Assert.Equal(ExpectedCoverage(0x80), codec.Calls[CutoutCall].Transparency);
        Assert.Equal(47, codec.Calls[CutoutCall].Transparency.Count(static value => value == 255));
        Assert.Equal(ExpectedDarkened(0x80, DocksCf), codec.Calls[PlainCall].Rgb);
        var ambient = Row(document, BosLevelSceneNativeState.AlphaKind)["ambient"]!;
        Assert.Equal(0x80, ambient["alpha"]!.GetValue<int>());
        Assert.Equal("StartScript", ambient["source"]!.GetValue<string>());
        Assert.Equal(Alpha.OverrideName, ambient["script"]!["longName"]!.GetValue<string>());
        Assert.Equal([90, 90, 130, 0x80], Bytes(ambient["start"]!));
        Assert.Contains("site 0x1D25C", ambient["script"]!["sites"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("Af 0x80 (record +0xD0..+0xD3 = 40, 40, 60, 0x64; start-up state 90, 90, 130, 0x80)",
            Diagnostic(document, BosLevelSceneDiagnostics.Alpha), StringComparison.Ordinal);

        // ⛔ Control: the ordinary name.
        var ordinary = Row(Read(Alpha.Files(), Alpha.DataFilePath).Document,
            BosLevelSceneNativeState.AlphaKind)["ambient"]!;
        Assert.Equal(0x64, ordinary["alpha"]!.GetValue<int>());
        Assert.Equal("Record", ordinary["source"]!.GetValue<string>());
        Assert.Equal([40, 40, 60, 0x64], Bytes(ordinary["start"]!));
    }

    /// <summary>A JSON array of small integers as an int array.</summary>
    private static int[] Bytes(JsonNode node)
    {
        return node.AsArray().Select(static value => value!.GetValue<int>()).ToArray();
    }

    /// <summary>
    ///     ⚑ The flag-0x10 element draws as two primitives: <c>element:2</c>, the program-72 quad (two triangles, four
    ///     vertices) on an OPAQUE material over the modulated colors, no tRNS; and <c>element:2/darkened</c>, the program-70
    ///     triangle after the FLUSH (one triangle, three vertices) on a second OPAQUE material over a second image
    ///     (<c>.../darkened</c>) whose PLTE is the plain darkening. The parts hold the whole arrays' triangles and vertices.
    ///     ⛔ Control: with the second DIRECT writing ALPHA_1 = 9 instead of 2, the batch is not a darkening batch: one
    ///     primitive of three triangles, no darkened image, and the state check reports the mismatch.
    /// </summary>
    [Fact]
    public void Environment_SplitsItsDarkeningBatchesIntoTheirOwnPrimitive()
    {
        var codec = new PaletteSpy();
        var document = Read(Alpha.Files(), Alpha.DataFilePath, codec: codec).Document;

        var mesh = document.Meshes[Node(document, "element:2").MeshIndex!.Value];
        Assert.Equal(SplitPrimitives, mesh.Primitives.Select(static primitive => primitive.Name));
        var (environment, darkened) = (mesh.Primitives[0], mesh.Primitives[1]);
        Assert.Equal((6, 4), (environment.Indices.Count, environment.Vertices.Count));
        Assert.Equal((3, 3), (darkened.Indices.Count, darkened.Vertices.Count));
        var environmentMaterial = document.Materials[environment.MaterialIndex!.Value];
        var darkenedMaterial = document.Materials[darkened.MaterialIndex!.Value];
        Assert.Equal((SceneAlphaMode.Opaque, SceneAlphaMode.Opaque),
            (environmentMaterial.AlphaMode, darkenedMaterial.AlphaMode));
        Assert.EndsWith(BosLevelSceneTextures.DarkeningSuffix,
            document.Images[darkenedMaterial.Texture!.Value.ImageIndex].Name, StringComparison.Ordinal);
        Assert.Equal(ExpectedModulated(RecordCf), codec.Calls[EnvironmentCall].Rgb);
        Assert.Empty(codec.Calls[EnvironmentCall].Transparency);
        Assert.Equal(ExpectedDarkened(Alpha.RecordAlpha, RecordCf), codec.Calls[DarkenedCall].Rgb);
        var split = Row(document, BosLevelSceneNativeState.AlphaKind)["darkening"]!;
        Assert.Equal((1, 1, 1L), (split["splitElements"]!.GetValue<int>(), split["splitBatches"]!.GetValue<int>(),
            split["splitTriangles"]!.GetValue<long>()));
        Assert.Contains("1 of them draw 1 batch(es) after a mid-packet FLUSH",
            Diagnostic(document, BosLevelSceneDiagnostics.Passes), StringComparison.Ordinal);

        // ⛔ Control: the second DIRECT writes ALPHA_1 = 9.
        var control = Read(Alpha.Files(darkeningAlpha1: 9), Alpha.DataFilePath).Document;
        var whole = Assert.Single(control.Meshes[Node(control, "element:2").MeshIndex!.Value].Primitives);
        Assert.Equal(9, whole.Indices.Count);
        Assert.DoesNotContain(control.Images, static image =>
            image.Name.EndsWith(BosLevelSceneTextures.DarkeningSuffix, StringComparison.Ordinal));
        Assert.Equal(1, Row(control, BosLevelSceneNativeState.AlphaKind)["stateCheck"]!["mismatches"]!.GetValue<int>());
    }

    /// <summary>
    ///     ⚑ The alpha row's texel totals over the covered texels (each logical index once per texture): the cutout keeps
    ///     the 61 entries below the boundary and discards 195; the plain element's darkening sum is the sum of
    ///     128 - min(128, As) over its 256 texels; one plain element changes. The class census counts one drawn and
    ///     textured element per class, and every drawn batch's stored state agrees with its class.
    ///     ⛔ Control: an inspection read decodes nothing, so its texel totals are null while its classes, materials and
    ///     palette-entry counts are the same.
    /// </summary>
    [Fact]
    public void AlphaRow_CountsTheTexelsAndTheClasses()
    {
        var document = Read(Alpha.Files(), Alpha.DataFilePath).Document;
        var row = Row(document, BosLevelSceneNativeState.AlphaKind);

        var texels = row["texels"]!;
        Assert.Equal((256L, 61L, 195L), (texels["cutoutCovered"]!.GetValue<long>(), texels["cutoutKept"]!.GetValue<long>(),
            texels["cutoutDiscarded"]!.GetValue<long>()));
        Assert.Equal(256L, texels["plainCovered"]!.GetValue<long>());
        Assert.Equal(ExpectedDarkeningSum(Alpha.RecordAlpha), texels["plainDarkening"]!.GetValue<long>());
        Assert.Equal((1, 0), (texels["plainChangedElements"]!.GetValue<int>(),
            texels["plainUnchangedElements"]!.GetValue<int>()));
        foreach (var name in new[] { "Plain", "Cutout", "Environment" })
        {
            Assert.Equal(1, row["classes"]![name]!["drawn"]!.GetValue<int>());
            Assert.Equal(1, row["classes"]![name]!["textured"]!.GetValue<int>());
        }

        Assert.Equal((4, 0), (row["stateCheck"]!["checkedBatches"]!.GetValue<int>(),
            row["stateCheck"]!["mismatches"]!.GetValue<int>()));
        var elements = Row(document, BosLevelSceneNativeState.AlphaElementsKind)["elements"]!.AsArray();
        Assert.Equal(254, elements[Alpha.PlainElement]![7]!.GetValue<int>());
        Assert.Equal(61, elements[Alpha.CutoutElement]![7]!.GetValue<int>());
        Assert.Equal(61L, elements[Alpha.CutoutElement]![9]!.GetValue<long>());

        // ⛔ Control: the inspection read.
        var inspection = Read(Alpha.Files(), Alpha.DataFilePath, ModelReadPurpose.Inspection).Document;
        Assert.Null(Row(inspection, BosLevelSceneNativeState.AlphaKind)["texels"]);
        Assert.Equal(document.Materials.Select(static m => (m.Name, m.AlphaMode)),
            inspection.Materials.Select(static m => (m.Name, m.AlphaMode)));
        var inspected = Row(inspection, BosLevelSceneNativeState.AlphaElementsKind)["elements"]!.AsArray();
        Assert.Equal(61, inspected[Alpha.CutoutElement]![7]!.GetValue<int>());
        Assert.Null(inspected[Alpha.CutoutElement]![8]);
    }

    /// <summary>
    ///     ⚑ The diagnostics state the rules: the alpha note (Af and its source, each class's lowering, the texel totals),
    ///     the passes note (the environment reflection not reproduced, the split) and, since slice S11, the vertex lighting
    ///     note naming B (the record's here: no script names the level), the record's vertex color and the
    ///     static first-visit rendering state.
    /// </summary>
    [Fact]
    public void Diagnostics_StateTheRulesAndTheAssumptions()
    {
        var document = Read(Alpha.Files(), Alpha.DataFilePath).Document;

        var alpha = Diagnostic(document, BosLevelSceneDiagnostics.Alpha);
        Assert.StartsWith("Af 0x64 (record +0xD0..+0xD3 = 40, 40, 60, 0x64): the record's +0xD3", alpha,
            StringComparison.Ordinal);
        Assert.Contains("the cutouts keep 61 of 256 covered texels and discard 195", alpha, StringComparison.Ordinal);
        Assert.Contains("is not reproduced", Diagnostic(document, BosLevelSceneDiagnostics.Passes),
            StringComparison.Ordinal);
        var lighting = Diagnostic(document, BosLevelSceneDiagnostics.Lighting);
        Assert.StartsWith("Vertex lighting:", lighting,
            StringComparison.Ordinal);
        Assert.Contains("vertex color is (40, 40, 60)", lighting, StringComparison.Ordinal);
        Assert.Contains("B = (40, 40, 60, 0x64)", lighting, StringComparison.Ordinal);
        Assert.Contains("Static first-visit lighting", lighting, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ Xbox: the palette stores a' = 2a - 1 and the bake reads it back, so the S5 fixture's alpha 0xFE is a = 127 and,
    ///     at a record Af of 0x80, every plain entry's modulated m = min(255, (c x Cf) >> 7) becomes m + floor(-m x 127 / 128)
    ///     (255 becomes 1, not 0), c being the entry the loader's saturation boost made (<see cref="BosXboxTexture" />, its
    ///     arithmetic pinned to the executable's own output by BosXboxTextureTests; the ordering near misses are
    ///     BosLevelSceneXboxBoostTests'); the record sets B to (168, 169, 190) and A to 0, so the Xbox chain's Cf (B) is the
    ///     PS2 chain's (B + A) and the alpha rule alone is under test; the Xbox lighting note states that the world alpha
    ///     follows the PS2 rules.
    ///     ⛔ Control: the raw a' (254) as the PS2 alpha darkens every entry to 0.
    /// </summary>
    [Fact]
    public void Xbox_ReadsTheStoredAlphaBackBeforeTheRule()
    {
        var codec = new PaletteSpy();
        var files = XboxFixture.Files();
        files[XboxFixture.DataFilePath] = BosLevelFixture.DataFile(BosLevelFixture.Record(
            BosLevelSceneAlphaFixture.LevelRecord(XboxFixture.LongName, 0x80, (168, 169, 190), (0, 0, 0))));
        var document = Read(files, XboxFixture.DataFilePath, codec: codec).Document;

        var expected = new byte[768];
        for (var i = 0; i < 256; i++)
        {
            var boosted = BosXboxTexture.BoostPaletteEntry(
                (uint)i | ((uint)(255 - i) << 8) | ((uint)(i ^ 0x5A) << 16) | (0xFEu << 24));
            int[] channels = [(int)(boosted & 0xFF), (int)((boosted >> 8) & 0xFF), (int)((boosted >> 16) & 0xFF)];
            for (var c = 0; c < 3; c++)
            {
                var modulated = Math.Min(255, (channels[c] * RecordCf[c]) >> 7);
                expected[3 * i + c] = (byte)Math.Max(0, modulated + (int)Math.Floor(-modulated * 127 / 128.0));
            }
        }

        Assert.Equal(expected, codec.Calls[0].Rgb);
        Assert.Equal(1, codec.Calls[0].Rgb[3 * 255]);
        Assert.Contains(BosLevelSceneDiagnostics.XboxWorldAlphaNote,
            Diagnostic(document, BosLevelSceneDiagnostics.Lighting), StringComparison.Ordinal);

        // ⛔ Control: the raw a' (As 254) darkens every channel below 0, so a raw bake would hold no non-zero byte.
        Assert.Equal(0, Math.Max(0, 1 + (int)Math.Floor(-254 / 128.0)));
        Assert.Contains(codec.Calls[0].Rgb, static value => value > 0);
    }

    /// <summary>The material of the node's first primitive.</summary>
    private static SceneMaterial MaterialOf(ModelDocument document, string node)
    {
        var mesh = document.Meshes[Node(document, node).MeshIndex!.Value];
        return document.Materials[mesh.Primitives[0].MaterialIndex!.Value];
    }

    /// <summary>The logical entry i's stored position: bits 3 and 4 swapped (GS CSM1).</summary>
    private static int Swap34(int index)
    {
        return (index & ~0x18) | ((index & 0x08) << 1) | ((index & 0x10) >> 1);
    }

    /// <summary>The fixture palette's stored RGB in logical order.</summary>
    private static byte[] ExpectedStored()
    {
        var rgb = new byte[768];
        for (var i = 0; i < 256; i++)
        {
            var s = Swap34(i);
            rgb[3 * i] = (byte)s;
            rgb[3 * i + 1] = (byte)(255 - s);
            rgb[3 * i + 2] = (byte)(s ^ 0x5A);
        }

        return rgb;
    }

    /// <summary>The fixture palette modulated by a vertex color: min(255, (c x Cf) >> 7) per channel.</summary>
    private static byte[] ExpectedModulated(int[] cf)
    {
        var stored = ExpectedStored();
        var rgb = new byte[768];
        for (var i = 0; i < 768; i++)
        {
            rgb[i] = (byte)Math.Min(255, (stored[i] * cf[i % 3]) >> 7);
        }

        return rgb;
    }

    /// <summary>
    ///     The fixture palette modulated by <paramref name="cf" /> and darkened at <paramref name="af" />: m + floor(-m x As
    ///     / 128), As = (At x Af) >> 7.
    /// </summary>
    private static byte[] ExpectedDarkened(int af, int[] cf)
    {
        var stored = ExpectedModulated(cf);
        var rgb = new byte[768];
        for (var i = 0; i < 256; i++)
        {
            var texel = Math.Min(255, (Alpha.StoredAlpha(Swap34(i)) * af) >> 7);
            for (var c = 0; c < 3; c++)
            {
                var channel = stored[3 * i + c];
                rgb[3 * i + c] = (byte)Math.Max(0, channel + (int)Math.Floor(-channel * texel / 128.0));
            }
        }

        return rgb;
    }

    /// <summary>The fixture palette's coverage at <paramref name="af" />: 255 where (At x Af) >> 7 is below 0x2F.</summary>
    private static byte[] ExpectedCoverage(int af)
    {
        var coverage = new byte[256];
        for (var i = 0; i < 256; i++)
        {
            coverage[i] = ((Alpha.StoredAlpha(Swap34(i)) * af) >> 7) < 0x2F ? (byte)255 : (byte)0;
        }

        return coverage;
    }

    /// <summary>The sum of 128 - min(128, As) over the 256 logical entries (each texel of the texture once).</summary>
    private static long ExpectedDarkeningSum(int af)
    {
        long sum = 0;
        for (var i = 0; i < 256; i++)
        {
            sum += 128 - Math.Min(128, (Alpha.StoredAlpha(Swap34(i)) * af) >> 7);
        }

        return sum;
    }

    /// <summary>The production codec, recording each indexed PNG's PLTE and tRNS in call order and counting truecolor PNGs.</summary>
    private sealed class PaletteSpy : IBosLevelSceneTextureCodec
    {
        public List<(byte[] Rgb, byte[] Transparency)> Calls { get; } = [];

        public int TruecolorCalls { get; private set; }

        public bool TryDecodeWorldTexture(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor,
            out BosWorldTextureImage image, out string error)
        {
            return BosLevelSceneTextureCodec.Instance.TryDecodeWorldTexture(chunk, descriptor, out image, out error);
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
            Calls.Add((paletteRgb, transparency));
            return BosLevelSceneTextureCodec.Instance.EncodeIndexedPng(width, height, indices, paletteRgb, transparency);
        }

        public byte[] EncodeTruecolorPng(int width, int height, byte[] pixels, bool alpha)
        {
            TruecolorCalls++;
            return BosLevelSceneTextureCodec.Instance.EncodeTruecolorPng(width, height, pixels, alpha);
        }
    }
}
