// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 3 to 13.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using BethesdaMultitool.Core.Formats.Bink2;
using Xunit;
using Flat = BethesdaMultitool.Tests.Core.Formats.Bink2.Bink2PictureFixture.Flat;
using Ripple = BethesdaMultitool.Tests.Core.Formats.Bink2.Bink2PictureFixture.Ripple;
using Step = BethesdaMultitool.Tests.Core.Formats.Bink2.Bink2PictureFixture.Step;

namespace BethesdaMultitool.Tests.Core.Formats.Bink2;

/// <summary>
///     Decodes the synthetic pictures of <see cref="Bink2PictureFixture" />. Every expected sample is worked out by
///     hand from the specification, in the test or in the fixture's summary; none was taken from the decoder.
/// </summary>
public sealed class Bink2PictureDecoderTests
{
    private const uint FullRange = Bink2VideoFormat.FullRangeFlag;
    private const uint NoSmoothing = Bink2PictureFixture.NoSmoothing;
    private const uint Smoothing = Bink2PictureFixture.RequiredFlag;

    /// <summary>
    ///     A flat key picture has the coded sample in every macroblock of every plane. Near misses: Cr and Cb in the
    ///     other order, macroblocks in columns, or a dc prediction that reaches into the wrong neighbor.
    /// </summary>
    [Theory]
    [InlineData('g', NoSmoothing)]
    [InlineData('j', NoSmoothing)]
    [InlineData('n', NoSmoothing)]
    [InlineData('n', NoSmoothing | Bink2PictureFixture.WideResidue)]
    public void Decode_FlatKeyPicture_HasTheCodedSamples(char version, uint flags)
    {
        var decoder = Make(version);

        DecodeKey(
            decoder, Key(flags, new Flat(100, 90, 140), new(140, 100, 150), new(60, 110, 160), new(200, 120, 170)));

        AssertMacroblocks(decoder.Luma, decoder.LumaStride, 32, 100, 140, 60, 200);
        AssertMacroblocks(decoder.Cr, decoder.ChromaStride, 16, 90, 100, 110, 120);
        AssertMacroblocks(decoder.Cb, decoder.ChromaStride, 16, 140, 150, 160, 170);
    }

    /// <summary>
    ///     A coefficient of horizontal frequency 1 changes a block from left to right and alike in all rows. Near
    ///     miss: a transform that takes index 8 as the vertical frequency.
    /// </summary>
    /// <remarks>
    ///     The level 1 at position 1 goes to index scan[1] = 8 with the weight 1313 and quantizer 16, so a shift of 4:
    ///     (1313 x 16 + 64) / 128 = 164. Index 0 holds (1024 + 4) x 8 = 8224. The first pass (section 11.1) has C = D =
    ///     164 and A = B = 0, so h0 = 164 + 41 - 10 = 195, h1 = 164, h2 = 164 - 41 - 10 = 113 and h3 = 41. They are
    ///     added to 8224 for columns 0 to 3 and taken from it for columns 4 to 7. The second pass changes nothing.
    ///     8419, 8388, 8337, 8265, 8183, 8111, 8060 and 8029, divided by 64, give the samples below.
    /// </remarks>
    [Fact]
    public void Decode_HorizontalFrequency_ChangesTheBlockFromLeftToRight()
    {
        var decoder = Make('j');

        DecodeKey(
            decoder, Key(NoSmoothing, new Flat(128, Ripple: Ripple.LeftToRight), new(128), new(128), new(128)));

        for (var row = 0; row < 8; row++)
        {
            AssertRow(decoder.Luma, decoder.LumaStride, row, 0, 131, 131, 130, 129, 127, 126, 125, 125, 128);
        }

        AssertRow(decoder.Luma, decoder.LumaStride, 8, 0, 128, 128, 128, 128, 128, 128, 128, 128);
    }

    /// <summary>
    ///     A coefficient of vertical frequency 1 changes a block from top to bottom, with a weight of its own. Near
    ///     misses: the two frequencies exchanged, and a run that is counted from the wrong position.
    /// </summary>
    [Fact]
    public void Decode_VerticalFrequency_ChangesTheBlockFromTopToBottom()
    {
        var decoder = Make('j');

        DecodeKey(decoder, VerticalRipple());

        AssertVerticalRipple(decoder);
    }

