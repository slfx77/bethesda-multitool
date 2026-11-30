using BethesdaMultitool.Core.Actors.Preview;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Preview;

/// <summary>
///     The clip canvas: every frame bottom-centered on one canvas as large as the clip's largest frame, a mirrored frame
///     the exact mirror image of the unmirrored composite (an asymmetric frame, which a flip cannot pass unchanged), and
///     the clip budget refused one frame past its edge.
/// </summary>
public sealed class ActorSpriteCanvasTests
{
    [Fact]
    public void FramesAreBottomCenteredOnTheClipsLargestFrame()
    {
        var small = Frame(2, 1);
        var clip = Clip([Run(small), null, Run(Frame(4, 3))]);

        var canvas = Assert.IsType<ActorSpriteCanvas>(ActorSpriteCanvas.For(clip));
        var composed = canvas.Compose(small, mirrored: false);

        Assert.Equal((4, 3), (canvas.Width, canvas.Height));
        Assert.Equal((1, 2), canvas.Origin(small, mirrored: false));
        Assert.Equal(small.Rgba, composed.AsSpan(4 * (2 * 4 + 1), small.Rgba.Length).ToArray());
        Assert.All(composed.AsSpan(0, 4 * 2 * 4).ToArray(), static value => Assert.Equal((byte)0, value));
    }

    [Fact]
    public void AMirroredFrameIsTheExactMirrorImage()
    {
        var frame = Frame(3, 2);
        var canvas = ActorSpriteCanvas.For(Clip([Run(frame), Run(Frame(6, 2))]))!;

        var plain = canvas.Compose(frame, mirrored: false);
        var mirrored = canvas.Compose(frame, mirrored: true);

        Assert.NotEqual(plain, mirrored);
        for (var y = 0; y < canvas.Height; y++)
        {
            for (var x = 0; x < canvas.Width; x++)
            {
                var left = 4 * (y * canvas.Width + x);
                var right = 4 * (y * canvas.Width + canvas.Width - 1 - x);
                Assert.Equal(plain.AsSpan(left, 4).ToArray(), mirrored.AsSpan(right, 4).ToArray());
            }
        }
    }

    [Theory]
    [InlineData(16, true)]
    [InlineData(17, false)]
    public void TheClipBudgetIsRefusedPastItsEdge(int frames, bool fits)
    {
        // 1,024 x 1,024 x 4 bytes is 4 MiB a frame; 16 of them are the 64 MiB budget exactly.
        var large = new ActorSpriteFrame(1024, 1024, new byte[4 * 1024 * 1024]);
        var run = new ActorSpriteRun(Enumerable.Repeat(large, frames).ToArray(),
            SpriteFrameRate.PerSecond(10, SpriteRateSource.Stored), false, "large");

        Assert.Equal(fits, ActorSpriteCanvas.For(Clip([run])) is not null);
    }

    /// <summary>An asymmetric frame: pixel (x, y) is (x + 1, y + 1, x * y, 255).</summary>
    private static ActorSpriteFrame Frame(int width, int height)
    {
        var rgba = new byte[4 * width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var at = 4 * (y * width + x);
                rgba[at] = (byte)(x + 1);
                rgba[at + 1] = (byte)(y + 1);
                rgba[at + 2] = (byte)(x * y);
                rgba[at + 3] = 255;
            }
        }

        return new ActorSpriteFrame(width, height, rgba);
    }

    private static ActorSpriteRun Run(ActorSpriteFrame frame) =>
        new([frame], SpriteFrameRate.PerSecond(10, SpriteRateSource.Stored), false, "frame");

    private static ActorSpriteClip Clip(ActorSpriteRun?[] runs) =>
        new(new ActorSpriteClipEntry("clip", "Clip", "CLIP", 0), runs, null);
}
