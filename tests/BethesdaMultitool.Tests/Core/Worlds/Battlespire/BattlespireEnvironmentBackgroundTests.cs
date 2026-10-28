using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Slfx77.Multitool.Core.Presentation;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.Battlespire.BattlespireEnvironmentTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The environment as Shared's screen background (<see cref="BattlespireEnvironmentBackground" />): its clock declaration,
///     its content key (review finding R-4: it keys what the pixels read, so a still camera refills only when the sky steps
///     or the water's frame turns, and a walk refills only when the eye's height, the orientation or the covered rows
///     change), and the refusal of an image described for another request.
/// </summary>
public sealed class BattlespireEnvironmentBackgroundTests
{
    private const int Width = 64;
    private const int Height = 48;

    /// <summary>
    ///     ⚑ The clock: 20 frames a second while the environment draws a sky or water, 0 when it draws neither; the first frame
    ///     1, the solid clears' and the Redguard sky's, so a pane that shows a Battlespire level first seeds its counter where
    ///     a Redguard sky starts. Shared's check accepts both.
    /// </summary>
    [Fact]
    public void Clock_IsTwentyFramesASecond_FromFrameOne()
    {
        var animated = new BattlespireEnvironmentBackground(LakeRenderer());
        var still = new BattlespireEnvironmentBackground(BattlespireEnvironmentRenderer.Create(Settings(3, LakeWater),
            null, null, Parsed(LineHazeBytes()), Parsed(UnderHazeBytes()), Parsed(TintBytes()), []));

        ScreenBackgroundClock.Validate(animated);
        ScreenBackgroundClock.Validate(still);
        Assert.Equal(20, animated.FramesPerSecond);
        Assert.Equal(0, still.FramesPerSecond);
        Assert.Equal(1, animated.FirstFrame);
        Assert.Equal(ClassicSolidScreenBackground.FirstFrameNumber, animated.FirstFrame);
        Assert.Equal(RedguardSkyClock.FirstFrame, animated.FirstFrame);
        Assert.Equal(TimeSpan.FromMilliseconds(50), ScreenBackgroundClock.Interval(animated));
    }

    /// <summary>
    ///     ⚑ The same request gives the same description and the same pixels; the image is the viewport's size.
    /// </summary>
    [Fact]
    public void SameRequest_SameKeyAndPixels()
    {
        var background = new BattlespireEnvironmentBackground(LakeRenderer());
        var request = Request(Camera(0, -72, 0, 30, 30, Width, Height), 7);

        var first = background.Describe(request);
        var second = background.Describe(request);
        var a = Fill(background, request, first);
        var b = Fill(background, request, second);

        Assert.Equal(first, second);
        Assert.Equal((Width, Height), (first.Width, first.Height));
        Assert.Equal(a, b);
    }

    /// <summary>
    ///     ⚑ The key follows the clock only through what it moves: frames 1 and 2 (50 and 100 ms) differ, the sky stepping
    ///     from 0 to 1 at a divisor of 100; frames 2 and 3 (100 and 150 ms) differ on the lake line under water, whose water
    ///     turns from frame 0 to 1 at 142 ms, and are one image on line 7 (the sky alone, step 1 at both) and on the lake line
    ///     looking up above water (no water row shown). ⛔ Near miss: a key that changes every frame, which refills the image
    ///     20 times a second for nothing.
    /// </summary>
    [Fact]
    public void Key_ChangesWithTheStepAndTheWaterFrame_Only()
    {
        var lake = new BattlespireEnvironmentBackground(LakeRenderer());
        var top = new BattlespireEnvironmentBackground(TopRenderer());
        var lakeCamera = Camera(0, 397, 0, 0, 80, Width, Height);
        var topCamera = Camera(0, -72, 0, 0, 80, Width, Height);

        Assert.NotEqual(top.Describe(Request(topCamera, 1)).ContentKey, top.Describe(Request(topCamera, 2)).ContentKey);
        Assert.Equal(top.Describe(Request(topCamera, 2)).ContentKey, top.Describe(Request(topCamera, 3)).ContentKey);
        Assert.NotEqual(lake.Describe(Request(lakeCamera, 2)).ContentKey,
            lake.Describe(Request(lakeCamera, 3)).ContentKey);
        var sky = Request(Camera(0, -72, 0, 0, 80, Width, Height), 2);
        Assert.True(LakeRenderer().Describe(Width, Height, sky.Camera, 2).WaterRows.IsEmpty);
        Assert.Equal(lake.Describe(sky).ContentKey,
            lake.Describe(Request(Camera(0, -72, 0, 0, 80, Width, Height), 3)).ContentKey);
    }

    /// <summary>
    ///     ⚑ The key follows the eye's height (the water's depth, the haze and the state read it) but not a horizontal move
    ///     that keeps the covered rows, since the texture is anchored to the eye: looking down 60 degrees the water covers
    ///     every row, so a 10-unit move along x and z draws the same image under the same key, while 10 units up changes
    ///     both. ⛔ Near misses: a key that ignores the eye (a stale water after a vertical move) and one that hashes the
    ///     whole position (a refill on every walking frame).
    /// </summary>
    [Fact]
    public void Key_FollowsTheEyesHeight_NotAHorizontalMove()
    {
        var background = new BattlespireEnvironmentBackground(LakeRenderer());
        var here = Request(Camera(0, -72, 0, 15, -60, Width, Height), 1);
        var aside = Request(Camera(10, -72, 10, 15, -60, Width, Height), 1);
        var higher = Request(Camera(0, -82, 0, 15, -60, Width, Height), 1);

        var key = background.Describe(here).ContentKey;
        Assert.Equal(key, background.Describe(aside).ContentKey);
        Assert.Equal(Fill(background, here, background.Describe(here)),
            Fill(background, aside, background.Describe(aside)));
        Assert.NotEqual(key, background.Describe(higher).ContentKey);
        Assert.NotEqual(Fill(background, here, background.Describe(here)),
            Fill(background, higher, background.Describe(higher)));
    }

    /// <summary>Fill refuses an image described for another request, as every screen background source does.</summary>
    [Fact]
    public void Fill_RefusesAForeignImage()
    {
        var background = new BattlespireEnvironmentBackground(LakeRenderer());
        var request = Request(Camera(0, -72, 0, 30, 30, Width, Height), 1);
        var described = background.Describe(request);
        var foreign = new ScreenBackgroundImage(described.Width, described.Height, described.ContentKey ^ 1);
        var buffer = new uint[Width * Height];

        Assert.Throws<ArgumentException>(() =>
            background.Fill(request, foreign, new ScreenBackgroundPixels(buffer, Width, Height)));
    }

    private static ScreenBackgroundRequest Request(CameraFrame camera, long frame)
    {
        return new ScreenBackgroundRequest(Width, Height, camera, frame);
    }

    private static uint[] Fill(BattlespireEnvironmentBackground background, ScreenBackgroundRequest request,
        ScreenBackgroundImage image)
    {
        var buffer = new uint[image.Width * image.Height];
        background.Fill(request, image, new ScreenBackgroundPixels(buffer, image.Width, image.Height));
        return buffer;
    }
}
