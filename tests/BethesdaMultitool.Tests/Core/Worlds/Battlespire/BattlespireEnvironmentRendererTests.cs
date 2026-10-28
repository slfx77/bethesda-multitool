using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Slfx77.Multitool.Core.Presentation;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.Battlespire.BattlespireEnvironmentTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The environment renderer over the coded fixtures (<see cref="BattlespireEnvironmentTestData" />) on line 3's settings
///     (far 1336, start 824, the sky 528 above the eye at S 66,800, the water at y 300), against a reference written here
///     from the rules of docs/formats/battlespire-game-exe-sky-water-20261027.md section 7: the texel by floor division
///     rather than the renderer's shift and mask, the haze and tint by the coded functions rather than the tables.
/// </summary>
/// <remarks>
///     The yaw-30 poses are the chirality control (review findings R-2 and PB-1): at yaw 0 the center ray has Qx = 0, so
///     u = v and a mirrored x axis, swapped u and v or a wrong document-to-game x map draw the same texel; with the coded
///     sky (texel 2 ((u + 3 v) mod 128)) and the coded water (texel 2 (((u + 3 v + f) mod 12) + 1)), neither symmetric in u
///     and v, every one of them changes the sky slot of test (a)'s yawed pixel and the tint level of test (c)'s.
/// </remarks>
public sealed class BattlespireEnvironmentRendererTests
{
    private const int Width = 101;
    private const int Height = 81;

    /// <summary>The sky origin at step 0 for S 66,800: the low half of bits(float32(-33,400)) = 0xC7027800.</summary>
    private const int SkyOrigin = 0x7800;

    /// <summary>The water origin for S_w 66,800: the same bits, no scroll.</summary>
    private const int WaterOrigin = 0x7800;

    /// <summary>
    ///     ⚑ (a) The center pixel at yaw 30, pitch 30 draws the eye-anchored texel at Q = t F hazed at the view depth t =
    ///     528 / sin 30 = 1056 (level 17 of the line's coded haze: red 17), and an edge pixel is hazed by its view depth (the
    ///     forward component of its ray, 799 there, before the start 824: no haze), not its ray length (993: level 21).
    ///     ⛔ Near misses: the world-anchored map (Q plus the eye at x 1000, z -2000), the mirrored x axis and swapped u and v
    ///     (each another slot at yaw 30), and the haze keyed by the ray's length.
    /// </summary>
    [Fact]
    public void Pixels_AreEyeAnchored_AndHazedByViewDepth()
    {
        var renderer = LakeRenderer();
        var camera = Camera(1000, -72, -2000, 30, 30, Width, Height);
        var image = renderer.Describe(Width, Height, camera, 1);

        Assert.False(image.UnderWater);
        Assert.Equal(0, image.SkyStep);
        Assert.True(image.SkyRows.Contains(Height / 2));
        var forward = Game(camera.Pose.Forward);
        var center = renderer.Pixel(image, Width / 2, Height / 2);
        Assert.Equal(Reference(-72, forward, SkyOrigin, 0), center);
        Assert.Equal(17, (center >> 10) & 31);
        Assert.NotEqual(SkyColor(-72, forward, SkyOrigin, worldX: 1000, worldZ: -2000), center);
        Assert.NotEqual(SkyColor(-72, (-forward.X, forward.Y, forward.Z), SkyOrigin), center);
        Assert.NotEqual(SkyColor(-72, forward, SkyOrigin, swapped: true), center);

        var edge = Ray(camera, 0, 27);
        var t = -528 / edge.Y;
        var length = Math.Sqrt(edge.X * edge.X + edge.Y * edge.Y + edge.Z * edge.Z);
        Assert.Null(HazeLevel(t, 1336, 824));
        Assert.NotNull(HazeLevel(t * length, 1336, 824));
        var unhazed = renderer.Pixel(image, 0, 27);
        Assert.Equal(Reference(-72, edge, SkyOrigin, 0), unhazed);
        Assert.Equal(31, (unhazed >> 10) & 31);
    }

