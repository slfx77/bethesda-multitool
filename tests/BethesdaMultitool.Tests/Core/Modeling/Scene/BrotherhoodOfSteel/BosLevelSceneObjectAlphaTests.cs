using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Objects = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneObjectFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Synthetic checks of the placed objects' texture alpha (OBJ-ALPHA, <see cref="BosLevelSceneFormat.ObjectAlphaRuleId" />)
///     on <see cref="BosLevelSceneObjectFixture" /> with the crate's mesh, texture and record flags chosen per case: the
///     material's mode, the PNG's tRNS (read out of the PNG bytes), the declared alpha meanings, the documents row and the
///     diagnostics, each class against its rival. The crate texture is built here from the spec (a 16 x 16 PSMT8
///     <c>.tex</c>, TFX 3) with its CLUT entries' alphas and the number of uploaded index bytes naming each entry.
/// </summary>
public sealed class BosLevelSceneObjectAlphaTests
{
    private const ulong Translucent = 0x01;

    private const ulong Environment = 0x0000_0080_0000_0009;

    private const ulong FixedAdditive = 0x0000_0050_0000_0029;

    private const ulong Additive = 0x48;

    private const int Blended = 0x15C;

    private const int Unblended = 0x11C;

    /// <summary>
    ///     ALPHA_1 0x01 with every texel at At 1 (an opaque body): OPAQUE, no tRNS, the source and the PNG declaring Opaque,
    ///     the documents row naming the class, the mode, the rule and the 256 low texels. ⛔ Rival, the old scaled branch:
    ///     At 1 would be alpha 2, the body about 1% visible.
    /// </summary>
    [Fact]
    public void Translucent_AnOpaqueBody_DrawsOpaqueWithoutATrns()
    {
        var document = Read(Objects.Files(crateMesh: Objects.CrateMesh(Translucent, Blended),
            crateTexture: CrateTexture((1, 256)))).Document;

        var (material, source) = Crate(document);
        Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
        Assert.Empty(Trns(source));
        Assert.Equal(SceneAlphaMeaning.Opaque, source.Descriptor.AlphaMeaning);
        Assert.Equal(SceneAlphaMeaning.Opaque, source.Derivation!.Descriptor!.AlphaMeaning);
        var row = CrateRow(document);
        Assert.Equal("Translucent", row("alphaClass")!.GetValue<string>());
        Assert.Equal("Opaque", row("alphaMode")!.GetValue<string>());
        Assert.Equal(BosLevelSceneFormat.ObjectAlphaRuleId, row("alphaRule")!.GetValue<string>());
        Assert.Equal(256, row("alphaLow")!.GetValue<int>());
        Assert.Equal("0x0000000000000001", row("alpha1")!.GetValue<string>());
        Assert.Equal(2, BosTexture.ScaleAlpha(1));
    }

    /// <summary>
    ///     0x01 with At 1 and 0x80 texels only (a character's card filler): MASK with cutoff 0.5 over a coverage tRNS, 255 for
    ///     entry 0 (At 1) and 0 for entry 1 (0x80), the source and the PNG declaring Coverage. ⛔ Rival, GEQUAL 0x7F: it would
    ///     keep entry 1 and cut entry 0, the exact complement.
    /// </summary>
    [Fact]
    public void Translucent_CutCards_DrawMaskOverACoverageTrns()
    {
        var document = Read(Objects.Files(crateMesh: Objects.CrateMesh(Translucent, Blended),
            crateTexture: CrateTexture((1, 200), (0x80, 56)))).Document;

        var (material, source) = Crate(document);
        Assert.Equal(SceneAlphaMode.Mask, material.AlphaMode);
        Assert.Equal(0.5f, material.AlphaCutoff);
        var trns = Trns(source);
        byte[] coverage = [255, 0];
        Assert.Equal(coverage, trns[..2]);
        Assert.Equal(SceneAlphaMeaning.Coverage, source.Descriptor.AlphaMeaning);
        Assert.Equal(SceneAlphaMeaning.Coverage, source.Derivation!.Descriptor!.AlphaMeaning);
        Assert.Equal(56, CrateRow(document)("alphaHoles")!.GetValue<int>());

        // GEQUAL keeps At >= 0x7F: entry 0 (At 1) cut, entry 1 (0x80) kept.
        byte[] greaterOrEqual = [0, 255];
        Assert.NotEqual(greaterOrEqual, trns[..2]);
    }

