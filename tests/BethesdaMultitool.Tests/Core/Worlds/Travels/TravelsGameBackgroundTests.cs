using System.Numerics;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Presentation;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.Travels.TravelsGameSpotTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The game's background that turns with the camera and darkens with the lens's fade
///     (<see cref="TravelsGameBackground" /> with a <see cref="TravelsGameSpot" />, design d20 D7; tests of 6.2 P1), over
///     the column-coded floor of <see cref="TravelsGameSpotTestData.ColumnPictures" />, whose texel depends on its
///     column alone, and, for the rows and the lens scene, the plain floor of
///     <see cref="TravelsGameSpotTestData.SideWallPictures" />, whose texel depends on its row alone; the tests
///     work out each frame and key from the picture alone. Also the background without a spot, which every lens
///     scene still draws.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values</b>, worked by hand from D7 with F = 143.3310984 / 0.5361975 = 267.310293 (the camera's
///         fitted lens): a warp's key is the frame's XOR (bit 63 | (qPsi + 32768) &lt;&lt; 27 | (qPhi + 32768)
///         &lt;&lt; 11 | qFade), qPsi and qPhi the yaw and pitch in 1e-4 radian steps and qFade the fade in 1,024ths, each
///         rounded half to even. Yaw 1 degree: qPsi 175, fade 0.0034852 -&gt; qFade 4, term 0x800004057C000004; yaw
///         5 degrees: qPsi 873, qFade 235, term 0x8000041B4C0000EB; yaw 0.4 degrees: qPsi 70, qFade 0, term
///         0x8000040234000000; pitch 1 degree: qPhi 175, qFade 8, term 0x8000040004057808; yaw 3 and pitch 2 degrees:
///         qPsi 524, qPhi 349, qFade 144, term 0x80000410640AE890. A texel's frame column under pure yaw psi is
///         c = 88 + F (u + F tan psi) / (F - u tan psi), u = (i + 0.5) / k - 88, read at picture column floor(c) mod 36;
///         its texel is darkened channel by channel to (c (1024 - qFade) + 512) &gt;&gt; 10. The texel values are listed
///         in <see cref="TravelsGameSpotTestData" />.
///     </para>
/// </remarks>
public sealed class TravelsGameBackgroundTests
{
    /// <summary>
    ///     The background without a spot never moves: <c>For(pictures, 2)</c> at a request yawed 5 degrees describes the
    ///     frame's own 176 x 156 and key and fills the frame, and holds no spot. The lens scene the source builds (over the
    ///     side-wall install every lens scene test loads) draws the background WITH the scene's spot since design d20 3.7
    ///     (P3): its spot is the scene's lens control, and at its start pose turned 5 degrees right it describes a
    ///     704 x 624 warp under the install frame's key XOR 0x8000041B4C0000EB (the start is a canonical pose of a usable
    ///     cell: fade 0.229161 -&gt; qFade 235, qPsi 873). Control that must fail: the same frame without a spot (the
    ///     source before P3) describes and fills the install's own frame there (the plain floor (90, band, 90) on every
    ///     column).
    /// </summary>
    [Fact]
    public async Task TodaysOverloadNeverMoves_AndTheSourcesLensSceneWarps()
    {
        var (columnPixels, columnKey) = ColumnFrame();
        var still = TravelsGameBackground.For(ColumnPictures(), ShownMap);
        var yawed = Request(CanonicalNorth, Yawed(1, Degrees(5)));

        Assert.Null(still.Spot);
        Assert.Equal(columnKey, still.ContentKey);
        var stillImage = still.Describe(yawed);
        Assert.Equal(new ScreenBackgroundImage(176, 156, columnKey), stillImage);
        Assert.Equal(columnPixels, Fill(still, yawed, stillImage));

        var token = TestContext.Current.CancellationToken;
        using var install = StormholdWithSideWall();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        source.GameLens = 1;
        var catalog = await source.LoadCatalogAsync(token);
        var scene = await source.LoadSceneResultAsync(TravelsWorldFadeSourceTests.Entry(catalog, "travels/dungeon/2"),
            token);
        Assert.NotNull(scene);
        Assert.NotNull(scene.Snapshot);
        var start = scene.Document.StartPose;
        Assert.NotNull(start);
        var lensBackground = Assert.IsType<TravelsGameBackground>(scene.Document.ScreenBackground);
        var (plainPixels, plainKey) = PlainFrame();
        var turned = Request(start.Position, Yawed(TravelsScreenPlaces.Facing(start.Forward), Degrees(5)));

        Assert.NotNull(lensBackground.Spot);
        Assert.Same(scene.Document.PaletteLightLens, lensBackground.Spot);
        Assert.Equal(plainKey, lensBackground.ContentKey);
        var warped = lensBackground.Describe(turned);
        Assert.Equal((704, 624), (warped.Width, warped.Height));
        Assert.Equal(0x8000041B4C0000EBUL, warped.ContentKey ^ plainKey);

        var unspotted = TravelsGameBackground.For(SideWallPictures(), ShownMap);
        Assert.Equal(plainKey, unspotted.ContentKey);
        var unspottedImage = unspotted.Describe(turned);
        Assert.Equal(new ScreenBackgroundImage(176, 156, plainKey), unspottedImage);
        Assert.Equal(plainPixels, Fill(unspotted, turned, unspottedImage));
    }

