using BethesdaMultitool.Core.Formats.Mpeg2;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Mpeg2;

/// <summary>Pins the MPEG-2 stream index and its strict profile on hand-built streams.</summary>
public sealed class Mpeg2VideoFileTests
{
    private static readonly (int Y, int Cb, int Cr) Gray = (128, 128, 128);

    /// <summary>
    ///     Two complete sequences: the size, the 4:3 code and the exact rate of the header, five pictures, two starting
    ///     points with their own first frames, and the zero padding left out of what a decoder reads.
    /// </summary>
    [Fact]
    public void AStreamOfTwoSequencesIsIndexedByItsStartCodes()
    {
        var data = Mpeg2MediaFixture.Standard();

        var movie = Mpeg2VideoFile.Parse(data, "two.smg", TestContext.Current.CancellationToken);

        Assert.Equal((16, 16, 2), (movie.Width, movie.Height, movie.AspectCode));
        Assert.Equal((30000, 1001, 5), (movie.FrameRateNumerator, movie.FrameRateDenominator, movie.FrameCount));
        Assert.Equal(5 * 1001 / 30000.0, movie.DurationSeconds, 12);
        Assert.Equal(data.Length - Mpeg2MediaFixture.PaddingBytes, movie.DataLength);
        Assert.Equal(2, movie.Segments.Count);
        Assert.Equal((0, 0, 3), (movie.Segments[0].Offset, movie.Segments[0].FirstFrame, movie.Segments[0].FrameCount));
        Assert.Equal((3, 2), (movie.Segments[1].FirstFrame, movie.Segments[1].FrameCount));

        // The second sequence starts at the header behind the first end code.
        Assert.Equal([0, 0, 1, 0xB7], data.AsSpan(movie.Segments[1].Offset - 4, 4).ToArray());
        Assert.Equal([0, 0, 1, 0xB3], movie.DataFrom(movie.Segments[1]).Span[..4].ToArray());
        Assert.Equal([0, 0, 1, 0xB7], movie.DataFrom(movie.Segments[1]).Span[^4..].ToArray());
        Assert.Equal([0, 0, 0, 3, 3], Enumerable.Range(0, 5).Select(frame => movie.SegmentOf(frame).FirstFrame));
        Assert.Throws<ArgumentOutOfRangeException>(() => movie.SegmentOf(5));
    }

    /// <summary>
    ///     A header repeated inside a sequence is no new starting point, and a stream without an end code ends with the
    ///     file.
    /// </summary>
    [Fact]
    public void ARepeatedHeaderAndAMissingEndCodeKeepOneSequence()
    {
        byte[] data =
        [
            .. Mpeg2MediaFixture.Sequence(), .. Mpeg2MediaFixture.Group(), .. Mpeg2MediaFixture.Picture(0, Gray),
            .. Mpeg2MediaFixture.Sequence(), .. Mpeg2MediaFixture.Group(false), .. Mpeg2MediaFixture.Picture(0, Gray)
        ];

        var movie = Mpeg2VideoFile.Parse(data, "one.m2v", TestContext.Current.CancellationToken);

        Assert.Equal(new Mpeg2Segment(0, 0, 2), Assert.Single(movie.Segments));
        Assert.Equal(data.Length, movie.DataLength);
    }

    /// <summary>
    ///     The extension widens the size and multiplies the rate, and both quantizer matrices are stepped over.
    /// </summary>
    [Fact]
    public void TheExtensionIsFoundBehindTheMatricesAndChangesSizeAndRate()
    {
        byte[] data =
        [
            .. Mpeg2MediaFixture.Sequence(4096 + 32, 1, 2, matrices: true, rateNumeratorLessOne: 2,
                rateDenominatorLessOne: 6),
            .. Mpeg2MediaFixture.Group(), .. Mpeg2MediaFixture.Picture(0, Gray), .. Mpeg2MediaFixture.End()
        ];

        var movie = Mpeg2VideoFile.Parse(data, "wide.m2v", TestContext.Current.CancellationToken);

        Assert.Equal((4128, 16, 1), (movie.Width, movie.Height, movie.AspectCode));
        Assert.Equal((24 * 3, 7), (movie.FrameRateNumerator, movie.FrameRateDenominator));
        Assert.Equal((4128, 16), Mpeg2DecodedMediaDecoder.DisplaySize(movie));

        // The head needs both matrices before it can show the extension that tells MPEG-2 from MPEG-1.
        Assert.True(Mpeg2VideoFile.IsMpeg2Video(data.AsSpan(0, 12 + 128 + 5)));
        Assert.False(Mpeg2VideoFile.IsMpeg2Video(data.AsSpan(0, 12 + 128 + 4)));
    }