    /// <summary>
    ///     A copied macroblock repeats the picture just before. Near miss: a decoder that copies from the picture
    ///     two before, which still has the old sample.
    /// </summary>
    [Fact]
    public void Decode_Copies_RepeatTheLastPicture()
    {
        var decoder = Make('g');
        DecodeKey(decoder, Key(NoSmoothing, new Flat(100, 90, 140), new(140), new(60), new(200)));
        DecodeNext(decoder, Follow(NoSmoothing, Step.MoveAndAdd(0, 0, 20), Step.Copy, Step.Copy, Step.Copy));

        DecodeNext(decoder, Follow(NoSmoothing, Step.Copy, Step.Copy, Step.Copy, Step.Copy));

        AssertMacroblocks(decoder.Luma, decoder.LumaStride, 32, 120, 140, 60, 200);
        AssertMacroblocks(decoder.Cr, decoder.ChromaStride, 16, 90, 128, 128, 128);
        AssertMacroblocks(decoder.Cb, decoder.ChromaStride, 16, 140, 128, 128, 128);
    }

    /// <summary>
    ///     A residue changes the luma of its macroblock only, up or down. Near misses: a residue that starts from
    ///     the intra dc 1024, one that also changes the neighbors or the chroma, and a wrong sign.
    /// </summary>
    [Theory]
    [InlineData(NoSmoothing, 20)]
    [InlineData(NoSmoothing, -60)]
    [InlineData(Smoothing, 20)]
    [InlineData(NoSmoothing | Bink2PictureFixture.WideResidue, 20)]
    public void Decode_Residue_ChangesItsMacroblockOnly(uint flags, int change)
    {
        var decoder = Make('j');
        DecodeKey(decoder, Key(NoSmoothing, new Flat(100, 90, 140), new(140, 100, 150), new(60), new(200)));

        DecodeNext(decoder, Follow(flags, Step.Copy, Step.MoveAndAdd(0, 0, change), Step.Copy, Step.Copy));

        AssertMacroblocks(decoder.Luma, decoder.LumaStride, 32, 100, 140 + change, 60, 200);
        AssertMacroblocks(decoder.Cr, decoder.ChromaStride, 16, 90, 100, 128, 128);
    }

    /// <summary>
    ///     An intra macroblock beside a copied one starts from the average of the copied samples, not from the 1024 of
    ///     a first block. Near misses: that start (148 here), and the dc the block at the left had in the key picture.
    /// </summary>
    /// <remarks>
    ///     After the second picture the left macroblock has the sample 120, so it counts as a dc of 8 x 120 (section
    ///     9.2). The intra macroblock adds 20 and takes the chroma of the left one unchanged.
    /// </remarks>
    [Fact]
    public void Decode_IntraBesideACopy_StartsFromTheCopiedSamples()
    {
        var decoder = Make('n');
        DecodeKey(decoder, Key(NoSmoothing, new Flat(100, 90, 140), new(200), new(60), new(200)));
        DecodeNext(decoder, Follow(NoSmoothing, Step.MoveAndAdd(0, 0, 20), Step.Copy, Step.Copy, Step.Copy));

        DecodeNext(decoder, Follow(NoSmoothing, Step.Copy, Step.Intra(20), Step.Copy, Step.Copy));

        AssertMacroblocks(decoder.Luma, decoder.LumaStride, 32, 120, 140, 60, 200);
        AssertMacroblocks(decoder.Cr, decoder.ChromaStride, 16, 90, 90, 128, 128);
        AssertMacroblocks(decoder.Cb, decoder.ChromaStride, 16, 140, 140, 128, 128);
    }

