using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The automap decoder (<see cref="BosAutomap" />) over hand-built automaps (<see cref="BosAutomapFixture" />): both PS2
///     forms, the Xbox P8 form, the CLUT and the layer alpha, every gate's refusal, and the near misses each test can tell
///     from the rule (a high-nibble-first direct read, a linear read of the swizzled upload, the rows reversed).
/// </summary>
public sealed class BosAutomapTests
{
    /// <summary>GS alphas of the test CLUT: 0 and 1 are never drawn, 2 is the faintest drawn, 0x40 and up near opaque.</summary>
    private static readonly int[] ClutAlphas = [0, 1, 2, 0x80, 0x40, 0x41, 10, 20, 30, 40, 50, 60, 70, 80, 90, 100];

    /// <summary>
    ///     ⚑ A direct automap of ODD width (5 x 3, as 7 of the 10 retail direct automaps are odd-width) reads as one PSMT4
    ///     stream, low nibble first, with no row padding: every texel back, the CLUT as stored, the header and transfer
    ///     fields reported. ⛔ The near miss a high-nibble-first reader makes (texel k from nibble k ^ 1) differs on every
    ///     texel of this raster, so it fails here.
    /// </summary>
    [Fact]
    public void Direct_OddWidth_ReadsOneStreamLowNibbleFirst()
    {
        const int width = 5;
        const int height = 3;
        var indices = Pattern(width, height, static (u, v) => (3 * u + 5 * v + 1) % 16);
        var bytes = BosAutomapFixture.Direct(width, height, indices, Clut());

        Assert.True(BosAutomap.TryParsePs2(bytes, "direct", out var automap, out var error), error);

        Assert.Equal(BosPlatform.Ps2, automap.Platform);
        Assert.Equal(BosAutomapForm.Ps2Direct, automap.Form);
        Assert.Equal((width, height), (automap.Width, automap.Height));
        Assert.Equal(indices, automap.Indices);
        Assert.Equal(Clut(), automap.Palette);
        Assert.Equal(0x2450u, automap.Flags);
        Assert.False(automap.IsSaturationBoosted);
        Assert.Equal(0x80, automap.GifOffset);
        Assert.Equal(37, automap.AllocationBlocks);
        Assert.Equal((2, 2, 5, 3, 1), (automap.TextureBufferWidth, automap.TransferBufferWidth,
            automap.TransferWidth, automap.TransferHeight, automap.TexelPackets));
        var highFirst = new byte[indices.Length];
        for (var k = 0; k < indices.Length; k++)
        {
            highFirst[k] = (k ^ 1) < indices.Length ? indices[k ^ 1] : (byte)0;
        }

        Assert.All(Enumerable.Range(0, indices.Length), k => Assert.NotEqual(indices[k], highFirst[k]));
    }

