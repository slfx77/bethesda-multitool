using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Battlespire.BattlespireTalkScreenFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     A line's clips on the voice's clock (BS-DIALOGUE-SPRITE), by the owner's choice of the game's no-sound rule:
///     talk 00 first, lasting N + 2 delays (the game's leading delay), every later clip N + 1, a talk clip at a clip
///     end before 4,000 ms and a wait clip from then, chosen by a draw seeded with the step code; the picture a pure
///     function of the position. The synthetic set (BattlespireTalkScreenFixture.SkSet): SKTALK00 2 frames of 100 ms,
///     SKTALK01 3 of 50 ms, SKWAIT00 1 of 200 ms. The expected schedules were computed by an independent script of the
///     rule (stage/scripts/s01_synthetic_pins.py of the package).
/// </summary>
public sealed class BattlespireTalkScheduleTests
{
    private static readonly string[] Sk1A11Clips =
    [
        "SKTALK00.FLC", "SKTALK01.FLC", "SKTALK00.FLC", "SKTALK01.FLC", "SKTALK01.FLC", "SKTALK00.FLC"
    ];

    private static readonly int[] Sk1A11Starts = [0, 400, 600, 900, 1100, 1300];

    /// <summary>Index 1 (SKTALK00's frame 1 at cut (0, 0)): red 8 shifted to 1, widened to 8; blue 64 to 66.</summary>
    private static readonly byte[] Talk00First = [66, 0, 8, 255];

    /// <summary>Index 2 (SKTALK00's frame 2 at cut (1, 0)): red 16 to 2, widened to 16.</summary>
    private static readonly byte[] Talk00Second = [66, 0, 16, 255];

    /// <summary>Index 17 (SKTALK01's frame 1 at cut (0, 0)): red 136 to 17, widened to 140.</summary>
    private static readonly byte[] Talk01First = [66, 0, 140, 255];

    /// <summary>Index 18 (SKTALK01's frame 2 at cut (1, 0)): red 144 to 18, widened to 148.</summary>
    private static readonly byte[] Talk01Second = [66, 0, 148, 255];

    /// <summary>
    ///     SK1A11 over 10 s: SKTALK00 at 0 (2 frames + the leading delay + the loop-back image: 400 ms), SKTALK01 at
    ///     400 (3 + 1 images of 50 ms: 200 ms), SKTALK00 at 600 (3 images: 300 ms), ...; the clip that ends at 4,000 ms
    ///     is followed by SKWAIT00, and the last clip starts at 10,000, the voice's end. The seed is FNV-1a of the
    ///     code, 0xDFEC7B6F. The same code gives the same schedule; SK1A12 another (control: the draw depends on the
    ///     code). Near misses: N + 1 for the first clip (SKTALK01 at 300), the game's rand() (not reproducible).
    /// </summary>
    [Fact]
    public void ALineSchedulesItsClipsByTheGamesRule()
    {
        using var screen = F.Screen(F.SkSet());
        var set = screen.Set("SK");
        var cancellationToken = TestContext.Current.CancellationToken;

        var schedule = BattlespireTalkSchedule.Build(set, "SK1A11", TimeSpan.FromSeconds(10), cancellationToken);
        var again = BattlespireTalkSchedule.Build(set, "sk1a11", TimeSpan.FromSeconds(10), cancellationToken);
        var other = BattlespireTalkSchedule.Build(set, "SK1A12", TimeSpan.FromSeconds(10), cancellationToken);

        Assert.Equal(0xDFEC7B6Fu, BattlespireTalkSchedule.SeedOf("SK1A11"));
        Assert.Equal(Sk1A11Clips, schedule.Clips.Take(6).Select(static clip => clip.Clip.Name));
        Assert.Equal(Sk1A11Starts, schedule.Clips.Take(6).Select(static clip => (int)clip.Start.TotalMilliseconds));
        var atFour = schedule.Clips.Single(static clip => clip.Start == TimeSpan.FromMilliseconds(4000));
        Assert.Equal("SKWAIT00.FLC", atFour.Clip.Name);
        Assert.Equal(TimeSpan.FromSeconds(10), schedule.Clips[^1].Start);
        Assert.Equal(31, schedule.Clips.Count);
        Assert.Equal(Names(schedule), Names(again));
        Assert.NotEqual(Names(schedule), Names(other));
        Assert.Equal("SKTALK01.FLC", other.Clips[2].Clip.Name);
    }

