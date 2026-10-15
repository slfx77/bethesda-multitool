using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The Oblivion PSP world material and light rules one at a time, each against a near miss that must fail: the sampler
///     the GE derives from the bound raster's word (<see cref="OblivionPspWorldSampler" />), the alpha classes
///     (<see cref="OblivionPspWorldAlpha" />), the sector gathering (<see cref="OblivionPspWorldLights" />) and the vertex
///     color bake (<see cref="OblivionPspWorldShading" />). Expected values come from the materials verifier's REPORT.md
///     section 3 and the investigator's confirmed GE words (TFLT 0xC6000101 / 0xC6000004 / 0xC6000105, TWRAP 0xC7000000).
/// </summary>
public sealed class OblivionPspWorldMaterialRulesTests
{
    private static readonly byte[] Gray20 = [20, 20, 20, 255];

    private static readonly byte[] Gray30 = [30, 30, 30, 255];

    private static readonly byte[] Gray70 = [70, 70, 70, 255];

    private static readonly byte[] Amber = [120, 80, 18, 255];

    private static readonly byte[] Full = [255, 255, 255, 255];

    private static readonly bool[] ClampByMode = [false, false, false, true, true];

    /// <summary>
    ///     GE min = f - 1 below 3, else f + 1; mag linear iff f is even; a mip code with one sampled level samples as its
    ///     in-level filter.
    /// </summary>
    /// <param name="word">The bound raster's word.</param>
    /// <param name="levels">The levels the GE samples.</param>
    /// <param name="min">The min filter.</param>
    /// <param name="mag">The mag filter.</param>
    [Theory]
    [InlineData(0x1102u, 1, SceneTextureFilter.Linear, SceneTextureFilter.Linear)]
    [InlineData(0x1101u, 1, SceneTextureFilter.Nearest, SceneTextureFilter.Nearest)]
    [InlineData(0x1103u, 4, SceneTextureFilter.NearestMipmapNearest, SceneTextureFilter.Nearest)]
    [InlineData(0x1104u, 3, SceneTextureFilter.LinearMipmapNearest, SceneTextureFilter.Linear)]
    [InlineData(0x1105u, 2, SceneTextureFilter.NearestMipmapLinear, SceneTextureFilter.Nearest)]
    [InlineData(0x1106u, 2, SceneTextureFilter.LinearMipmapLinear, SceneTextureFilter.Linear)]
    [InlineData(0x1103u, 1, SceneTextureFilter.Nearest, SceneTextureFilter.Nearest)]
    [InlineData(0x1104u, 1, SceneTextureFilter.Linear, SceneTextureFilter.Linear)]
    public void Filter_FollowsTheGeMapping(uint word, int levels, SceneTextureFilter min, SceneTextureFilter mag)
    {
        var sampler = OblivionPspWorldSampler.Sampler(word, levels, out var defined);

        Assert.True(defined);
        Assert.Equal(min, sampler.MinFilter);
        Assert.Equal(mag, sampler.MagFilter);
    }

    /// <summary>
    ///     An address nibble clamps for RenderWare clamp (3) and border (4) and repeats for wrap (1) and MIRROR (2): the GE
    ///     has no mirror. Near miss: mirror as MirroredRepeat.
    /// </summary>
    /// <param name="word">The bound raster's word.</param>
    /// <param name="u">The U wrap.</param>
    /// <param name="v">The V wrap.</param>
    [Theory]
    [InlineData(0x1102u, SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)]
    [InlineData(0x2102u, SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)]
    [InlineData(0x1202u, SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)]
    [InlineData(0x3402u, SceneTextureWrap.ClampToEdge, SceneTextureWrap.ClampToEdge)]
    [InlineData(0x0302u, SceneTextureWrap.ClampToEdge, SceneTextureWrap.Repeat)]
    public void Wrap_ClampsOnlyClampAndBorder(uint word, SceneTextureWrap u, SceneTextureWrap v)
    {
        var sampler = OblivionPspWorldSampler.Sampler(word, 1, out _);

        Assert.Equal(u, sampler.WrapU);
        Assert.Equal(v, sampler.WrapV);
        Assert.NotEqual(SceneTextureWrap.MirroredRepeat, sampler.WrapV);
    }

