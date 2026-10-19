using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Exercises the production bounded reader with observable reads and borrowed decoder buffers.</summary>
public sealed class VideoPosterFrameReaderTests
{
    /// <summary>Mean luma uses an inclusive cutoff, preserving useful bright uniform frames.</summary>
    /// <param name="gray">Opaque gray channel value.</param>
    /// <param name="skip">Whether this frame is near-black.</param>
    [Theory]
    [InlineData((byte)0, true)]
    [InlineData((byte)2, true)]
    [InlineData((byte)3, false)]
    [InlineData((byte)74, false)]
    [InlineData((byte)255, false)]
    public void UniformFramesUseTheConservativeMeanBoundary(byte gray, bool skip)
    {
        Assert.Equal(skip, VideoPosterFrameReader.IsNearBlackLowContrast(Image(gray, gray), Token));
    }

    /// <summary>Both predicates matter: one bright detail preserves a mostly black frame once its range exceeds 24.</summary>
    /// <param name="bright">The only nonzero gray in a 25-pixel frame.</param>
    /// <param name="skip">Whether the exact range boundary permits skipping.</param>
    [Theory]
    [InlineData((byte)24, true)]
    [InlineData((byte)25, false)]
    [InlineData((byte)255, false)]
    public void LocalContrastPreservesADarkFrame(byte bright, bool skip)
    {
        var values = new byte[25];
        values[0] = bright;
        Assert.Equal(skip, VideoPosterFrameReader.IsNearBlackLowContrast(Image(values), Token));
    }

    /// <summary>The mean is not truncated before comparison: 2.5 is above the cutoff even though integer division is 2.</summary>
    [Fact]
    public void FractionalMeanAboveTwoIsUseful()
    {
        Assert.True(VideoPosterFrameReader.IsNearBlackLowContrast(Image(0, 4), Token));
        Assert.False(VideoPosterFrameReader.IsNearBlackLowContrast(Image(0, 5), Token));
    }

    /// <summary>A nonuniform 0.14-luma control defeats the old first-different-pixel idea, without using retail bytes.</summary>
    [Fact]
    public void NonuniformNearBlackFadeIsSkipped()
    {
        var values = new byte[100];
        values.AsSpan(0, 14).Fill(1);
        Assert.True(VideoPosterFrameReader.IsNearBlackLowContrast(Image(values), Token));
    }

    /// <summary>Alpha affects the decision but never rewrites the returned pixels.</summary>
    /// <param name="alpha">Straight alpha over an otherwise white pixel.</param>
    /// <param name="skip">Whether the black-composited value is still near-black.</param>
    [Theory]
    [InlineData((byte)0, true)]
    [InlineData((byte)2, true)]
    [InlineData((byte)3, false)]
    [InlineData((byte)255, false)]
    public void AlphaIsCompositedOnlyForTheDecision(byte alpha, bool skip)
    {
        var image = new DecodedImage(1, 1, new byte[] { 255, 255, 255, alpha });
        Assert.Equal(skip, VideoPosterFrameReader.IsNearBlackLowContrast(image, Token));
        Assert.Equal(new byte[] { 255, 255, 255, alpha }, image.Pixels.ToArray());
    }

    /// <summary>The integer RGB weights keep the expected dark boundary for each independent color channel.</summary>
    /// <param name="red">Red component.</param>
    /// <param name="green">Green component.</param>
    /// <param name="blue">Blue component.</param>
    /// <param name="skip">Whether the hand-calculated rounded luma is at most two.</param>
    [Theory]
    [InlineData((byte)9, (byte)0, (byte)0, true)]
    [InlineData((byte)12, (byte)0, (byte)0, false)]
    [InlineData((byte)0, (byte)3, (byte)0, true)]
    [InlineData((byte)0, (byte)4, (byte)0, false)]
    [InlineData((byte)0, (byte)0, (byte)27, true)]
    [InlineData((byte)0, (byte)0, (byte)34, false)]
    public void ColorChannelsUseTheDeclaredLumaRule(byte red, byte green, byte blue, bool skip)
    {
        Assert.Equal(skip, VideoPosterFrameReader.IsNearBlackLowContrast(new DecodedImage(1, 1,
            new byte[] { red, green, blue, 255 }), Token));
    }

    /// <summary>A useful original stops immediately, preserves RGBA/dimensions/timestamp, and owns its copy.</summary>
    [Fact]
    public async Task UsefulOriginalDoesNotReadAheadOrRewritePixels()
    {
        byte[] pixels = [80, 20, 5, 128, 255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255];
        var original = new VideoFrame(new DecodedImage(2, 2, pixels), TimeSpan.FromMilliseconds(900), TimeSpan.FromMilliseconds(200));
        await using var decoder = new Decoder((index, _) => index == 0 ? original : throw new InvalidOperationException("Read ahead."));

        var selected = Assert.NotNull(VideoPosterFrameReader.Read(decoder, TimeSpan.FromSeconds(1), Token));

        Assert.Equal(1, decoder.Reads);
        Assert.Equal((2, 2), (selected.Image.Width, selected.Image.Height));
        Assert.Equal(original.Timestamp, selected.Timestamp);
        Assert.Equal(pixels, selected.Image.Rgba);
        Assert.NotSame(pixels, selected.Image.Rgba);
    }