    /// <summary>
    ///     0x01 with a graded texel and blending on (PRIM 0x15C): BLEND over a straight tRNS, 1 - At / 128: entry 0 (At 1)
    ///     255, entry 1 (0x20) 191, entry 2 (0x80) 0. ⛔ Rival, normal polarity a x 255 / 128: 2, 64, 255.
    /// </summary>
    [Fact]
    public void Translucent_Graded_DrawsBlendOverOneMinusAt()
    {
        var document = Read(Objects.Files(crateMesh: Objects.CrateMesh(Translucent, Blended),
            crateTexture: CrateTexture((1, 128), (0x20, 64), (0x80, 64)))).Document;

        var (material, source) = Crate(document);
        Assert.Equal(SceneAlphaMode.Blend, material.AlphaMode);
        var trns = Trns(source);
        byte[] transparency = [255, 191, 0];
        byte[] normal = [BosTexture.ScaleAlpha(1), BosTexture.ScaleAlpha(0x20), BosTexture.ScaleAlpha(0x80)];
        Assert.Equal(transparency, trns[..3]);
        Assert.Equal(SceneAlphaMeaning.Straight, source.Descriptor.AlphaMeaning);
        Assert.NotEqual(normal, trns[..3]);
    }

    /// <summary>
    ///     The same texture under a mesh whose batch draws PRIM 0x11C (blending off: the hardwood, apple and Chain-Link Gate
    ///     batches): MASK, the graded entry solid (255) and the hole cut; the row says unblended with one unblended context-1
    ///     tag. ⛔ Control: the PRIM 0x15C case above draws BLEND.
    /// </summary>
    [Fact]
    public void Translucent_BlendingOff_DrawsMask()
    {
        var document = Read(Objects.Files(crateMesh: Objects.CrateMesh(Translucent, Unblended),
            crateTexture: CrateTexture((1, 128), (0x20, 64), (0x80, 64)))).Document;

        var (material, source) = Crate(document);
        Assert.Equal(SceneAlphaMode.Mask, material.AlphaMode);
        var trns = Trns(source);
        byte[] coverage = [255, 255, 0];
        Assert.Equal(coverage, trns[..3]);
        var row = CrateRow(document);
        Assert.True(row("unblended")!.GetValue<bool>());
        Assert.Equal((0, 1), (row("blendedTags")!.GetValue<int>(), row("unblendedTags")!.GetValue<int>()));
    }

    /// <summary>
    ///     ALPHA_1 0x09 (the environment pass's weight) with graded texels and no hole: OPAQUE, no tRNS, the colors as stored,
    ///     the row stating what the alpha means. With a hole: MASK. ⛔ Rival, the 0x01 rule on the graded texture: BLEND.
    /// </summary>
    [Fact]
    public void Environment_DrawsOpaqueUnlessAHoleIsCut()
    {
        var graded = Read(Objects.Files(crateMesh: Objects.CrateMesh(Environment, Blended),
            crateTexture: CrateTexture((1, 100), (0x40, 156)))).Document;
        var holed = Read(Objects.Files(crateMesh: Objects.CrateMesh(Environment, Blended),
            crateTexture: CrateTexture((1, 100), (0x40, 155), (0x80, 1)))).Document;
        var rival = Read(Objects.Files(crateMesh: Objects.CrateMesh(Translucent, Blended),
            crateTexture: CrateTexture((1, 100), (0x40, 156)))).Document;

        var (material, source) = Crate(graded);
        Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
        Assert.Empty(Trns(source));
        Assert.Contains("environment pass", CrateRow(graded)("alphaMeaning")!.GetValue<string>(),
            StringComparison.Ordinal);
        Assert.Equal(SceneAlphaMode.Mask, Crate(holed).Material.AlphaMode);
        Assert.Equal(SceneAlphaMode.Blend, Crate(rival).Material.AlphaMode);
    }

    /// <summary>ALPHA_1 0x29 (FIX in bits 32..39; the alpha unused) with graded texels: OPAQUE, the row's class FixedAdditive.</summary>
    [Fact]
    public void FixedAdditive_DrawsOpaque()
    {
        var document = Read(Objects.Files(crateMesh: Objects.CrateMesh(FixedAdditive, Blended),
            crateTexture: CrateTexture((1, 64), (0x30, 192)))).Document;

        Assert.Equal(SceneAlphaMode.Opaque, Crate(document).Material.AlphaMode);
        Assert.Equal("FixedAdditive", CrateRow(document)("alphaClass")!.GetValue<string>());
    }

