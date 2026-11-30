using BethesdaMultitool.Core.Actors.Preview;
using BethesdaMultitool.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Preview;

/// <summary>
///     The sprite actor's playback: the frame shown follows the elapsed time at the run's own rate, turning keeps the
///     clock, stepping pauses, a clip that arrives after another was selected is dropped, and a variant keeps the clip of
///     the same name. Every run of four frames below plays at 10 frames a second (100 ms a frame).
/// </summary>
public sealed class ActorSpritePlaybackTests
{
    private static readonly string[] WalkOnly = ["Walk"];

    [Fact]
    public void OpensOnTheDefaultsAndPlaysWhenTheClipArrives()
    {
        var (catalog, clock) = (Catalog(), new ManualClock());
        var playback = new ActorSpritePlayback(catalog, clock);

        Assert.Equal((0, 2), (playback.RequestedClip, playback.SelectedDirection));
        Assert.False(playback.IsPlaying);
        Assert.True(playback.Attach(Clip(catalog, 0, 4, 4, 4, 4)));
        Assert.True(playback.IsPlaying);

        clock.Advance(TimeSpan.FromMilliseconds(250));
        Assert.True(playback.Advance());
        Assert.Equal(2, playback.Frame);
        // A late tick skips frames: 1,050 ms after the start is frame 10 mod 4.
        clock.Advance(TimeSpan.FromMilliseconds(800));
        playback.Advance();
        Assert.Equal(2, playback.Frame);
        clock.Advance(TimeSpan.FromMilliseconds(100));
        playback.Advance();
        Assert.Equal(3, playback.Frame);
    }

    [Fact]
    public void PlayingOnceStopsOnTheLastFrameAndPlayAgainRestarts()
    {
        var (catalog, clock) = (Catalog(), new ManualClock());
        var playback = new ActorSpritePlayback(catalog, clock);
        playback.Attach(Clip(catalog, 0, 4, 4, 4, 4));
        playback.SetLooping(false);

        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True(playback.Advance());
        Assert.Equal((3, false), (playback.Frame, playback.IsPlaying));

        playback.SetPlaying(true);
        Assert.Equal(0, playback.Frame);
    }

    [Fact]
    public void TurningKeepsTheClockAndSkipsDirectionsWithoutArt()
    {
        var (catalog, clock) = (Catalog(), new ManualClock());
        var playback = new ActorSpritePlayback(catalog, clock);
        playback.Attach(Clip(catalog, 0, 4, 0, 4, 0));
        clock.Advance(TimeSpan.FromMilliseconds(200));
        playback.Advance();

        playback.Turn(1);
        // Direction 3 has no art: the turn goes on to 0, at the same point of the cycle.
        Assert.Equal((0, 2), (playback.SelectedDirection, playback.Frame));
        clock.Advance(TimeSpan.FromMilliseconds(100));
        playback.Advance();
        Assert.Equal(3, playback.Frame);
        playback.Turn(-1);
        Assert.Equal(2, playback.SelectedDirection);
        playback.SelectDirection(1);
        Assert.Equal(2, playback.SelectedDirection);
    }

    [Fact]
    public void StepPausesAndWrapsAndSeekClamps()
    {
        var (catalog, clock) = (Catalog(), new ManualClock());
        var playback = new ActorSpritePlayback(catalog, clock);
        playback.Attach(Clip(catalog, 0, 4, 4, 4, 4));

        playback.Step(-1);
        Assert.Equal((3, false), (playback.Frame, playback.IsPlaying));
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(playback.Advance());
        playback.Seek(99);
        Assert.Equal(3, playback.Frame);
    }

    [Fact]
    public void AClipForAnEarlierSelectionIsDropped()
    {
        var (catalog, clock) = (Catalog(), new ManualClock());
        var playback = new ActorSpritePlayback(catalog, clock);
        var requests = 0;
        playback.ClipRequested += (_, _) => requests++;

        playback.SelectClip(1);
        Assert.Equal(1, requests);
        Assert.False(playback.Attach(Clip(catalog, 0, 4, 4, 4, 4)));
        Assert.Null(playback.LoadedClip);
        playback.Fail(0, "stale");
        Assert.Null(playback.Status);
        playback.Fail(1, "The file does not decode.");
        Assert.Equal("The file does not decode.", playback.Status);
        Assert.True(playback.Attach(Clip(catalog, 1, 4, 4, 4, 4)));
        Assert.Null(playback.Status);
    }

    [Fact]
    public void AttachMovesToADirectionWithArtAndRefusesAWrongDirectionCount()
    {
        var (catalog, clock) = (Catalog(), new ManualClock());
        var playback = new ActorSpritePlayback(catalog, clock);

        Assert.False(playback.Attach(new ActorSpriteClip(catalog.Clips[0], [Run(4)], null)));
        Assert.True(playback.Attach(Clip(catalog, 0, 0, 4, 0, 4)));
        Assert.Equal(3, playback.SelectedDirection);
    }

    [Fact]
    public void AVariantKeepsTheClipOfTheSameName()
    {
        var (catalog, clock) = (Catalog(), new ManualClock());
        var playback = new ActorSpritePlayback(catalog, clock);
        playback.SelectClip(1);

        playback.SelectVariant(1);

        Assert.Equal(2, playback.RequestedClip);
        Assert.Equal(WalkOnly, playback.ClipLabels);
        Assert.Equal(0, playback.SelectedClip);
    }

    [Fact]
    public void ChangedFollowsEveryChangeTheModelMakes()
    {
        var (catalog, clock) = (Catalog(), new ManualClock());
        var playback = new ActorSpritePlayback(catalog, clock);
        var changes = 0;
        playback.Changed += (_, _) => changes++;

        playback.Attach(Clip(catalog, 0, 4, 4, 4, 4));
        playback.SetPlaying(false);
        playback.Turn(1);
        playback.Step(1);

        Assert.Equal(4, changes);
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(playback.Advance());
        Assert.Equal(4, changes);
    }

    /// <summary>Stand and Walk in variant 0, Walk in variant 1; four directions; opens on clip 0, direction 2.</summary>
    private static ActorSpriteCatalog Catalog() => new(
        [
            new ActorSpriteClipEntry("aa", "Stand", "A.FRM", 0),
            new ActorSpriteClipEntry("ab", "Walk", "B.FRM", 0),
            new ActorSpriteClipEntry("db", "Walk", "C.FRM", 1)
        ],
        [
            new ActorSpriteDirection("n", "N"),
            new ActorSpriteDirection("e", "E"),
            new ActorSpriteDirection("s", "S"),
            new ActorSpriteDirection("w", "W")
        ],
        ["Unarmed", "Weapon"], "Weapon", 0, 2, []);

    /// <summary>A clip with one run per direction of the given frame counts; 0 is a direction without art.</summary>
    private static ActorSpriteClip Clip(ActorSpriteCatalog catalog, int clip, params int[] frames) =>
        new(catalog.Clips[clip], frames.Select(static count => count == 0 ? null : Run(count)).ToArray(), null);

    private static ActorSpriteRun Run(int frames) => new(
        Enumerable.Range(0, frames).Select(static index => new ActorSpriteFrame(1, 1, [(byte)index, 0, 0, 255]))
            .ToArray(),
        SpriteFrameRate.PerSecond(10, SpriteRateSource.Stored), false, "run");

    /// <summary>A clock that moves only when the test advances it.</summary>
    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp = TimeSpan.TicksPerDay;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Interlocked.Read(ref _timestamp);

        internal void Advance(TimeSpan elapsed) => Interlocked.Add(ref _timestamp, elapsed.Ticks);
    }
}
