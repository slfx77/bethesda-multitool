using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Materials;

/// <summary>
///     FO4-MATERIALS rules R1 to R6 and R10 (docs/formats/fallout4-bslighting-materials-20261029.md): the material
///     precedence Fallout4.exe applies to a BSLightingShaderProperty, read in the 1.10.155 PDB build and confirmed in the
///     1.11.240 Steam exe. Every material file is hand-laid by <see cref="NifK6MaterialFiles" /> (not by BMT's parser)
///     and patched field by field; every test states the near miss it rejects.
/// </summary>
public sealed class Fallout4MaterialPrecedenceTests
{
    private const string BlockDiffuse = @"textures\block\wall_d.dds";
    private const string BlockNormal = @"textures\block\wall_n.dds";
    private const string BlockSmoothSpec = @"textures\block\wall_s.dds";

    [Fact]
    public void Name_EmptyBindsNothing()
    {
        Assert.Null(Fallout4MaterialName.Prepare(null));
        Assert.Null(Fallout4MaterialName.Prepare(""));
    }

    /// <summary>
    ///     PrepareName (C2): a first-character match keeps a full-prefix Name and prepends to any other (no search); a
    ///     mismatch searches for a "materials" segment that a separator both precedes and follows. Near miss "prefix
    ///     only" (keep a prefixed Name, else prepend) gives materials\C:\projects\... for the build path.
    /// </summary>
    [Theory]
    [InlineData(@"C:\projects\Fallout4\Build\PC\Data\materials\A\B.BGSM", @"materials\A\B.BGSM")]
    [InlineData(@"Materials\X.bgsm", @"Materials\X.bgsm")]
    [InlineData(@"Metal\X.bgsm", @"materials\Metal\X.bgsm")]
    [InlineData(@"foo\materialsx\Y.bgsm", @"materials\foo\materialsx\Y.bgsm")]
    [InlineData(@"data/MATERIALS/z.bgsm", @"MATERIALS/z.bgsm")]
    [InlineData(@"materials/x.bgsm", @"materials\materials/x.bgsm")]
    public void Name_PrepareNameRule(string name, string expected)
    {
        Assert.Equal(expected, Fallout4MaterialName.Prepare(name));
        Assert.Equal(@"materials\C:\projects\Fallout4\Build\PC\Data\materials\A\B.BGSM",
            PrefixOnly(@"C:\projects\Fallout4\Build\PC\Data\materials\A\B.BGSM"));
        Assert.NotEqual(@"materials\A\B.BGSM", PrefixOnly(@"C:\projects\Fallout4\Build\PC\Data\materials\A\B.BGSM"));
    }

    /// <summary>
    ///     C4: the material file's WHOLE set replaces the block's; an empty .bgsm normal slot takes the NormalMap default
    ///     (BMT draws the geometric normal) and never the block's normal. Near miss: HEAD's per-slot fallback kept the
    ///     block's path (design D2, 308 retail shapes; slot 1 on 1).
    /// </summary>
    [Fact]
    public void TextureSet_WholeSetReplaces()
    {
        var file = Parse(NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader(),
            [@"mat\wall_d.dds", "", @"mat\wall_s.dds", "", "", "", "", "", ""]));

        var resolved = Fallout4MaterialPrecedence.Resolve(Block(), file);