    /// <summary>
    ///     ALPHA_1 0x48, Cs At / 128 + Cd: Shared's ADDITIVE (bos-map-layers) with NORMAL polarity, entry 0 (At 0) 0, entry 1
    ///     (0x40) 128, entry 2 (0x7E) 251 (the tRNS the former BLEND carried); the row names the mode. ⛔ Rivals: BLEND, the
    ///     mode before the switch; the transparency reading: 255, 128, 4.
    /// </summary>
    [Fact]
    public void Additive_DrawsAdditiveWithNormalPolarity()
    {
        var document = Read(Objects.Files(crateMesh: Objects.CrateMesh(Additive, Blended),
            crateTexture: CrateTexture((0, 64), (0x40, 128), (0x7E, 64)))).Document;

        var (material, source) = Crate(document);
        Assert.Equal(SceneAlphaMode.Additive, material.AlphaMode);
        Assert.NotEqual(SceneAlphaMode.Blend, material.AlphaMode);
        Assert.Equal("Additive", CrateRow(document)("alphaMode")!.GetValue<string>());
        var trns = Trns(source);
        byte[] normal = [0, 128, 251];
        byte[] transparency = [255, 128, 4];
        Assert.Equal(normal, trns[..3]);
        Assert.NotEqual(transparency, trns[..3]);
    }

    /// <summary>
    ///     The crate record's <c>+0x08</c> bit 4 (no depth write in the game): of the crate pair's four placements (crate, big
    ///     crate, Tarp_4016, the class-3 item) one carries it, and the documents row counts 1; the diagnostic counts it.
    ///     ⛔ Control: without the flag the row counts 0.
    /// </summary>
    [Fact]
    public void NoDepthWrite_IsCountedPerDocument()
    {
        var flagged = Read(Objects.Files(crateFlags: BosObjectAlpha.NoDepthWriteRecordFlag)).Document;
        var plain = Read(Objects.Files()).Document;

        Assert.Equal((4, 1), (CrateRow(flagged)("placements")!.GetValue<int>(),
            CrateRow(flagged)("noDepthWritePlacements")!.GetValue<int>()));
        Assert.Equal(0, CrateRow(plain)("noDepthWritePlacements")!.GetValue<int>());
        Assert.Contains("1 of 5 placements draw without a depth write",
            Diagnostic(flagged, BosLevelSceneObjectDiagnostics.Alpha), StringComparison.Ordinal);
    }

    /// <summary>
    ///     An inspection read decodes no pixel yet decides as the conversion read does (the decision reads the uploaded index
    ///     bytes): the same MASK material and Coverage declaration, no derivation, the same row counts.
    /// </summary>
    [Fact]
    public void Inspection_DecidesAsTheConversionRead()
    {
        var files = Objects.Files(crateMesh: Objects.CrateMesh(Translucent, Blended),
            crateTexture: CrateTexture((1, 200), (0x80, 56)));
        var conversion = Read(files).Document;
        var inspection = Read(files, purpose: ModelReadPurpose.Inspection).Document;

        var (material, source) = Crate(inspection);
        Assert.Equal(SceneAlphaMode.Mask, material.AlphaMode);
        Assert.Equal(SceneAlphaMeaning.Coverage, source.Descriptor.AlphaMeaning);
        Assert.Null(source.Derivation);
        Assert.Equal(Crate(conversion).Material.AlphaMode, material.AlphaMode);
        Assert.Equal(CrateRow(conversion)("alphaHoles")!.GetValue<int>(), CrateRow(inspection)("alphaHoles")!.GetValue<int>());
    }

