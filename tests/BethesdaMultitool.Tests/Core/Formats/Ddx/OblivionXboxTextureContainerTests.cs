using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Tests.Helpers;
using Xunit;
using T = BethesdaMultitool.Tests.Helpers.SyntheticOblivionXboxTexture;

namespace BethesdaMultitool.Tests.Core.Formats.Ddx;

/// <summary>
///     The Oblivion Xbox 360 texture reader (<see cref="OblivionXboxTextureContainer" />) on hand-laid containers
///     (<see cref="SyntheticOblivionXboxTexture" />): every rebuild is compared with the PC-order elements the
///     container was built from, and every layout rule has a near miss built the wrong way that must rebuild to other
///     bytes (no untile, no byte swap, a tail level at the tile origin). Refusals are sentences, never exceptions.
/// </summary>
public sealed class OblivionXboxTextureContainerTests
{
    /// <summary>The walked set's parts in stored order: the base, the variant, then a companion (no suffix).</summary>
    private static readonly string?[] WalkedSuffixes = ["", "_Black.dds", null];

    /// <summary>The walked set's kinds in stored order: none for the two diffuse parts, then kind 1.</summary>
    private static readonly byte?[] WalkedKinds = [null, null, 1];

    /// <summary>
    ///     The helper's Xenos 2D address equals fixed addresses the OB-X360-MEASURE verifier's Python computed
    ///     (verify/scripts/vxenos.py, tiled_offset), for 8, 16 and 1-byte elements on a 32-element pitch. Fails if the
    ///     helper the other tests lay containers out with is wrong.
    /// </summary>
    [Theory]
    [InlineData(8, new[] { 0, 1, 2, 3, 4, 37, 8, 64, 528, 256, 1007, 1024, 1024, 691 })]
    [InlineData(16, new[] { 0, 2, 1, 3, 16, 50, 4, 64, 520, 128, 1015, 1024, 1024, 811 })]
    [InlineData(1, new[] { 0, 1, 16, 17, 2, 7, 64, 8, 384, 2048, 2431, 512, 512, 437 })]
    public void TiledIndex_HelperMatchesTheVerifiedRule(int elementBytes, int[] expected)
    {
        (int X, int Y)[] points =
        [
            (0, 0), (1, 0), (0, 1), (1, 1), (2, 0), (7, 0), (8, 0), (0, 2), (0, 8), (0, 16), (31, 31), (32, 0), (0, 32),
            (5, 13)
        ];

        var actual = points.Select(point => T.TiledIndex(point.X, point.Y, 32, elementBytes)).ToArray();

        Assert.Equal(expected, actual);
    }

    /// <summary>
    ///     A 128 x 128 DXT1 XDDO rebuilds to a DXT1 DDS whose blocks are the PC-order blocks it was laid out from, row
    ///     by row. Near misses: the same blocks stored in row order (no tiling) or tiled but not swapped rebuild to
    ///     other bytes, so the pin sees both the untile and the swap.
    /// </summary>
    [Fact]
    public void Xddo_Dxt1_RebuildsToItsBlocksInRowOrder()
    {
        var blocks = T.SolidBc1(32 * 32, 1);
        var format = T.Of(T.Dxt1);
        var container = Single(format, 128, 128, [blocks]);

        Assert.True(OblivionXboxTextureContainer.TryRebuild(container, OblivionXboxTextureMember.First, out var dds,
            out var refusal), refusal);

        Assert.Equal("DXT1", Encoding.ASCII.GetString(dds, 84, 4));
        Assert.Equal((128, 128, 1), (Word(dds, 16), Word(dds, 12), Word(dds, 28)));
        Assert.Equal(blocks, dds[128..]);
        Assert.NotEqual(blocks, Rebuilt(Single(format, 128, 128, [blocks], untile: false))[128..]);
        Assert.NotEqual(blocks, Rebuilt(Single(format, 128, 128, [blocks], swap: false))[128..]);
    }