    /// <summary>
    ///     ⚑ (b) Full rows: with the eye 900 short of the quad's +x edge and 500 inside its -z edge, facing +x at pitch 10,
    ///     the edge x = S projects to one row; the rows from the top to floor of its row are covered and every pixel there
    ///     draws the sheet, including those whose ray passes beyond the quad (the edge row's centers beyond x = S, the right
    ///     end of a row beyond z = -S), and the first row below is the clear on its whole width. ⛔ Near miss: a per-pixel
    ///     quad test, which leaves those pixels the clear.
    /// </summary>
    [Fact]
    public void CoveredRows_AreFullRows_AndTheRowBelowIsTheClear()
    {
        const double size = 66_800;
        var renderer = LakeRenderer();
        var camera = Camera(size - 900, -72, -(size - 500), 90, 10, Width, Height);
        var image = renderer.Describe(Width, Height, camera, 1);

        var forward = Game(camera.Pose.Forward);
        var up = Game(camera.Pose.Up);
        var depth = 900 * forward.X + -528 * forward.Y;
        var height = 900 * up.X + -528 * up.Y;
        var edgeRow = (1 - height * camera.Projection.M22 / depth) / 2 * Height;
        Assert.InRange(edgeRow - Math.Floor(edgeRow), 0.1, 0.9);
        var last = (int)Math.Floor(edgeRow);
        Assert.Equal(new BattlespireRowSpan(0, last), image.SkyRows);

        var words = renderer.Words(image, BattlespireEnvironmentPath.Automatic);
        for (var x = 0; x < Width; x++)
        {
            Assert.Equal((ushort)0x0421, words[(last + 1) * Width + x]);
            var ray = Ray(camera, x, last);
            Assert.Equal(Reference(-72, ray, SkyOrigin, 0), words[last * Width + x]);
            Assert.NotEqual((ushort)0x0421, words[last * Width + x]);
        }

        var centerRay = Ray(camera, Width / 2, last);
        Assert.True(size - 900 + -528 / centerRay.Y * centerRay.X > size, "the edge row's center lies beyond x = S");
        var rightRay = Ray(camera, Width - 1, last - 1);
        Assert.True(-(size - 500) + -528 / rightRay.Y * rightRay.Z < -size, "the row's right end lies beyond z = -S");
        Assert.NotEqual((ushort)0x0421, words[(last - 1) * Width + Width - 1]);
    }

    /// <summary>
    ///     ⚑ (c) A background pixel in a water row: the clear 0x0421 tinted at level w / 2 (the coded tint keeps green 1 and
    ///     writes the level into blue), then hazed at the water's depth t_w = 372 / sin 20 (level 15: red 15). At yaw 30,
    ///     pitch -22 and the eye off the origin (x 900, z -400) the center ray has Qx != 0, so u != v: the pixel shows the
    ///     eye-anchored texel, hazed at t_w = 372 / sin 22 (level 21). ⛔ Near misses (review finding PB-1): the texel itself
    ///     as the level; at yaw 30 the world-anchored map (Q plus the eye), the mirrored x axis and swapped u and v (a
    ///     transposed texel index), each another tint level there.
    /// </summary>
    [Fact]
    public void WaterRow_TintsTheClear_ThenHazesItAtTheSurfaceDepth()
    {
        var renderer = LakeRenderer();
        var camera = Camera(0, -72, 0, 0, -20, Width, Height);
        var image = renderer.Describe(Width, Height, camera, 1);

        Assert.True(image.WaterRows.Contains(Height / 2));
        Assert.False(image.SkyRows.Contains(Height / 2));
        var forward = Game(camera.Pose.Forward);
        var color = renderer.Pixel(image, Width / 2, Height / 2);
        Assert.Equal(Reference(-72, forward, SkyOrigin, 0), color);
        Assert.Equal((15, 1), ((color >> 10) & 31, (color >> 5) & 31));
        var tw = 372 / forward.Y;
        var u = TexelOf(tw * forward.X, tw * forward.Z, WaterOrigin, 128, plus: true);
        var v = TexelOf(tw * forward.X, tw * forward.Z, WaterOrigin, 128, plus: false);
        Assert.Equal(WaterTexel(0, u, v) / 2, color & 31);
        Assert.NotEqual(WaterTexel(0, u, v), color & 31);

        var yawed = Camera(900, -72, -400, 30, -22, Width, Height);
        var yawedImage = renderer.Describe(Width, Height, yawed, 1);
        Assert.True(yawedImage.WaterRows.Contains(Height / 2));
        Assert.False(yawedImage.SkyRows.Contains(Height / 2));
        var yawedForward = Game(yawed.Pose.Forward);
        var yawedColor = renderer.Pixel(yawedImage, Width / 2, Height / 2);
        Assert.Equal(Reference(-72, yawedForward, SkyOrigin, 0), yawedColor);
        Assert.Equal((21, 1), ((yawedColor >> 10) & 31, (yawedColor >> 5) & 31));
        var yawedDepth = 372 / yawedForward.Y;
        var yawedU = TexelOf(yawedDepth * yawedForward.X, yawedDepth * yawedForward.Z, WaterOrigin, 128, plus: true);
        var yawedV = TexelOf(yawedDepth * yawedForward.X, yawedDepth * yawedForward.Z, WaterOrigin, 128, plus: false);
        Assert.NotEqual(yawedU, yawedV);
        Assert.Equal(WaterTexel(0, yawedU, yawedV) / 2, yawedColor & 31);
        Assert.NotEqual(Reference(-72, yawedForward, SkyOrigin, 0, waterWorldX: 900, waterWorldZ: -400), yawedColor);
        Assert.NotEqual(Reference(-72, (-yawedForward.X, yawedForward.Y, yawedForward.Z), SkyOrigin, 0), yawedColor);
        Assert.NotEqual(Reference(-72, yawedForward, SkyOrigin, 0, waterSwapped: true), yawedColor);
    }