    /// <summary>
    ///     Unturned at a spot, the background is today's exactly: at (360, 112, 407) facing north it describes 176 x 156
    ///     under the frame's own key and fills the frame. Control that must fail: yawed 0.4 degrees (inside the fade's
    ///     plateau, fade 0) it already turns: 704 x 624 under the key XOR 0x8000040234000000.
    /// </summary>
    [Fact]
    public void UnturnedAtASpot_TheBackgroundIsTodays()
    {
        var (pixels, key) = ColumnFrame();
        var background = TravelsGameBackground.For(ColumnPictures(), ShownMap, Scene());
        var request = Request(CanonicalNorth, North);

        Assert.NotNull(background.Spot);
        var image = background.Describe(request);
        Assert.Equal(new ScreenBackgroundImage(176, 156, key), image);
        Assert.Equal(pixels, Fill(background, request, image));

        var slightly = background.Describe(Request(CanonicalNorth, Yawed(1, Degrees(0.4))));
        Assert.Equal((704, 624), (slightly.Width, slightly.Height));
        Assert.Equal(0x8000040234000000UL, slightly.ContentKey ^ key);
    }

    /// <summary>
    ///     No spot or a whole fade is one black texel under key 0: an eye in rock, (504, 112, 263); an orthographic
    ///     eye at the canonical pose facing north (D8: no spot, whatever the pose); yawed 20 and 25 degrees at the
    ///     canonical eye (fade 1); each fill writes 0xFF000000. The (1, 1, 0) equality is what discriminates: a
    ///     background that warped at a whole fade would describe 704 x 624 under the key XOR 0x8000046D1C000400 at
    ///     20 degrees and XOR 0x800004885C000400 at 25 degrees, two keys that refill on every turn; a Describe that
    ///     took every eye for a perspective one would describe the orthographic eye as (176, 156, the frame's key),
    ///     which the perspective eye at that pose describes (asserted here as the control's other half).
    /// </summary>
    [Fact]
    public void WithoutASpotOrAtAWholeFade_TheImageIsOneBlackTexel()
    {
        var (_, key) = ColumnFrame();
        var background = TravelsGameBackground.For(ColumnPictures(), ShownMap, Scene());
        var black = new ScreenBackgroundImage(1, 1, 0);

        var inRock = Request(new Vector3(504, 112, 263), North);
        var inRockImage = background.Describe(inRock);
        Assert.Equal(black, inRockImage);
        Assert.Equal(0xFF000000u, Assert.Single(Fill(background, inRock, inRockImage)));

        var orthographic = new ScreenBackgroundRequest(1760, 1560,
            new CameraFrame(new CameraPose(CanonicalNorth, North, Vector3.UnitY),
                CameraLens.Orthographic(156f, 1f, 10_000f), 1760 / 1560f), 0);
        var orthographicImage = background.Describe(orthographic);
        Assert.Equal(black, orthographicImage);
        Assert.Equal(0xFF000000u, Assert.Single(Fill(background, orthographic, orthographicImage)));
        Assert.Equal(new ScreenBackgroundImage(176, 156, key), background.Describe(Request(CanonicalNorth, North)));

        var twenty = Request(CanonicalNorth, Yawed(1, Degrees(20)));
        var twentyImage = background.Describe(twenty);
        var twentyFive = background.Describe(Request(CanonicalNorth, Yawed(1, Degrees(25))));
        Assert.Equal(black, twentyImage);
        Assert.Equal(black, twentyFive);
        Assert.Equal(twentyImage, twentyFive);
        Assert.Equal(0xFF000000u, Assert.Single(Fill(background, twenty, twentyImage)));
    }