    /// <summary>
    ///     The GE command words of the three retail bound words, as the investigator's table lists them. Near miss: the
    ///     material's own word 0x1106 samples linear between levels where its bound 0x1103 raster samples nearest.
    /// </summary>
    [Fact]
    public void GeWords_MatchTheConfirmedTable()
    {
        Assert.NotEqual(OblivionPspWorldSampler.Sampler(0x1106, 4, out _),
            OblivionPspWorldSampler.Sampler(0x1103, 4, out _));
        Assert.Equal(0xC6000101u, OblivionPspWorldSampler.TextureFilterWord(0x1102));
        Assert.Equal(0xC6000004u, OblivionPspWorldSampler.TextureFilterWord(0x1103));
        Assert.Equal(0xC6000105u, OblivionPspWorldSampler.TextureFilterWord(0x1104));
        Assert.Equal(0xC7000000u, OblivionPspWorldSampler.TextureWrapWord(0x1102));
        Assert.Equal(0xC7000000u, OblivionPspWorldSampler.TextureWrapWord(0x2102));
        Assert.Equal(0xC7000101u, OblivionPspWorldSampler.TextureWrapWord(0x3402));
        Assert.Equal(ClampByMode, Enumerable.Range(0, 5).Select(OblivionPspWorldSampler.GeClamps).ToArray());
    }

    /// <summary>
    ///     A filter byte outside 1 to 6 has no GE code under the read mapping: reported, default filtering kept.
    /// </summary>
    /// <param name="word">The word.</param>
    [Theory]
    [InlineData(0x1100u)]
    [InlineData(0x1107u)]
    public void AFilterByteWithoutAGeCode_IsUndefined(uint word)
    {
        var sampler = OblivionPspWorldSampler.Sampler(word, 1, out var defined);

        Assert.False(defined);
        Assert.Equal(SceneTextureFilter.Automatic, sampler.MinFilter);
        Assert.Null(OblivionPspWorldSampler.TextureFilterWord(word));
    }

    /// <summary>
    ///     The GE level count comes from a mipmapped raster's WIDTH (128 four, 64 three), not its stored chain (7 or 8 on
    ///     retail, the near miss); a raster without the mipmap bit has one level; only a mip min filter samples below 0.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="mipmapped">The mipmap bit.</param>
    /// <param name="levels">The GE level count.</param>
    [Theory]
    [InlineData(512, true, 6)]
    [InlineData(256, true, 5)]
    [InlineData(128, true, 4)]
    [InlineData(64, true, 3)]
    [InlineData(32, true, 2)]
    [InlineData(16, true, 1)]
    [InlineData(100, true, 1)]
    [InlineData(128, false, 1)]
    public void GeLevels_ComeFromTheWidth(int width, bool mipmapped, int levels)
    {
        Assert.Equal(levels, OblivionPspWorldSampler.GeLevels(width, mipmapped));
        Assert.False(OblivionPspWorldSampler.UsesLevels(0x1102));
        Assert.True(OblivionPspWorldSampler.UsesLevels(0x1103));
        Assert.True(OblivionPspWorldSampler.UsesLevels(0x1104));
    }

    /// <summary>
    ///     The raster format word at +0x00 carries the mipmap bit 0x8000 (the flags the native read gives its raster create).
    ///     Near miss: the low byte's 0x80 is not it.
    /// </summary>
    /// <param name="format">The format word.</param>
    /// <param name="mipmapped">Whether the raster reads as mipmapped.</param>
    [Theory]
    [InlineData(0x8000u, true)]
    [InlineData(0x8004u, true)]
    [InlineData(0x0080u, false)]
    [InlineData(0u, false)]
    public void RasterFormatWord_CarriesTheMipmapBit(uint format, bool mipmapped)
    {
        var body = Raster("r", 0xFF20A000);
        BinaryPrimitives.WriteUInt32LittleEndian(body, format);

        var texture = RwPspTexture.TryParse(body);

        Assert.NotNull(texture);
        Assert.Equal(format, texture.RasterFormatWord);
        Assert.Equal(mipmapped, texture.IsMipmapped);
    }