    /// <summary>
    ///     ⚑ (d) The under-water test is strict (U-1): the eye exactly at the water level (y 300) is above, 300.001 is under.
    ///     ⛔ Near miss: a non-strict compare, which puts the eye at 300 under water.
    /// </summary>
    [Fact]
    public void UnderWater_IsStrict()
    {
        var renderer = LakeRenderer();

        Assert.False(renderer.IsUnderWater(300));
        Assert.True(renderer.IsUnderWater(300.001));
        Assert.False(renderer.Describe(Width, Height, Camera(0, 300, 0, 0, 80, Width, Height), 1).UnderWater);
        Assert.True(renderer.Describe(Width, Height, Camera(0, 300.001, 0, 0, 80, Width, Height), 1).UnderWater);
    }

    /// <summary>
    ///     ⚑ (e) Under water the sky is tinted where it lies beyond the surface: the eye 97 below it (the sky 528 above, beyond)
    ///     shows the sky hazed by the under-water haze, tinted, then hazed at the surface's depth; the eye 597 below it (the
    ///     sky nearer) shows the hazed sky alone. ⛔ Near miss: the inverted depth test, which swaps the two.
    /// </summary>
    [Fact]
    public void UnderWater_TintsTheSkyOnlyBeyondTheSurface()
    {
        var renderer = LakeRenderer();
        var near = Camera(0, 397, 0, 0, 80, Width, Height);
        var deep = Camera(0, 897, 0, 0, 80, Width, Height);
        var nearImage = renderer.Describe(Width, Height, near, 1);
        var deepImage = renderer.Describe(Width, Height, deep, 1);

        Assert.True(nearImage.UnderWater);
        Assert.True(deepImage.UnderWater);
        var nearForward = Game(near.Pose.Forward);
        var deepForward = Game(deep.Pose.Forward);
        var tinted = renderer.Pixel(nearImage, Width / 2, Height / 2);
        var hazed = renderer.Pixel(deepImage, Width / 2, Height / 2);
        Assert.Equal(Reference(397, nearForward, SkyOrigin, 0), tinted);
        Assert.Equal(Reference(897, deepForward, SkyOrigin, 0), hazed);
        Assert.Equal(SkyColor(897, deepForward, SkyOrigin), hazed);
        Assert.NotEqual(SkyColor(397, nearForward, SkyOrigin), tinted);
        Assert.NotEqual(Reference(897, deepForward, SkyOrigin, 0, inverted: true), hazed);
    }

    /// <summary>
    ///     ⚑ (f) On a camera whose right vector is level the row path (one depth and haze level a row) and the pixel path give
    ///     the same image, under water where both planes cover rows; every sampled pixel also equals <c>Pixel</c>.
    /// </summary>
    [Fact]
    public void RowPath_EqualsThePixelPath()
    {
        var renderer = LakeRenderer();
        var camera = Camera(120, 397, -80, 20, 30, Width, Height);
        var image = renderer.Describe(Width, Height, camera, 3);

        Assert.True(BattlespireEnvironmentRenderer.UsesRowPath(image));
        Assert.False(image.SkyRows.IsEmpty);
        Assert.False(image.WaterRows.IsEmpty);
        var rows = renderer.Words(image, BattlespireEnvironmentPath.PerRow);
        var pixels = renderer.Words(image, BattlespireEnvironmentPath.PerPixel);
        Assert.Equal(pixels, rows);
        for (var y = 0; y < Height; y += 10)
        {
            for (var x = 0; x < Width; x += 10)
            {
                Assert.Equal(pixels[y * Width + x], renderer.Pixel(image, x, y));
            }
        }
    }