    /// <summary>
    ///     The 4,000 ms window is strict: a first clip ending at 3,999 ms (1 frame of 1,333 ms) is followed by a talk
    ///     clip, one ending at 4,000 ms (8 frames of 400 ms) by a wait clip. Near misses, on a 10 s voice: the
    ///     sound-card rule (talk only once the voice is done) would take the wait clip at 3,999; "talk while the voice
    ///     plays" would take the talk clip at 4,000.
    /// </summary>
    [Fact]
    public void TheTalkWindowEndsAtFourSeconds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var early = F.Screen(("SKTALK00.FLC", F.Flc(1, 1333)), ("SKWAIT00.FLC", F.Flc(1, 50)));
        using var late = F.Screen(("SKTALK00.FLC", F.Flc(8, 400)), ("SKWAIT00.FLC", F.Flc(1, 50)));

        var talk = BattlespireTalkSchedule.Build(early.Set("SK"), "SK1A11", TimeSpan.FromSeconds(10),
            cancellationToken);
        var wait = BattlespireTalkSchedule.Build(late.Set("SK"), "SK1A11", TimeSpan.FromSeconds(10),
            cancellationToken);

        Assert.Equal((TimeSpan.FromMilliseconds(3999), "SKTALK00.FLC"), (talk.Clips[1].Start, talk.Clips[1].Clip.Name));
        Assert.Equal((TimeSpan.FromMilliseconds(4000), "SKWAIT00.FLC"), (wait.Clips[1].Start, wait.Clips[1].Clip.Name));
    }

    /// <summary>
    ///     The image at a position: the first clip shows frame 1 in its leading delay and its first image (0 to 199
    ///     ms), frame 2 from 200 ms, and frame 1 again in its loop-back image (300 to 399 ms); a later clip shows frame
    ///     1 from its start. The picture returns one object while one image shows and the same object for a clip's
    ///     frame 1 wherever it shows (Rest at 0, the loop-back image), each clip's own (SKTALK01's frame 1 at 410 ms is
    ///     not Rest); a backward seek through the picture shows what the forward play showed; -1 s shows Rest; an
    ///     image made again after a seek holds the same pixels; the same frame number of another clip shows that
    ///     clip's pixels (frame 2 of SKTALK00 at 250 ms, of SKTALK01 at 460 ms). The fixture marks clip c's frame f at
    ///     cut (f, 0) with index 16 c + f + 1 (BattlespireTalkScreenFixture.Marker); an index i below 32 is colored
    ///     (8 i, 0, 64) and shown, after the shift right 3 and the widening, as B, G, R = 66, 0, Widen5(i). Near
    ///     misses: frame 2 from 100 ms (no leading delay); caches keyed by the frame number alone (SKTALK00's pixels at
    ///     460 ms).
    /// </summary>
    [Fact]
    public void ThePictureIsAFunctionOfThePosition()
    {
        using var screen = F.Screen(F.SkSet());
        var schedule = BattlespireTalkSchedule.Build(screen.Set("SK"), "SK1A11", TimeSpan.FromSeconds(10),
            TestContext.Current.CancellationToken);
        var picture = new BattlespireSpeakerPicture(schedule);

        Assert.Equal(0, schedule.ImageAt(TimeSpan.FromMilliseconds(150)).Frame);
        Assert.Equal(1, schedule.ImageAt(TimeSpan.FromMilliseconds(250)).Frame);
        Assert.Equal(0, schedule.ImageAt(TimeSpan.FromMilliseconds(350)).Frame);
        Assert.Equal(("SKTALK01.FLC", 0), Image(schedule, 410));
        Assert.Equal(("SKTALK01.FLC", 1), Image(schedule, 460));
        Assert.Same(picture.Rest, picture.At(TimeSpan.Zero));
        Assert.Same(picture.Rest, picture.At(TimeSpan.FromMilliseconds(350)));
        Assert.Same(picture.Rest, picture.At(TimeSpan.FromSeconds(-1)));
        Assert.NotSame(picture.Rest, picture.At(TimeSpan.FromMilliseconds(410)));
        Assert.Same(picture.At(TimeSpan.FromMilliseconds(460)), picture.At(TimeSpan.FromMilliseconds(480)));
        Assert.Same(picture.At(TimeSpan.FromMilliseconds(410)), picture.At(TimeSpan.FromMilliseconds(560)));
        Assert.Equal((320, 288), (picture.Rest.Width, picture.Rest.Height));
        Assert.Equal(368_640, picture.Rest.PremultipliedBgra.Length);
        Assert.Equal(Talk00First, picture.Rest.PremultipliedBgra[..4]);
        Assert.Equal(Talk01First, PixelsOf(picture, 410)[..4]);

        var forward = Enumerable.Range(0, 1000).Select(step => TopRow(picture, step * 10)).ToList();
        var backward = Enumerable.Range(0, 1000).Reverse().Select(step => TopRow(picture, step * 10)).Reverse()
            .ToList();
        Assert.Equal(forward, backward);
        var second = PixelsOf(picture, 250);
        var talk01Second = PixelsOf(picture, 460);
        Assert.Equal(second, PixelsOf(picture, 250));
        Assert.NotEqual(picture.Rest.PremultipliedBgra, second);
        Assert.Equal(Talk00Second, second[4..8]);
        Assert.Equal(Talk01Second, talk01Second[4..8]);
    }

    /// <summary>
    ///     The position is clamped to the voice: a 450 ms line ends in SKTALK01 (from 400 ms), showing its frame 2 at
    ///     450 ms, and 11 s shows that same object, not SKTALK01's frame 1. Near miss: no clamp, where 11 s would be
    ///     image 212 of SKTALK01, past its frames, and show its frame 1.
    /// </summary>
    [Fact]
    public void APositionPastTheEndHoldsTheLastImage()
    {
        using var screen = F.Screen(F.SkSet());
        var schedule = BattlespireTalkSchedule.Build(screen.Set("SK"), "SK1A11", TimeSpan.FromMilliseconds(450),
            TestContext.Current.CancellationToken);
        var picture = new BattlespireSpeakerPicture(schedule);

        Assert.Equal(2, schedule.Clips.Count);
        Assert.Equal(("SKTALK01.FLC", 1), Image(schedule, 450));
        Assert.Equal(("SKTALK01.FLC", 1), Image(schedule, 11_000));
        Assert.Same(picture.At(TimeSpan.FromMilliseconds(450)), picture.At(TimeSpan.FromSeconds(11)));
        Assert.NotSame(picture.At(TimeSpan.FromMilliseconds(410)), picture.At(TimeSpan.FromSeconds(11)));
    }

    /// <summary>
    ///     A line with no voice (duration 0) has its first clip only, the only clip decoded, and shows Rest wherever
    ///     asked. Near miss: the clips of a 10 s line scheduled anyway.
    /// </summary>
    [Fact]
    public void ASilentLineShowsItsFirstFrame()
    {
        using var screen = F.Screen(F.SkSet());
        var set = screen.Set("SK");

        var schedule = BattlespireTalkSchedule.Build(set, "SK1A41", TimeSpan.Zero,
            TestContext.Current.CancellationToken);
        var picture = new BattlespireSpeakerPicture(schedule);

        Assert.Single(schedule.Clips);
        Assert.Equal(1, set.DecodedCount);
        Assert.Same(picture.Rest, picture.At(TimeSpan.FromSeconds(3)));
    }

    private static (string Clip, int Frame) Image(BattlespireTalkSchedule schedule, int milliseconds)
    {
        var (clip, frame) = schedule.ImageAt(TimeSpan.FromMilliseconds(milliseconds));
        return (clip.Name, frame);
    }

    private static List<string> Names(BattlespireTalkSchedule schedule)
    {
        return schedule.Clips.Select(static clip => clip.Clip.Name).ToList();
    }

    private static byte[] PixelsOf(BattlespireSpeakerPicture picture, int milliseconds)
    {
        return picture.At(TimeSpan.FromMilliseconds(milliseconds)).PremultipliedBgra;
    }

    /// <summary>The first 8 pixels of the cut's top row shown at a position (every mark lies there), as hex.</summary>
    private static string TopRow(BattlespireSpeakerPicture picture, int milliseconds)
    {
        return Convert.ToHexString(PixelsOf(picture, milliseconds), 0, 32);
    }
}