    /// <summary>
    ///     ⚑ A swizzled automap two PSMT4 pages wide and tall (130 x 129: TBW 4, the PSMCT32 rectangle 128 x 64 at DBW 2), its
    ///     upload split over two IMAGE packets (1,000 and 1,048 qwords), decodes through the closed form to exactly the
    ///     indices the fixture wrote through the GS model (PSMT4 nibble addresses read back through PSMCT32 addressing); the
    ///     same image in one IMAGE packet at GIF offset 0x80 decodes the same. ⛔ A plain linear PSMT4 read of the uploaded
    ///     words agrees on only 1,012 of the 16,770 texels (about 1 in 16, chance), so it fails here.
    /// </summary>
    [Fact]
    public void Swizzled_TwoImagePackets_MatchesTheGsModel()
    {
        const int width = 130;
        const int height = 129;
        var indices = Pattern(width, height, static (u, v) => (u * 7 + v * 13 + (u >> 3) * (v >> 2)) & 15);
        var bytes = BosAutomapFixture.Swizzled(width, height, indices, Clut(), 1000);

        Assert.True(BosAutomap.TryParsePs2(bytes, "swizzled", out var automap, out var error), error);

        Assert.Equal(BosAutomapForm.Ps2Swizzled, automap.Form);
        Assert.Equal(indices, automap.Indices);
        Assert.Equal(0x40, automap.GifOffset);
        Assert.Equal((4, 2, 128, 64, 2), (automap.TextureBufferWidth, automap.TransferBufferWidth,
            automap.TransferWidth, automap.TransferHeight, automap.TexelPackets));
        Assert.Equal(2 * 32 * 2 + 5, automap.AllocationBlocks);

        var single = BosAutomapFixture.Swizzled(width, height, indices, Clut(), 0, 0x80);
        Assert.True(BosAutomap.TryParsePs2(single, "single", out var one, out error), error);
        Assert.Equal(1, one.TexelPackets);
        Assert.Equal(indices, one.Indices);

        var data = BosAutomapFixture.SwizzledTexels(width, height, indices);
        var linear = 0;
        for (var k = 0; k < indices.Length; k++)
        {
            if (((data[k >> 1] >> (4 * (k & 1))) & 0xF) == indices[k])
            {
                linear++;
            }
        }

        Assert.Equal(1012, linear);
    }

    /// <summary>
    ///     The closed form's coordinates at a few texels (pinned regression values; the GS-model test above is the
    ///     independent check): the first 8 texels of row 0 are words 0..7 of row 0, nibble 0; row 2 moves them 4 words right
    ///     at nibble 1; u = 8 is nibble 2; u = 32 is word row 8; v = 16 is word column 8; the next page is 64 words right and
    ///     32 rows down.
    /// </summary>
    [Fact]
    public void SwizzledWord_ClosedForm()
    {
        Assert.Equal((0, 0, 0), BosAutomap.SwizzledWord(0, 0));
        Assert.Equal((7, 0, 0), BosAutomap.SwizzledWord(7, 0));
        Assert.Equal((4, 0, 1), BosAutomap.SwizzledWord(0, 2));
        Assert.Equal((0, 1, 0), BosAutomap.SwizzledWord(0, 1));
        Assert.Equal((0, 0, 2), BosAutomap.SwizzledWord(8, 0));
        Assert.Equal((0, 8, 0), BosAutomap.SwizzledWord(32, 0));
        Assert.Equal((8, 0, 0), BosAutomap.SwizzledWord(0, 16));
        Assert.Equal((64, 32, 0), BosAutomap.SwizzledWord(128, 128));
    }

    /// <summary>
    ///     ⚑ CLUT identity: a 16 x 1 automap of indices 0..15 shows each texel in its OWN stored word's RGB, never the
    ///     neighbor's (i ^ 1, the near miss that wins one retail level by MAD alone), and never through a CSM1 swap (a
    ///     16-entry CLUT has none).
    /// </summary>
    [Fact]
    public void Clut_IndexReadsItsOwnStoredWord()
    {
        var indices = Pattern(16, 1, static (u, _) => u);
        var clut = Clut();
        Assert.True(BosAutomap.TryParsePs2(BosAutomapFixture.Direct(16, 1, indices, clut), "clut", out var automap,
            out var error), error);

        for (var i = 0; i < 16; i++)
        {
            var rgb = ((int)automap.Rgba[4 * i], (int)automap.Rgba[4 * i + 1], (int)automap.Rgba[4 * i + 2]);
            Assert.Equal(Rgb(clut[i]), rgb);
            Assert.NotEqual(Rgb(clut[i ^ 1]), rgb);
        }
    }