    /// <summary>
    ///     A vector of 32 half samples takes the samples 16 places to the right, so the first macroblock becomes half
    ///     itself and half its neighbor. Near miss: a vector in whole samples, which gives the neighbor alone.
    /// </summary>
    [Fact]
    public void Decode_Vector_MovesSamplesByHalfItsNumber()
    {
        var decoder = Make('g');
        DecodeKey(decoder, Key(NoSmoothing, new Flat(100, 90, 140), new(140, 100, 150), new(60), new(200)));

        DecodeNext(decoder, Follow(NoSmoothing, Step.Move(32, 0), Step.Copy, Step.Copy, Step.Copy));

        AssertBlock(decoder.Luma, decoder.LumaStride, 0, 0, 32, 16, 100);
        AssertBlock(decoder.Luma, decoder.LumaStride, 0, 16, 32, 48, 140);
        AssertBlock(decoder.Luma, decoder.LumaStride, 32, 0, 32, 32, 60);
        AssertBlock(decoder.Cr, decoder.ChromaStride, 0, 0, 16, 8, 90);
        AssertBlock(decoder.Cr, decoder.ChromaStride, 0, 8, 16, 24, 100);
    }

    /// <summary>
    ///     A vector that points down takes rows. Near miss: x and y exchanged, which moves the neighbor at the right.
    /// </summary>
    [Fact]
    public void Decode_VectorDown_TakesTheRowsBelow()
    {
        var decoder = Make('j');
        DecodeKey(decoder, Key(NoSmoothing, new Flat(100), new(140), new(60), new(200)));

        DecodeNext(decoder, Follow(NoSmoothing, Step.Copy, Step.Move(0, 32), Step.Copy, Step.Copy));

        AssertBlock(decoder.Luma, decoder.LumaStride, 0, 32, 16, 32, 140);
        AssertBlock(decoder.Luma, decoder.LumaStride, 16, 32, 16, 32, 200);
        AssertBlock(decoder.Luma, decoder.LumaStride, 0, 0, 32, 32, 100);
    }

    /// <summary>
    ///     An odd vector goes through the six-sample filter, and in chroma through a blend by quarters. Near misses: a
    ///     plain average of two samples (128, 128 and 144), and a filter shifted by one column.
    /// </summary>
    /// <remarks>
    ///     The picture has 128 up to column 31 and 160 from column 32 on. For the column c the filter (section 10.1)
    ///     takes c - 2 to c + 3. Column 29 has one sample of 160, the last: (19 x 256) / 2 + 288 / 2 - 2 x 256 + 8 =
    ///     2072, / 16 = 129. Column 30 has two: 2432 + 144 - 2 x 288 + 8 = 2008, / 16 = 125. Column 31 has three:
    ///     (19 x 288) / 2 + 144 - 576 + 8 = 2312, / 16 = 144. The chroma position is a quarter sample to the right:
    ///     column 15 is (3 x 128 + 160) x 4 + 8 = 2184, / 16 = 136.
    /// </remarks>
    [Fact]
    public void Decode_HalfSampleVector_FiltersSixSamples()
    {
        var decoder = Make('j');
        DecodeKey(decoder, Key(NoSmoothing, new Flat(128, 128), new(160, 160), new(128, 128), new(160, 160)));

        DecodeNext(decoder, Follow(NoSmoothing, Step.Move(1, 0), Step.Copy, Step.Copy, Step.Copy));

        for (var row = 0; row < 32; row++)
        {
            AssertRow(decoder.Luma, decoder.LumaStride, row, 27, 128, 128, 129, 125, 144, 160);
        }

        AssertBlock(decoder.Luma, decoder.LumaStride, 0, 0, 32, 28, 128);
        AssertRow(decoder.Cr, decoder.ChromaStride, 0, 13, 128, 128, 136, 160);
    }

    /// <summary>
    ///     A position left of the picture goes to the right end without the flag of the signed limit, and to the
    ///     left end with it (section 10.1). Near miss for each: the other form.
    /// </summary>
    /// <remarks>
    ///     The vector -2 gives the left squares the position -2. Without the flag that is 128 - 32 = 96 half samples,
    ///     column 48, where the sample is 160; with it column 0, where it is 128. The right squares start at column 15.
    /// </remarks>
    [Theory]
    [InlineData(NoSmoothing, 160)]
    [InlineData(NoSmoothing | Bink2PictureFixture.SignedVectorLimit, 128)]
    public void Decode_VectorOutOfThePicture_IsLimitedAsTheFlagSays(uint flags, int expected)
    {
        var decoder = Make('j');
        DecodeKey(decoder, Key(NoSmoothing, new Flat(128, 128), new(160, 160), new(128, 128), new(160, 160)));

        DecodeNext(decoder, Follow(flags, Step.Move(-2, 0), Step.Copy, Step.Copy, Step.Copy));

        AssertBlock(decoder.Luma, decoder.LumaStride, 0, 0, 32, 16, expected);
        AssertBlock(decoder.Luma, decoder.LumaStride, 0, 16, 32, 16, 128);
        AssertBlock(decoder.Cr, decoder.ChromaStride, 0, 0, 16, 8, expected);
    }

