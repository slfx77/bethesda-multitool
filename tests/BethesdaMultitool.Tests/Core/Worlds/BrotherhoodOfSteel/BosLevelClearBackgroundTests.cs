using System.Numerics;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     The Brotherhood of Steel frame clear through Shared's screen background contract
///     (<see cref="BosLevelClearBackground" />): its clock, Describe at any request, and Fill's one black texel in Shared's
///     pixel layout, each against the near miss that would draw something else.
/// </summary>
public sealed class BosLevelClearBackgroundTests
{
    /// <summary>
    ///     The presenter's clear color as the screen shows it, linear 0.04 encoded as sRGB 56: what BMT drew past a level's
    ///     edge before the frame clear (218,400 of 218,400 pixels of BAR's void in the 2026-10-19 capture).
    /// </summary>
    private static readonly uint PresenterGray = ScreenBackgroundPixels.Pack(56, 56, 56);

    /// <summary>
    ///     The PS2 clear's gray-48 branch (RGBAQ 0x80303030 while [0x0020AB28] is set), which retail never takes.
    /// </summary>
    private static readonly uint UnreachablePs2Gray = ScreenBackgroundPixels.Pack(48, 48, 48);

    /// <summary>
    ///     The clear has no clock: zero frames a second and first frame 0, which pass Shared's clock check (the presenter
    ///     and the capture run it before they show a source), while Shared refuses it a tick interval, as it would not
    ///     refuse a drifting sky's.
    /// </summary>
    [Fact]
    public void Clock_IsNone()
    {
        var background = BosLevelClearBackground.Instance;

        ScreenBackgroundClock.Validate(background);

        Assert.Equal(0d, background.FramesPerSecond);
        Assert.Equal(0L, background.FirstFrame);
        Assert.Throws<ArgumentException>(() => ScreenBackgroundClock.Interval(background));
    }

    /// <summary>
    ///     ⚑ Describe gives one texel under one key at any request, which Shared stretches over the viewport: 1920 x 1080
    ///     at frame 0, 8192 x 4320 facing another way at frame 7 (past Shared's 4,096-texel image limit), and 1 x 1 at the
    ///     largest frame. ⛔ Near miss: an adaptive source such as the Redguard sky describes 1920 x 1080 for the first
    ///     request and a capped 4096 x 2160 for the second.
    /// </summary>
    [Fact]
    public void Describe_IsOneTexelUnderOneKey_AtAnyRequest()
    {
        var background = BosLevelClearBackground.Instance;

        var full = background.Describe(new ScreenBackgroundRequest(1920, 1080, Camera(Vector3.UnitY), 0));
        var large = background.Describe(new ScreenBackgroundRequest(8192, 4320, Camera(-Vector3.UnitX), 7));
        var single = background.Describe(new ScreenBackgroundRequest(1, 1, Camera(Vector3.UnitY), long.MaxValue));

        Assert.Equal((1, 1, BosLevelClearBackground.ContentKey), (full.Width, full.Height, full.ContentKey));
        Assert.Equal(full, large);
        Assert.Equal(full, single);
    }

    /// <summary>
    ///     ⚑ Fill writes the one texel as opaque black, 0xFF000000 in Shared's layout (red in bits 0 to 7, alpha in 24 to
    ///     31), over whatever an earlier image left there, and nothing past it. ⛔ Near misses: the presenter's gray
    ///     (0xFF383838), which BMT drew before, and the PS2 clear's unreachable gray 48 (0xFF303030).
    /// </summary>
    [Fact]
    public void Fill_WritesOpaqueBlack()
    {
        var background = BosLevelClearBackground.Instance;
        var request = new ScreenBackgroundRequest(1920, 1080, Camera(Vector3.UnitY), 0);
        var image = background.Describe(request);
        uint[] pixels = [0x12345678u, 0x9ABCDEF0u];

        background.Fill(request, image, new ScreenBackgroundPixels(pixels, image.Width, image.Height));

        Assert.Equal(0xFF000000u, pixels[0]);
        Assert.Equal(ScreenBackgroundPixels.Pack(0, 0, 0), pixels[0]);
        Assert.Equal(0x9ABCDEF0u, pixels[1]);
        Assert.Equal(0xFF383838u, PresenterGray);
        Assert.NotEqual(PresenterGray, pixels[0]);
        Assert.Equal(0xFF303030u, UnreachablePs2Gray);
        Assert.NotEqual(UnreachablePs2Gray, pixels[0]);
    }

    /// <summary>
    ///     Fill refuses an image it did not describe, as the Redguard sky does, and writes nothing: two texels wide,
    ///     another key, or rows of another size than the image. The described image over its own rows fills.
    /// </summary>
    [Fact]
    public void Fill_RefusesAnImageNotDescribedForIt()
    {
        var background = BosLevelClearBackground.Instance;
        var request = new ScreenBackgroundRequest(1920, 1080, Camera(Vector3.UnitY), 0);
        var described = background.Describe(request);
        var pixels = new uint[2];

        Assert.Throws<ArgumentException>(() => background.Fill(request,
            new ScreenBackgroundImage(2, 1, BosLevelClearBackground.ContentKey), new ScreenBackgroundPixels(pixels, 2, 1)));
        Assert.Throws<ArgumentException>(() => background.Fill(request,
            new ScreenBackgroundImage(1, 1, BosLevelClearBackground.ContentKey + 1),
            new ScreenBackgroundPixels(pixels, 1, 1)));
        Assert.Throws<ArgumentException>(() =>
            background.Fill(request, described, new ScreenBackgroundPixels(pixels, 2, 1)));
        Assert.Equal([0u, 0u], pixels);

        background.Fill(request, described, new ScreenBackgroundPixels(pixels, 1, 1));

        Assert.Equal([0xFF000000u, 0u], pixels);
    }

    /// <summary>A camera frame at the origin facing <paramref name="forward" />, +Z up.</summary>
    private static CameraFrame Camera(Vector3 forward)
    {
        return new CameraFrame(new CameraPose(Vector3.Zero, forward, Vector3.UnitZ),
            CameraLens.Perspective(MathF.PI / 3, 1, 1000), 16f / 9f);
    }
}