    /// <summary>
    ///     ⚑ The layer alpha of the fully revealed map (Af = 255, As = (At x 255) &gt;&gt; 7): At 0 and 1 are never drawn
    ///     (TEST GREATER 1), At 2 is 6, 0x40 is 253, 0x41 and up 255 (As above 128 clamped); the decoded RGBA carries the
    ///     same. The Xbox's stored a' reads back as a' / 2 (ASSUMED): 254 is opaque, 4 is 6, 3 is never drawn.
    /// </summary>
    [Fact]
    public void LayerAlpha_IsWhatTheFullyRevealedDrawShows()
    {
        Assert.Equal(0, BosAutomap.LayerAlpha(0));
        Assert.Equal(0, BosAutomap.LayerAlpha(1));
        Assert.Equal(6, BosAutomap.LayerAlpha(2));
        Assert.Equal(253, BosAutomap.LayerAlpha(0x40));
        Assert.Equal(255, BosAutomap.LayerAlpha(0x41));
        Assert.Equal(255, BosAutomap.LayerAlpha(0x80));
        Assert.Equal(127, BosAutomap.XboxGsAlpha(254));
        Assert.Equal(6, BosAutomap.LayerAlpha(BosAutomap.XboxGsAlpha(4)));
        Assert.Equal(0, BosAutomap.LayerAlpha(BosAutomap.XboxGsAlpha(3)));

        var indices = Pattern(4, 1, static (u, _) => u);
        Assert.True(BosAutomap.TryParsePs2(BosAutomapFixture.Direct(4, 1, indices, Clut()), "alpha", out var automap,
            out var error), error);
        Assert.Equal((0, 0, 6, 255),
            ((int)automap.Rgba[3], (int)automap.Rgba[7], (int)automap.Rgba[11], (int)automap.Rgba[15]));
        Assert.Equal((0, 1, 2, 0x80), (automap.GsAlphaAt(0, 0), automap.GsAlphaAt(1, 0), automap.GsAlphaAt(2, 0),
            automap.GsAlphaAt(3, 0)));
    }

    /// <summary>
    ///     The Xbox automap is an ordinary P8 texture: 3 x 2 indices into a 256-entry palette as stored, flags 0xC454, the
    ///     alpha through a' / 2, and the RGB the game draws, through the clump upload's saturation boost (bit 0x08 clear):
    ///     stored (200, 55, 88) shows as (226, 37, 80) and (7, 248, 21) as (0, 255, 0), the executable's own output; no PS2
    ///     field is reported. ⛔ Controls: the stored RGB is not what the layer shows, and the header's bit 0x08 (flags
    ///     0xC45C) keeps it.
    /// </summary>
    [Fact]
    public void Xbox_IsAnOrdinaryP8Texture()
    {
        var palette = new uint[256];
        for (var i = 0; i < 256; i++)
        {
            palette[i] = Color(i, 255 - i, (i * 3) & 0xFF, i == 7 ? 254 : 4);
        }

        byte[] indices = [7, 1, 2, 200, 7, 0];
        Assert.True(BosAutomap.TryParseXbox(BosAutomapFixture.Xbox(3, 2, indices, palette), "xbox", out var automap,
            out var error), error);

        Assert.Equal(BosPlatform.Xbox, automap.Platform);
        Assert.Equal(BosAutomapForm.XboxP8, automap.Form);
        Assert.Equal((3, 2), (automap.Width, automap.Height));
        Assert.Equal(indices, automap.Indices);
        Assert.Equal(palette, automap.Palette);
        Assert.Equal(0xC454u, automap.Flags);
        Assert.Equal((0, 0, 0), (automap.GifQwords, automap.TransferWidth, automap.TexelPackets));
        Assert.True(automap.IsSaturationBoosted);
        Assert.Equal((0, 255, 0, 255), Pixel(automap.Rgba, 0));
        Assert.Equal((0, 255, 0, 6), Pixel(automap.Rgba, 1));
        Assert.Equal((226, 37, 80, 6), Pixel(automap.Rgba, 3));
        Assert.Equal(127, automap.GsAlphaAt(0, 0));

        // ⛔ Controls: the stored RGB, which the opt-out bit keeps.
        Assert.NotEqual((200, 55, 88, 6), Pixel(automap.Rgba, 3));
        var optOut = BosAutomapFixture.Xbox(3, 2, indices, palette);
        BinaryPrimitives.WriteUInt32LittleEndian(optOut.AsSpan(4), 0xC45C);
        Assert.True(BosAutomap.TryParseXbox(optOut, "kept", out var kept, out error), error);
        Assert.False(kept.IsSaturationBoosted);
        Assert.Equal(palette, kept.Palette);
        Assert.Equal((7, 248, 21, 255), Pixel(kept.Rgba, 0));
        Assert.Equal((200, 55, 88, 6), Pixel(kept.Rgba, 3));
    }