    /// <summary>
    ///     Yawed 1 degree right at the canonical eye, at k = 4: 704 x 624 under the key XOR 0x800004057C000004; in every
    ///     row texel column 0 shows picture column 5 (c = 5.279), columns 351 and 352 picture column 20 (c = 92.553 and
    ///     92.803, frame 92) and column 703 picture column 1 (c = 181.089, frame 181), each darkened by 4 steps. Controls
    ///     that must fail: the wrap disabled (column 703 clamped to frame 175, picture column 31) gives 0xFFC021DA there;
    ///     a yaw positive to the LEFT puts column 0 at c = -5.09, picture column 30, 0xFFBD28D5.
    /// </summary>
    [Fact]
    public void YawedOneDegree_TurnsAndWrapsTheFrame()
    {
        var (_, key) = ColumnFrame();
        var background = TravelsGameBackground.For(ColumnPictures(), ShownMap, Scene());
        var request = Request(CanonicalNorth, Yawed(1, Degrees(1)));

        var image = background.Describe(request);
        Assert.Equal(new ScreenBackgroundImage(704, 624, key ^ 0x800004057C000004UL), image);
        var pixels = Fill(background, request, image);
        AssertColumn(pixels, 624, 704, 0, 0xFF73D659u);
        AssertColumn(pixels, 624, 704, 351, 0xFF9F6EA3u);
        AssertColumn(pixels, 624, 704, 352, 0xFF9F6EA3u);
        AssertColumn(pixels, 624, 704, 703, 0xFF67F245u);
        Assert.NotEqual(0xFFC021DAu, pixels[703]);
        Assert.NotEqual(0xFFBD28D5u, pixels[0]);
    }

    /// <summary>
    ///     Two requests with one key fill the same pixels, because the fill reads the key, never the camera: yaws 0.01746
    ///     and 0.01754 radians (qPsi 175 both, qFade 4 both) describe one image under the key XOR 0x800004057C000004, and
    ///     their fills are identical, texel column 560 picture column 0 (c = 144.998 at psi 0.0175) and column 564
    ///     picture column 2 (c = 146.005) in every row. Control that must fail: a fill from the request's camera reads
    ///     picture column 1 (0xFF67F245) at column 560 for 0.01754 (c = 145.009) and at column 564 for 0.01746
    ///     (c = 145.994).
    /// </summary>
    [Fact]
    public void EqualKeys_FillEqualPixels()
    {
        var (_, key) = ColumnFrame();
        var background = TravelsGameBackground.For(ColumnPictures(), ShownMap, Scene());
        var lower = Request(CanonicalNorth, Yawed(1, 0.01746));
        var upper = Request(CanonicalNorth, Yawed(1, 0.01754));

        var lowerImage = background.Describe(lower);
        var upperImage = background.Describe(upper);
        Assert.Equal(new ScreenBackgroundImage(704, 624, key ^ 0x800004057C000004UL), lowerImage);
        Assert.Equal(lowerImage, upperImage);
        var lowerPixels = Fill(background, lower, lowerImage);
        var upperPixels = Fill(background, upper, upperImage);
        Assert.True(lowerPixels.AsSpan().SequenceEqual(upperPixels), "The two fills of one key differ.");
        AssertColumn(lowerPixels, 624, 704, 560, 0xFF64F940u);
        AssertColumn(lowerPixels, 624, 704, 564, 0xFF6AEB4Au);
        Assert.NotEqual(0xFF67F245u, upperPixels[560]);
        Assert.NotEqual(0xFF67F245u, lowerPixels[564]);
    }