    /// <summary>
    ///     Two flat blocks whose dc values differ by 64 are drawn as a slope with the threshold 72, and stay as
    ///     they are with 64, which the difference must be below. Near miss: "at most" in place of "below".
    /// </summary>
    /// <remarks>
    ///     Section 13.1 with o = 1024 at the left and 1088 at the right. Left block: 1028 plus, from its right neighbor
    ///     alone, 0, 64 / 128, 64 / 32, 64 / 16, then the products 7, 12, 18 and 26 (64 x 0x1C00, 0x3000, 0x4800 and
    ///     0x6800 / 65536). Right block: 1092 plus -26, -18, -12, -7, then -64 / 16, / 32 and / 128 rounded down, and
    ///     0. All divided by 8. The rows above and below are alike, so every row is the same.
    /// </remarks>
    [Theory]
    [InlineData(9, new[] { 128, 128, 128, 128, 129, 129, 130, 130, 131, 133, 134, 135, 135, 136, 136, 136, 136 })]
    [InlineData(8, new[] { 128, 128, 128, 128, 128, 128, 128, 128, 128, 136, 136, 136, 136, 136, 136, 136, 136 })]
    public void Decode_FlatNeighbors_AreBlendedBelowTheThreshold(int threshold, int[] expected)
    {
        var decoder = Make('g');

        DecodeKey(decoder, Key(Smoothing | (uint)threshold, new Flat(128), new(136), new(128), new(136)));

        foreach (var row in new[] { 0, 7, 31, 32, 63 })
        {
            AssertRow(decoder.Luma, decoder.LumaStride, row, 23, expected);
        }
    }

    /// <summary>
    ///     The edge between two squares is smoothed when their vectors differ by more than 1, first across columns,
    ///     then across rows. Near misses: a difference of exactly 1, and the two passes in the other order, for the
    ///     whole picture (first case) or for each row of blocks (second case).
    /// </summary>
    /// <param name="macroblock">The macroblock that moves: at the right, above or below.</param>
    /// <param name="vector">Its vector down. It moves inside its own color, so only the filter changes samples.</param>
    /// <param name="line">A line that the edge between the rows does not reach, in luma and in chroma.</param>
    /// <param name="acrossColumns">The samples around column 32 in this line.</param>
    /// <param name="acrossRows">The samples around row 32 in column 32.</param>
    /// <remarks>
    ///     Across column 32: d = 160 - 128 = 32, outer step 36 / 8 = 4, inner step 34 / 4 = 8 (section 13.2). Then
    ///     across row 32 at column 32. When the upper one moved, it has 152 there and the lower one 160: d = 8, outer
    ///     step 12 / 8 = 1, inner step 10 / 4 = 2. When the lower one moved: d = -8, outer step -4 / 8 rounded down =
    ///     -1, inner step -6 / 4 rounded down = -2. With the rows first both sides have 160, so nothing changes there.
    /// </remarks>
    [Theory]
    [InlineData(1, 2, 0, new[] { 128, 132, 136, 152, 156, 160 }, new[] { 152, 153, 154, 158, 159, 160 })]
    [InlineData(3, 2, 40, new[] { 128, 132, 136, 152, 156, 160 }, new[] { 160, 159, 158, 154, 153, 152 })]
    [InlineData(1, 1, 0, new[] { 128, 128, 128, 160, 160, 160 }, new[] { 160, 160, 160, 160, 160, 160 })]
    public void Decode_DifferentVectors_SmoothTheEdgeBetweenSquares(
        int macroblock, int vector, int line, int[] acrossColumns, int[] acrossRows)
    {
        var decoder = Make('j');
        DecodeKey(decoder, Key(Smoothing, new Flat(128, 128), new(160, 160), new(128, 128), new(160, 160)));
        Step[] steps = [Step.Copy, Step.Copy, Step.Copy, Step.Copy];
        steps[macroblock] = Step.Move(0, vector);

        DecodeNext(decoder, Follow(Smoothing, steps));

        AssertRow(decoder.Luma, decoder.LumaStride, line, 29, acrossColumns);
        AssertRow(decoder.Cr, decoder.ChromaStride, line / 2, 13, acrossColumns);
        AssertColumn(decoder.Luma, decoder.LumaStride, 29, 32, acrossRows);
    }