    /// <summary>Skips near-black successors and stops at the first useful one, not a brighter later candidate.</summary>
    [Fact]
    public async Task FirstUsefulSuccessorWins()
    {
        await using var decoder = new Decoder((index, _) => Frame(index * 100, index switch { 0 => 0, 1 => 1, 2 => 40, _ => 255 }));

        var selected = Assert.NotNull(VideoPosterFrameReader.Read(decoder, TimeSpan.Zero, Token));

        Assert.Equal(3, decoder.Reads);
        Assert.Equal(TimeSpan.FromMilliseconds(200), selected.Timestamp);
        Assert.Equal(new byte[] { 40, 40, 40, 255 }, selected.Image.Rgba);
    }

    /// <summary>The final admitted read can win; one later cannot be consumed or selected.</summary>
    /// <param name="usefulIndex">Zero-based useful frame index.</param>
    /// <param name="expectedGray">Chosen gray, original fallback or final admitted useful frame.</param>
    [Theory]
    [InlineData(31, (byte)80)]
    [InlineData(32, (byte)0)]
    public async Task FrameReadBudgetIsInclusive(int usefulIndex, byte expectedGray)
    {
        await using var decoder = new Decoder((index, _) => Frame(index * 10, index == usefulIndex ? 80 : 0, durationMilliseconds: 10));

        var selected = Assert.NotNull(VideoPosterFrameReader.Read(decoder, TimeSpan.Zero, Token));

        Assert.Equal(32, VideoPosterFrameReader.MaximumFrameReads);
        Assert.Equal(32, decoder.Reads);
        Assert.Equal(expectedGray, selected.Image.Rgba[0]);
        Assert.Equal(TimeSpan.FromMilliseconds(usefulIndex == 31 ? 310 : 0), selected.Timestamp);
    }

    /// <summary>The time window is inclusive, anchored to the requested position rather than the fallback's timestamp.</summary>
    /// <param name="extraTicks">Zero lies exactly at the boundary; one tick is outside.</param>
    /// <param name="expectedGray">The useful successor or the original fallback.</param>
    [Theory]
    [InlineData(0L, (byte)80)]
    [InlineData(1L, (byte)1)]
    public async Task MediaTimeBoundaryIsInclusiveAndAnchoredToInitialPosition(long extraTicks, byte expectedGray)
    {
        var initial = TimeSpan.FromMilliseconds(750);
        var boundary = TimeSpan.FromMilliseconds(2750) + TimeSpan.FromTicks(extraTicks);
        await using var decoder = new Decoder((index, _) => index == 0 ? Frame(700, 1) :
            new VideoFrame(Image(80), boundary, TimeSpan.FromMilliseconds(100)));

        var selected = Assert.NotNull(VideoPosterFrameReader.Read(decoder, initial, Token));

        Assert.Equal(TimeSpan.FromSeconds(2), VideoPosterFrameReader.MaximumLookAhead);
        Assert.Equal(2, decoder.Reads);
        Assert.Equal(expectedGray, selected.Image.Rgba[0]);
        Assert.Equal(extraTicks == 0 ? boundary : TimeSpan.FromMilliseconds(700), selected.Timestamp);
    }

    /// <summary>Every read counts, including preroll that ends exactly at the default position.</summary>
    [Fact]
    public async Task FramesBeforePositionConsumeTheSameReadBudget()
    {
        await using var decoder = new Decoder((index, _) => Frame(index, 90, durationMilliseconds: 1));

        Assert.Null(VideoPosterFrameReader.Read(decoder, TimeSpan.FromSeconds(1), Token));
        Assert.Equal(32, decoder.Reads);
    }

    /// <summary>An original whose end equals the position is skipped; the next display slot owns the position.</summary>
    [Fact]
    public async Task FrameEndingAtPositionCannotBeSelected()
    {
        await using var decoder = new Decoder((index, _) => Frame(index * 100, index == 0 ? 40 : 80));

        var selected = Assert.NotNull(VideoPosterFrameReader.Read(decoder, TimeSpan.FromMilliseconds(100), Token));

        Assert.Equal(2, decoder.Reads);
        Assert.Equal(TimeSpan.FromMilliseconds(100), selected.Timestamp);
        Assert.Equal(80, selected.Image.Rgba[0]);
    }