    /// <summary>
    ///     The diagnostics and the metadata: the object-alpha diagnostic states the class and mode counts and the
    ///     current object state; the textures diagnostic states the alpha mode; the admission rules still list
    ///     the three object alpha rules. The fixture's default crate mesh carries ALPHA_1 0 (no retail mesh does): it is
    ///     unclassified and drawn opaque.
    /// </summary>
    [Fact]
    public void Diagnostics_NameTheRuleTheModesAndTheAssumedState()
    {
        var document = Read(Objects.Files()).Document;

        var alpha = Diagnostic(document, BosLevelSceneObjectDiagnostics.Alpha);
        Assert.Contains("by the mesh's ALPHA_1 class, from uploaded texels", alpha, StringComparison.Ordinal);
        Assert.Contains("unclassified OPAQUE 1", alpha, StringComparison.Ordinal);
        Assert.Contains("Object fade and vertex alpha are zero; the shell pass is not drawn.", alpha,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Xbox:", alpha, StringComparison.Ordinal);
        var textures = Diagnostic(document, BosLevelSceneObjectDiagnostics.Textures);
        Assert.DoesNotContain("V-ALPHA", textures, StringComparison.Ordinal);
        Assert.Contains("uses the object's alpha mode", textures, StringComparison.Ordinal);
        Assert.Equal("Unclassified", CrateRow(document)("alphaClass")!.GetValue<string>());
        Assert.Equal(SceneAlphaMode.Opaque, Crate(document).Material.AlphaMode);
        var rules = BosLevelSceneFormat.Metadata.AdmissionRules.Select(static rule => rule.Id).ToList();
        Assert.Contains(BosLevelSceneFormat.ObjectAlphaRuleId, rules);
        Assert.Contains(BosLevelSceneFormat.ObjectXboxAlphaRuleId, rules);
        Assert.Contains(BosLevelSceneFormat.ObjectAlphaStateRuleId, rules);
    }

    /// <summary>
    ///     ⚑ The PS2 documents row keeps the alpha rule list and basis it had before BOS-XBOX-LIGHT, byte for byte, so the PS2
    ///     Blender package and <c>scene info --json</c> stay identical: object-alpha/2, object-xbox-alpha/1 (the list as it
    ///     stood) and object-alpha-state/1, and the basis naming object-xbox-alpha/1. ⛔ Near miss: the Xbox's list names
    ///     object-xbox-alpha/2 and its basis is the Xbox's own draw's, which a list shared by both consoles would put in the
    ///     PS2 row.
    /// </summary>
    [Fact]
    public void DocumentsRow_KeepsThePs2RuleListAndBasis()
    {
        var row = Row(Read(Objects.Files()).Document, BosLevelSceneObjectNativeState.DocumentsKind);

        string[] ps2Rules =
            ["bmt.bos.level.object-alpha/2", "bmt.bos.level.object-xbox-alpha/1", "bmt.bos.level.object-alpha-state/1"];
        const string ps2Basis =
            "every texel the texture uploads, by PS2 alpha band (<= 1, 2..0x7E, >= 0x7F): PS2 the CLUT alpha of each index " +
            "byte of its pixel transfers, Xbox each index's palette alpha read back (bmt.bos.level.object-xbox-alpha/1); " +
            "the same in every read purpose";
        Assert.Equal(ps2Rules, row["alphaRules"]!.AsArray().Select(static rule => rule!.GetValue<string>()));
        Assert.Equal(ps2Basis, row["alphaBasis"]!.GetValue<string>());

        // ⛔ Near miss: the Xbox's list and basis.
        string[] xboxRules =
            ["bmt.bos.level.object-alpha/2", "bmt.bos.level.object-xbox-alpha/2", "bmt.bos.level.object-alpha-state/1"];
        Assert.Equal(xboxRules, BosLevelSceneObjectNativeState.AlphaRules(BosPlatform.Xbox));
        Assert.NotEqual(ps2Basis, BosLevelSceneObjectNativeState.AlphaBasis(BosPlatform.Xbox));
        Assert.Contains("bmt.bos.level.object-xbox-alpha/2", BosLevelSceneObjectNativeState.AlphaBasis(BosPlatform.Xbox),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A 16 x 16 PSMT8 <c>.tex</c> (spec 9 and BosTexture's layout): TEX0 low word 0x7664C2 (TFX 3, HIGHLIGHT2), flags
    ///     0x14, a CLUT transfer whose logical entry k (at its CSM1 slot) is (10 k, 255 - k, k ^ 0x5A) with alpha
    ///     <paramref name="bands" />[k].Alpha (the others 0x80), and one 8 x 8 PSMCT32 index transfer whose 256 bytes name
    ///     entry k bands[k].Count times, in order.
    /// </summary>
    private static byte[] CrateTexture(params (uint Alpha, int Count)[] bands)
    {
        Assert.Equal(256, bands.Sum(static band => band.Count));
        var clut = new byte[1024];
        for (var i = 0; i < 256; i++)
        {
            var alpha = i < bands.Length ? bands[i].Alpha : 0x80u;
            var color = (uint)((10 * i) & 0xFF) | ((uint)(255 - i) << 8) | ((uint)(i ^ 0x5A) << 16) | (alpha << 24);
            var slot = (i & ~0x18) | ((i & 8) << 1) | ((i & 16) >> 1);
            BinaryPrimitives.WriteUInt32LittleEndian(clut.AsSpan(slot * 4), color);
        }

        var indices = new byte[256];
        var at = 0;
        for (var k = 0; k < bands.Length; k++)
        {
            indices.AsSpan(at, bands[k].Count).Fill((byte)k);
            at += bands[k].Count;
        }

        byte[] payload = [.. Transfer(16, 16, clut), .. Transfer(8, 8, indices)];
        var b = new byte[BosTexture.HeaderLength + payload.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(b, 16);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(6), (ushort)(payload.Length / 16));
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x0C), 0x7664C2);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x10), 0x80);
        payload.CopyTo(b, BosTexture.HeaderLength);
        return b;
    }

