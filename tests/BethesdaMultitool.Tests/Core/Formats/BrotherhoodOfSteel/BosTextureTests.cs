using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Vectors for the Fallout: Brotherhood of Steel <c>.tex</c> texture: a 0x80 header, a CLUT
///     transfer in CSM1 order, and PSMT8 texels uploaded as PSMCT32 in the GS block layout.
///     <para>
///         The swizzle oracle is the game's OWN block table (<c>0x0019F400</c>), transcribed from
///         the decompile and pinned below by literals computed from that formula outside this
///         code base — not the GS address tables the decoder uses. A decoder built on wrong GS
///         tables would read every one of the 256 texels somewhere else.
///     </para>
/// </summary>
public sealed class BosTextureTests
{
    private const int RegisterBitbltbuf = 0x50;
    private const int RegisterTrxpos = 0x51;
    private const int RegisterTrxreg = 0x52;
    private const int RegisterTrxdir = 0x53;

    /// <summary>
    ///     The TEX0 low word the builder writes by default: TBW 2, PSM 0x13, TW = TH = 6, TCC 1 and TFX 0 (MODULATE), the
    ///     sprite-path textures' function, whose alpha keeps the GS convention.
    /// </summary>
    internal const uint ModulatePacked = 0x1664C2;

    /// <summary>The same word with TFX 3 (HIGHLIGHT2), every object texture's: alpha a transparency.</summary>
    internal const uint Highlight2Packed = 0x7664C2;

    /// <summary>
    ///     The first 16 entries of the game's block table, evaluated by hand from the two helpers
    ///     <c>0x0019F368</c> / <c>0x0019F398</c>: transfer byte p carries texel table[p] of the 16×16 tile.
    /// </summary>
    private static readonly byte[] GameTableHead = [0, 36, 8, 44, 1, 37, 9, 45, 2, 38, 10, 46, 3, 39, 11, 47];

    private static byte[] AdPacket(params (int Register, ulong Data)[] registers)
    {
        var b = new byte[16 + registers.Length * 16];
        BinaryPrimitives.WriteUInt64LittleEndian(b,
            (ulong)registers.Length | (1UL << 15) | (1UL << 60)); // NLOOP, EOP, NREG=1, FLG=0
        BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(8), 0xE); // A+D
        for (var i = 0; i < registers.Length; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(b.AsSpan(16 + i * 16), registers[i].Data);
            b[16 + i * 16 + 8] = (byte)registers[i].Register;
        }