    /// <summary>
    ///     Texel alpha over the sampled levels: one partial texel in any level makes it Partial (the near miss reads level 0
    ///     alone and calls it Binary).
    /// </summary>
    [Fact]
    public void TexelAlpha_IsClassifiedOverEverySampledLevel()
    {
        var binary = Level(0, 255, 255, 0);
        var partial = Level(255, 128, 255, 255);
        var opaque = Level(255, 255, 255, 255);

        Assert.Equal(OblivionPspTexelAlpha.Opaque, OblivionPspWorldAlpha.Classify([opaque]));
        Assert.Equal(OblivionPspTexelAlpha.Binary, OblivionPspWorldAlpha.Classify([binary, opaque]));
        Assert.Equal(OblivionPspTexelAlpha.Partial, OblivionPspWorldAlpha.Classify([binary, partial]));
        Assert.Equal(OblivionPspTexelAlpha.Binary, OblivionPspWorldAlpha.Classify([binary]));
    }

    /// <summary>
    ///     Blend when an applied source can be partial, Mask when only the texel varies and it is binary, Opaque otherwise.
    ///     A material alpha that does not apply (a lit sector of a world without 0x40) does not count; one of exactly 0
    ///     fails the GREATER 0 test everywhere, which Mask reproduces.
    /// </summary>
    /// <param name="texel">The texel alpha.</param>
    /// <param name="alpha">The material alpha.</param>
    /// <param name="applies">Whether the material alpha applies.</param>
    /// <param name="prelit">Whether a prelit corner is below 255.</param>
    /// <param name="mode">The mode.</param>
    [Theory]
    [InlineData(OblivionPspTexelAlpha.Opaque, 255, true, false, SceneAlphaMode.Opaque)]
    [InlineData(OblivionPspTexelAlpha.Binary, 255, true, false, SceneAlphaMode.Mask)]
    [InlineData(OblivionPspTexelAlpha.Partial, 255, true, false, SceneAlphaMode.Blend)]
    [InlineData(OblivionPspTexelAlpha.Opaque, 127, true, false, SceneAlphaMode.Blend)]
    [InlineData(OblivionPspTexelAlpha.Opaque, 127, false, false, SceneAlphaMode.Opaque)]
    [InlineData(OblivionPspTexelAlpha.Binary, 127, true, false, SceneAlphaMode.Blend)]
    [InlineData(OblivionPspTexelAlpha.Opaque, 255, true, true, SceneAlphaMode.Blend)]
    [InlineData(OblivionPspTexelAlpha.Opaque, 0, true, false, SceneAlphaMode.Mask)]
    internal void AlphaMode_FollowsTheAppliedSources(OblivionPspTexelAlpha texel, int alpha, bool applies,
        bool prelit, SceneAlphaMode mode)
    {
        Assert.Equal(mode, OblivionPspWorldAlpha.Mode(texel, (byte)alpha, applies, prelit));
    }

    /// <summary>
    ///     A world ambient light lights every sector (no hardware light; the ambient its RGB over 255). Near miss: an
    ///     atomics-only light (flags enum 1) lights no sector.
    /// </summary>
    [Fact]
    public void AnAmbientWorldLight_LightsEverySector()
    {
        var world = Lights(Ambient(Gray30, 2));
        var atomics = Lights(Ambient(Gray30, 1));

        var lit = world.Gather(Vector3.Zero, Vector3.One);

        Assert.True(lit.IsLit);
        Assert.Empty(lit.HardwareLights);
        Assert.True(world.HasAmbient);
        Assert.Equal(new Vector3(30f / 255f), world.Ambient);
        Assert.Empty(atomics.WorldLights);
        Assert.False(atomics.Gather(Vector3.Zero, Vector3.One).IsLit);
    }

