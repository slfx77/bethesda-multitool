using System.Numerics;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     The classic worlds' solid frame clear through Shared's screen background contract
///     (<see cref="ClassicSolidScreenBackground" />): its clock, Describe at any request and its content key, Fill's one
///     texel in Shared's pixel layout, the refusals and the Inspection line, each against the near miss that would draw or
///     say something else.
/// </summary>
public sealed class ClassicSolidScreenBackgroundTests
{
    /// <summary>
    ///     The presenter's clear color as the screen shows it, linear 0.04 encoded as sRGB 56: what BMT drew where nothing
    ///     is drawn before the frame clears (2,445 such pixels in the two void corners of the accepted Battlespire L1 gate
    ///     capture).
    /// </summary>
    private static readonly uint PresenterGray = ScreenBackgroundPixels.Pack(56, 56, 56);

    /// <summary>
    ///     The clear has no clock: zero frames a second, which Shared refuses a tick interval, and first frame 1, the
    ///     Redguard sky's first frame (RG.EXE's sky_frame after its first increment), so a clear shown first in a Maps pane
    ///     seeds the pane's counter where a Redguard sky starts. The generic type keeps its own constant; this pins it equal
    ///     to <see cref="RedguardSkyClock.FirstFrame" />, so a change to either fails here. ⛔ Near miss: the Brotherhood of
    ///     Steel clear declares 0, which seeds a pane one drift step before the sky.
    /// </summary>
    [Fact]
    public void Clock_IsNone_AndStartsWhereTheRedguardSkyStarts()
    {
        var background = new ClassicSolidScreenBackground(8, 8, 8, "test");

        ScreenBackgroundClock.Validate(background);

        Assert.Equal(0d, background.FramesPerSecond);
        Assert.Equal(1L, background.FirstFrame);
        Assert.Equal(RedguardSkyClock.FirstFrame, ClassicSolidScreenBackground.FirstFrameNumber);
        Assert.Equal(ClassicSolidScreenBackground.FirstFrameNumber, background.FirstFrame);
        Assert.NotEqual(BosLevelClearBackground.Instance.FirstFrame, background.FirstFrame);
        Assert.Throws<ArgumentException>(() => ScreenBackgroundClock.Interval(background));
    }

    /// <summary>
    ///     ⚑ Describe gives one texel at any request, under a key made from the color: "ClSol" in the high 40 bits and the
    ///     red, green and blue bytes below, 0x436C536F6C7B7B7B for (123, 123, 123). Two colors give two keys, so a presenter
    ///     that shows one clear after another never keeps the first upload. ⛔ Near misses: a constant key (the Brotherhood
    ///     of Steel clear's form, 0x426F53436C656172) would alias two colors, and an adaptive source describes the viewport
    ///     (1920 x 1080 for the first request).
    /// </summary>
    [Fact]
    public void Describe_IsOneTexel_UnderAKeyMadeFromTheColor()
    {
        var gray = new ClassicSolidScreenBackground(123, 123, 123, "gray");
        var dark = new ClassicSolidScreenBackground(8, 8, 8, "dark");

        var full = gray.Describe(new ScreenBackgroundRequest(1920, 1080, Camera(Vector3.UnitY), 1));
        var large = gray.Describe(new ScreenBackgroundRequest(8192, 4320, Camera(-Vector3.UnitX), 9));
        var single = gray.Describe(new ScreenBackgroundRequest(1, 1, Camera(Vector3.UnitY), long.MaxValue));

        Assert.Equal((1, 1, 0x436C536F6C7B7B7BUL), (full.Width, full.Height, full.ContentKey));
        Assert.Equal(full, large);
        Assert.Equal(full, single);
        Assert.Equal(0x436C536F6C080808UL, dark.ContentKey);
        Assert.NotEqual(gray.ContentKey, dark.ContentKey);
        Assert.NotEqual(BosLevelClearBackground.ContentKey, new ClassicSolidScreenBackground(0, 0, 0, "black").ContentKey);
        Assert.Equal(dark.ContentKey, new ClassicSolidScreenBackground(8, 8, 8, "another summary").ContentKey);
    }