    /// <summary>A GS upload: an A+D packet (BITBLTBUF DBW 1 PSMCT32, TRXPOS 0, TRXREG w x h, TRXDIR 0) and an IMAGE packet.</summary>
    private static byte[] Transfer(int width, int height, byte[] data)
    {
        var registers = new (int Register, ulong Value)[]
        {
            (0x50, 1UL << 48), (0x51, 0), (0x52, (uint)width | ((ulong)(uint)height << 32)), (0x53, 0)
        };
        var ad = new byte[16 + 16 * registers.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(ad, (ulong)registers.Length | (1UL << 15) | (1UL << 60));
        BinaryPrimitives.WriteUInt64LittleEndian(ad.AsSpan(8), 0xE);
        for (var i = 0; i < registers.Length; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(ad.AsSpan(16 + 16 * i), registers[i].Value);
            ad[16 + 16 * i + 8] = (byte)registers[i].Register;
        }

        var image = new byte[16 + data.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(image, (ulong)(data.Length / 16) | (1UL << 15) | (2UL << 58));
        data.CopyTo(image, 16);
        return [.. ad, .. image];
    }

    /// <summary>The crate placement's material and its image's source.</summary>
    private static (SceneMaterial Material, SceneImageSource Source) Crate(ModelDocument document)
    {
        var helper = Node(document, "object:" + Objects.Crate.ToString(CultureInfo.InvariantCulture));
        var root = document.Nodes[Assert.Single(helper.Children)];
        var primitive = document.Meshes[root.MeshIndex!.Value].Primitives[0];
        var material = document.Materials[primitive.MaterialIndex!.Value];
        var binding = Assert.IsType<SceneTextureBinding>(material.Texture);
        return (material, document.Images[binding.ImageIndex].Source!);
    }

    /// <summary>The tRNS chunk of the image's PNG (empty when it has none, or no PNG on an inspection read).</summary>
    private static byte[] Trns(SceneImageSource source)
    {
        var png = source.Derivation?.Payload?.CopyContent() ?? [];
        var at = 8;
        while (at + 12 <= png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at));
            var type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            if (type == "tRNS")
            {
                return png.AsSpan(at + 8, length).ToArray();
            }

            at += 12 + length;
        }

        return [];
    }

    /// <summary>The crate pair's documents row entry, by column name.</summary>
    private static Func<string, JsonNode?> CrateRow(ModelDocument document)
    {
        var row = Row(document, BosLevelSceneObjectNativeState.DocumentsKind);
        var columns = row["columns"]!.AsArray().Select(static column => column!.GetValue<string>()).ToList();
        var mesh = string.Create(CultureInfo.InvariantCulture, $"0x{Objects.CrateMeshTag:X8}");
        var texture = string.Create(CultureInfo.InvariantCulture, $"0x{Objects.CrateTextureTag:X8}");
        var entry = row["documents"]!.AsArray().Select(static item => item!.AsArray())
            .Single(item => item[columns.IndexOf("meshTag")]!.GetValue<string>() == mesh &&
                            item[columns.IndexOf("textureTag")]?.GetValue<string>() == texture);
        return name =>
        {
            var index = columns.IndexOf(name);
            Assert.True(index >= 0, name);
            return entry[index];
        };
    }
}