    /// <summary>
    ///     ⛔ The walk must end exactly at the declared <c>+6</c> qwords: one qword more declared (a zero qword after the
    ///     packets) is an empty tag where the packets have ended; one fewer leaves the texel IMAGE packet running past it.
    /// </summary>
    [Fact]
    public void Walk_NotEndingAtTheDeclaredQwords_IsRefused()
    {
        var bytes = DirectAutomap();
        var qwords = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(6));

        var longer = new byte[bytes.Length + 16];
        bytes.CopyTo(longer, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(longer.AsSpan(6), (ushort)(qwords + 1));
        Assert.False(BosAutomap.TryParsePs2(longer, "early", out _, out var error));
        Assert.Contains("an empty GIF tag", error, StringComparison.Ordinal);
        Assert.Contains("the packets end before the declared", error, StringComparison.Ordinal);

        var shorter = (byte[])bytes.Clone();
        BinaryPrimitives.WriteUInt16LittleEndian(shorter.AsSpan(6), (ushort)(qwords - 1));
        Assert.False(BosAutomap.TryParsePs2(shorter, "past", out _, out error));
        Assert.Contains("runs past the declared", error, StringComparison.Ordinal);
    }

    /// <summary>⛔ A texel transfer that is neither PSMT4 nor PSMCT32 is refused with its DPSM, never guessed.</summary>
    [Fact]
    public void UnknownTexelDpsm_IsRefusedWithItsValue()
    {
        var bytes = DirectAutomap();
        bytes[BosAutomapFixture.TexelBitbltbuf(0x80) + 7] = 0x13;

        Assert.False(BosAutomap.TryParsePs2(bytes, "dpsm", out _, out var error));

        Assert.Contains("BITBLTBUF DPSM is 0x13, neither PSMT4", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⛔ Every other gate refuses with its reason: a short header, flags other than 0x2450, a TEX0 that is not PSMT4, a
    ///     CLUT transfer that is not 8 x 2, a TRXPOS other than (0, 0), a direct transfer whose DBW is not TBW and a swizzled
    ///     one whose DBW is not TBW / 2.
    /// </summary>
    [Fact]
    public void Gates_RefuseWithTheirReasons()
    {
        Assert.False(BosAutomap.TryParsePs2(new byte[16], "short", out _, out var error));
        Assert.Contains("shorter than the 32-byte automap header", error, StringComparison.Ordinal);

        AssertRefused(bytes => bytes[8] = 0x51, "flags 0x2451 at +8");
        AssertRefused(bytes => bytes[0xC + 1] = 0x04, "names PSM 0x10, not PSMT4 (0x14)");
        AssertRefused(bytes => bytes[0x80 + 0x30] = 16, "the first transfer is not the 8 x 2 PSMCT32 CLUT");
        AssertRefused(bytes => bytes[0x80 + 0x20 + 4] = 1, "transfer 0 has TRXPOS 0x100000000");
        AssertRefused(bytes => bytes[BosAutomapFixture.TexelBitbltbuf(0x80) + 6] = 3,
            "the direct (PSMT4) transfer is DBW 3");

        var swizzled = BosAutomapFixture.Swizzled(130, 129, new byte[130 * 129], Clut(), 0);
        swizzled[BosAutomapFixture.TexelBitbltbuf(0x40) + 6] = 3;
        Assert.False(BosAutomap.TryParsePs2(swizzled, "swizzled", out _, out error));
        Assert.Contains("the swizzled (PSMCT32) transfer is DBW 3", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A world routes its automap by its console: the S1 Xbox world fixture's 2 x 2 P8 automap decodes (every texel index
    ///     0x44, RGB 68 and a' 68 read back as At 34, layer alpha 133); the S1 PS2 world fixture's one-qword placeholder is
    ///     refused (its TEX0 is 0, PSM 0x00); a world whose header <c>+0x6C</c> is 0 (the S7 ground fixture) has none.
    /// </summary>
    [Fact]
    public void World_RoutesByItsConsole()
    {
        var xbox = BosWorldFile.Parse(BosWorldFixture.Build(BosPlatform.Xbox).Bytes, BosPlatform.Xbox, "xbox world");
        Assert.True(BosAutomap.TryRead(xbox, out var automap, out var error), error);
        Assert.Equal(BosAutomapForm.XboxP8, automap.Form);
        Assert.All(automap.Indices, static index => Assert.Equal((byte)0x44, index));
        Assert.Equal(4, automap.Indices.Length);
        Assert.True(automap.IsSaturationBoosted);
        Assert.Equal((68, 68, 68, 133), Pixel(automap.Rgba, 3));

        var ps2 = BosWorldFile.Parse(BosWorldFixture.Build(BosPlatform.Ps2).Bytes, BosPlatform.Ps2, "ps2 world");
        Assert.False(BosAutomap.TryRead(ps2, out _, out error));
        Assert.Equal("ps2 world automap: TEX0 at +0xC names PSM 0x00, not PSMT4 (0x14).", error);

        Assert.False(BosAutomap.TryRead(BosLevelSceneGroundFixture.ParsedWorld(), out _, out error));
        Assert.Equal("ground fixture: the world has no automap (header +0x6C is 0).", error);
    }

    /// <summary>The test CLUT: entry i is (16 i + 3, 250 - 13 i, 37 i mod 256) with <see cref="ClutAlphas" />[i].</summary>
    private static uint[] Clut()
    {
        var clut = new uint[16];
        for (var i = 0; i < 16; i++)
        {
            clut[i] = Color(16 * i + 3, 250 - 13 * i, (37 * i) & 0xFF, ClutAlphas[i]);
        }

        return clut;
    }

    private static uint Color(int r, int g, int b, int a)
    {
        return (uint)(r | (g << 8) | (b << 16) | (a << 24));
    }

    private static (int R, int G, int B) Rgb(uint color)
    {
        return ((int)(color & 0xFF), (int)((color >> 8) & 0xFF), (int)((color >> 16) & 0xFF));
    }

    private static (int R, int G, int B, int A) Pixel(byte[] rgba, int texel)
    {
        return (rgba[4 * texel], rgba[4 * texel + 1], rgba[4 * texel + 2], rgba[4 * texel + 3]);
    }

    private static byte[] Pattern(int width, int height, Func<int, int, int> index)
    {
        var indices = new byte[width * height];
        for (var v = 0; v < height; v++)
        {
            for (var u = 0; u < width; u++)
            {
                indices[v * width + u] = (byte)(index(u, v) & 0xF);
            }
        }

        return indices;
    }

    private static byte[] DirectAutomap()
    {
        return BosAutomapFixture.Direct(5, 3, Pattern(5, 3, static (u, v) => (3 * u + 5 * v + 1) % 16), Clut());
    }

    private static void AssertRefused(Action<byte[]> patch, string reason)
    {
        var bytes = DirectAutomap();
        patch(bytes);
        Assert.False(BosAutomap.TryParsePs2(bytes, "gate", out _, out var error));
        Assert.Contains(reason, error, StringComparison.Ordinal);
    }
}