    /// <summary>
    ///     The content test. Near misses: an MPEG-1 header (the same 12 bytes with no extension behind them), the
    ///     header of another extension, a missing marker bit, reserved aspect and rate codes, an empty picture, and
    ///     other bytes.
    /// </summary>
    [Fact]
    public void OnlyASequenceHeaderWithItsExtensionOpensAStream()
    {
        var head = Mpeg2MediaFixture.Sequence();
        Assert.True(Mpeg2VideoFile.IsMpeg2Video(head));
        Assert.True(Mpeg2VideoFile.IsMpeg2Video(head.AsSpan(0, 17)));
        Assert.False(Mpeg2VideoFile.IsMpeg2Video(head.AsSpan(0, 16)));
        Assert.False(Mpeg2VideoFile.IsMpeg2Video([]));
        Assert.False(Mpeg2VideoFile.IsMpeg2Video("RIFF    WAVEfmt                 "u8));

        Assert.False(Mpeg2VideoFile.IsMpeg2Video(With(head, 15, 0xB8)));
        Assert.False(Mpeg2VideoFile.IsMpeg2Video(With(head, 16, 0x24)));
        Assert.False(Mpeg2VideoFile.IsMpeg2Video(With(head, 10, (byte)(head[10] & ~0x20))));
        Assert.False(Mpeg2VideoFile.IsMpeg2Video(With(head, 7, 0x04)));
        Assert.False(Mpeg2VideoFile.IsMpeg2Video(With(head, 7, 0x20)));
        Assert.False(Mpeg2VideoFile.IsMpeg2Video(With(head, 7, 0x29)));
        Assert.False(Mpeg2VideoFile.IsMpeg2Video(With(With(head, 4, 0), 5, (byte)(head[5] & 0x0F))));
    }

    /// <summary>
    ///     What the profile leaves out is refused with its reason, where a lenient player would guess a pace or a size.
    /// </summary>
    /// <param name="change">The one thing that differs from an admitted stream.</param>
    /// <param name="reason">A part of the stated reason.</param>
    [Theory]
    [InlineData("second size", "changes its picture size")]
    [InlineData("second rate", "changes its picture size, aspect or rate")]
    [InlineData("chroma 4:2:2", "does not store 4:2:0 chroma")]
    [InlineData("field picture", "not one whole frame (structure 1")]
    [InlineData("repeated field", "repeated field True")]
    [InlineData("open group", "with an open group of pictures")]
    [InlineData("no group", "without a group of pictures")]
    public void AStreamOutsideTheProfileIsRefused(string change, string reason)
    {
        var second = change switch
        {
            "second size" => Mpeg2MediaFixture.Sequence(32),
            "second rate" => Mpeg2MediaFixture.Sequence(rate: 5),
            _ => Mpeg2MediaFixture.Sequence()
        };
        byte[] data =
        [
            .. Mpeg2MediaFixture.Sequence(chroma: change == "chroma 4:2:2" ? 2 : 1), .. Mpeg2MediaFixture.Group(),
            .. Mpeg2MediaFixture.Picture(0, Gray), .. Mpeg2MediaFixture.End(), .. second,
            .. change == "no group" ? [] : Mpeg2MediaFixture.Group(change != "open group"),
            .. Mpeg2MediaFixture.Picture(0, Gray, change == "field picture" ? 1 : 3, change == "repeated field"),
            .. Mpeg2MediaFixture.End()
        ];

        var refusal = Assert.Throws<NotSupportedException>(() =>
            Mpeg2VideoFile.Parse(data, "odd.smg", TestContext.Current.CancellationToken));

        Assert.Contains(reason, refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>Bytes that break the stream's own order are invalid, not merely unsupported.</summary>
    [Fact]
    public void ABrokenOrderIsInvalid()
    {
        var token = TestContext.Current.CancellationToken;
        byte[] empty = [.. Mpeg2MediaFixture.Sequence(), .. Mpeg2MediaFixture.Group(), .. Mpeg2MediaFixture.End()];
        byte[] outside = [.. Mpeg2MediaFixture.Standard(), .. Mpeg2MediaFixture.Picture(0, Gray)];
        byte[] bareHeader = [.. Mpeg2MediaFixture.Standard(), .. Mpeg2MediaFixture.Sequence().AsSpan(0, 12)];

        Assert.Contains("without a picture",
            Assert.Throws<InvalidDataException>(() => Mpeg2VideoFile.Parse(empty, "a.m2v", token)).Message,
            StringComparison.Ordinal);
        Assert.Contains("outside any sequence",
            Assert.Throws<InvalidDataException>(() => Mpeg2VideoFile.Parse(outside, "a.m2v", token)).Message,
            StringComparison.Ordinal);
        Assert.Contains("without its MPEG-2 extension",
            Assert.Throws<InvalidDataException>(() => Mpeg2VideoFile.Parse(bareHeader, "a.m2v", token)).Message,
            StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => Mpeg2VideoFile.Parse(new byte[64], "a.m2v", token));
    }

    private static byte[] With(byte[] source, int at, byte value)
    {
        var copy = (byte[])source.Clone();
        copy[at] = value;
        return copy;
    }
}