    /// <summary>
    ///     The background refuses what it cannot be: a spot of map 2 for map 3's background; with a spot, fills of
    ///     images it never describes, each refused as an undescribed image (parameter <c>image</c>): 2 x 2 and
    ///     352 x 312 under the frame's own key, and 704 x 624 under a key with bit 63 clear. Controls that must fail:
    ///     a fill that took the frame's key at any size copies the frame into the 352 x 312 rows and returns, and
    ///     refuses the 2 x 2 rows only through the copy's own exception (parameter <c>destination</c>); the same
    ///     704 x 624 image with bit 63 set fills.
    /// </summary>
    [Fact]
    public void ArgumentChecks_RefuseAnotherMapAndAnUndescribedImage()
    {
        var (_, key) = ColumnFrame();
        var pictures = ColumnPictures();
        var background = TravelsGameBackground.For(pictures, ShownMap, Scene());
        var request = Request(CanonicalNorth, North);
        var small = new ScreenBackgroundImage(2, 2, key);
        var twice = new ScreenBackgroundImage(352, 312, key);
        var cleared = new ScreenBackgroundImage(704, 624, key ^ 0x000004057C000004UL);
        var set = new ScreenBackgroundImage(704, 624, key ^ 0x800004057C000004UL);
        var buffer = new uint[704 * 624];

        Assert.Throws<ArgumentException>(() => TravelsGameBackground.For(pictures, 3, Scene()));
        var smallRefused = Assert.Throws<ArgumentException>(() =>
            background.Fill(request, small, new ScreenBackgroundPixels(buffer, 2, 2)));
        Assert.Equal("image", smallRefused.ParamName);
        var twiceRefused = Assert.Throws<ArgumentException>(() =>
            background.Fill(request, twice, new ScreenBackgroundPixels(buffer, 352, 312)));
        Assert.Equal("image", twiceRefused.ParamName);
        var clearedRefused = Assert.Throws<ArgumentException>(() =>
            background.Fill(request, cleared, new ScreenBackgroundPixels(buffer, 704, 624)));
        Assert.Equal("image", clearedRefused.ParamName);
        background.Fill(request, set, new ScreenBackgroundPixels(buffer, 704, 624));
        Assert.Equal(0xFF73D659u, buffer[0]);
    }

    /// <summary>
    ///     The darkening away from 4 steps: yawed 5 degrees at the canonical eye, 704 x 624 under the key XOR
    ///     0x8000041B4C0000EB (qFade 235), texel columns 351 and 352 (c = 111.270 and 111.522, picture column 3,
    ///     (79, 229, 109)) are 0xFF54B03D in every row, each channel (c 789 + 512) &gt;&gt; 10. Controls that must fail:
    ///     darkening by the unquantized fade (x 0.7708393, rounded) gives 0xFF54B13D; truncating c 789 / 1024 gives
    ///     0xFF53B03C.
    /// </summary>
    [Fact]
    public void AFadeOf235Steps_DarkensEachChannelInWholeNumbers()
    {
        var (_, key) = ColumnFrame();
        var background = TravelsGameBackground.For(ColumnPictures(), ShownMap, Scene());
        var request = Request(CanonicalNorth, Yawed(1, Degrees(5)));

        var image = background.Describe(request);
        Assert.Equal(new ScreenBackgroundImage(704, 624, key ^ 0x8000041B4C0000EBUL), image);
        var pixels = Fill(background, request, image);
        AssertColumn(pixels, 624, 704, 351, 0xFF54B03Du);
        AssertColumn(pixels, 624, 704, 352, 0xFF54B03Du);
        Assert.NotEqual(0xFF54B13Du, pixels[351]);
        Assert.NotEqual(0xFF53B03Cu, pixels[352]);
    }