    /// <summary>
    ///     ⚑ (g) A rolled camera (an up hint tilted off world up) has a right vector with a vertical component, so it takes the
    ///     pixel path; the row path refuses it.
    /// </summary>
    [Fact]
    public void RolledCamera_TakesThePixelPath()
    {
        var renderer = LakeRenderer();
        var pose = new CameraPose(Document(0, -72, 0), new Vector3(0, 0.8f, -0.6f), Vector3.Normalize(new Vector3(0.3f, 1, 0)));
        var camera = new CameraFrame(pose, CameraLens.Perspective((float)FieldOfView, 16f, 1e9f), Width / (float)Height);
        var image = renderer.Describe(Width, Height, camera, 1);

        Assert.False(BattlespireEnvironmentRenderer.UsesRowPath(image));
        Assert.Equal(renderer.Words(image, BattlespireEnvironmentPath.PerPixel),
            renderer.Words(image, BattlespireEnvironmentPath.Automatic));
        Assert.Throws<InvalidOperationException>(() => renderer.Words(image, BattlespireEnvironmentPath.PerRow));
    }

    /// <summary>
    ///     Fill writes each word widened by bit replication, and the clock moves the sky: frame 20 (1,000 ms) is step 10,
    ///     origin 0x6E00 (bits(float32(-33,390)) = 0xC7026E00). At the horizon (pitch 0, the center row of an odd view) no
    ///     plane is hit, so the pixel is the clear 0x0421, (8, 8, 8) with alpha 255.
    /// </summary>
    [Fact]
    public void Fill_WritesTheWidenedWords_AndTheClockStepsTheSky()
    {
        var renderer = LakeRenderer();
        var camera = Camera(0, -72, 0, 30, 30, Width, Height);
        var image = renderer.Describe(Width, Height, camera, 20);
        var buffer = new uint[Width * Height];

        renderer.Fill(image, new ScreenBackgroundPixels(buffer, Width, Height));

        Assert.Equal(10, image.SkyStep);
        var words = renderer.Words(image, BattlespireEnvironmentPath.Automatic);
        for (var i = 0; i < buffer.Length; i++)
        {
            Assert.Equal(ExpandPacked(words[i]), buffer[i]);
        }

        Assert.Equal(Reference(-72, Game(camera.Pose.Forward), 0x6E00, 0),
            renderer.Pixel(image, Width / 2, Height / 2));
        var level = renderer.Describe(Width, Height, Camera(0, -72, 0, 0, 0, Width, Height), 1);
        var horizon = new uint[Width * Height];
        renderer.Fill(level, new ScreenBackgroundPixels(horizon, Width, Height));
        Assert.Equal(0xFF080808u, horizon[Height / 2 * Width + Width / 2]);
    }

    /// <summary>
    ///     Without HAZE.666 the under-water state shows its clear (33, 33, 214) alone and says why; above water the image is
    ///     unchanged.
    /// </summary>
    [Fact]
    public void UnderWater_WithoutHaze666_ShowsItsClearAlone()
    {
        var renderer = LakeRenderer(underWaterHaze: false);
        var under = renderer.Describe(Width, Height, Camera(0, 397, 0, 0, 80, Width, Height), 1);
        var above = Camera(0, -72, 0, 30, 30, Width, Height);

        Assert.False(renderer.ModelsUnderWater);
        Assert.All(renderer.Words(under, BattlespireEnvironmentPath.Automatic),
            static word => Assert.Equal((ushort)0x109A, word));
        Assert.Contains("alone, since HAZE.666 did not read", renderer.Summary(), StringComparison.Ordinal);
        var full = LakeRenderer();
        Assert.Equal(full.Words(full.Describe(Width, Height, above, 1), BattlespireEnvironmentPath.Automatic),
            renderer.Words(renderer.Describe(Width, Height, above, 1), BattlespireEnvironmentPath.Automatic));
    }