    /// <summary>
    ///     A picture that refers to a missing one is refused. Near miss: a decoder that predicts from empty planes.
    /// </summary>
    [Fact]
    public void Decode_FollowingPictureFirst_IsRefused()
    {
        var decoder = Make('g');
        var picture = Follow(NoSmoothing, Step.Copy, Step.Copy, Step.Copy, Step.Copy);

        Assert.Throws<InvalidDataException>(() => DecodeNext(decoder, picture));

        Assert.False(decoder.HasPicture);
        Assert.Throws<InvalidOperationException>(() => decoder.Luma.Length);
    }

    /// <summary>
    ///     Movies with a feature that was never measured are refused by its name. Near miss: a refusal of everything
    ///     unusual, which <see cref="Create_SupportedHeaders_AreAccepted" /> rules out.
    /// </summary>
    [Theory]
    [InlineData('j', 64, FullRange | 0x10_0000, "alpha")]
    [InlineData('j', 64, FullRange | 0x2_0000, "Grayscale")]
    [InlineData('h', 64, FullRange, "KB2h")]
    [InlineData('g', 16, FullRange, "16 lines or less")]
    [InlineData('g', 1, FullRange, "16 lines or less")]
    public void Create_UnsupportedFeature_IsRefusedByName(char version, int height, uint flags, string name)
    {
        var format = new Bink2VideoFormat(version, 64, height, flags);

        var refusal = Assert.Throws<NotSupportedException>(() => new Bink2PictureDecoder(format));

        Assert.Contains(name, refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The flag of the other sound coding, every slice count and 17 lines are accepted. Near miss: a decoder that
    ///     refuses the flag 0x40000, which every <c>KB2n</c> movie has.
    /// </summary>
    [Theory]
    [InlineData('n', 64, FullRange | 0x4_0000 | 2)]
    [InlineData('j', 17, FullRange | 3)]
    [InlineData('g', 64, 0u)]
    public void Create_SupportedHeaders_AreAccepted(char version, int height, uint flags)
    {
        var decoder = new Bink2PictureDecoder(new Bink2VideoFormat(version, 64, height, flags));

        Assert.Equal(height, decoder.Height);
        Assert.Equal((height + 1) / 2, decoder.ChromaHeight);
        Assert.Equal((flags & FullRange) != 0, decoder.Format.IsFullRange);
    }

    /// <summary>
    ///     Picture flags that no known picture has are refused by name, and the same picture without them decodes.
    ///     Near miss: a decoder that ignores the flag and returns samples.
    /// </summary>
    [Theory]
    [InlineData(NoSmoothing | 0x8_0000, "constant alpha")]
    [InlineData(NoSmoothing & ~Bink2PictureFixture.RequiredFlag, "0x2000")]
    [InlineData(NoSmoothing | 0x100, "no known picture")]
    public void Decode_UnsupportedPictureFlags_AreRefusedByName(uint flags, string name)
    {
        var decoder = Make('j');
        var refused = Key(flags, new Flat(100), new(100), new(100), new(100));

        var refusal = Assert.Throws<InvalidDataException>(() => DecodeKey(decoder, refused));

        Assert.Contains(name, refusal.Message, StringComparison.Ordinal);
        DecodeKey(decoder, Key(NoSmoothing, new Flat(100), new(100), new(100), new(100)));
        AssertMacroblocks(decoder.Luma, decoder.LumaStride, 32, 100, 100, 100, 100);
    }

    /// <summary>
    ///     A picture cut at any byte, or with a word too many, ends in <see cref="InvalidDataException" /> and nothing
    ///     else. Near miss: a decoder that takes missing bits as zeros, or does not notice a wrong end of the slice.
    /// </summary>
    [Fact]
    public void Decode_PictureOfTheWrongLength_IsInvalid()
    {
        var decoder = Make('j');
        var picture = Key(NoSmoothing, new Flat(100, 90, 140), new(140, 100, 150), new(60, 110, 160), new(200));
        Assert.True(picture.Length > 16);

        for (var length = 0; length < picture.Length; length++)
        {
            var cut = picture[..length];
            Assert.Throws<InvalidDataException>(() => DecodeKey(decoder, cut));
            Assert.False(decoder.HasPicture);
        }

        byte[] longer = [.. picture, 0, 0, 0, 0];
        Assert.Throws<InvalidDataException>(() => DecodeKey(decoder, longer));
        DecodeKey(decoder, picture);
        AssertMacroblocks(decoder.Luma, decoder.LumaStride, 32, 100, 140, 60, 200);
    }

    /// <summary>
    ///     After a damaged picture only a key picture decodes, and nothing of the damaged one is left in it. Near
    ///     misses: a decoder that goes on from half a picture, and one that keeps the coefficients of the block it
    ///     stopped in.
    /// </summary>
    /// <remarks>
    ///     The damaged picture ends inside the first block of its second macroblock, after the coefficient: the first
    ///     macroblock takes 16 bits (1 for the quantizer, 2 for the luma pattern, 1 for the luma, 1 + 9 for Cr, whose
    ///     number 3 has the code 1110 and a sign, and 1 + 1 for Cb), and the second has its coefficient in the bits 28
    ///     to 30 (after 1 for the quantizer, 10 for the pattern and 1 for the luma). Only 32 bits are left of it.
    /// </remarks>
    [Fact]
    public void Decode_AfterAFailure_NeedsAKeyPicture()
    {
        var decoder = Make('g');
        var whole = Key(
            NoSmoothing, new Flat(128, 134), new(128, 134, Ripple: Ripple.LeftToRight), new(128), new(128));
        var copy = Follow(NoSmoothing, Step.Copy, Step.Copy, Step.Copy, Step.Copy);
        DecodeKey(decoder, whole);
        DecodeNext(decoder, copy);

        Assert.Throws<InvalidDataException>(() => DecodeKey(decoder, whole[..(8 + 4)]));

        Assert.Throws<InvalidDataException>(() => DecodeNext(decoder, copy));
        DecodeKey(decoder, VerticalRipple());
        DecodeNext(decoder, copy);
        AssertVerticalRipple(decoder);
    }

    /// <summary>
    ///     After a reset the decoder has no picture and refuses one that needs it, until the next key picture. Near
    ///     miss: a reset that leaves the old picture in use after a jump in the movie.
    /// </summary>
    [Fact]
    public void Reset_ForgetsThePicture()
    {
        var decoder = Make('n');
        var copy = Follow(NoSmoothing, Step.Copy, Step.Copy, Step.Copy, Step.Copy);
        DecodeKey(decoder, Key(NoSmoothing, new Flat(100), new(140), new(60), new(200)));
        Assert.True(decoder.HasPicture);

        decoder.Reset();

        Assert.False(decoder.HasPicture);
        Assert.Throws<InvalidDataException>(() => DecodeNext(decoder, copy));
        DecodeKey(decoder, Key(NoSmoothing, new Flat(60), new(60), new(60), new(60)));
        DecodeNext(decoder, copy);
        AssertMacroblocks(decoder.Luma, decoder.LumaStride, 32, 60, 60, 60, 60);
    }

    /// <summary>
    ///     A stop asked for before a picture begins changes nothing: the next picture still decodes. Near miss: a
    ///     decoder that counts the picture as failed and then needs a key picture.
    /// </summary>
    [Fact]
    public void Decode_CanceledBeforeTheStart_KeepsThePicture()
    {
        var decoder = Make('j');
        var copy = Follow(NoSmoothing, Step.Copy, Step.Copy, Step.Copy, Step.Copy);
        DecodeKey(decoder, Key(NoSmoothing, new Flat(100), new(140), new(60), new(200)));

        Assert.Throws<OperationCanceledException>(() => decoder.Decode(copy, false, new CancellationToken(true)));

        DecodeNext(decoder, copy);
        AssertMacroblocks(decoder.Luma, decoder.LumaStride, 32, 100, 140, 60, 200);
    }

    private static Bink2PictureDecoder Make(char version) =>
        new(new Bink2VideoFormat(version, Bink2PictureFixture.Size, Bink2PictureFixture.Size, FullRange));

    private static byte[] Key(uint flags, params ReadOnlySpan<Flat> macroblocks) =>
        Bink2PictureFixture.Key(flags, macroblocks);

    private static byte[] Follow(uint flags, params ReadOnlySpan<Step> steps) =>
        Bink2PictureFixture.Follow(flags, steps);

    private static byte[] VerticalRipple() =>
        Key(NoSmoothing, new Flat(128, Ripple: Ripple.TopToBottom), new(128), new(128), new(128));

    /// <summary>
    ///     Checks the first block of <see cref="VerticalRipple" />. The level 1 at position 2 goes to index scan[2] = 1
    ///     with the weight 1432: (1432 x 16 + 64) / 128 = 179. The second pass has C = D = 179 and A = B = 0, so h0 =
    ///     179 + 44 - 11 = 212, h1 = 179, h2 = 179 - 44 - 11 = 124 and h3 = 44. Added to 8224 and taken from it they
    ///     give 8436, 8403, 8348, 8268, 8180, 8100, 8045 and 8012 for the rows, divided by 64 the samples below.
    /// </summary>
    private static void AssertVerticalRipple(Bink2PictureDecoder decoder)
    {
        int[] expected = [131, 131, 130, 129, 127, 126, 125, 125, 128];
        for (var row = 0; row < expected.Length; row++)
        {
            AssertBlock(decoder.Luma, decoder.LumaStride, row, 0, 1, 8, expected[row]);
            AssertBlock(decoder.Luma, decoder.LumaStride, row, 8, 1, 24, 128);
        }
    }

    private static void DecodeKey(Bink2PictureDecoder decoder, byte[] picture) =>
        decoder.Decode(picture, true, TestContext.Current.CancellationToken);

    private static void DecodeNext(Bink2PictureDecoder decoder, byte[] picture) =>
        decoder.Decode(picture, false, TestContext.Current.CancellationToken);

    /// <summary>Checks that each of the four macroblocks of a plane has one value in all its samples.</summary>
    private static void AssertMacroblocks(
        ReadOnlySpan<byte> plane, int stride, int size, int upperLeft, int upperRight, int lowerLeft, int lowerRight)
    {
        AssertBlock(plane, stride, 0, 0, size, size, upperLeft);
        AssertBlock(plane, stride, 0, size, size, size, upperRight);
        AssertBlock(plane, stride, size, 0, size, size, lowerLeft);
        AssertBlock(plane, stride, size, size, size, size, lowerRight);
    }

    private static void AssertBlock(
        ReadOnlySpan<byte> plane, int stride, int row, int column, int height, int width, int expected)
    {
        for (var y = row; y < row + height; y++)
        {
            for (var x = column; x < column + width; x++)
            {
                Assert.True(
                    plane[(y * stride) + x] == expected,
                    $"Row {y}, column {x}: expected {expected}, found {plane[(y * stride) + x]}.");
            }
        }
    }

    private static void AssertRow(
        ReadOnlySpan<byte> plane, int stride, int row, int column, params ReadOnlySpan<int> expected)
    {
        var found = new int[expected.Length];
        for (var i = 0; i < found.Length; i++)
        {
            found[i] = plane[(row * stride) + column + i];
        }

        Assert.Equal(expected.ToArray(), found);
    }

    private static void AssertColumn(
        ReadOnlySpan<byte> plane, int stride, int row, int column, ReadOnlySpan<int> expected)
    {
        for (var i = 0; i < expected.Length; i++)
        {
            AssertRow(plane, stride, row + i, column, expected[i]);
        }
    }
}