    /// <summary>
    ///     The decoded picture puts each block where the PC has it: block (2, 0) red and block (0, 1) blue on black.
    ///     Near miss: the payload read in storage order (the untile left out) puts red at block (4, 0) and blue at
    ///     (2, 0), the row-order places of their tiled indices, 4 and 2.
    /// </summary>
    [Fact]
    public void Xddo_Dxt1_DecodesEachBlockWhereThePcHasIt()
    {
        var blocks = new byte[32 * 32 * 8];
        Solid(blocks, 2, 0xF800);
        Solid(blocks, 32, 0x001F);
        var format = T.Of(T.Dxt1);
        var container = Single(format, 128, 128, [blocks]);

        var texture = DdsTextureDecoder.Decode(Rebuilt(container));
        var payload = container.AsSpan(container.Length - 8192).ToArray();
        for (var i = 0; i + 1 < payload.Length; i += 2)
        {
            (payload[i], payload[i + 1]) = (payload[i + 1], payload[i]);
        }

        var storageOrder = DdsTextureDecoder.Decode(SyntheticPs3Texture.FourCc("DXT1", 128, 128, 0, payload));

        Assert.NotNull(texture);
        Assert.Equal((255, 0, 0), Rgb(texture, 9, 1));
        Assert.Equal((0, 0, 255), Rgb(texture, 1, 5));
        Assert.Equal((0, 0, 0), Rgb(texture, 17, 1));
        Assert.NotNull(storageOrder);
        Assert.Equal((255, 0, 0), Rgb(storageOrder, 17, 1));
        Assert.Equal((0, 0, 255), Rgb(storageOrder, 9, 1));
    }

    /// <summary>
    ///     A k_DXN XDDO (the landscape LOD <c>_fn</c> maps) becomes an ATI2 DDS with its blocks unchanged: the first 8
    ///     bytes are X (red), the second Y (green). Near miss: reading the halves the other way gives red 50.
    /// </summary>
    [Fact]
    public void Xddo_Dxn_KeepsXThenY()
    {
        byte[] block = [200, 200, 0, 0, 0, 0, 0, 0, 50, 50, 0, 0, 0, 0, 0, 0];
        var blocks = T.Repeat(block, 16 * 16);
        var container = Single(T.Of(T.Dxn), 64, 64, [blocks]);

        var dds = Rebuilt(container);
        var texture = DdsTextureDecoder.Decode(dds);

        Assert.Equal("ATI2", Encoding.ASCII.GetString(dds, 84, 4));
        Assert.Equal(blocks, dds[128..]);
        Assert.NotNull(texture);
        Assert.Equal((200, 50), (texture.Pixels[0], texture.Pixels[1]));
    }

    /// <summary>
    ///     A texture whose shorter edge is 16 or less keeps level 0 in the packed tail: 16 texels along x for a 16 x 16
    ///     (4 blocks), along y for a 64 x 16 whose width is the wider edge. Near miss: the same blocks laid at the tile
    ///     origin rebuild to other bytes.
    /// </summary>
    [Theory]
    [InlineData(16, 16)]
    [InlineData(64, 16)]
    [InlineData(16, 128)]
    public void TailOnly_LevelZeroSitsAtItsTailOffset(int width, int height)
    {
        var blocks = T.SolidBc1(T.Elements(width, 4) * T.Elements(height, 4), 3);
        var format = T.Of(T.Dxt1);
        var container = Single(format, width, height, [blocks]);
        var atOrigin = new byte[T.SurfaceBytes(width, height, format)];
        for (var y = 0; y < T.Elements(height, 4); y++)
        {
            for (var x = 0; x < T.Elements(width, 4); x++)
            {
                var element = blocks.AsSpan(((y * T.Elements(width, 4)) + x) * 8, 8).ToArray();
                T.Order(element, 1);
                element.CopyTo(atOrigin, T.TiledIndex(x, y, 32, 8) * 8);
            }
        }

        var wrong = T.Xddo("textures\\t\\wrong", T.Fetch(format, width, height, 1, 0), atOrigin);

        Assert.Equal(blocks, Rebuilt(container)[128..]);
        Assert.NotEqual(blocks, Rebuilt(wrong)[128..]);
    }