        return b;
    }

    private static byte[] ImagePacket(byte[] data)
    {
        var b = new byte[16 + data.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(b,
            (ulong)(data.Length / 16) | (1UL << 15) | (2UL << 58)); // FLG=2 IMAGE
        data.CopyTo(b.AsSpan(16));
        return b;
    }

    private static byte[] Transfer(int dbw, int x, int y, int w, int h, byte[] data)
    {
        var bitbltbuf = (ulong)dbw << 48; // DBP 0, DBW, DPSM 0 = PSMCT32
        var trxpos = ((ulong)x << 32) | ((ulong)y << 48);
        var trxreg = (uint)w | ((ulong)(uint)h << 32);
        return
        [
            .. AdPacket((RegisterBitbltbuf, bitbltbuf), (RegisterTrxpos, trxpos), (RegisterTrxreg, trxreg),
                (RegisterTrxdir, 0)),
            .. ImagePacket(data)
        ];
    }

    private static byte[] Texture(int width, int height, uint flags, params byte[][] packets)
    {
        return Texture(width, height, flags, ModulatePacked, packets);
    }

    private static byte[] Texture(int width, int height, uint flags, uint packed, params byte[][] packets)
    {
        var payload = packets.SelectMany(p => p).ToArray();
        var b = new byte[BosTexture.HeaderLength + payload.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), (ushort)height);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(6), (ushort)(payload.Length / 16));
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0xc), packed);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x10), 0x80);
        payload.CopyTo(b.AsSpan(BosTexture.HeaderLength));
        return b;
    }

    /// <summary>The CLUT as the disc stores it: logical entry i at CSM1 slot i with bits 3 and 4 swapped.</summary>
    private static byte[] ClutBytes(uint[] logical)
    {
        var b = new byte[1024];
        for (var i = 0; i < 256; i++)
        {
            var slot = (i & ~0x18) | ((i & 8) << 1) | ((i & 16) >> 1);
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(slot * 4), logical[i]);
        }

        return b;
    }

    private static uint[] TestClut()
    {
        var clut = new uint[256];
        for (var i = 0; i < 256; i++)
        {
            var alpha = (i & 1) == 0 ? 0x80u : 0x40u;
            clut[i] = (uint)i | ((uint)(255 - i) << 8) | ((uint)(i ^ 0x5A) << 16) | (alpha << 24);
        }

        return clut;
    }

    /// <summary>A 16×16 tile swizzled by the GAME'S table: transfer byte p carries texel table[p].</summary>
    private static byte[] SwizzleTile(byte[] indices)
    {
        var table = BosGsLayout.BuildGameBlockTable();
        var block = new byte[256];
        for (var p = 0; p < 256; p++)
        {
            block[p] = indices[table[p]];
        }

        return block;
    }

    [Fact]
    public void GameBlockTable_MatchesTheDecompiledFormulaAndIsAPermutation()
    {
        var table = BosGsLayout.BuildGameBlockTable();

        Assert.Equal(GameTableHead, table.Take(16));
        Assert.Equal(256, table.Distinct().Count());
    }

    [Fact]
    public void Csm1ClutIndex_SwapsEntriesEightToFifteenWithSixteenToTwentyThree()
    {
        Assert.Equal(0, BosGsLayout.Csm1ClutIndex(0));
        Assert.Equal(16, BosGsLayout.Csm1ClutIndex(8));
        Assert.Equal(8, BosGsLayout.Csm1ClutIndex(16));
        Assert.Equal(24, BosGsLayout.Csm1ClutIndex(24));
        Assert.Equal(48, BosGsLayout.Csm1ClutIndex(40));
        Assert.Equal(255, BosGsLayout.Csm1ClutIndex(255));
    }

    [Fact]
    public void Parse_UnswizzlesATileThroughTheGsLayoutToTheGamesOwnBlockTable()
    {
        // Every texel a distinct index (7 is coprime with 256), so a wrong address maps to a wrong colour.
        var indices = Enumerable.Range(0, 256).Select(t => (byte)(t * 7 + 3)).ToArray();
        var clut = TestClut();
        var bytes = Texture(16, 16, 0x14,
            Transfer(1, 0, 0, 16, 16, ClutBytes(clut)),
            Transfer(1, 0, 0, 8, 8, SwizzleTile(indices)));

        var texture = BosTexture.Parse(bytes, "tile.tex");

        Assert.Equal(16, texture.Width);
        Assert.Equal(16, texture.Height);
        Assert.False(texture.IsTrueColour);
        Assert.True(texture.IsFullyCovered);
        Assert.Equal(2, texture.Uploads.Count);
        Assert.Equal(0x13, texture.PixelStorageFormat);
        Assert.Equal(indices, texture.Indices);
        for (var t = 0; t < 256; t++)
        {
            var colour = clut[indices[t]];
            Assert.Equal((byte)colour, texture.Rgba[t * 4]);
            Assert.Equal((byte)(colour >> 8), texture.Rgba[t * 4 + 1]);
            Assert.Equal((byte)(colour >> 16), texture.Rgba[t * 4 + 2]);
            Assert.Equal((indices[t] & 1) == 0 ? 255 : 128, texture.Rgba[t * 4 + 3]);
        }
    }

    [Fact]
    public void Parse_PlacesHandComputedTransferBytesOnTheirTexels()
    {
        // Evaluated by hand from 0x0019F368/0x0019F398 for a = 0..1, b = 0: transfer byte 1 is
        // texel 36 (row 2, column 4), byte 2 is texel 8 (row 0, column 8), byte 4 is texel 1
        // (row 0, column 1). Neither the game table nor the GS address tables are consulted here.
        var block = new byte[256];
        block[1] = 0xAA;
        block[2] = 0xBB;
        block[4] = 0xCC;
        var texture = BosTexture.Parse(
            Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(TestClut())), Transfer(1, 0, 0, 8, 8, block)),
            "hand.tex");

        Assert.Equal(0xAA, texture.Indices![2 * 16 + 4]);
        Assert.Equal(0xBB, texture.Indices[8]);
        Assert.Equal(0xCC, texture.Indices[1]);
        Assert.Equal(0, texture.Indices[36 + 1]);
        Assert.Equal(253, texture.Indices.Count(i => i == 0));
    }

    [Fact]
    public void Parse_ReadsTheClutInCsm1Order()
    {
        // Logical entry 8 is stored at slot 16: a decoder reading the CLUT linearly would hand
        // texel index 8 the colour of entry 16.
        var clut = TestClut();
        Assert.Equal(8u, clut[8] & 0xFF);
        Assert.Equal(16u, clut[16] & 0xFF);

        var indices = new byte[256];
        Array.Fill(indices, (byte)8);
        var texture = BosTexture.Parse(
            Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(clut)),
                Transfer(1, 0, 0, 8, 8, SwizzleTile(indices))),
            "clut.tex");

        Assert.Equal(clut, texture.Clut);
        Assert.Equal(8, texture.Rgba[0]);
        Assert.Equal(255 - 8, texture.Rgba[1]);
    }

    [Fact]
    public void Parse_TreatsAnAlphaOfZeroOrOneOnEverySampledTexelAsACoverageFlag()
    {
        // 2,137 shipped CLUT textures sample nothing but GS alpha 0 or 1 (1/128 is no visible
        // surface in any blend mode). Entry 5 is alpha 0 and entry 9 alpha 1 here; the graded
        // entries 0x40/0x80 exist in the CLUT but no texel samples them, so the flag still holds.
        var clut = TestClut();
        clut[5] = 0x00112233u;
        clut[9] = 0x01445566u;
        var indices = new byte[256];
        Array.Fill(indices, (byte)9);
        indices[3] = 5;
        var texture = BosTexture.Parse(
            Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(clut)),
                Transfer(1, 0, 0, 8, 8, SwizzleTile(indices))),
            "flag.tex");

        Assert.True(texture.AlphaIsFlag);
        Assert.Equal(255, texture.Rgba[3]);
        Assert.Equal(0, texture.Rgba[3 * 4 + 3]);
        Assert.Equal(0x66, texture.Rgba[0]);

        // One sampled texel at alpha 2 and the texture is graded: 0x80 → 255, 2 → 4, 1 → 2.
        clut[7] = 0x02000000u;
        indices[4] = 7;
        indices[5] = 0;
        var graded = BosTexture.Parse(
            Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(clut)),
                Transfer(1, 0, 0, 8, 8, SwizzleTile(indices))),
            "graded.tex");
        Assert.False(graded.AlphaIsFlag);
        Assert.Equal(2, graded.Rgba[3]);
        Assert.Equal(4, graded.Rgba[4 * 4 + 3]);
        Assert.Equal(255, graded.Rgba[5 * 4 + 3]);
    }

    [Fact]
    public void Parse_RendersTexelsNoTransferWroteAsTransparent()
    {
        // 462 shipped textures upload less than w/2 × h/2. A 32×16 texture whose only pixel
        // transfer is the left 8×8 PSMCT32 quarter covers its left 16 columns only.
        var indices = new byte[256];
        Array.Fill(indices, (byte)2);
        var clut = TestClut();
        var texture = BosTexture.Parse(
            Texture(32, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(clut)),
                Transfer(1, 0, 0, 8, 8, SwizzleTile(indices))),
            "half.tex");

        Assert.Equal(256, texture.CoveredTexels);
        Assert.False(texture.IsFullyCovered);
        Assert.Equal(255, texture.Rgba[(0 * 32 + 15) * 4 + 3]);
        Assert.Equal(0, texture.Rgba[(0 * 32 + 16) * 4 + 3]);
        Assert.Equal(0, texture.Rgba[(15 * 32 + 31) * 4 + 3]);
    }

    [Fact]
    public void Parse_DecodesATrueColourTextureWithoutAClut()
    {
        // The three flag-0x20 textures: one PSMCT32 transfer that IS the image.
        var pixels = new byte[16 * 16 * 4];
        for (var i = 0; i < 256; i++)
        {
            pixels[i * 4] = (byte)i;
            pixels[i * 4 + 1] = (byte)(i * 3);
            pixels[i * 4 + 2] = (byte)(255 - i);
            pixels[i * 4 + 3] = 0x80;
        }

        // PSMCT32 written and read through the same layout is the identity, so the transfer
        // order of a 16×16 image at dbw 1 is what the texels come back as.
        var texture = BosTexture.Parse(Texture(16, 16, 0x420, Transfer(1, 0, 0, 16, 16, pixels)), "true.tex");

        Assert.True(texture.IsTrueColour);
        Assert.Null(texture.Indices);
        Assert.True(texture.IsFullyCovered);
        for (var i = 0; i < 256; i++)
        {
            Assert.Equal(pixels[i * 4], texture.Rgba[i * 4]);
            Assert.Equal(pixels[i * 4 + 2], texture.Rgba[i * 4 + 2]);
            Assert.Equal(255, texture.Rgba[i * 4 + 3]);
        }
    }

    [Fact]
    public void Parse_RefusesAClutlessTextureWithoutTheTrueColourFlag()
    {
        // An 8×8 first transfer is not a CLUT; with flag 0x20 clear the file fits neither reading.
        var error = Assert.Throws<InvalidDataException>(() =>
            BosTexture.Parse(Texture(16, 16, 0x14, Transfer(1, 0, 0, 8, 8, new byte[256])), "odd.tex"));
        Assert.Contains("flag 0x20", error.Message, StringComparison.Ordinal);

        // And a CLUT that is followed by nothing is refused too.
        var lonely = Assert.Throws<InvalidDataException>(() =>
            BosTexture.Parse(Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(TestClut()))), "clut.tex"));
        Assert.Contains("no pixel transfer", lonely.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Parse_RequiresThePacketWalkToConsumeTheDeclaredPayloadExactly()
    {
        // A zero qword the header DECLARES is a GIF tag that is neither A+D nor IMAGE, and is refused. The same
        // sixteen bytes left undeclared are a pad, which the next test accepts.
        var indices = new byte[256];
        var good = Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(TestClut())),
            Transfer(1, 0, 0, 8, 8, SwizzleTile(indices)));
        var trailing = new byte[good.Length + 16];
        good.CopyTo(trailing, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(trailing.AsSpan(6), (ushort)((trailing.Length - 0x80) / 16));

        var error = Assert.Throws<InvalidDataException>(() => BosTexture.Parse(trailing, "tail.tex"));
        Assert.Contains("neither A+D nor IMAGE", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ 107 retail sections are 1,616 bytes whose header declares 64, 96 or 224 fewer, all zero: the section was
    ///     sized for a full 8 × 8 PSMCT32 block and the header declares only the rows the pixel transfer fills (8 × 6,
    ///     8 × 5, 8 × 1). The game sends +6 qwords from +0x10 (D2_QWC at <c>0x00138F38</c>), so the pad never reaches
    ///     the GS: a padded texture must decode to exactly the image of the same bytes without the pad.
    /// </summary>
    [Theory]
    [InlineData(16)]
    [InlineData(64)]
    [InlineData(96)]
    [InlineData(224)]
    public void Parse_DecodesATextureFollowedByAZeroPadAsItDecodesWithout(int pad)
    {
        var indices = Enumerable.Range(0, 256).Select(t => (byte)(t * 7 + 3)).ToArray();
        var exact = Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(TestClut())),
            Transfer(1, 0, 0, 8, 8, SwizzleTile(indices)));
        var padded = new byte[exact.Length + pad];
        exact.CopyTo(padded, 0);

        Assert.True(BosTexture.IsTexture(padded));
        var plain = BosTexture.Parse(exact, "exact.tex");
        var texture = BosTexture.Parse(padded, "padded.tex");

        Assert.Equal(0, plain.TrailingPadLength);
        Assert.Equal(pad, texture.TrailingPadLength);
        Assert.Equal(plain.PayloadQwords, texture.PayloadQwords);
        Assert.Equal(plain.Uploads, texture.Uploads);
        Assert.Equal(indices, texture.Indices);
        Assert.Equal(plain.Rgba, texture.Rgba);
        Assert.Equal(256, texture.CoveredTexels);
    }

    /// <summary>
    ///     The pad is accepted only when it is all zero, a whole number of qwords and at most 224 bytes (the largest
    ///     retail pad on a section that decodes). 240 is one qword past the bound; 1,472 is the near miss below; a
    ///     single non-zero byte anywhere in the pad, or a pad that is not whole qwords, is refused as before.
    /// </summary>
    [Theory]
    [InlineData(240, -1)]
    [InlineData(1472, -1)]
    [InlineData(8, -1)]
    [InlineData(4, -1)]
    [InlineData(64, 0)]
    [InlineData(64, 63)]
    [InlineData(224, 223)]
    public void IsTexture_RefusesATailThatIsNotAWholeQwordZeroPadOfAtMost224Bytes(int tail, int nonZeroAt)
    {
        var exact = Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(TestClut())),
            Transfer(1, 0, 0, 8, 8, SwizzleTile(new byte[256])));
        var tailed = new byte[exact.Length + tail];
        exact.CopyTo(tailed, 0);
        if (nonZeroAt >= 0)
        {
            tailed[exact.Length + nonZeroAt] = 0x01;
        }

        Assert.False(BosTexture.IsTexture(tailed));
        Assert.False(BosTexture.TryParse(tailed, "tail.tex", out _, out var error));
        Assert.Contains("not a .tex", error, StringComparison.Ordinal);
        Assert.Contains("224 zero bytes", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚠ THE NEAR MISS, modeled on the two retail sections a looser rule would admit: SFX.CLP #2B6F780D (128 × 128,
    ///     flags 0x280) and #65389D9E (128 × 64, flags 0x80) are 1,616-byte sections whose header passes every gate but
    ///     the length. +6 declares ONE qword, an empty A+D packet (NLOOP 0), and 1,472 zero bytes follow. A rule that
    ///     accepted any zero tail would type them as textures; Parse then refuses them (no IMAGE transfer), and
    ///     SpriteRenderPipeline, which parses every texture a clump's probe finds, would throw on all of SFX.CLP.
    /// </summary>
    [Fact]
    public void IsTexture_RefusesTheImagelessPlaceholderShapeAndAHeaderThatDeclaresNoPayload()
    {
        var placeholder = new byte[1616];
        BinaryPrimitives.WriteUInt16LittleEndian(placeholder, 128);
        BinaryPrimitives.WriteUInt16LittleEndian(placeholder.AsSpan(2), 128);
        BinaryPrimitives.WriteUInt16LittleEndian(placeholder.AsSpan(4), 160);
        BinaryPrimitives.WriteUInt16LittleEndian(placeholder.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(placeholder.AsSpan(8), 0x280);
        BinaryPrimitives.WriteUInt32LittleEndian(placeholder.AsSpan(0xc), 0x77082);
        BinaryPrimitives.WriteUInt32LittleEndian(placeholder.AsSpan(0x10), 0x80);
        BinaryPrimitives.WriteUInt64LittleEndian(placeholder.AsSpan(0x80), (1UL << 15) | (1UL << 60)); // NLOOP 0, EOP, A+D
        BinaryPrimitives.WriteUInt64LittleEndian(placeholder.AsSpan(0x88), 0xE);

        Assert.False(BosTexture.IsTexture(placeholder));

        // Its declared bytes alone are exact, so they pass the probe and then fail the parse: not a texture in any
        // reading of the length.
        var declared = placeholder.AsSpan(0, 0x90).ToArray();
        Assert.True(BosTexture.IsTexture(declared));
        var error = Assert.Throws<InvalidDataException>(() => BosTexture.Parse(declared, "placeholder.tex"));
        Assert.Contains("no IMAGE transfer", error.Message, StringComparison.Ordinal);

        // A header that declares no payload at all is refused however short the zero bytes after it, as it was
        // when the length had to be exact (+6 = 0 could never equal a length of at least 0x90).
        var empty = (byte[])placeholder.Clone();
        BinaryPrimitives.WriteUInt16LittleEndian(empty.AsSpan(6), 0);
        Assert.False(BosTexture.IsTexture(empty.AsSpan(0, 0x90)));
        Assert.False(BosTexture.IsTexture(empty.AsSpan(0, 0x80 + 224)));
    }

    [Fact]
    public void FindTextureSections_ClaimsAPaddedTextureButNotThePlaceholderShape()
    {
        var exact = Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(TestClut())),
            Transfer(1, 0, 0, 8, 8, SwizzleTile(new byte[256])));
        var padded = new byte[exact.Length + 64];
        exact.CopyTo(padded, 0);
        var placeholder = new byte[1616];
        BinaryPrimitives.WriteUInt16LittleEndian(placeholder, 128);
        BinaryPrimitives.WriteUInt16LittleEndian(placeholder.AsSpan(2), 64);
        BinaryPrimitives.WriteUInt16LittleEndian(placeholder.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(placeholder.AsSpan(0x10), 0x80);
        BinaryPrimitives.WriteUInt64LittleEndian(placeholder.AsSpan(0x80), (1UL << 15) | (1UL << 60));
        BinaryPrimitives.WriteUInt64LittleEndian(placeholder.AsSpan(0x88), 0xE);
        var entries = new List<BosClumpFixture.Entry>
        {
            new(BosAssetHash.Compute("flies01.tex"), padded),
            new(BosAssetHash.Compute("placeholder.tex"), placeholder),
            new(BosAssetHash.Compute("exptable.exp"), new byte[300])
        };
        var b = BosClumpFixture.Build(256, entries, "bar.clp");
        var clump = BosClumpFile.Parse(b, "BAR.CLP");

        var found = Assert.Single(BosTexture.FindTextureSections(b, clump));
        Assert.Equal(BosAssetHash.Compute("flies01.tex"), found.Tag);
        Assert.Equal(64, BosTexture.Parse(BosClumpFile.Read(b, found), "flies01.tex").TrailingPadLength);
    }

    [Fact]
    public void IsTexture_RequiresTheHeaderRelations()
    {
        var indices = new byte[256];
        var good = Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(TestClut())),
            Transfer(1, 0, 0, 8, 8, SwizzleTile(indices)));
        Assert.True(BosTexture.IsTexture(good));

        var wrongQwords = (byte[])good.Clone();
        BinaryPrimitives.WriteUInt16LittleEndian(wrongQwords.AsSpan(6), 1);
        Assert.False(BosTexture.IsTexture(wrongQwords));

        var wrongGifOffset = (byte[])good.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(wrongGifOffset.AsSpan(0x10), 0x90);
        Assert.False(BosTexture.IsTexture(wrongGifOffset));

        var relocated = (byte[])good.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(relocated.AsSpan(0x1c), 0xFFFFFFFF);
        Assert.False(BosTexture.IsTexture(relocated));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0x40, 128)]
    [InlineData(0x7F, 253)]
    [InlineData(0x80, 255)]
    [InlineData(0xFF, 255)]
    public void ScaleAlpha_TreatsGsZeroEightyAsOpaque(int gs, int expected)
    {
        Assert.Equal(expected, BosTexture.ScaleAlpha((byte)gs));
    }

    [Fact]
    public void FindTextureSections_ReportsOnlyTexShapedSections()
    {
        var tex = Texture(16, 16, 0x14, Transfer(1, 0, 0, 16, 16, ClutBytes(TestClut())),
            Transfer(1, 0, 0, 8, 8, SwizzleTile(new byte[256])));
        var entries = new List<BosClumpFixture.Entry>
        {
            new(BosAssetHash.Compute("halo1.tex"), tex),
            new(BosAssetHash.Compute("exptable.exp"), new byte[300])
        };
        var b = BosClumpFixture.Build(256, entries, "inventry.clp");
        var clump = BosClumpFile.Parse(b, "INVENTRY.CLP");

        var found = BosTexture.FindTextureSections(b, clump).ToList();
        Assert.Equal(BosAssetHash.Compute("halo1.tex"), Assert.Single(found).Tag);
        Assert.Equal("halo1", BosKnownAssetNames.NameOrTag(found[0].Tag));
        Assert.Equal("tag_00000001", BosKnownAssetNames.NameOrTag(1));
    }

    /// <summary>
    ///     A CLUT whose logical entries 0 to 5 carry the alphas the object rule separates (1, 0x20, 0x80, 0x7E, 0x7F, 0) and
    ///     every other entry 0x80; colors as <see cref="TestClut" />.
    /// </summary>
    private static uint[] BandClut()
    {
        uint[] alphas = [1, 0x20, 0x80, 0x7E, 0x7F, 0];
        var clut = TestClut();
        for (var i = 0; i < clut.Length; i++)
        {
            var alpha = i < alphas.Length ? alphas[i] : 0x80u;
            clut[i] = (clut[i] & 0x00FFFFFFu) | (alpha << 24);
        }

        return clut;
    }

    /// <summary>A 16 x 16 texture whose texel t is logical entry t mod 6 of <see cref="BandClut" />, with the given TEX0 word.</summary>
    private static byte[] BandTexture(uint packed)
    {
        var indices = Enumerable.Range(0, 256).Select(static t => (byte)(t % 6)).ToArray();
        return Texture(16, 16, 0x14, packed, Transfer(1, 0, 0, 16, 16, ClutBytes(BandClut())),
            Transfer(1, 0, 0, 8, 8, SwizzleTile(indices)));
    }

    /// <summary>
    ///     ⚑ OBJ-ALPHA: a TFX-3 (HIGHLIGHT2) texture is an object texture, drawn under TEST LESS 0x7F with ALPHA_1 0x01, so
    ///     its alpha is a TRANSPARENCY: At 1 and 0 opaque (255), 0x20 -> (128 - 32) x 255 / 128 = 191, 0x7E -> 4, 0x7F and
    ///     0x80 holes (0). ⛔ Rival, the same bytes as TFX 0 (MODULATE, the sprite path's GS convention, which the scaled
    ///     branch used to apply to every texture): 2, 64, 255, 251, 253, 0, so an opaque body (At 1) is about 1% visible
    ///     and a hole solid. RGB is the same under both.
    /// </summary>
    [Fact]
    public void Parse_LowersAHighlight2TextureAsATransparencyWhereTheModulateRuleScales()
    {
        var highlight = BosTexture.Parse(BandTexture(Highlight2Packed), "object.tex");
        var modulate = BosTexture.Parse(BandTexture(ModulatePacked), "sprite.tex");

        Assert.Equal(BosTexture.TfxHighlight2, highlight.TextureFunction);
        Assert.True(highlight.IsHighlight2);
        Assert.Equal(BosTexture.TfxModulate, modulate.TextureFunction);
        Assert.False(highlight.AlphaIsFlag);
        Assert.Equal(BosObjectTextureBinding.Transparency, highlight.AlphaBinding);
        byte[] transparency = [255, 191, 0, 4, 0, 255];
        byte[] scaled = [2, 64, 255, 251, 253, 0];
        for (var t = 0; t < 256; t++)
        {
            Assert.Equal(transparency[t % 6], highlight.Rgba[t * 4 + 3]);
            Assert.Equal(scaled[t % 6], modulate.Rgba[t * 4 + 3]);
            Assert.Equal(modulate.Rgba.AsSpan(t * 4, 3).ToArray(), highlight.Rgba.AsSpan(t * 4, 3).ToArray());
        }
    }

    /// <summary>
    ///     A caller that knows the texture's binding passes it: Additive (bound only to ALPHA_1 0x48 meshes) reads the alpha
    ///     with NORMAL polarity, At x 255 / 128, the holes still 0 (1 -> 2, 0x20 -> 64, 0x7E -> 251, 0 -> 0); Auxiliary (bound
    ///     only to 0x09 and 0x29 meshes) is opaque apart from the holes. ⛔ Control: a TFX-0 texture ignores the binding (the
    ///     GS convention) though it records it.
    /// </summary>
    [Fact]
    public void Parse_WithABindingLowersAHighlight2TextureByItsClass()
    {
        var additive = BosTexture.Parse(BandTexture(Highlight2Packed), "glow.tex", BosObjectTextureBinding.Additive);
        var auxiliary = BosTexture.Parse(BandTexture(Highlight2Packed), "chrome.tex", BosObjectTextureBinding.Auxiliary);
        var sprite = BosTexture.Parse(BandTexture(ModulatePacked), "hud.tex", BosObjectTextureBinding.Additive);

        byte[] normal = [2, 64, 0, 251, 0, 0];
        byte[] holesOnly = [255, 255, 0, 255, 0, 255];
        byte[] scaled = [2, 64, 255, 251, 253, 0];
        for (var t = 0; t < 256; t++)
        {
            Assert.Equal(normal[t % 6], additive.Rgba[t * 4 + 3]);
            Assert.Equal(holesOnly[t % 6], auxiliary.Rgba[t * 4 + 3]);
            Assert.Equal(scaled[t % 6], sprite.Rgba[t * 4 + 3]);
        }

        Assert.Equal(BosObjectTextureBinding.Additive, sprite.AlphaBinding);
    }

    /// <summary>
    ///     The 2,242 retail TFX-3 sections whose every covered alpha is exactly 1 stay opaque, as the flag reading made them:
    ///     the transparency reading gives 255 too. ⛔ Control: one texel at 0x80 makes the texture graded, and under TFX 3
    ///     that texel is a hole (0), where the old scaled branch made it solid (255) and every At-1 texel 2.
    /// </summary>
    [Fact]
    public void Parse_KeepsAnAllOneHighlight2TextureOpaqueAndCutsAHole()
    {
        var clut = TestClut().Select(static entry => (entry & 0x00FFFFFFu) | (1u << 24)).ToArray();
        clut[200] = 0x80000000u;
        var indices = new byte[256];
        var opaque = BosTexture.Parse(Texture(16, 16, 0x14, Highlight2Packed,
            Transfer(1, 0, 0, 16, 16, ClutBytes(clut)), Transfer(1, 0, 0, 8, 8, SwizzleTile(indices))), "flag.tex");

        Assert.True(opaque.AlphaIsFlag);
        Assert.All(Enumerable.Range(0, 256), t => Assert.Equal(255, opaque.Rgba[t * 4 + 3]));

        indices[17] = 200;
        var holed = BosTexture.Parse(Texture(16, 16, 0x14, Highlight2Packed,
            Transfer(1, 0, 0, 16, 16, ClutBytes(clut)), Transfer(1, 0, 0, 8, 8, SwizzleTile(indices))), "holed.tex");
        Assert.False(holed.AlphaIsFlag);
        Assert.Equal(0, holed.Rgba[17 * 4 + 3]);
        Assert.Equal(255, holed.Rgba[16 * 4 + 3]);
        Assert.Equal(255, BosTexture.ScaleAlpha(0x80));
        Assert.Equal(2, BosTexture.ScaleAlpha(1));
    }

    /// <summary>
    ///     The census the object rule decides from: every index byte the pixel transfers carry, counted by its CLUT alpha,
    ///     no GS layout. The band texture's 256 texels are entries 0 to 3 43 times and 4 and 5 42 times. The half-covered
    ///     32 x 16 texture uploads 256 index bytes, exactly its covered texels. ⛔ Controls: a section that is not a texture
    ///     counts nothing and reports false; a histogram of the wrong length is refused.
    /// </summary>
    [Fact]
    public void TryCountStoredAlpha_CountsEveryUploadedIndexByteByItsClutAlpha()
    {
        var counts = new int[256];
        Assert.True(BosTexture.TryCountStoredAlpha(BandTexture(Highlight2Packed), counts));
        Assert.Equal(43, counts[1]);
        Assert.Equal(43, counts[0x20]);
        Assert.Equal(43, counts[0x80]);
        Assert.Equal(43, counts[0x7E]);
        Assert.Equal(42, counts[0x7F]);
        Assert.Equal(42, counts[0]);
        Assert.Equal(256, counts.Sum());

        var half = new int[256];
        var halfIndices = new byte[256];
        Array.Fill(halfIndices, (byte)3);
        var halfBytes = Texture(32, 16, 0x14, Highlight2Packed, Transfer(1, 0, 0, 16, 16, ClutBytes(BandClut())),
            Transfer(1, 0, 0, 8, 8, SwizzleTile(halfIndices)));
        Assert.True(BosTexture.TryCountStoredAlpha(halfBytes, half));
        Assert.Equal(256, half[0x7E]);
        Assert.Equal(BosTexture.Parse(halfBytes, "half.tex").CoveredTexels, half.Sum());

        var none = new int[256];
        Assert.False(BosTexture.TryCountStoredAlpha(new byte[0x90], none));
        Assert.Equal(0, none.Sum());
        Assert.Throws<ArgumentException>(() => BosTexture.TryCountStoredAlpha(BandTexture(Highlight2Packed), new int[255]));
    }

    /// <summary>
    ///     The sprite route (<c>sprite render</c> and the browser's image route) lowers a TFX-3 texture with the binding its
    ///     tag has in <see cref="BosObjectAlphaTable" />: an entry named by the additive-only tag (<c>#A12D5EC7</c>, a
    ///     clump entry's name) reads normal polarity, 1 -> 2, 0x20 -> 64. ⛔ Control: the same bytes under a plain name read
    ///     as a transparency, 1 -> 255, 0x20 -> 191. The tag reader takes <c>#XXXXXXXX</c> with a <c>~N</c> or an extension
    ///     after it and <c>tag_XXXXXXXX</c>, and nothing else.
    /// </summary>
    [Fact]
    public void TheSpriteRoute_TakesTheBindingOfTheEntrysTag()
    {
        var bytes = BandTexture(Highlight2Packed);
        var additive = Assert.Single(SpriteRenderPipeline.DecodeBytes(bytes, "GLOBAL.CLP/#A12D5EC7", static _ => null)
            .Frames).Texture.Pixels;
        var plain = Assert.Single(SpriteRenderPipeline.DecodeBytes(bytes, "glow.tex", static _ => null).Frames)
            .Texture.Pixels;
        byte[] normal = [2, 64, 0, 251, 0, 0];
        byte[] transparency = [255, 191, 0, 4, 0, 255];
        for (var t = 0; t < 256; t++)
        {
            Assert.Equal(normal[t % 6], additive[t * 4 + 3]);
            Assert.Equal(transparency[t % 6], plain[t * 4 + 3]);
        }

        Assert.True(SpriteRenderPipeline.TryReadBosTag("x/tag_a12d5ec7", out var tag));
        Assert.Equal(0xA12D5EC7u, tag);
        Assert.True(SpriteRenderPipeline.TryReadBosTag("#A12D5EC7~1", out tag));
        Assert.Equal(0xA12D5EC7u, tag);
        Assert.True(SpriteRenderPipeline.TryReadBosTag("#A12D5EC7.tex", out _));
        Assert.False(SpriteRenderPipeline.TryReadBosTag("#A12D5EC7X", out _));
        Assert.False(SpriteRenderPipeline.TryReadBosTag("#A12D", out _));
        Assert.False(SpriteRenderPipeline.TryReadBosTag("glow.tex", out _));
    }
}