    /// <summary>
    ///     A point light lights the sectors its sphere meets (Assumed tie rule) and no other; a radius of 0 makes no hardware
    ///     light. A directional light alone lights every sector (the rival "ambient only" would light none).
    /// </summary>
    [Fact]
    public void PointAndDirectionalLights_LightTheSectorsTheyReach()
    {
        var point = Lights(Point(new Vector3(2, 5, 2), 10f, Full));
        var zero = Lights(Point(new Vector3(2, 5, 2), 0f, Full));
        var directional = Lights(Directional(-Vector3.UnitY, Amber));

        var near = point.Gather(Vector3.Zero, new Vector3(4, 0, 4));
        var far = point.Gather(new Vector3(100, 0, 0), new Vector3(104, 0, 4));

        Assert.True(near.IsLit);
        Assert.Equal(OblivionPspLight.Point, Assert.Single(near.HardwareLights).RenderWareType);
        Assert.False(far.IsLit);
        Assert.False(zero.Gather(Vector3.Zero, new Vector3(4, 0, 4)).IsLit);
        Assert.True(directional.Gather(new Vector3(100, 0, 0), new Vector3(104, 0, 4)).IsLit);
        Assert.True(OblivionPspWorldLights.SphereMeetsBox(new Vector3(2, 5, 2), 5f, new Vector3(4, 0, 4), Vector3.Zero));
        Assert.False(OblivionPspWorldLights.SphereMeetsBox(new Vector3(2, 5, 2), 4.99f, Vector3.Zero,
            new Vector3(4, 0, 4)));
    }

    /// <summary>At most four hardware lights a sector, globals first.</summary>
    [Fact]
    public void HardwareLights_AreCappedAtFour()
    {
        var lights = Lights(Enumerable.Range(0, 5).Select(_ => Directional(-Vector3.UnitY, Amber)).ToArray());

        var sector = lights.Gather(Vector3.Zero, Vector3.One);

        Assert.Equal(5, lights.Directionals.Count);
        Assert.Equal(OblivionPspWorldLights.MaximumHardwareLights, sector.HardwareLights.Count);
    }

    /// <summary>
    ///     Unlit: material color times prelit color, alpha likewise, WITH or without the world's 0x40 flag. Near miss: the
    ///     material color applied only with 0x40 would leave red at 1.
    /// </summary>
    [Fact]
    public void Unlit_MultipliesMaterialByPrelit_WithoutTheModulateFlag()
    {
        var sector = Sector(Vector3.Zero, Vector3.UnitY, [255, 128, 64, 200]);
        var material = Material(128, 255, 255, 127);

        var color = OblivionPspWorldShading.VertexColor(RwWorldFlags.Prelit | RwWorldFlags.Normals, sector, 0,
            material, OblivionPspWorldLights.None, OblivionPspSectorLighting.Unlit);

        Assert.Equal(128f / 255f, color.X, 6);
        Assert.Equal(128f / 255f, color.Y, 6);
        Assert.Equal(64f / 255f, color.Z, 6);
        Assert.Equal(127f / 255f * (200f / 255f), color.W, 6);
    }

    /// <summary>
    ///     Lit by an ambient: the prelit color plus EMC = trunc(255 x A x material RGB) (modulating world), the prelit color
    ///     NOT multiplied by the material, clamped to 1. A = 20, material 140: 10.98 truncates to 10. Near misses: rounding
    ///     (11) and prelit x material.
    /// </summary>
    [Fact]
    public void LitAmbient_AddsTheTruncatedEmissionToThePrelitColor()
    {
        var lights = Lights(Ambient(Gray20, 2));
        var sector = Sector(Vector3.Zero, Vector3.UnitY, [100, 0, 250, 255]);
        var material = Material(140, 140, 140, 255);
        const uint flags = RwWorldFlags.Prelit | RwWorldFlags.Normals | RwWorldFlags.ModulateMaterialColor;

        var color = OblivionPspWorldShading.VertexColor(flags, sector, 0, material, lights,
            lights.Gather(Vector3.Zero, Vector3.Zero));

        Assert.Equal(110f / 255f, color.X, 6);
        Assert.Equal(10f / 255f, color.Y, 6);
        Assert.Equal(1f, color.Z);
        Assert.Equal(1f, color.W);
    }