    /// <summary>
    ///     A 128 x 128 DXT1 with its whole chain (8 levels: 128, 64 and 32 in their own surfaces, 16 to 1 in the tail
    ///     at (4, 0), (2, 0), (1, 0), (0, 2) and (0, 1) blocks) rebuilds every level, largest first, with mip address 2
    ///     (the 8 KB level-0 surface). Near miss: a mip address of 1 is refused with its sentence.
    /// </summary>
    [Fact]
    public void MipChain_EveryLevelIsRebuilt()
    {
        var levels = Enumerable.Range(0, 8)
            .Select(level => T.SolidBc1(T.Elements(128 >> level, 4) * T.Elements(128 >> level, 4), 10 + level))
            .ToArray();
        var format = T.Of(T.Dxt1);
        var (payload, mipAddress) = T.Payload(format, 128, 128, levels);
        var container = T.Xddo("textures\\t\\chain", T.Fetch(format, 128, 128, 8, mipAddress), payload);
        var offByOne = T.Xddo("textures\\t\\chain", T.Fetch(format, 128, 128, 8, mipAddress - 1), payload);

        var dds = Rebuilt(container);
        var refused = OblivionXboxTextureContainer.TryRebuild(offByOne, OblivionXboxTextureMember.First, out _,
            out var refusal);

        Assert.Equal(2, mipAddress);
        Assert.Equal(32768, payload.Length);
        Assert.Equal(8, Word(dds, 28));
        Assert.Equal(levels.SelectMany(static level => level).ToArray(), dds[128..]);
        Assert.False(refused);
        Assert.Contains("mip address", refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     k_8 (the glow maps) is stored unswapped and becomes an 8-bit luminance DDS; k_5_6_5 is swapped and becomes
    ///     R5G6B5; both tiled with one-texel elements. Near miss: k_5_6_5 laid out without the swap rebuilds to other
    ///     bytes.
    /// </summary>
    [Fact]
    public void TexelFormats_K8IsLuminanceAndK565IsSwapped()
    {
        var gray = Enumerable.Range(0, 32 * 32).Select(static i => (byte)(i * 7)).ToArray();
        var colors = Enumerable.Range(0, 64 * 16 * 2).Select(static i => (byte)((i * 13) + 1)).ToArray();
        var glow = Single(T.Of(T.K8), 32, 32, [gray]);
        var bar = Single(T.Of(T.K565), 64, 16, [colors]);
        var unswapped = Single(T.Of(T.K565), 64, 16, [colors], swap: false);

        var glowDds = Rebuilt(glow);
        var barDds = Rebuilt(bar);

        Assert.Equal((0x20000u, 8u, 0xFFu),
            ((uint)Word(glowDds, 80), (uint)Word(glowDds, 88), (uint)Word(glowDds, 92)));
        Assert.Equal(gray, glowDds[128..]);
        Assert.Equal((0x40u, 16u, 0xF800u), ((uint)Word(barDds, 80), (uint)Word(barDds, 88), (uint)Word(barDds, 92)));
        Assert.Equal(colors, barDds[128..]);
        Assert.NotEqual(colors, Rebuilt(unswapped)[128..]);
    }

    /// <summary>
    ///     k_8_8_8_8 is LINEAR (rows of 256 bytes), each texel's 32-bit word reversed, then B, G, R, A: the rebuild is
    ///     an A8R8G8B8 DDS whose texels are the PC's, level 0 at its tail origin (an 8 x 4 is width-wider: 16 rows
    ///     down). A linear texture with a chain keeps level 0 alone (mip count 1). Near miss: the texels laid at the
    ///     surface's start (no tail origin, no 256-byte rows) rebuild to other bytes.
    /// </summary>
    [Fact]
    public void K8888_IsLinearAndReversed()
    {
        var texels = Enumerable.Range(0, 8 * 4 * 4).Select(static i => (byte)((i * 29) + 3)).ToArray();
        var format = T.Of(T.K8888);
        var single = Single(format, 8, 4, [texels]);
        var chained = T.Xddo("textures\\t\\vortex",
            T.Fetch(format, 4, 4, 3, 0),
            T.Payload(format, 4, 4, [texels[..64], texels[64..80], texels[80..84]]).Payload);
        var atStart = Single(format, 8, 4, [texels], untile: false);

        var dds = Rebuilt(single);
        var chainDds = Rebuilt(chained);

        Assert.Equal((0x41u, 32u, 0x00FF0000u, 0xFF000000u),
            ((uint)Word(dds, 80), (uint)Word(dds, 88), (uint)Word(dds, 92), (uint)Word(dds, 104)));
        Assert.Equal(texels, dds[128..]);
        Assert.Equal(1, Word(chainDds, 28));
        Assert.Equal(texels[..64], chainDds[128..]);
        Assert.NotEqual(texels, Rebuilt(atStart)[128..]);
    }

    /// <summary>
    ///     A set (<c>""</c> and <c>_Black.dds</c>, companions 6, 1 and 5) gives each PC name its own texture: the first
    ///     and the base are texture 0, the variant (matched ignoring case) texture 1, the glow map kind 5 as luminance,
    ///     and the normal map the A8R8G8B8 composite of kind 1 (X in red, Y in green) and kind 6 (alpha), Z rebuilt in
    ///     blue by the DDS decoder's BC5 rule. Near miss: the variant name of another set is refused.
    /// </summary>
    [Fact]
    public void Xddc_EachNameRebuildsItsOwnTexture()
    {
        var baseBlocks = T.SolidBc1(16 * 16, 20);
        var blackBlocks = T.SolidBc1(16 * 16, 21);
        byte[] normalBlock = [200, 200, 0, 0, 0, 0, 0, 0, 60, 60, 0, 0, 0, 0, 0, 0];
        var set = T.Xddc("textures\\t\\wall", ["", "_Black.dds"], [6, 1, 5],
        [
            T.Texture(T.Dxt1, 64, 64, baseBlocks),
            T.Texture(T.Dxt1, 64, 64, blackBlocks),
            T.Texture(T.Dxt5A, 64, 64, T.Repeat(T.SolidBc4(77), 16 * 16)),
            T.Texture(T.Dxn, 64, 64, T.Repeat(normalBlock, 16 * 16)),
            T.Texture(T.K8, 32, 32, Enumerable.Repeat((byte)150, 32 * 32).ToArray())
        ]);

        var first = Rebuilt(set, OblivionXboxTextureMember.First);
        var baseTexture = Rebuilt(set, OblivionXboxTextureMember.Base);
        var black = Rebuilt(set, OblivionXboxTextureMember.Variant("_black.dds"));
        var glow = Rebuilt(set, OblivionXboxTextureMember.GlowMap);
        var normal = Rebuilt(set, OblivionXboxTextureMember.NormalMap);
        var bc5 = DdsTextureDecoder.Decode(SyntheticPs3Texture.FourCc("ATI2", 4, 4, 0, normalBlock));
        var other = OblivionXboxTextureContainer.TryRebuild(set, OblivionXboxTextureMember.Variant("_snow.dds"),
            out _, out var refusal);

        Assert.Equal(baseBlocks, first[128..]);
        Assert.Equal(baseBlocks, baseTexture[128..]);
        Assert.Equal(blackBlocks, black[128..]);
        Assert.Equal(Enumerable.Repeat((byte)150, 32 * 32).ToArray(), glow[128..]);
        Assert.Equal((0x41u, 64, 64), ((uint)Word(normal, 80), Word(normal, 16), Word(normal, 12)));
        Assert.NotNull(bc5);
        Assert.Equal(new byte[] { bc5.Pixels[2], 60, 200, 77 }, normal[128..132]);
        Assert.False(other);
        Assert.Contains("'_snow.dds'", refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A set with kind 1 and no kind 6 gives its DXN as stored (ATI2, X and Y only): the PC twin of such a set is
    ///     an alpha-less DXT1 on every sampled pair. Near miss: the composite route would give A8R8G8B8.
    /// </summary>
    [Fact]
    public void Xddc_NormalWithoutKind6_IsTheDxnAsStored()
    {
        byte[] normalBlock = [10, 240, 0x24, 0x49, 0x92, 0x24, 0x49, 0x92, 128, 128, 0, 0, 0, 0, 0, 0];
        var blocks = T.Repeat(normalBlock, 16 * 16);
        var set = T.Xddc("textures\\t\\cloth", [""], [1],
            [T.Texture(T.Dxt1, 64, 64, T.SolidBc1(256, 4)), T.Texture(T.Dxn, 64, 64, blocks)]);

        var normal = Rebuilt(set, OblivionXboxTextureMember.NormalMap);

        Assert.Equal("ATI2", Encoding.ASCII.GetString(normal, 84, 4));
        Assert.Equal(blocks, normal[128..]);
    }

    /// <summary>
    ///     Kind 6 half kind 1's size (the 53 character heads): level 0's alpha at (x, y) is kind 6's texel
    ///     (x >> 1, y >> 1), and level 1 takes kind 6's level 0 texel for texel. Near miss: the same texel (x, y) of
    ///     kind 6 would read block 2's value at x = 8, where the halved texel reads block 1's.
    /// </summary>
    [Fact]
    public void Xddc_HalfSizeAlpha_IsReadAtTheHalvedTexel()
    {
        var alphaBlocks = Enumerable.Range(0, 8 * 8).SelectMany(static i => T.SolidBc4((byte)(10 + i))).ToArray();
        var alphaLevel1 = T.Repeat(T.SolidBc4(5), 4 * 4);
        byte[] normalBlock = [128, 128, 0, 0, 0, 0, 0, 0, 128, 128, 0, 0, 0, 0, 0, 0];
        var set = T.Xddc("textures\\characters\\head", [""], [6, 1],
        [
            T.Texture(T.Dxt1, 64, 64, T.SolidBc1(256, 5)),
            T.Texture(T.Dxt5A, 32, 32, alphaBlocks, alphaLevel1),
            T.Texture(T.Dxn, 64, 64, T.Repeat(normalBlock, 256), T.Repeat(normalBlock, 64))
        ]);

        var normal = Rebuilt(set, OblivionXboxTextureMember.NormalMap);
        int Alpha(int x, int y) => normal[128 + ((((y * 64) + x) * 4) + 3)];
        int AlphaLevel1(int x, int y) => normal[128 + (64 * 64 * 4) + ((((y * 32) + x) * 4) + 3)];

        Assert.Equal(2, Word(normal, 28));
        Assert.Equal(10, Alpha(0, 0));
        Assert.Equal(11, Alpha(8, 0));
        Assert.Equal(10 + 8 + 1, Alpha(9, 9));
        Assert.Equal(10 + (7 * 8) + 7, Alpha(63, 63));
        Assert.Equal(10 + 2, AlphaLevel1(8, 0));
        Assert.NotEqual(10 + 2, Alpha(8, 0));
    }

    /// <summary>
    ///     The composite normal map's size is bounded from kind 1's fetch constant before anything is rebuilt or
    ///     decoded: a 4,096 x 4,096 kind 1 with kind 6 composes to 64 MiB of level 0 alone plus the 128-byte header,
    ///     and is refused over the bound though its payload is 16 bytes. Near miss: the same kind 1 without kind 6
    ///     composes nothing, so its rebuild runs and its footprint refuses it (the sentence the set with kind 6 gave
    ///     when the bound followed the decode).
    /// </summary>
    [Fact]
    public void Composite_IsBoundedBeforeAnyDecode()
    {
        var normal = (T.Fetch(T.Of(T.Dxn), 4096, 4096, 1, 0), new byte[16]);
        var alpha = (T.Fetch(T.Of(T.Dxt5A), 4096, 4096, 1, 0), new byte[16]);
        var diffuse = T.Texture(T.Dxt1, 64, 64, T.SolidBc1(256, 3));
        var withAlpha = T.Xddc(@"textures\t\big", [""], [6, 1], [diffuse, alpha, normal]);
        var withoutAlpha = T.Xddc(@"textures\t\big", [""], [1], [diffuse, normal]);

        var composed = OblivionXboxTextureContainer.TryRebuild(withAlpha, OblivionXboxTextureMember.NormalMap,
            out _, out var bounded);
        var alone = OblivionXboxTextureContainer.TryRebuild(withoutAlpha, OblivionXboxTextureMember.NormalMap,
            out _, out var footprint);

        Assert.False(composed);
        Assert.False(alone);
        Assert.Contains("compose to a 67108992-byte DDS", bounded, StringComparison.Ordinal);
        Assert.Contains("implies 16777216", footprint, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A member the container does not hold is refused, never another texture in its place: the glow map of a set
    ///     without kind 5, the normal map of an XDDO, the base of a set whose names are all variants.
    /// </summary>
    [Fact]
    public void MissingMembers_AreRefusedNeverSubstituted()
    {
        var set = T.Xddc("textures\\t\\post", ["_Dark.dds", "_Grey.dds"], [1],
        [
            T.Texture(T.Dxt1, 64, 64, T.SolidBc1(256, 6)),
            T.Texture(T.Dxt1, 64, 64, T.SolidBc1(256, 7)),
            T.Texture(T.Dxn, 64, 64, new byte[256 * 16])
        ]);
        var single = Single(T.Of(T.Dxt1), 64, 64, [T.SolidBc1(256, 8)]);

        Assert.False(OblivionXboxTextureContainer.TryRebuild(set, OblivionXboxTextureMember.GlowMap, out _,
            out var glow));
        Assert.False(OblivionXboxTextureContainer.TryRebuild(set, OblivionXboxTextureMember.Base, out _,
            out var missingBase));
        Assert.False(OblivionXboxTextureContainer.TryRebuild(single, OblivionXboxTextureMember.NormalMap, out _,
            out var normal));
        Assert.True(OblivionXboxTextureContainer.TryRebuild(set, OblivionXboxTextureMember.First, out var first,
            out _));
        Assert.Contains("kind 5", glow, StringComparison.Ordinal);
        Assert.Contains("'_Dark.dds'", missingBase, StringComparison.Ordinal);
        Assert.Contains("kind 1", normal, StringComparison.Ordinal);
        Assert.Equal(T.SolidBc1(256, 6), first[128..]);
    }

    /// <summary>
    ///     Every guard refuses with a sentence and never throws: the walk (a short file, a path past the end, a set's
    ///     trailing byte), the head, the fetch constant (an unknown format, a volume, too many levels) and the
    ///     footprint.
    /// </summary>
    [Theory]
    [InlineData("short")]
    [InlineData("path")]
    [InlineData("head")]
    [InlineData("footprint")]
    [InlineData("format")]
    [InlineData("dimension")]
    [InlineData("levels")]
    [InlineData("trailing")]
    public void Guards_RefuseWithASentence(string mutation)
    {
        var format = T.Of(T.Dxt1);
        var blocks = T.SolidBc1(16 * 16, 9);
        var good = Single(format, 64, 64, [blocks]);
        var payload = T.Payload(format, 64, 64, [blocks]).Payload;
        byte[] bytes = mutation switch
        {
            "short" => good[..6],
            "path" => WithWord(good, 4, 0x7FFF_FFFF),
            "head" => Flip(good, 8 + "textures\\t\\a".Length + 1),
            "footprint" => good[..^1],
            "format" => T.Xddo("textures\\t\\a", T.Fetch(format with { Code = 0x1A }, 64, 64, 1, 0), payload),
            "dimension" => T.Xddo("textures\\t\\a", T.Fetch(format, 64, 64, 1, 0, dimension: 2), payload),
            "levels" => T.Xddo("textures\\t\\a", T.Fetch(format, 64, 64, 9, 0), payload),
            _ => [.. T.Xddc("textures\\t\\a", [""], [], [T.Texture(T.Dxt1, 64, 64, blocks)]), 0]
        };

        var rebuilt = OblivionXboxTextureContainer.TryRebuild(bytes, OblivionXboxTextureMember.First, out var dds,
            out var refusal);

        Assert.True(OblivionXboxTextureContainer.TryRebuild(good, OblivionXboxTextureMember.First, out _, out _));
        Assert.False(rebuilt);
        Assert.Null(dds);
        Assert.False(string.IsNullOrWhiteSpace(refusal));
        Assert.EndsWith(".", refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The first texture's size comes from its fetch constant; an XDDO's stored path is read as written.
    /// </summary>
    [Fact]
    public void Walk_ReadsThePathTheSizeAndThePlaces()
    {
        var set = T.Xddc("textures\\creatures\\horse\\horse", ["", "_Black.dds"], [1],
        [
            T.Texture(T.Dxt1, 128, 64, T.SolidBc1(32 * 16, 1)),
            T.Texture(T.Dxt1, 128, 64, T.SolidBc1(32 * 16, 2)),
            T.Texture(T.Dxn, 64, 32, new byte[16 * 8 * 16])
        ]);

        Assert.True(OblivionXboxTextureContainer.TryReadSize(set, out var width, out var height));
        Assert.True(OblivionXboxTextureContainer.TryReadParts(set, out var path, out var parts, out _));
        Assert.Equal((128, 64), (width, height));
        Assert.Equal("textures\\creatures\\horse\\horse", path);
        Assert.Equal(WalkedSuffixes, parts.Select(static part => part.Suffix));
        Assert.Equal(WalkedKinds, parts.Select(static part => part.Kind));
        Assert.Equal(set.Length, parts[^1].PayloadOffset + parts[^1].PayloadBytes);
        Assert.True(OblivionXboxTextureContainer.IsSet(set));
        Assert.False(OblivionXboxTextureContainer.IsContainer("3XDO"u8));
    }

    private static byte[] Single(T.Format format, int width, int height, byte[][] levels, bool untile = true,
        bool swap = true)
    {
        var (payload, mipAddress) = T.Payload(format, width, height, levels, untile, swap);
        return T.Xddo("textures\\t\\a", T.Fetch(format, width, height, levels.Length, mipAddress), payload);
    }

    private static byte[] Rebuilt(byte[] container) => Rebuilt(container, OblivionXboxTextureMember.First);

    private static byte[] Rebuilt(byte[] container, OblivionXboxTextureMember member)
    {
        Assert.True(OblivionXboxTextureContainer.TryRebuild(container, member, out var dds, out var refusal), refusal);
        return dds;
    }

    private static int Word(byte[] bytes, int offset) =>
        (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset));

    private static (int R, int G, int B) Rgb(DecodedTexture texture, int x, int y)
    {
        var at = ((y * texture.Width) + x) * 4;
        return (texture.Pixels[at], texture.Pixels[at + 1], texture.Pixels[at + 2]);
    }

    private static void Solid(byte[] blocks, int index, ushort color)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(blocks.AsSpan(index * 8), color);
        BinaryPrimitives.WriteUInt16LittleEndian(blocks.AsSpan((index * 8) + 2), color);
    }

    private static byte[] WithWord(byte[] bytes, int offset, uint value)
    {
        var copy = bytes.ToArray();
        BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(offset), value);
        return copy;
    }

    private static byte[] Flip(byte[] bytes, int offset)
    {
        var copy = bytes.ToArray();
        copy[offset] ^= 0xFF;
        return copy;
    }
}
