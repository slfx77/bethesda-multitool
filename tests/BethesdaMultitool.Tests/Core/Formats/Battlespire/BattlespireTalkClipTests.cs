using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Battlespire.BattlespireTalkScreenFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     A talk clip as the speaker box shows it (BS-DIALOGUE-SPRITE): decoded by BMT's FLIC reader, cut to x 0..319, y
///     96..383 of the 640 x 480 screen, colored as GAME.EXE's sub_5c9fd colors it (each channel shifted right 3) and
///     widened by BsiDisplayPalette.Widen5; a clip of another size refused; the clip sets named and counted as
///     sub_5a6d6 counts them. Synthetic files only (BattlespireTalkScreenFixture).
/// </summary>
public sealed class BattlespireTalkClipTests
{
    private static readonly byte[] Widened = [255, 16, 132, 255];

    private static readonly byte[] Unwidened = [248, 16, 128, 255];

    /// <summary>
    ///     Palette entry (0x87, 0x10, 0xFF) shows as B, G, R, A (255, 16, 132, 255): 0x87 &gt;&gt; 3 = 16 widens to
    ///     132, 0x10 &gt;&gt; 3 = 2 to 16, 0xFF &gt;&gt; 3 = 31 to 255. Near miss: the game's x555 unwidened, (248, 16,
    ///     128).
    /// </summary>
    [Fact]
    public void AColorIsTheGamesX555Widened()
    {
        var bytes = F.Flc(1, 71, static _ => [(0, BattlespireTalkClip.CropY, 1)], colors: [(1, 0x87, 0x10, 0xFF)]);

        var clip = BattlespireTalkClip.Decode(bytes, "SKTALK00.FLC", TestContext.Current.CancellationToken);
        var bgra = clip.ToBgra(0);

        Assert.Equal(Widened, bgra[..4]);
        Assert.NotEqual(Unwidened, bgra[..4]);
    }

    /// <summary>
    ///     The cut: a pixel changed at screen (10, 100) shows at cut (10, 4); one changed at (400, 50), right of and
    ///     above the cut, is not shown; every other pixel is the background's; a frame is 320 x 288 x 4 = 368,640
    ///     bytes. The header's frame count and delay are kept. Near miss: a cut from the screen's top (the pixel at row
    ///     100).
    /// </summary>
    [Fact]
    public void AFrameIsCutToTheTalker()
    {
        var bytes = F.Flc(2, 85, static frame => frame == 1 ? [(10, 100, 2), (400, 50, 3)] : []);

        var clip = BattlespireTalkClip.Decode(bytes, "SKWAIT00.FLC", TestContext.Current.CancellationToken);
        var bgra = clip.ToBgra(1);

        Assert.Equal((2, 85u), (clip.FrameCount, clip.DelayMilliseconds));
        Assert.Equal(850_000L, clip.DelayTicks);
        Assert.Equal(368_640, bgra.Length);
        Assert.Equal((byte)2, clip.IndexAt(1, 10, 4));
        Assert.Equal((byte)0, clip.IndexAt(1, 10, 100));
        Assert.Equal((byte)0, clip.IndexAt(0, 10, 4));
        var changed = Enumerable.Range(0, bgra.Length / 4)
            .Where(pixel => !bgra.AsSpan(pixel * 4, 4).SequenceEqual(bgra.AsSpan(0, 4)))
            .ToList();
        Assert.Equal([4 * BattlespireTalkClip.CropWidth + 10], changed);
    }

    /// <summary>A clip that is not 640 x 480 is refused, never fitted: a 320 x 200 FLC (Arena's size).</summary>
    [Fact]
    public void AClipOfAnotherSizeIsRefused()
    {
        var bytes = F.Flc(1, 71, null, 320, 200);

        var error = Assert.Throws<InvalidDataException>(() =>
            BattlespireTalkClip.Decode(bytes, "SKTALK00.FLC", TestContext.Current.CancellationToken));

        Assert.Contains("320 x 200", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The game's count (<c>%2stalk0?.flc</c>, upper-cased, the find ignoring case): SKTALK00 and SKTALK0A count,
    ///     SKTALK10 and SKTALK00.BSI do not; the wait clips are counted apart. Near miss: a prefix match (3 talk
    ///     clips).
    /// </summary>
    [Fact]
    public void ClipsAreCountedByTheGamesPattern()
    {
        string[] names = ["SKTALK00.FLC", "sktalk0a.flc", "SKTALK10.FLC", "SKTALK00.BSI", "SKWAIT00.FLC"];

        Assert.Equal(2, BattlespireTalkScreen.Count(names, "SK", BattlespireTalkScreen.TalkWord));
        Assert.Equal(1, BattlespireTalkScreen.Count(names, "SK", BattlespireTalkScreen.WaitWord));
        Assert.Equal(0, BattlespireTalkScreen.Count(names, "VM", BattlespireTalkScreen.TalkWord));
    }

    /// <summary>
    ///     A set runs from 00 with no gap, as the game names its clips by <c>%02d</c>: SKTALK00 and SKTALK01 and
    ///     SKWAIT00 give a set of two talk clips and one wait clip, asked for in any case; a gap (00 and 02: the game
    ///     would ask for 01) and a set with no wait clip (the game would divide by zero) are refused.
    /// </summary>
    [Fact]
    public void ASetRunsFromZeroWithNoGap()
    {
        var clip = F.Flc(1, 71);
        using var whole = F.Screen(F.SkSet());
        using var gap = F.Screen(("SKTALK00.FLC", clip), ("SKTALK02.FLC", clip), ("SKWAIT00.FLC", clip));
        using var noWait = F.Screen(("SKTALK00.FLC", clip));

        var set = whole.Set("sk");

        Assert.Equal("SK", set.Code);
        Assert.Equal(["SKTALK00.FLC", "SKTALK01.FLC"], set.Talk);
        Assert.Equal(["SKWAIT00.FLC"], set.Wait);
        Assert.Same(set, whole.Set("SK"));
        Assert.Contains("SKTALK01.FLC", Assert.Throws<InvalidDataException>(() => gap.Set("SK")).Message,
            StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => noWait.Set("SK"));
    }
}
