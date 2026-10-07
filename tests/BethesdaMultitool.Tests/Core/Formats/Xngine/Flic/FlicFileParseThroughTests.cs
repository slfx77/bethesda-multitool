using BethesdaMultitool.Core.Formats.Xngine.Flic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;

/// <summary>
///     The bounded FLC decode a poster uses: the same codec as <see cref="FlicFile.Parse" />, stopped after a
///     requested frame. Its frames must equal the full parse's bit for bit, its frame count must be the full
///     count, and it must not read a chunk past the requested frame.
/// </summary>
public sealed class FlicFileParseThroughTests
{
    /// <summary>Every prefix of the four-slot fixture (hold, palette-only and delta slots) equals the full parse.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    public void PrefixEqualsTheFullParseBitForBit(int lastFrame, bool celPrefix)
    {
        var bytes = FlicMediaFixture.Create(prefix: celPrefix);
        var full = FlicFile.Parse(bytes, "A.CEL");

        var prefix = FlicFile.ParseThrough(bytes, "A.CEL", lastFrame, TestContext.Current.CancellationToken);

        Assert.Equal(4, full.Frames.Count);
        Assert.Equal(lastFrame + 1, prefix.Frames.Count);
        Assert.Equal(full.FrameCount, prefix.FrameCount);
        Assert.Equal((full.Width, full.Height, full.MillisecondsPerFrame), (prefix.Width, prefix.Height, prefix.MillisecondsPerFrame));
        for (var index = 0; index <= lastFrame; index++)
        {
            Assert.Equal(full.Frames[index].Image.Indices, prefix.Frames[index].Image.Indices);
            Assert.Equal(full.Frames[index].Palette.Rgba.ToArray(), prefix.Frames[index].Palette.Rgba.ToArray());
        }
    }

    /// <summary>A bound at or past the loop-back block yields exactly the display frames: the loop-back is still dropped.</summary>
    [Theory]
    [InlineData(4)]
    [InlineData(1000)]
    public void BoundPastTheEndReturnsEveryDisplayFrame(int lastFrame)
    {
        var bytes = FlicMediaFixture.Create();
        var full = FlicFile.Parse(bytes, "A.FLC");

        var prefix = FlicFile.ParseThrough(bytes, "A.FLC", lastFrame, TestContext.Current.CancellationToken);

        Assert.Equal(4, prefix.Frames.Count);
        Assert.Equal(4, prefix.FrameCount);
        for (var index = 0; index < 4; index++)
        {
            Assert.Equal(full.Frames[index].Image.Indices, prefix.Frames[index].Image.Indices);
            Assert.Equal(full.Frames[index].Palette.Rgba.ToArray(), prefix.Frames[index].Palette.Rgba.ToArray());
        }
    }

    /// <summary>A bound of -1 decodes nothing and still describes the animation, its display count included.</summary>
    [Fact]
    public void MinusOneDecodesNothingAndStillCounts()
    {
        var outline = FlicFile.ParseThrough(FlicMediaFixture.Create(declaredFrames: 4), "A.FLC", -1,
            TestContext.Current.CancellationToken);

        Assert.Empty(outline.Frames);
        Assert.Equal(4, outline.FrameCount);
        Assert.Equal(4, outline.DeclaredFrameCount);
        Assert.Equal((2, 1, 142u), (outline.Width, outline.Height, outline.MillisecondsPerFrame));
        Assert.Equal(4 * 0.142, outline.DurationSeconds, 9);
    }

    /// <summary>
    ///     The fixture's delta block (display slot 3) is truncated to one byte, which the codec rejects. The full
    ///     parse throws, a prefix through slot 2 never reads that chunk and still decodes slot 2 exactly as an
    ///     intact file does, and a prefix through slot 3 throws as the full parse does.
    /// </summary>
    [Fact]
    public void PrefixStopsAtTheRequestedFrame()
    {
        var broken = FlicMediaFixture.Create(deltaBody: [1]);
        var intact = FlicFile.Parse(FlicMediaFixture.Create(), "A.FLC");

        Assert.Throws<InvalidDataException>(() => FlicFile.Parse(broken, "A.FLC"));
        var prefix = FlicFile.ParseThrough(broken, "A.FLC", 2, TestContext.Current.CancellationToken);
        Assert.Equal(3, prefix.Frames.Count);
        Assert.Equal(4, prefix.FrameCount);
        Assert.Equal(intact.Frames[2].Image.Indices, prefix.Frames[2].Image.Indices);
        Assert.Equal(intact.Frames[2].Palette.Rgba.ToArray(), prefix.Frames[2].Palette.Rgba.ToArray());
        Assert.Throws<InvalidDataException>(() =>
            FlicFile.ParseThrough(broken, "A.FLC", 3, TestContext.Current.CancellationToken));
    }

    /// <summary>A bound below -1 is a caller error.</summary>
    [Fact]
    public void BoundBelowMinusOneIsRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            FlicFile.ParseThrough(FlicMediaFixture.Create(), "A.FLC", -2, TestContext.Current.CancellationToken));
    }

    /// <summary>After a full parse the new display count is exactly the frames held, and the duration follows it.</summary>
    [Fact]
    public void FullParseFrameCountIsTheFramesHeld()
    {
        var full = FlicFile.Parse(FlicMediaFixture.Create(), "A.FLC");

        Assert.Equal(full.Frames.Count, full.FrameCount);
        Assert.Equal(4, full.FrameCount);
        Assert.Equal(4 * 0.142, full.DurationSeconds, 9);
    }

    /// <summary>A canceled token stops the walk before any frame, as the full parse's cancellation does.</summary>
    [Fact]
    public void PreCanceledPrefixThrows()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            FlicFile.ParseThrough(FlicMediaFixture.Create(), "A.FLC", 1, canceled.Token));
    }
}