    /// <summary>
    ///     The pitch: its sign and the order of the turns (the column-coded floor shows both through the keystone).
    ///     Pitched 1 degree up at the canonical eye: 704 x 624 under the key XOR 0x8000040004057808 (qPhi 175, qFade 8);
    ///     texel (0, 0) reads c = -0.339, frame column -1, picture column 35, 0xFFCB05ED. Turned 3 degrees right and
    ///     2 up: the key XOR 0x80000410640AE890 (qPsi 524, qPhi 349, qFade 144); texel (700, 0), the pitch about the
    ///     camera's right first and then the yaw about up, reads c = 191.889, picture column 11, 0xFF729566. Controls
    ///     that must fail: the pitch's sign flipped gives c = 0.557, picture column 0, 0xFF63F840; the yaw first and then
    ///     the pitch gives c = 192.045, picture column 12, 0xFF758F6B.
    /// </summary>
    [Fact]
    public void ThePitch_TurnsAboutTheCamerasRightAfterTheYaw()
    {
        var (_, key) = ColumnFrame();
        var background = TravelsGameBackground.For(ColumnPictures(), ShownMap, Scene());

        var pitched = Request(CanonicalNorth, Turned(1, 0, Degrees(1)));
        var pitchedImage = background.Describe(pitched);
        Assert.Equal(new ScreenBackgroundImage(704, 624, key ^ 0x8000040004057808UL), pitchedImage);
        var pitchedPixels = Fill(background, pitched, pitchedImage);
        Assert.Equal(0xFFCB05EDu, pitchedPixels[0]);
        Assert.NotEqual(0xFF63F840u, pitchedPixels[0]);

        var both = Request(CanonicalNorth, Turned(1, Degrees(3), Degrees(2)));
        var bothImage = background.Describe(both);
        Assert.Equal(new ScreenBackgroundImage(704, 624, key ^ 0x80000410640AE890UL), bothImage);
        var bothPixels = Fill(background, both, bothImage);
        Assert.Equal(0xFF729566u, bothPixels[700]);
        Assert.NotEqual(0xFF758F6Bu, bothPixels[700]);
    }

    /// <summary>
    ///     The rows, on the plain floor, whose texel depends on its row alone ((90, band, 90) on every column:
    ///     green 40 in rows 0 to 8, 250 in rows 9 and 147, 120 in rows 10 to 146, 200 in rows 148 to 155): a
    ///     texel's turned ray is projected with F to row r = 78 - F Y / Z and read there, clamped to rows 0 to 155.
    ///     Yawed 1 degree at the canonical eye (the key XOR 0x800004057C000004, qFade 4): texel (352, 0) reads
    ///     r = 0.112, row 0, (90, 40, 90) unchanged by 4 steps, 0xFF5A285A; texel (352, 623) reads r = 155.888,
    ///     row 155, (90, 200, 90) darkened to 0xFF5AC75A. Pitched 1 degree up (the key XOR 0x8000040004057808,
    ///     qFade 8): texel (352, 0) reads r = -4.976, clamped to row 0, (90, 40, 90) darkened to 0xFF592859; texel
    ///     (352, 48), game row 12.125, reads r = 7.141, row 7, 0xFF592859; texel (352, 55), game row 13.875,
    ///     Y = 68.793 and Z = 266.147, reads r = 8.906, row 8, 0xFF592859. Controls that must fail: the row's sign
    ///     flipped (r = 78 + F Y / Z) swaps the two yawed texels and reads the pitched (352, 48) at r = 148.859,
    ///     row 148, 0xFF59C659; a row read without the projection (the texel's own game row) reads the pitched
    ///     (352, 48) at row 12, 0xFF597759; rows wrapped mod 156 instead of clamped read the pitched (352, 0)
    ///     at row 151, (90, 200, 90) darkened to 0xFF59C659; a row without the perspective divide (r = 78 - Y) reads
    ///     the pitched (352, 55) at r = 9.207, row 9, (90, 250, 90) darkened to 0xFF59F859.
    /// </summary>
    [Fact]
    public void TheWarpsRows_AreProjectedWithTheLensAndClamped()
    {
        // The frame draws no wall, so the side-wall pictures' frame is the plain floor's alone (PlainFrame).
        var (_, key) = PlainFrame();
        var background = TravelsGameBackground.For(SideWallPictures(), ShownMap, Scene());
        Assert.Equal(key, background.ContentKey);

        var yawed = Request(CanonicalNorth, Yawed(1, Degrees(1)));
        var yawedImage = background.Describe(yawed);
        Assert.Equal(new ScreenBackgroundImage(704, 624, key ^ 0x800004057C000004UL), yawedImage);
        var yawedPixels = Fill(background, yawed, yawedImage);
        Assert.Equal(0xFF5A285Au, yawedPixels[352]);
        Assert.Equal(0xFF5AC75Au, yawedPixels[704 * 623 + 352]);
        Assert.NotEqual(0xFF5AC75Au, yawedPixels[352]);

        var pitched = Request(CanonicalNorth, Turned(1, 0, Degrees(1)));
        var pitchedImage = background.Describe(pitched);
        Assert.Equal(new ScreenBackgroundImage(704, 624, key ^ 0x8000040004057808UL), pitchedImage);
        var pitchedPixels = Fill(background, pitched, pitchedImage);
        var pitchedTexel = pitchedPixels[704 * 48 + 352];
        Assert.Equal(0xFF592859u, pitchedTexel);
        Assert.NotEqual(0xFF59C659u, pitchedTexel);
        Assert.NotEqual(0xFF597759u, pitchedTexel);
        Assert.Equal(0xFF592859u, pitchedPixels[352]);
        Assert.NotEqual(0xFF59C659u, pitchedPixels[352]);
        Assert.Equal(0xFF592859u, pitchedPixels[704 * 55 + 352]);
        Assert.NotEqual(0xFF59F859u, pitchedPixels[704 * 55 + 352]);
    }