    /// <summary>EOF after dark successors returns the original copy, even when the decoder overwrites one shared buffer.</summary>
    /// <param name="frames">One short frame or three dark frames before EOF.</param>
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task EndOfStreamKeepsOriginalDespiteBorrowedBufferReuse(int frames)
    {
        byte[] borrowed = [0, 0, 0, 255];
        await using var decoder = new Decoder((index, _) =>
        {
            if (index == frames)
            {
                borrowed.AsSpan().Fill(99);
                return null;
            }
            borrowed[0] = borrowed[1] = borrowed[2] = (byte)index;
            return new VideoFrame(new DecodedImage(1, 1, borrowed), TimeSpan.FromMilliseconds(index * 100), TimeSpan.FromMilliseconds(100));
        });

        var selected = Assert.NotNull(VideoPosterFrameReader.Read(decoder, TimeSpan.Zero, Token));

        Assert.Equal(frames + 1, decoder.Reads);
        Assert.Equal(TimeSpan.Zero, selected.Timestamp);
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, selected.Image.Rgba);
        Assert.NotSame(borrowed, selected.Image.Rgba);
    }

    /// <summary>A movie with no frame cannot manufacture a fallback.</summary>
    [Fact]
    public async Task EmptyDecoderReturnsNoPoster()
    {
        await using var decoder = new Decoder((_, _) => null);
        Assert.Null(VideoPosterFrameReader.Read(decoder, TimeSpan.Zero, Token));
        Assert.Equal(1, decoder.Reads);
    }

    /// <summary>A decode error after retaining the fallback is observable, not converted to a successful old frame.</summary>
    [Fact]
    public async Task DecodeFailureAfterFallbackIsNotHidden()
    {
        var failure = new InvalidDataException("Synthetic corrupt successor.");
        await using var decoder = new Decoder((index, _) => index == 0 ? Frame(0, 0) : throw failure);

        var observed = Assert.Throws<InvalidDataException>(() => VideoPosterFrameReader.Read(decoder, TimeSpan.Zero, Token));

        Assert.Same(failure, observed);
        Assert.Equal(2, decoder.Reads);
    }

    /// <summary>A pre-canceled request reads nothing and the score helper observes the same cancellation.</summary>
    [Fact]
    public async Task PreCancellationReadsNothing()
    {
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await canceled.CancelAsync();
        await using var decoder = new Decoder((_, _) => throw new InvalidOperationException("Unexpected read."));

        var failure = Assert.Throws<OperationCanceledException>(() => VideoPosterFrameReader.Read(decoder, TimeSpan.Zero, canceled.Token));
        Assert.Equal(canceled.Token, failure.CancellationToken);
        Assert.Throws<OperationCanceledException>(() => VideoPosterFrameReader.IsNearBlackLowContrast(Image(0), canceled.Token));
        Assert.Equal(0, decoder.Reads);
    }

    /// <summary>Cancellation raised by a later read propagates before scoring/copying and cannot return a fallback.</summary>
    [Fact]
    public async Task CancellationAfterFallbackDoesNotReturnSuccess()
    {
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Token);
        await using var decoder = new Decoder((index, token) =>
        {
            Assert.Equal(canceled.Token, token);
            if (index == 1)
            {
                canceled.Cancel();
            }
            return Frame(index * 100, index == 0 ? 0 : 80);
        });

        var failure = Assert.Throws<OperationCanceledException>(() => VideoPosterFrameReader.Read(decoder, TimeSpan.Zero, canceled.Token));
        Assert.Equal(canceled.Token, failure.CancellationToken);
        Assert.Equal(2, decoder.Reads);
    }

    /// <summary>The test runner's lifetime token.</summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A known opaque grayscale row, without using production luma calculations to make expected results.</summary>
    private static DecodedImage Image(params byte[] grays)
    {
        var pixels = new byte[grays.Length * 4];
        for (var index = 0; index < grays.Length; index++)
        {
            var offset = index * 4;
            pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = grays[index];
            pixels[offset + 3] = 255;
        }
        return new DecodedImage(grays.Length, 1, pixels);
    }

    /// <summary>A single gray frame with explicit time and duration.</summary>
    private static VideoFrame Frame(int milliseconds, int gray, int durationMilliseconds = 100) =>
        new(Image((byte)gray), TimeSpan.FromMilliseconds(milliseconds), TimeSpan.FromMilliseconds(durationMilliseconds));

    /// <summary>An observable borrowed-frame source; unused audio/seek calls fail to detect accidental extra work.</summary>
    private sealed class Decoder(Func<int, CancellationToken, VideoFrame?> read) : IDecodedMediaDecoder
    {
        /// <summary>Read attempts, including EOF or a thrown callback.</summary>
        internal int Reads { get; private set; }

        /// <inheritdoc />
        public DecodedMediaDescription Description { get; } = new([], TimeSpan.Zero, null, DecodedMediaSeekKind.None);

        /// <inheritdoc />
        public DecodedMediaTrackSelection Selection { get; } = new("video", null);

        /// <inheritdoc />
        public ValueTask<VideoFrame?> ReadVideoAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(read(Reads++, cancellationToken));

        /// <inheritdoc />
        public ValueTask<DecodedAudioReadResult> ReadAudioAsync(Memory<float> samples, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Poster selection must not read audio.");

        /// <inheritdoc />
        public ValueTask<DecodedMediaPosition> SeekAsync(DecodedMediaSeekRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Poster selection must not seek again.");

        /// <inheritdoc />
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