    /// <summary>
    ///     The world flag 0x20 gates the sector lighting (0x001F3848..0x001F385C): with it the ambient world light lifts the
    ///     prelit color (prelit 100 plus EMC 10); without it the callback gathers nothing (0x001E93E8(0, 1) turns lighting
    ///     off), so the same sector, material and light bake the unlit material x prelit. Near miss: gathering whatever the
    ///     world flags say, which lights the sector in both worlds.
    /// </summary>
    [Fact]
    public void WorldWithoutTheLightFlag_DrawsEverySectorUnlit()
    {
        var lights = Lights(Ambient(Gray20, 2));
        var sector = Sector(Vector3.Zero, Vector3.UnitY, [100, 0, 250, 255]);
        var material = Material(140, 140, 140, 255);
        const uint flags = RwWorldFlags.Prelit | RwWorldFlags.Normals | RwWorldFlags.ModulateMaterialColor;

        var lit = lights.Gather(flags | RwWorldFlags.Light, Vector3.Zero, Vector3.Zero);
        var gated = lights.Gather(flags, Vector3.Zero, Vector3.Zero);
        var litColor = OblivionPspWorldShading.VertexColor(flags | RwWorldFlags.Light, sector, 0, material, lights, lit);
        var gatedColor = OblivionPspWorldShading.VertexColor(flags, sector, 0, material, lights, gated);

        Assert.True(lit.IsLit);
        Assert.Equal(110f / 255f, litColor.X, 6);
        Assert.Same(OblivionPspSectorLighting.Unlit, gated);
        Assert.Equal(140f / 255f * (100f / 255f), gatedColor.X, 6);
        Assert.Equal(0f, gatedColor.Y);
        Assert.Equal(140f / 255f * (250f / 255f), gatedColor.Z, 6);
        Assert.Equal(1f, gatedColor.W);

        // The near miss: the ungated gather lights the sector of the world without 0x20 too.
        Assert.True(lights.Gather(Vector3.Zero, Vector3.Zero).IsLit);
    }

    /// <summary>
    ///     Lit alpha = the material alpha only when the world modulates, times the prelit alpha. Near miss: the unlit rule,
    ///     which always multiplies the material alpha in.
    /// </summary>
    [Fact]
    public void LitAlpha_TakesTheMaterialAlphaOnlyWhenTheWorldModulates()
    {
        var lights = Lights(Ambient(Gray20, 2));
        var lighting = lights.Gather(Vector3.Zero, Vector3.Zero);
        var sector = Sector(Vector3.Zero, Vector3.UnitY, [0, 0, 0, 200]);
        var material = Material(255, 255, 255, 127);

        var plain = OblivionPspWorldShading.VertexColor(RwWorldFlags.Prelit, sector, 0, material, lights, lighting);
        var modulated = OblivionPspWorldShading.VertexColor(RwWorldFlags.Prelit | RwWorldFlags.ModulateMaterialColor,
            sector, 0, material, lights, lighting);

        Assert.Equal(200f / 255f, plain.W, 6);
        Assert.Equal(127f / 255f * (200f / 255f), modulated.W, 6);
    }

    /// <summary>
    ///     A greybox world (no prelight: the ambient material is black) lit by its ambient and a directional light shining
    ///     down (at = -Y, so L = +Y): EMC 28 (70 x 102 / 255) plus DMC 102 x the light color x N . L. Near miss: L = +at
    ///     would face away and leave the ambient alone.
    /// </summary>
    [Fact]
    public void Directional_AddsDiffuseTimesColorTimesLambert()
    {
        var lights = Lights(Ambient(Gray70, 2), Directional(-Vector3.UnitY, Amber));
        var sector = Sector(Vector3.Zero, Vector3.UnitY, null);
        var material = Material(102, 102, 102, 255);
        const uint flags = RwWorldFlags.Normals | RwWorldFlags.ModulateMaterialColor;

        var color = OblivionPspWorldShading.VertexColor(flags, sector, 0, material, lights,
            lights.Gather(Vector3.Zero, Vector3.Zero));

        Assert.Equal(76f / 255f, color.X, 5);
        Assert.Equal(60f / 255f, color.Y, 5);
        Assert.Equal(35.2f / 255f, color.Z, 5);
        Assert.Equal(1f, color.W);
        Assert.NotEqual(28f / 255f, color.X, 5);
    }

