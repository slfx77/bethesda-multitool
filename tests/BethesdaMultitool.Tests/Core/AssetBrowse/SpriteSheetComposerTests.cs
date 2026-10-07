using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the sheet painter: each frame's rows land at its centered origin byte for byte, and every gutter, cell
///     margin and unused cell stays zero. Expected sheets are written out pixel by pixel, independently of the
///     layout arithmetic.
/// </summary>
public sealed class SpriteSheetComposerTests
{
    /// <summary>
    ///     A 3x2 frame and a 1x1 frame in two 3x2 cells with a 1-pixel gutter: a 7x2 sheet. The small frame sits at
    ///     column 4 + (3 - 1) / 2 = 5, row (2 - 1) / 2 = 0; column 3 is the gutter and column 4 a margin.
    /// </summary>
    [Fact]
    public void Compose_CentersEachFrameAndLeavesEverythingElseTransparent()
    {
        var layout = new SpriteSheetLayout(2, 3, 2, 2, 1, 1, 0);
        var large = Enumerable.Range(1, 24).Select(value => (byte)value).ToArray();
        byte[] small = [0xA0, 0xA1, 0xA2, 0xA3];

        var sheet = SpriteSheetComposer.Compose(layout, [(3, 2, large), (1, 1, small)]);

        byte[] expected =
        [
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 0, 0, 0, 0, 0, 0, 0, 0, 0xA0, 0xA1, 0xA2, 0xA3, 0, 0, 0, 0,
            13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0
        ];
        Assert.Equal(expected, sheet);
    }

    /// <summary>Three frames in a 2x2 grid leave the fourth cell transparent.</summary>
    [Fact]
    public void Compose_LeavesUnusedCellsTransparent()
    {
        var layout = new SpriteSheetLayout(3, 1, 1, 2, 2, 0, 0);
        byte[] opaque = [255, 254, 253, 252];

        var sheet = SpriteSheetComposer.Compose(layout, [(1, 1, opaque), (1, 1, opaque), (1, 1, opaque)]);

        Assert.Equal(new byte[] { 255, 254, 253, 252, 255, 254, 253, 252, 255, 254, 253, 252, 0, 0, 0, 0 }, sheet);
    }

    /// <summary>A layout from the viewport rules and the painter agree: every frame is found intact at its origin.</summary>
    [Fact]
    public void Compose_PlacesEveryFrameAtTheLayoutsOrigin()
    {
        (int Width, int Height)[] sizes = [(4, 2), (2, 3), (3, 3)];
        var frames = sizes.Select((size, index) => (size.Width, size.Height,
            Enumerable.Repeat((byte)(index + 1), size.Width * size.Height * 4).ToArray())).ToArray();
        var layout = SpriteSheetLayout.ForViewport(sizes, 0, 0, 1)!;

        var sheet = SpriteSheetComposer.Compose(layout, frames);

        Assert.Equal(layout.Width * layout.Height * 4, sheet.Length);
        for (var index = 0; index < frames.Length; index++)
        {
            var (width, height, _) = frames[index];
            var (x, y) = layout.FrameOrigin(index, width, height);
            var fill = (byte)(index + 1);
            for (var row = 0; row < height; row++)
            {
                var start = (((y + row) * layout.Width) + x) * 4;
                Assert.All(sheet.AsSpan(start, width * 4).ToArray(), value => Assert.Equal(fill, value));
            }
        }

        var painted = frames.Sum(frame => frame.Item3.Length);
        Assert.Equal(painted, sheet.Count(value => value != 0));
    }

    /// <summary>A frame whose byte count does not match its size is refused rather than copied short or long.</summary>
    [Fact]
    public void Compose_RefusesAFrameWhoseBytesDoNotMatchItsSize()
    {
        var layout = new SpriteSheetLayout(1, 2, 2, 1, 1, 0, 0);

        Assert.Throws<ArgumentException>(() => SpriteSheetComposer.Compose(layout, [(2, 2, new byte[12])]));
        Assert.Throws<ArgumentException>(() => SpriteSheetComposer.Compose(layout, [(2, 2, new byte[20])]));
    }

    /// <summary>A frame count that differs from the layout's, a frame larger than its cell, or a grid too small is refused.</summary>
    [Fact]
    public void Compose_RefusesFramesTheLayoutCannotHold()
    {
        var one = new SpriteSheetLayout(1, 2, 2, 1, 1, 0, 0);

        Assert.Throws<ArgumentException>(() => SpriteSheetComposer.Compose(one, []));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpriteSheetComposer.Compose(one, [(3, 2, new byte[24])]));
        Assert.Throws<ArgumentException>(() =>
            SpriteSheetComposer.Compose(new SpriteSheetLayout(3, 1, 1, 1, 2, 0, 0),
                [(1, 1, new byte[4]), (1, 1, new byte[4]), (1, 1, new byte[4])]));
    }
}
