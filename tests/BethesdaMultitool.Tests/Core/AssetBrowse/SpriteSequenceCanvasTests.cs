using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     One canvas per playing sequence (<see cref="SpriteSequenceCanvas" />): its size, each frame's origin by the
///     placement rule, the pane's bounds, and the whole-pixel copy. Every expected value is worked by hand in the
///     test's summary.
/// </summary>
public sealed class SpriteSequenceCanvasTests
{
    private static readonly (int Width, int Height)[] MixedSizes =
    [
        (2, 2),
        (4, 2),
        (2, 4),
        (3, 1)
    ];

    private static readonly (int X, int Y)[] MixedBottomCenterOrigins =
    [
        (1, 2),
        (0, 2),
        (1, 0),
        (0, 3)
    ];

    private static readonly (int X, int Y)[] UnionOrigins =
    [
        (0, 0),
        (4, 2)
    ];

    private static readonly int[] PlacedPixelOffsets = [36, 40, 52, 56];

    /// <summary>
    ///     Sizes (2,2), (4,2), (2,4), (3,1) bottom-centered: the canvas is the largest width by the largest height, 4 x
    ///     4; (4 - 3) / 2 floors to 0 and 4 - 1 = 3. Near misses: top-left placement; rounding the half up ((1,3) for
    ///     the last frame).
    /// </summary>
    [Fact]
    public void BottomCenterAlignsBottomsAndCentersWithFloor()
    {
        var canvas = SpriteSequenceCanvas.For(Animation(SpriteFramePlacement.BottomCenter, new (int X, int Y)[4]), 0,
            MixedSizes);

        Assert.NotNull(canvas);
        Assert.Equal((4, 4), (canvas.Width, canvas.Height));
        Assert.Equal(MixedBottomCenterOrigins, canvas.Origins);
    }

    /// <summary>
    ///     Offsets (-4,-2) size (3,2) and (0,0) size (2,5): left -4, top -2, right max(-1, 2) = 2, bottom max(0, 5) =
    ///     5, so 6 x 7 with origins (0,0) and (4,2). Near miss: the largest frame's size (3 x 5).
    /// </summary>
    [Fact]
    public void StoredOffsetsSpanTheUnion()
    {
        var canvas = SpriteSequenceCanvas.For(Animation(SpriteFramePlacement.StoredOffsets, [(-4, -2), (0, 0)]), 0,
            [(3, 2), (2, 5)]);

        Assert.NotNull(canvas);
        Assert.Equal((6, 7), (canvas.Width, canvas.Height));
        Assert.Equal(UnionOrigins, canvas.Origins);
    }

    /// <summary>
    ///     A 5,000 x 5,000 canvas holds 25,000,000 pixels, over the pane's 16,777,216; thirty 1,024 x 1,024 frames
    ///     hold 30 x 4,194,304 = 125,829,120 bytes, over 67,108,864. Sixteen such frames hold exactly 67,108,864 and
    ///     are admitted (the bound is inclusive), so the byte rule is a bound and not a guess.
    /// </summary>
    [Fact]
    public void OversizedCanvasesAreRefused()
    {
        Assert.Null(SpriteSequenceCanvas.For(Animation(SpriteFramePlacement.BottomCenter, new (int X, int Y)[2]), 0,
            [(5_000, 5_000), (1, 1)]));
        Assert.Null(SpriteSequenceCanvas.For(Animation(SpriteFramePlacement.BottomCenter, new (int X, int Y)[30]), 0,
            Enumerable.Repeat((1_024, 1_024), 30).ToArray()));
        Assert.NotNull(SpriteSequenceCanvas.For(Animation(SpriteFramePlacement.BottomCenter, new (int X, int Y)[16]),
            0, Enumerable.Repeat((1_024, 1_024), 16).ToArray()));
    }

    /// <summary>
    ///     Frame 0 (2 x 2, every byte 0xFF) on the 4 x 4 bottom-centered canvas lands at pixels (1,2), (2,2), (1,3) and
    ///     (2,3), whose bytes start at (y * 4 + x) * 4 = 36, 40, 52 and 56; the other 48 bytes stay 0.
    /// </summary>
    [Fact]
    public void ComposeCopiesWholePixelsOnly()
    {
        var canvas = SpriteSequenceCanvas.For(Animation(SpriteFramePlacement.BottomCenter, new (int X, int Y)[4]), 0,
            MixedSizes);
        Assert.NotNull(canvas);
        var frame = Enumerable.Repeat((byte)0xFF, 16).ToArray();

        var placed = canvas.Compose(0, 2, 2, frame);

        Assert.Equal(64, placed.Length);
        Assert.Equal(16, placed.Count(static value => value == 0xFF));
        foreach (var offset in PlacedPixelOffsets)
        {
            Assert.All(placed.Skip(offset).Take(4), static value => Assert.Equal(0xFF, value));
        }

        Assert.Throws<ArgumentException>(() => canvas.Compose(0, 2, 2, new byte[12]));
    }

    /// <summary>One playable sequence over every frame, at our rate, with the given placement and offsets.</summary>
    private static SpriteAnimation Animation(SpriteFramePlacement placement, (int X, int Y)[] offsets)
    {
        var animation = SpriteAnimation.TryCreate(SpriteAnimation.Whole(offsets.Length), SpriteAnimation.OursUnread,
            placement, offsets);
        Assert.NotNull(animation);
        return animation;
    }
}