    /// <summary>
    ///     A point light attenuates by 1 / (1 + 5 d^2 / r^2): at d 5, r 10 that is 1 / 2.25. Near misses: 1 / (1 + d / r)
    ///     (0.667) and no attenuation (1).
    /// </summary>
    [Fact]
    public void Point_AttenuatesByOnePlusFiveDSquaredOverRSquared()
    {
        var lights = Lights(Point(new Vector3(0, 5, 0), 10f, Full));
        var sector = Sector(Vector3.Zero, Vector3.UnitY, null);
        var material = Material(255, 255, 255, 255);
        const uint flags = RwWorldFlags.Normals | RwWorldFlags.ModulateMaterialColor;

        var color = OblivionPspWorldShading.VertexColor(flags, sector, 0, material, lights,
            lights.Gather(Vector3.Zero, Vector3.Zero));

        Assert.Equal(1f / 2.25f, color.X, 5);
        Assert.NotEqual(1f / 1.5f, color.X, 3);
    }

    /// <summary>A world without the normals flag gets only the ambient part, whatever lights reach it.</summary>
    [Fact]
    public void WithoutNormals_OnlyTheAmbientPart()
    {
        var lights = Lights(Ambient(Gray70, 2), Directional(-Vector3.UnitY, Amber));
        var sector = Sector(Vector3.Zero, Vector3.UnitY, null);
        var material = Material(102, 102, 102, 255);

        var color = OblivionPspWorldShading.VertexColor(RwWorldFlags.ModulateMaterialColor, sector, 0, material,
            lights, lights.Gather(Vector3.Zero, Vector3.Zero));

        Assert.Equal(28f / 255f, color.X, 6);
    }

    private static OblivionPspWorldLights Lights(params byte[][] entities)
    {
        var parsed = new List<OblivionPspEntity>();
        foreach (var chunk in entities)
        {
            var entity = OblivionPspEntity.TryParse(chunk.AsSpan(12), parsed.Count, out var error);
            Assert.Null(error);
            Assert.NotNull(entity);
            parsed.Add(entity);
        }

        var lights = OblivionPspWorldLights.Read(parsed, OblivionPspLightLayout.Original);
        Assert.Empty(lights.Problems);
        return lights;
    }

    private static byte[] Ambient(byte[] color, uint flagsEnum)
    {
        return OblivionPspWorldMaterialsTestData.Light(Vector3.Zero, color, (0u, U32(2)), (3u, U32(flagsEnum)));
    }

    private static byte[] Point(Vector3 position, float radius, byte[] color)
    {
        return OblivionPspWorldMaterialsTestData.Light(position, color, (0u, U32(3)), (2u, F32(radius)),
            (3u, U32(2)));
    }

    private static byte[] Directional(Vector3 at, byte[] color)
    {
        var right = Vector3.Normalize(Vector3.Cross(Vector3.UnitZ, at));
        var up = Vector3.Cross(at, right);
        return Entity("CColorLight", Guid.NewGuid(), 0, Section("CColorLight", (0u, color)),
            Section("CBaseLight", (0u, U32(1)), (3u, U32(2))), Place(Matrix(right, up, at, Vector3.Zero)));
    }

    private static RwWorldSector Sector(Vector3 position, Vector3 normal, byte[]? prelit)
    {
        return new RwWorldSector(0, position, position, [position], [normal], prelit, [], [], null, []);
    }

    private static RwWorldMaterial Material(byte red, byte green, byte blue, byte alpha)
    {
        var color = (uint)red | ((uint)green << 8) | ((uint)blue << 16) | ((uint)alpha << 24);
        return new RwWorldMaterial(0, color, 0, 1f, 1f, 1f, null);
    }

    private static DecodedTextureMipLevel Level(params byte[] alphas)
    {
        var pixels = new byte[alphas.Length * 4];
        for (var index = 0; index < alphas.Length; index++)
        {
            pixels[index * 4 + 3] = alphas[index];
        }

        return new DecodedTextureMipLevel { Width = alphas.Length, Height = 1, Pixels = pixels };
    }
}