    /// <summary>
    ///     The summary names the inputs and the stated approximations: the sky entry, 528 above the eye, the quad of
    ///     +-66,800, one texel each 2.83 world units along the diagonals (not 0.25 a unit), the drift of 40 a second, the
    ///     haze inputs, the water at y 300, the under-water clear and HAZE.666, the 20 Hz clock, and what is not shown.
    /// </summary>
    [Fact]
    public void Summary_NamesWhatIsDrawnAndWhatIsNot()
    {
        var summary = LakeRenderer().Summary();

        Assert.StartsWith("(8, 8, 8), GAME.EXE's frame clear 0x0421 of LEVELS.TXT line 3 (Lv3, haze 555)", summary,
            StringComparison.Ordinal);
        Assert.Contains("the sky sheet SKY1X.BSI (the first BSI.BSA entry GAME.EXE's findfirst SKY1*.BSI matches", summary,
            StringComparison.Ordinal);
        Assert.Contains("528 above the eye (600 above the feet)", summary, StringComparison.Ordinal);
        Assert.Contains("+-66,800 world units", summary, StringComparison.Ordinal);
        Assert.Contains("one texel each 2.83 world units along the world diagonals", summary, StringComparison.Ordinal);
        Assert.Contains("40 world units a second", summary, StringComparison.Ordinal);
        Assert.Contains("HAZE.555 (far 1336, start 824)", summary, StringComparison.Ordinal);
        Assert.Contains("the water plane WATER2.BSI at y 300 (8 frames of 142 ms", summary, StringComparison.Ordinal);
        Assert.Contains("the clear 0x109A, (33, 33, 214), and HAZE.666 (far 1024, start 8)", summary,
            StringComparison.Ordinal);
        Assert.Contains("the clock sampled 20 times a second (Assumed)", summary, StringComparison.Ordinal);
        Assert.Contains("Not shown: haze on the geometry", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("0.25 texel a world unit", summary, StringComparison.Ordinal);
        Assert.DoesNotContain("Not drawn", summary, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A sky whose quad leaves the exact domain is declined with its reason and the water still draws: an edited far of
    ///     1,000,000 gives S = 50,000,000, past 33,554,430 (retail S is at most 175,000). ⛔ Near miss: drawing it, where
    ///     trunc(S) and the float origin would no longer be GAME.EXE's.
    /// </summary>
    [Fact]
    public void HugeFar_DeclinesTheSkyOnly()
    {
        var rows = BattlespireLevelTable.Parse(
            "a.bs6\tLv1\t1336\tNNF\txxxx\t555\t1024\r\n" +
            "b.bs6\tLv2\t1336\tNNF\txxxx\t555\t1024\r\n" +
            "skylv.bs6\tLv3\t1000000\tNYF\tsky1.bsi\t555\t4000\r\n").Rows;
        var settings = BattlespireEnvironmentSettings.From(rows[2], Bs6File.Parse(Level(LakeWater, false), "SKYLV.BS6"));
        var renderer = BattlespireEnvironmentRenderer.Create(settings, CodedSky(), CodedWater(),
            Parsed(LineHazeBytes()), Parsed(UnderHazeBytes()), Parsed(TintBytes()), []);

        Assert.Equal(50_000_000d, settings.Sky!.Size);
        Assert.False(renderer.DrawsSky);
        Assert.True(renderer.DrawsWater);
        Assert.Contains(renderer.Reasons, static reason =>
            reason.Contains("lies outside 2 to 33,554,430", StringComparison.Ordinal));
        var image = renderer.Describe(Width, Height, Camera(0, -72, 0, 0, 80, Width, Height), 1);
        Assert.True(image.SkyRows.IsEmpty);
    }

    /// <summary>A pixel's ray in the game frame, built as the renderer builds it: (F + y' U) + x' R.</summary>
    private static (double X, double Y, double Z) Ray(CameraFrame camera, int x, int y)
    {
        var xPrime = (2.0 * (x + 0.5) / Width - 1) / camera.Projection.M11;
        var yPrime = (1 - 2.0 * (y + 0.5) / Height) / camera.Projection.M22;
        var f = Game(camera.Pose.Forward);
        var r = Game(camera.Pose.Right);
        var u = Game(camera.Pose.Up);
        return (f.X + yPrime * u.X + xPrime * r.X, f.Y + yPrime * u.Y + xPrime * r.Y, f.Z + yPrime * u.Z + xPrime * r.Z);
    }

    /// <summary>
    ///     The reference pixel for line 3's coded inputs (see the type summary): the state's clear, the sky at
    ///     t = -528 / d.y hazed at t, then the water at t_w = (300 - eye y) / d.y over the background, or over the sky when the
    ///     sky lies farther (the inverted rule when asked), tinted and hazed at t_w. The water's map is optionally
    ///     world-anchored (Q plus a world point) or read with u and v swapped, the near misses of test (c).
    /// </summary>
    private static ushort Reference(double eyeY, (double X, double Y, double Z) ray, int skyOrigin, int waterFrame,
        bool inverted = false, double waterWorldX = 0, double waterWorldZ = 0, bool waterSwapped = false)
    {
        var under = LakeWater < eyeY;
        var color = SkyColor(eyeY, ray, skyOrigin);
        var tSky = -528 / ray.Y;
        var hasSky = tSky > 0;
        var tWater = (LakeWater - eyeY) / ray.Y;
        var drawsWater = tWater > 0 && (!hasSky || (inverted ? tSky < tWater : tSky > tWater));
        if (!drawsWater)
        {
            return color;
        }

        var qx = tWater * ray.X + waterWorldX;
        var qz = tWater * ray.Z + waterWorldZ;
        var u = TexelOf(qx, qz, WaterOrigin, 128, plus: true);
        var v = TexelOf(qx, qz, WaterOrigin, 128, plus: false);
        var texel = waterSwapped ? WaterTexel(waterFrame, v, u) : WaterTexel(waterFrame, u, v);
        var tinted = Tint(texel / 2, color);
        return Hazed(tinted, tWater, under);
    }

    /// <summary>The state's clear, or the hazed sky where the ray rises to the sky (optionally world-anchored or swapped).</summary>
    private static ushort SkyColor(double eyeY, (double X, double Y, double Z) ray, int skyOrigin, double worldX = 0,
        double worldZ = 0, bool swapped = false)
    {
        var under = LakeWater < eyeY;
        var clear = under ? (ushort)0x109A : (ushort)0x0421;
        var t = -528 / ray.Y;
        if (!(t > 0))
        {
            return clear;
        }

        var qx = t * ray.X + worldX;
        var qz = t * ray.Z + worldZ;
        var u = TexelOf(qx, qz, skyOrigin, 256, plus: true);
        var v = TexelOf(qx, qz, skyOrigin, 256, plus: false);
        var texel = swapped ? SkyTexel(v, u) : SkyTexel(u, v);
        return Hazed(SkyWord(texel / 2), t, under);
    }

    /// <summary>A texel coordinate by floor division: floor((trunc(64 a) + origin) / 256) mod size, a = Qx + Qz or Qz - Qx.</summary>
    private static int TexelOf(double qx, double qz, int origin, int size, bool plus)
    {
        var along = plus ? qx + qz : qz - qx;
        var sum = Math.Truncate(64 * along) + origin;
        var index = (long)Math.Floor(sum / 256);
        return (int)(((index % size) + size) % size);
    }

    /// <summary>A color hazed at a view depth by the coded line or under-water haze.</summary>
    private static ushort Hazed(ushort color, double depth, bool under)
    {
        var level = under ? HazeLevel(depth, 1024, 8) : HazeLevel(depth, 1336, 824);
        if (level is not { } value)
        {
            return color;
        }

        return under ? UnderHaze(value, color) : LineHaze(value, color);
    }

    /// <summary>The haze level, restated: none at or before start, 0 at or past far, else (trunc(k (start - z)) + 0xF80 masked) / 128.</summary>
    private static int? HazeLevel(double depth, int far, int start)
    {
        if (depth <= start)
        {
            return null;
        }

        if (depth >= far)
        {
            return 0;
        }

        var fog = (long)Math.Truncate(3840.0 / (far - start) * (start - depth)) + 0xF80;
        return (int)((fog & 0xF80) / 128);
    }

    private static uint ExpandPacked(ushort word)
    {
        var (red, green, blue) = BsiDisplayPalette.ExpandX555(word);
        return ScreenBackgroundPixels.Pack(red, green, blue);
    }
}
