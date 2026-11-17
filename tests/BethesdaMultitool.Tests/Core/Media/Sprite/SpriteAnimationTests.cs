using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Sprite;

/// <summary>
///     What a decoded sprite plays (<see cref="SpriteAnimation" />): the sequences its decoder emits, the rate and its
///     source, and the frame each position names. The FRM rows run the real decode (SpriteRenderPipeline.DecodeBytes)
///     over the synthetic two-run FRM of <see cref="SpriteAnimationFixtures" />.
/// </summary>
public sealed class SpriteAnimationTests
{
    private static readonly int[] RunZero = [0, 1, 2];
    private static readonly int[] RunOne = [3, 4, 5];
    private static readonly int[] EvenFrames = [0, 2];
    private static readonly int[] OddFrames = [1, 3];
    private static readonly int[] WholeOfThree = [0, 1, 2];

    private static readonly (int X, int Y)[] FrmOffsets =
    [
        (0, 0),
        (1, 0),
        (0, -1),
        (0, 0),
        (1, 0),
        (0, -1)
    ];

    private static readonly string[] FrmLabels =
    [
        "d0_f00",
        "d0_f01",
        "d0_f02",
        "d1_f00",
        "d1_f01",
        "d1_f02"
    ];

    private static readonly (int X, int Y)[] ThreeOffsets =
    [
        (0, 0),
        (0, 0),
        (0, 0)
    ];

    /// <summary>
    ///     Each distinct direction run is one sequence at the file's own rate, waited as the game waits it (12 frames
    ///     a second: 1000 / 12 = 83 ms, 830,000 ticks; re-pinned by SPRITE-RATES, which read the delay from the
    ///     programs), bottom-centered, and the labels the commands print stay as they were. Near misses: one flattened
    ///     sequence of six; a constant rate; a second over the rate (833,333 ticks); d2 to d5 (which share d0's
    ///     artwork) counted as runs of their own.
    /// </summary>
    [Fact]
    public void AnFrmPlaysEachDistinctDirectionAtItsOwnRate()
    {
        var decoded = SpriteAnimationFixtures.Decode(12);

        var animation = decoded.Animation;
        Assert.NotNull(animation);
        Assert.Equal(2, animation.Sequences.Count);
        Assert.Equal(new SpriteSequenceKey(SpriteSequenceKind.Direction, 0, 0, null), animation.Sequences[0].Key);
        Assert.Equal(RunZero, animation.Sequences[0].Frames);
        Assert.Equal(new SpriteSequenceKey(SpriteSequenceKind.Direction, 1, 1, null), animation.Sequences[1].Key);
        Assert.Equal(RunOne, animation.Sequences[1].Frames);
        Assert.Equal(new SpriteFrameRate(12, 83, SpriteRateSource.Stored, 0, 830_000), animation.Rate);
        Assert.Equal(animation.Rate, animation.RateOf(1));
        Assert.Equal(SpriteFramePlacement.BottomCenter, animation.Placement);
        Assert.Equal(FrmOffsets, animation.Offsets);
        Assert.Equal(FrmLabels, decoded.Frames.Select(static frame => frame.Label));
    }

    /// <summary>
    ///     An FRM storing 0 plays the game's default, read from both programs: 10 frames a second, a 100 ms delay
    ///     (re-pinned by SPRITE-RATES: the default was ours, not read, before). Near miss: the words of our rate.
    /// </summary>
    [Fact]
    public void AnFrmWithRateZeroPlaysTheGamesDefault()
    {
        var animation = SpriteAnimationFixtures.Decode(0).Animation;

        Assert.NotNull(animation);
        Assert.Equal(new SpriteFrameRate(10, 100, SpriteRateSource.EngineDefault, 0, 1_000_000), animation.Rate);
    }

    /// <summary>
    ///     Keys group by value in first-appearance order, not by adjacency. Near miss: contiguous runs, which would
    ///     cut Tactics' frame-major order (direction varies fastest) into four one-frame sequences.
    /// </summary>
    [Fact]
    public void GroupFollowsTheKeysNotTheirAdjacency()
    {
        var a = new SpriteSequenceKey(SpriteSequenceKind.Animation, 0, 0, "A");
        var b = new SpriteSequenceKey(SpriteSequenceKind.Animation, 0, 1, "A");

        var sequences = SpriteAnimation.Group([a, b, a, b]);

        Assert.Equal(2, sequences.Length);
        Assert.Equal(a, sequences[0].Key);
        Assert.Equal(EvenFrames, sequences[0].Frames);
        Assert.Equal(b, sequences[1].Key);
        Assert.Equal(OddFrames, sequences[1].Frames);
    }

    /// <summary>
    ///     A sequence of one frame does not play: a decode of only such sequences has no animation, and a frame in one
    ///     starts playback at the first playable frame.
    /// </summary>
    [Fact]
    public void ASingleFrameRunDoesNotPlay()
    {
        var first = new SpriteSequenceKey(SpriteSequenceKind.Record, 0, 0, null);
        var second = new SpriteSequenceKey(SpriteSequenceKind.Record, 1, 0, null);

        Assert.Null(SpriteAnimation.TryCreate(
            [new SpriteSequence(first, [0]), new SpriteSequence(second, [1])],
            SpriteAnimation.OursUnread, SpriteFramePlacement.StoredOffsets, ThreeOffsets));

        var animation = SpriteAnimation.TryCreate(
            [new SpriteSequence(first, [0]), new SpriteSequence(second, [1, 2])],
            SpriteAnimation.OursUnread, SpriteFramePlacement.StoredOffsets, ThreeOffsets);

        Assert.NotNull(animation);
        Assert.Null(animation.SequenceOf(0));
        Assert.Equal(1, animation.SequenceOf(2));
        Assert.Equal(1, animation.PlayableStart(0));
        Assert.Equal(2, animation.PlayableStart(2));
        Assert.Equal(1, animation.PositionOf(1, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => animation.PositionOf(1, 0));
    }

    /// <summary>A sequence naming a frame the decode does not hold is refused, not played past the end.</summary>
    [Fact]
    public void OutOfRangeFramesThrow()
    {
        var key = new SpriteSequenceKey(SpriteSequenceKind.Whole, 0, 0, null);

        Assert.Throws<ArgumentOutOfRangeException>(() => SpriteAnimation.TryCreate(
            [new SpriteSequence(key, [1, 3])],
            SpriteAnimation.OursUnread, SpriteFramePlacement.StoredOffsets, ThreeOffsets));
    }

    /// <summary>A whole run is one sequence of every frame, and an empty run is none.</summary>
    [Fact]
    public void WholeIsOneRunOrNone()
    {
        var sequence = Assert.Single(SpriteAnimation.Whole(3));

        Assert.Equal(new SpriteSequenceKey(SpriteSequenceKind.Whole, 0, 0, null), sequence.Key);
        Assert.Equal(WholeOfThree, sequence.Frames);
        Assert.Empty(SpriteAnimation.Whole(0));
    }
}