    /// <summary>
    ///     Below k = 4, with rows lent a stride apart, as Shared lends them (a 256-byte row pitch: 384 texels for 352,
    ///     192 for 176). Yawed 1 degree at the canonical eye: a 352-wide viewport describes 352 x 312 (k = 2), a 300-wide
    ///     and a 175-wide one 176 x 156 (k = 1, the floor of 1), all under the key XOR 0x800004057C000004, never the
    ///     frame's own key. At k = 2 every row reads texel column 0 at picture column 5 (c = 5.403), 175 and 176 at 20
    ///     (c = 92.428, 92.929) and 350 at 0 (c = 180.457); at k = 1 column 0 at 5 (c = 5.650), 87 at 20 (c = 92.178) and
    ///     175 at 0 (c = 180.710); the padding past each row's width keeps the sentinel. Controls that must fail: a fill
    ///     that kept k = 4 reads column 350 at c = 92.303 (picture column 20, 0xFF9F6EA3) and column 175 at c = 48.667
    ///     (picture column 12, (124, 166, 136) darkened by 4 steps to 0xFF87A57C).
    /// </summary>
    [Fact]
    public void BelowFourTimes_TheWarpFillsStridedRows()
    {
        var (_, key) = ColumnFrame();
        var background = TravelsGameBackground.For(ColumnPictures(), ShownMap, Scene());
        var forward = Yawed(1, Degrees(1));
        const ulong Term = 0x800004057C000004UL;

        var twice = Request(CanonicalNorth, forward, 352, 312);
        var twiceImage = background.Describe(twice);
        Assert.Equal(new ScreenBackgroundImage(352, 312, key ^ Term), twiceImage);
        var once = Request(CanonicalNorth, forward, 300, 266);
        var onceImage = background.Describe(once);
        Assert.Equal(new ScreenBackgroundImage(176, 156, key ^ Term), onceImage);
        Assert.NotEqual(key, onceImage.ContentKey);
        Assert.Equal(new ScreenBackgroundImage(176, 156, key ^ Term),
            background.Describe(Request(CanonicalNorth, forward, 175, 155)));

        var twiceBuffer = Sentinel(312 * 384);
        background.Fill(twice, twiceImage, new ScreenBackgroundPixels(twiceBuffer, 352, 312, 384));
        AssertColumn(twiceBuffer, 312, 384, 0, 0xFF73D659u);
        AssertColumn(twiceBuffer, 312, 384, 175, 0xFF9F6EA3u);
        AssertColumn(twiceBuffer, 312, 384, 176, 0xFF9F6EA3u);
        AssertColumn(twiceBuffer, 312, 384, 350, 0xFF64F940u);
        AssertPaddingKept(twiceBuffer, 352, 312, 384);
        Assert.NotEqual(0xFF9F6EA3u, twiceBuffer[350]);

        var onceBuffer = Sentinel(156 * 192);
        background.Fill(once, onceImage, new ScreenBackgroundPixels(onceBuffer, 176, 156, 192));
        AssertColumn(onceBuffer, 156, 192, 0, 0xFF73D659u);
        AssertColumn(onceBuffer, 156, 192, 87, 0xFF9F6EA3u);
        AssertColumn(onceBuffer, 156, 192, 175, 0xFF64F940u);
        AssertPaddingKept(onceBuffer, 176, 156, 192);
        Assert.NotEqual(0xFF87A57Cu, onceBuffer[175]);
    }
}