        Assert.Equal(@"mat\wall_d.dds", resolved.Slot(0));
        Assert.Null(resolved.Slot(1));
        Assert.Equal(Fallout4EngineTextureDefault.Normal, resolved.EngineDefaults[1]);
        Assert.Equal(@"mat\wall_s.dds", resolved.Slot(7));
        Assert.NotEqual(BlockNormal, resolved.Slot(1));
        // Without a material the block's own set is used.
        Assert.Equal(BlockNormal, Fallout4MaterialPrecedence.Resolve(Block(), null).Slot(1));
    }

    /// <summary>
    ///     C15: an empty smooth/spec slot 7 is the White default (mask factor 1, smoothness factor 1), with and without
    ///     a material file. Near miss: HEAD drew no specular at all without a _s map (mask 0).
    /// </summary>
    [Fact]
    public void TextureSet_EmptySmoothSpecIsWhite()
    {
        var file = Parse(NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader(),
            [@"mat\a_d.dds", @"mat\a_n.dds", "", "", "", "", "", "", ""]));

        var withFile = Fallout4MaterialPrecedence.Resolve(Block(), file);
        var withoutFile = Fallout4MaterialPrecedence.Resolve(Block() with { TextureSet = [BlockDiffuse, BlockNormal] },
            null);

        Assert.Null(withFile.Slot(7));
        Assert.Equal(Fallout4EngineTextureDefault.White, withFile.EngineDefaults[7]);
        Assert.Null(withoutFile.Slot(7));
        Assert.Equal(Fallout4EngineTextureDefault.White, withoutFile.EngineDefaults[7]);
        Assert.Equal(BlockSmoothSpec, Fallout4MaterialPrecedence.Resolve(Block(), null).Slot(7));
    }

    /// <summary>
    ///     C14 correction K3: Environment_Mapping (file byte 57) with an empty string 4 takes EyeCubeMap.dds. Near miss:
    ///     BMT's earlier mipblur_defaultoutside1.dds (design D5, 736 retail shapes).
    /// </summary>
    [Fact]
    public void TextureSet_EmptyEnvironmentTakesEyeCube()
    {
        var file = Parse(NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader
        {
            EnvironmentMapping = true,
            EnvironmentMaskScale = 0.5f
        }));

        var resolved = Fallout4MaterialPrecedence.Resolve(Block(), file);

        Assert.True(resolved.EnvironmentEnabled);
        Assert.Equal(@"shared\cubemaps\eyecubemap.dds", resolved.EnvironmentCubePath);
        Assert.NotEqual(@"shared\cubemaps\mipblur_defaultoutside1.dds", resolved.EnvironmentCubePath);
        Assert.Equal(Fallout4EngineTextureDefault.EyeCube, resolved.EngineDefaults[4]);
        Assert.Equal(0.5f, resolved.EnvironmentScale);
        Assert.True((resolved.Flags1 & Fallout4MaterialPrecedence.EnvironmentMappingFlag1) != 0);

        // Control: the byte clear leaves the term off whatever the block's bit 7.
        var off = Fallout4MaterialPrecedence.Resolve(
            Block() with { Flags1 = Fallout4MaterialPrecedence.EnvironmentMappingFlag1 },
            Parse(NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader())));
        Assert.False(off.EnvironmentEnabled);
        Assert.Null(off.EnvironmentCubePath);
    }

    /// <summary>
    ///     R10 (C28): the composite weighs the cube by 3 x mask x min(1, sqrt(sat(s - 0.3))) x envScale, so the term is
    ///     zero on every pixel with the specular switch off, a specular strength or an environment scale of zero, or
    ///     a smoothness of 0.3 or less; the cube is bound only otherwise. Near miss: binding it whenever
    ///     Environment_Mapping is set, which made the GLB adapter keep the native writer for a map without effect.
    /// </summary>
    [Theory]
    [InlineData(true, 0.31f, 1f, 1f, true)]
    [InlineData(true, 0.3f, 1f, 1f, false)]
    [InlineData(true, 0.9f, 0f, 1f, false)]
    [InlineData(true, 0.9f, 1f, 0f, false)]
    [InlineData(false, 0.9f, 1f, 1f, false)]
    public void Environment_ContributesOnlyWithANonZeroWeight(
        bool specular, float smoothness, float strength, float environmentScale, bool expected)
    {
        var flags = Fallout4MaterialPrecedence.EnvironmentMappingFlag1 |
                    (specular ? Fallout4MaterialPrecedence.SpecularFlag1 : 0u);
        var resolved = Fallout4MaterialPrecedence.Resolve(
            Block() with
            {
                Flags1 = flags,
                Smoothness = smoothness,
                SpecularStrength = strength,
                EnvironmentMapScale = environmentScale
            },
            null);

        Assert.True(resolved.EnvironmentEnabled);
        Assert.NotNull(resolved.EnvironmentCubePath);
        Assert.Equal(expected, resolved.EnvironmentContributes);
    }

    /// <summary>
    ///     C6 (SetupAlphaProperty 0x1427c43b0, design review FM-4): a created property starts at 0xEC, and the and-masks
    ///     0xffe1 and 0xfe1f clear bits 1 to 8 before the factors are ORed, so nothing of 0xEC survives: with source 1,
    ///     destination 0 and the test on, the flags are exactly 0x202. Near miss: masking with ~0x1E1 keeps bits 2 and 3
    ///     (0x20E). With neither enabled, a non-blending property is removed and a blending one kept. Near miss ".bgsm
    ///     wins every alpha field" would remove the blending one too.
    /// </summary>
    [Fact]
    public void Alpha_CreatedRemovedKept()
    {
        var testing = Parse(NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader
        {
            Test = true, TestThreshold = 92, SourceBlend = 1, DestinationBlend = 0
        }));
        var created = Fallout4MaterialPrecedence.ResolveAlpha(null, testing);
        Assert.True(created.Created);
        var state = Assert.IsType<Fallout4AlphaPropertyState>(created.State);
        Assert.Equal((ushort)0x0202, state.Flags);
        Assert.NotEqual((ushort)((0x00EC & ~0x1E1) | 0x0202), state.Flags);
        Assert.Equal((byte)92, state.Threshold);
        Assert.Equal(0, state.TestFunction);

        var neither = Parse(NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader()));
        var removed = Fallout4MaterialPrecedence.ResolveAlpha(new Fallout4AlphaPropertyState(0x0200, 128), neither);
        Assert.True(removed.Removed);
        Assert.Null(removed.State);

        var blending = new Fallout4AlphaPropertyState(0x00ED, 0);
        var kept = Fallout4MaterialPrecedence.ResolveAlpha(blending, neither);
        Assert.False(kept.Removed);
        Assert.Equal(blending, kept.State);

        // An edited property keeps its stored function bits (10 to 12 are never written).
        var edited = Fallout4MaterialPrecedence.ResolveAlpha(new Fallout4AlphaPropertyState(0x1000, 0), testing);
        Assert.Equal(4, Assert.IsType<Fallout4AlphaPropertyState>(edited.State).TestFunction);
        Assert.False(edited.Created);
    }

    /// <summary>
    ///     C24: t = f32(f32(ref x 0x3B808081) + 0x3B80802C), plus 0x3B808081 when ref == 4; the shader discards a &lt; t.
    ///     ref 4 gives 0x3CC0C0AC (byte 5 fails, byte 6 passes) and ref 128 gives 0x3F018181 (byte 128 fails). Near
    ///     miss: HEAD's Greater against ref / 255 passes byte 5 for ref 4.
    /// </summary>
    [Fact]
    public void Alpha_ThresholdBits()
    {
        var four = Fallout4MaterialPrecedence.AlphaTestThreshold(4);
        var oneTwentyEight = Fallout4MaterialPrecedence.AlphaTestThreshold(128);

        Assert.Equal(0x3CC0C0AC, BitConverter.SingleToInt32Bits(four));
        Assert.Equal(0x3F018181, BitConverter.SingleToInt32Bits(oneTwentyEight));
        Assert.Equal(0x3B80802C, BitConverter.SingleToInt32Bits(Fallout4MaterialPrecedence.AlphaTestThreshold(0)));
        Assert.False(5f / 255f >= four);
        Assert.True(6f / 255f >= four);
        Assert.False(128f / 255f >= oneTwentyEight);
        Assert.True(129f / 255f >= oneTwentyEight);
    }

    /// <summary>
    ///     Review PB-2: the byte form the extractor hands to 8-bit consumers (the CPU rasterizer, the alpha classifier,
    ///     the GLB packer) is GREATER against the largest byte the shaders discard, which keeps exactly the bytes b with
    ///     f32(b / 255) &gt;= t for every reference (ref 4 gives 5, ref 128 gives 128, ref 255 gives 255). Through the
    ///     GLB packer ref 128 becomes a cutoff of 129 / 255. Near miss: the stored reference under GEQUAL, which the
    ///     packer turns into a cutoff of 127 / 255 and so keeps bytes 127 and 128 that the engine discards.
    /// </summary>
    [Fact]
    public void Alpha_GreaterByteFormKeepsTheEngineSet()
    {
        for (var reference = 0; reference <= 255; reference++)
        {
            var threshold = Fallout4MaterialPrecedence.AlphaTestThreshold((byte)reference);
            var greater = Fallout4MaterialPrecedence.AlphaTestGreaterThreshold((byte)reference);
            for (var value = 0; value <= 255; value++)
            {
                Assert.Equal(value / 255f >= threshold, value > greater);
            }
        }

        Assert.Equal((byte)5, Fallout4MaterialPrecedence.AlphaTestGreaterThreshold(4));
        Assert.Equal((byte)128, Fallout4MaterialPrecedence.AlphaTestGreaterThreshold(128));
        Assert.Equal((byte)255, Fallout4MaterialPrecedence.AlphaTestGreaterThreshold(255));

        var texture = DecodedTexture.FromBaseLevel(
            [
                255, 255, 255, 127,
                255, 255, 255, 128,
                255, 255, 255, 129
            ],
            3,
            1,
            false);
        var prepared = NpcGlbAlphaTexturePacker.Prepare(
            AlphaTestedSubmesh(4, Fallout4MaterialPrecedence.AlphaTestGreaterThreshold(128)),
            texture);
        var nearMiss = NpcGlbAlphaTexturePacker.Prepare(AlphaTestedSubmesh(6, 128), texture);

        Assert.Equal(NifAlphaRenderMode.Cutout, prepared.RenderMode);
        Assert.Equal((byte)129, prepared.AlphaThreshold);
        Assert.Equal((byte)127, nearMiss.AlphaThreshold);
    }

    /// <summary>C3: the material's Alpha (file byte 28) replaces the block's. Near miss: HEAD's product 0.4.</summary>
    [Fact]
    public void Opacity_Replaces()
    {
        var file = Parse(NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader { Alpha = 0.8f }));

        var resolved = Fallout4MaterialPrecedence.Resolve(Block() with { Alpha = 0.5f }, file);

        Assert.Equal(0.8f, resolved.Opacity);
        Assert.NotEqual(0.5f * 0.8f, resolved.Opacity);
        Assert.Equal(0.5f, Fallout4MaterialPrecedence.Resolve(Block() with { Alpha = 0.5f }, null).Opacity);
    }

    /// <summary>
    ///     R5 (the verifier-corrected part of C5): Double_Sided is file byte 48 and the specular switch the file's enable,
    ///     each replacing the block's bit; decal (byte 47) sets bits 26 and 27. Near miss: HEAD's OR keeps two-sided
    ///     (84 retail shapes) and the block's clear bit 0 dropped specular (28,152).
    /// </summary>
    [Fact]
    public void Flags_DoubleSidedAndSpecularReplace()
    {
        var bytes = NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader { TwoSided = false }, specular: true);
        bytes[47] = 1;
        var block = Block() with
        {
            Flags1 = 0x80400000u,
            Flags2 = Fallout4MaterialPrecedence.DoubleSidedFlag2 | 1u
        };

        var resolved = Fallout4MaterialPrecedence.Resolve(block, Parse(bytes));

        Assert.False(resolved.IsDoubleSided);
        Assert.True(resolved.SpecularEnabled);
        Assert.True(resolved.IsDecal);
        Assert.Equal(0x8C400001u, resolved.Flags1);
        Assert.Equal(1u, resolved.Flags2);
        // The OR near miss: block on | file off would stay two-sided.
        Assert.NotEqual((block.Flags2 & Fallout4MaterialPrecedence.DoubleSidedFlag2) != 0, resolved.IsDoubleSided);
    }

    /// <summary>
    ///     C3 correction K1: the rolloff is written 0 when the file's subsurface byte is clear; the backlight and the
    ///     smoothness are copied as stored, and the scale is the strength under the specular switch. Near miss: the
    ///     stored rolloff 0.5 (6,183 retail files carry a rolloff with the byte clear, design D12).
    /// </summary>
    [Fact]
    public void Scalars_RolloffZeroWhenSubsurfaceOff()
    {
        var bytes = NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader(), specularMult: 1.1f, smoothness: 0.6f);
        var tail = AfterStrings(bytes);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(tail + 6), 0.75f);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(tail + 11), 0.5f);

        var off = Fallout4MaterialPrecedence.Resolve(Block(), Parse(bytes));
        Assert.Equal(0f, off.Rolloff);
        Assert.NotEqual(0.5f, off.Rolloff);
        Assert.Equal(0.75f, off.Backlight);
        Assert.Equal(0.6f, off.Smoothness);
        Assert.Equal(1.1f, off.SpecularScale);

        bytes[tail + 10] = 1;
        Assert.Equal(0.5f, Fallout4MaterialPrecedence.Resolve(Block(), Parse(bytes)).Rolloff);

        var noSpecular = NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader(), specular: false, specularMult: 1.1f);
        Assert.Equal(0f, Fallout4MaterialPrecedence.Resolve(Block(), Parse(noSpecular)).SpecularScale);
    }

    /// <summary>
    ///     C22 correction K4: under the block's LOD_Landscape (flags2 bit 1) constant 1.xy are 0.22 and 0.06. Near miss:
    ///     the material's own smoothness and strength.
    /// </summary>
    [Fact]
    public void Scalars_LodLandscape()
    {
        var file = Parse(NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader(), specularMult: 1.1f, smoothness: 0.6f));

        var lod = Fallout4MaterialPrecedence.Resolve(
            Block() with { Flags2 = Fallout4MaterialPrecedence.LodLandscapeFlag2 }, file);
        var plain = Fallout4MaterialPrecedence.Resolve(Block(), file);

        Assert.Equal(0.22f, lod.Smoothness);
        Assert.Equal(0.06f, lod.SpecularScale);
        Assert.Equal(0.6f, plain.Smoothness);
        Assert.Equal(1.1f, plain.SpecularScale);
    }

    /// <summary>The block path (no material): its scalars, the Specular bit gate and the backlight rule (C7, C22).</summary>
    [Fact]
    public void Scalars_WithoutAMaterialComeFromTheBlock()
    {
        var block = Block() with
        {
            Flags1 = 0u,
            Smoothness = 0.3f,
            SpecularStrength = 2f,
            BacklightPower = 0.25f,
            SubsurfaceRolloff = 0.4f
        };

        var off = Fallout4MaterialPrecedence.Resolve(block, null);
        var on = Fallout4MaterialPrecedence.Resolve(block with { Flags1 = 1u }, null);

        Assert.False(off.HasMaterial);
        Assert.Equal(0f, off.SpecularScale);
        Assert.Equal(2f, on.SpecularScale);
        Assert.Equal(0.3f, on.Smoothness);
        Assert.Equal(0.25f, on.Backlight);
        Assert.Equal(0.4f, on.Rolloff);
        Assert.Equal(0f, Fallout4MaterialPrecedence.Resolve(block with { BacklightPower = null }, null).Backlight);
    }

    /// <summary>An effect file or a non-version-2 file is not a Fallout 4 lighting material: the block decides.</summary>
    [Fact]
    public void OnlyAFallout4LightingFileApplies()
    {
        var effect = Parse(NifK6MaterialFiles.Bgem(new NifK6MaterialHeader { Alpha = 0.25f }));

        var resolved = Fallout4MaterialPrecedence.Resolve(Block(), effect);

        Assert.False(resolved.HasMaterial);
        Assert.Equal(BlockDiffuse, resolved.Slot(0));
        Assert.Equal(1f, resolved.Opacity);
    }

    /// <summary>
    ///     R19: the material file's bytes choose the SkinTint material, and the eye, environment, glow and face kinds come
    ///     before it. Near miss: the block's own skin-tint bit and shader type, which the file replaces.
    /// </summary>
    [Theory]
    [InlineData(true, false, false, false, true)]
    [InlineData(false, false, false, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, false, true, false, false)]
    [InlineData(true, false, false, true, false)]
    public void SkinTint_IsTheFilesLastChoice(bool skinTint, bool facegen, bool glowmap, bool environment, bool expected)
    {
        var file = Parse(NifK6MaterialFiles.Bgsm(new NifK6MaterialHeader { EnvironmentMapping = environment },
            glowmap: glowmap, facegen: facegen, skinTint: skinTint));
        var block = Block() with
        {
            ShaderType = Fallout4MaterialPrecedence.SkinTintShaderType,
            Flags1 = Fallout4MaterialPrecedence.SkinTintFlag1
        };

        Assert.Equal(skinTint, file.StoredSkinTint);
        Assert.Equal(facegen, file.StoredFacegen);
        Assert.Equal(glowmap, file.StoredGlowmap);
        Assert.Equal(expected, Fallout4MaterialPrecedence.Resolve(block, file).IsSkinTinted);
    }

    /// <summary>R19: without a material file the block's shader type is the material kind, whatever its flag bits say.</summary>
    [Fact]
    public void SkinTint_WithoutAFileFollowsTheShaderType()
    {
        Assert.True(Fallout4MaterialPrecedence.Resolve(
            Block() with { ShaderType = Fallout4MaterialPrecedence.SkinTintShaderType }, null).IsSkinTinted);
        Assert.False(Fallout4MaterialPrecedence.Resolve(
            Block() with { ShaderType = 4, Flags1 = Fallout4MaterialPrecedence.SkinTintFlag1 }, null).IsSkinTinted);
    }

    private static Fallout4LightingBlockFacts Block() => new()
    {
        MaterialName = @"materials\block\wall.bgsm",
        Flags1 = 0x80400001u,
        Flags2 = 1u,
        TextureSet = [BlockDiffuse, BlockNormal, null, null, null, null, null, BlockSmoothSpec]
    };

    private static RenderableSubmesh AlphaTestedSubmesh(byte function, byte threshold) => new()
    {
        Positions = [0f, 0f, 0f],
        Triangles = [],
        HasAlphaTest = true,
        AlphaTestFunction = function,
        AlphaTestThreshold = threshold
    };

    private static BgsmMaterial Parse(byte[] bytes) => Assert.IsType<BgsmMaterial>(BgsmMaterial.Parse(bytes));

    /// <summary>The offset just past the nine texture strings of a hand-laid version-2 lighting file.</summary>
    private static int AfterStrings(byte[] bytes)
    {
        var pos = 63;
        for (var i = 0; i < 9; i++)
        {
            pos += 4 + (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(pos));
        }

        return pos;
    }

    /// <summary>The near miss of C2: keep a Name that starts with the prefix, else prepend it.</summary>
    private static string PrefixOnly(string name) =>
        name.StartsWith(Fallout4MaterialName.Prefix, StringComparison.OrdinalIgnoreCase)
            ? name
            : Fallout4MaterialName.Prefix + name;
}