    /// <summary>
    ///     ⚑ Fill writes the color opaque in Shared's layout (red in bits 0 to 7, alpha 255 in 24 to 31): (165, 138, 0)
    ///     is 0xFF008AA5 and (123, 123, 123) 0xFF7B7B7B, over whatever an earlier image left, and nothing past the texel.
    ///     ⛔ Near misses: the presenter's gray 0xFF383838; the bytes in blue, green, red order, 0xFFA58A00.
    /// </summary>
    [Fact]
    public void Fill_WritesTheColorOpaque()
    {
        var gold = new ClassicSolidScreenBackground(165, 138, 0, "gold");
        var gray = new ClassicSolidScreenBackground(123, 123, 123, "gray");
        var request = new ScreenBackgroundRequest(1920, 1080, Camera(Vector3.UnitY), 1);
        uint[] pixels = [0x12345678u, 0x9ABCDEF0u];
        uint[] grayPixels = [0u];

        gold.Fill(request, gold.Describe(request), new ScreenBackgroundPixels(pixels, 1, 1));
        gray.Fill(request, gray.Describe(request), new ScreenBackgroundPixels(grayPixels, 1, 1));

        Assert.Equal(0xFF008AA5u, pixels[0]);
        Assert.Equal(gold.Pixel, pixels[0]);
        Assert.Equal(0x9ABCDEF0u, pixels[1]);
        Assert.Equal(0xFF7B7B7Bu, grayPixels[0]);
        Assert.Equal(((byte)165, (byte)138, (byte)0), gold.Color);
        Assert.Equal(0xFF383838u, PresenterGray);
        Assert.NotEqual(PresenterGray, gray.Pixel);
        Assert.NotEqual(0xFFA58A00u, pixels[0]);
    }

    /// <summary>
    ///     Fill refuses an image it did not describe and writes nothing: two texels wide, another color's key, or rows of
    ///     another size. The described image over its own rows fills. A blank summary is refused at construction.
    /// </summary>
    [Fact]
    public void Fill_RefusesAnImageNotDescribedForIt()
    {
        var background = new ClassicSolidScreenBackground(12, 12, 12, "dungeon");
        var request = new ScreenBackgroundRequest(1920, 1080, Camera(Vector3.UnitY), 1);
        var described = background.Describe(request);
        var pixels = new uint[2];

        Assert.Throws<ArgumentException>(() => background.Fill(request,
            new ScreenBackgroundImage(2, 1, background.ContentKey), new ScreenBackgroundPixels(pixels, 2, 1)));
        Assert.Throws<ArgumentException>(() => background.Fill(request,
            new ScreenBackgroundImage(1, 1, new ClassicSolidScreenBackground(13, 12, 12, "x").ContentKey),
            new ScreenBackgroundPixels(pixels, 1, 1)));
        Assert.Throws<ArgumentException>(() =>
            background.Fill(request, described, new ScreenBackgroundPixels(pixels, 2, 1)));
        Assert.Equal([0u, 0u], pixels);

        background.Fill(request, described, new ScreenBackgroundPixels(pixels, 1, 1));

        Assert.Equal([0xFF0C0C0Cu, 0u], pixels);
        Assert.ThrowsAny<ArgumentException>(() => new ClassicSolidScreenBackground(0, 0, 0, " "));
    }

    /// <summary>
    ///     The Inspection line reads the document's background: a solid clear's summary, the "none" line for a document
    ///     without one (⛔ near miss: a constant line, which would describe a clear the view does not draw), and another
    ///     source by its type name.
    /// </summary>
    [Fact]
    public void InspectionText_FollowsTheDocumentsBackground()
    {
        var background = new ClassicSolidScreenBackground(0, 0, 0, "black, a test clear");

        Assert.Equal("black, a test clear", ClassicSolidScreenBackground.InspectionText(background));
        Assert.Equal(ClassicSolidScreenBackground.NoBackground, ClassicSolidScreenBackground.InspectionText(null));
        Assert.StartsWith("none: ", ClassicSolidScreenBackground.NoBackground, StringComparison.Ordinal);
        Assert.Equal(nameof(BosLevelClearBackground),
            ClassicSolidScreenBackground.InspectionText(BosLevelClearBackground.Instance));
    }

    /// <summary>A camera frame at the origin facing <paramref name="forward" />, +Z up.</summary>
    private static CameraFrame Camera(Vector3 forward)
    {
        return new CameraFrame(new CameraPose(Vector3.Zero, forward, Vector3.UnitZ),
            CameraLens.Perspective(MathF.PI / 3, 1, 1000), 16f / 9f);
    }
}
