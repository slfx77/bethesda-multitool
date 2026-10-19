namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     One frame's inputs to RG.EXE's sky band: the globals band 0xA2571 (0xA2293 for a 256-wide sky) reads, after
///     RG.EXE's own repairs (docs/formats/redguard-rg-exe-sky-20261015.md section 4).
/// </summary>
internal readonly record struct RedguardSkyFrame
{
    /// <summary>The screen the band is laid out for.</summary>
    public required RedguardScreenMode Mode { get; init; }

    /// <summary><c>screen_scale</c> after the raise, 128 to 256.</summary>
    public required int ScreenScale { get; init; }

    /// <summary>A, the camera's pitch word [0x3B67B8], raw (2,048 units a turn; positive looks down).</summary>
    public required int Pitch { get; init; }

    /// <summary>B, the camera's yaw word [0x3B67BC], raw (2,048 units a turn; positive turns right).</summary>
    public required int Yaw { get; init; }

    /// <summary>n, <c>sky_frame</c> after the dispatcher's increment (0xA2253), a 32-bit counter.</summary>
    public required uint Counter { get; init; }

    /// <summary><c>sky_move</c>; only 1 drifts the sky.</summary>
    public required int SkyMove { get; init; }

    /// <summary>The across rotate after the chain (magnitude at most 127).</summary>
    public required int XRotate { get; init; }

    /// <summary>The down rotate after the chain (magnitude at most 127).</summary>
    public required int YRotate { get; init; }

    /// <summary>The sky's width: 512 or 256.</summary>
    public required int TextureSize { get; init; }
}

/// <summary>
///     The constants band 0xA2571 computes for one frame, in its own 32-bit arithmetic (the 2026-10-19 verdict, item 3;
///     docs/formats/redguard-rg-exe-sky-20261015.md section 4): the 3D view W x H, the band's R = H / 2 rows, the pitch
///     row t and drift c of <see cref="V0" />, the row steps dv0 and ddv, the column steps du0 and ddu, the yaw origin
///     <see cref="Uc" />, the HAZE step and the texel mask.
/// </summary>
/// <remarks>
///     "/" is C#'s int division, truncating toward zero as <c>idiv</c> does, and "&gt;&gt;" on int is <c>sar</c>. The 640
///     wide screen halves du0, dv0, ddv, Uc and ddu; ELSE a 400-row screen halves dv0 and ddv ([V] C2: an else-if after the
///     640 and 360 widths; no RG.EXE screen is 360 wide, so that branch is not transcribed and the order cannot be
///     discriminated by any mode BMT draws). The 640 wide screen also reverses the pitch row and drifts a full row a frame
///     where the 320 wide ones drift half a row ([V] 26).
/// </remarks>
internal readonly record struct RedguardSkyConstants
{
    /// <summary>The HAZE accumulator's start: row 63 at the band's top (0x3F00).</summary>
    public const int TopAccumulator = 16128;

    /// <summary>The HAZE span the band's rows share (0x4000).</summary>
    public const int HazeSpan = 16384;

    /// <summary>The screen width the constants were laid out for.</summary>
    public required int ScreenWidth { get; init; }

    /// <summary>The screen height the constants were laid out for.</summary>
    public required int ScreenHeight { get; init; }

    /// <summary>W, the 3D view's width: 2 ((Ws / 2 x scale) &gt;&gt; 8).</summary>
    public required int Width { get; init; }

    /// <summary>H, the 3D view's height: 2 ((Hs / 2 x scale) &gt;&gt; 8).</summary>
    public required int Height { get; init; }

    /// <summary>t, the pitch row.</summary>
    public required int PitchRow { get; init; }

    /// <summary>c, the drift row (0 unless <c>sky_move</c> is 1).</summary>
    public required int Drift { get; init; }

    /// <summary>V0 = (t + c) &lt;&lt; 8, the band's texture row before its first step, in 1/256 rows.</summary>
    public required int V0 { get; init; }

    /// <summary>dv0, the first row step.</summary>
    public required int Dv0 { get; init; }

    /// <summary>ddv, the row step's change per row.</summary>
    public required int Ddv { get; init; }

    /// <summary>du0, the column step before the first row.</summary>
    public required int Du0 { get; init; }

    /// <summary>ddu, the column step's change per row.</summary>
    public required int Ddu { get; init; }

    /// <summary>Uc, the texture column at the view's center, in 1/256 columns.</summary>
    public required int Uc { get; init; }

    /// <summary>The HAZE accumulator's decrement per row: 16384 / R.</summary>
    public required int Step { get; init; }

    /// <summary>m, the texel mask: 511, or 255 for a 256-wide sky, which also masks rows.</summary>
    public required int Mask { get; init; }

    /// <summary>R, the band's rows: H / 2. The next R rows are the background.</summary>
    public int Rows => Height / 2;

    /// <summary>The constants of one frame, exactly as band 0xA2571 computes them (see the type remarks).</summary>
    /// <param name="frame">The frame's inputs.</param>
    /// <returns>The constants.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     An input lies outside the proved domain (the 2026-10-19 verdict, item 6).
    /// </exception>
    public static RedguardSkyConstants Of(in RedguardSkyFrame frame)
    {
        if (frame.ScreenScale is < RedguardSkySettings.MinimumScreenScale or > RedguardSkySettings.MaximumScreenScale)
        {
            throw new ArgumentOutOfRangeException(nameof(frame), "screen_scale is outside 128 to 256.");
        }

        if (!RedguardSkySettings.IsRotateInDomain(frame.XRotate) ||
            !RedguardSkySettings.IsRotateInDomain(frame.YRotate))
        {
            throw new ArgumentOutOfRangeException(nameof(frame), "A rotate's magnitude is above 127.");
        }

        if (frame.TextureSize is not (RedguardSkyTables.LargeSize or RedguardSkyTables.SmallSize))
        {
            throw new ArgumentOutOfRangeException(nameof(frame), "A sky is 512 or 256 texels wide.");
        }

        unchecked
        {
            var screenWidth = frame.Mode.Width();
            var screenHeight = frame.Mode.Height();
            var scale = frame.ScreenScale;
            var mask = frame.TextureSize - 1;
            var (width, height) = View(screenWidth, screenHeight, scale);
            var rows = height / 2;
            var p = -frame.Pitch & 2047;
            var wide = screenWidth == 640;
            var pitchRow = wide ? ((p << 9) >> 10) & mask : ((-p << 9) >> 10) & mask;
            var drift = 0;
            if (frame.SkyMove == 1)
            {
                drift = wide ? (int)(frame.Counter & (uint)mask) : ((int)frame.Counter >> 1) & mask;
            }

            var dv0 = 524288 / (8 * scale);
            var ddv = (frame.YRotate << 12) / (16 * scale);
            var ddu = (frame.XRotate << 9) / (2 * scale);
            var du0 = 256 + (screenHeight - height) / 2 * ddu;
            var uc = (frame.Yaw & 2047) << 8;
            if (wide)
            {
                du0 >>= 1;
                dv0 >>= 1;
                ddv >>= 1;
                uc >>= 1;
                ddu >>= 1;
            }
            else if (screenHeight == 400)
            {
                dv0 >>= 1;
                ddv >>= 1;
            }

            return new RedguardSkyConstants
            {
                ScreenWidth = screenWidth,
                ScreenHeight = screenHeight,
                Width = width,
                Height = height,
                PitchRow = pitchRow,
                Drift = drift,
                V0 = (pitchRow + drift) << 8,
                Dv0 = dv0,
                Ddv = ddv,
                Du0 = du0,
                Ddu = ddu,
                Uc = uc,
                Step = HazeSpan / rows,
                Mask = mask
            };
        }
    }

    /// <summary>
    ///     The constants of MainLoop's clear (a world without a sky, or <c>sky_disable</c> 1): only the screen and the 3D
    ///     view laid out for the scale, which place the clear's stripes. The clear reads no rotate, camera word or counter
    ///     (0x3433F9 fills the frame with the background byte, [V] 12, 35 and C5), so every band term is 0, and a rotate
    ///     outside the band's domain, which <see cref="Of" /> refuses, never reaches it.
    /// </summary>
    /// <param name="mode">The screen mode.</param>
    /// <param name="screenScale"><c>screen_scale</c> after the raise, 128 to 256.</param>
    /// <returns>The constants, with the HAZE step and the 512-wide mask of an unread band.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The scale is outside 128 to 256.</exception>
    public static RedguardSkyConstants OfClear(RedguardScreenMode mode, int screenScale)
    {
        if (screenScale is < RedguardSkySettings.MinimumScreenScale or > RedguardSkySettings.MaximumScreenScale)
        {
            throw new ArgumentOutOfRangeException(nameof(screenScale), "screen_scale is outside 128 to 256.");
        }

        var screenWidth = mode.Width();
        var screenHeight = mode.Height();
        var (width, height) = View(screenWidth, screenHeight, screenScale);
        return new RedguardSkyConstants
        {
            ScreenWidth = screenWidth,
            ScreenHeight = screenHeight,
            Width = width,
            Height = height,
            PitchRow = 0,
            Drift = 0,
            V0 = 0,
            Dv0 = 0,
            Ddv = 0,
            Du0 = 0,
            Ddu = 0,
            Uc = 0,
            Step = HazeSpan / (height / 2),
            Mask = RedguardSkyTables.LargeSize - 1
        };
    }

    /// <summary>
    ///     The 3D view a screen lays out at a scale of 128 to 256: W = 2 ((Ws / 2 x scale) &gt;&gt; 8) and
    ///     H = 2 ((Hs / 2 x scale) &gt;&gt; 8).
    /// </summary>
    private static (int Width, int Height) View(int screenWidth, int screenHeight, int scale)
    {
        return (2 * ((screenWidth / 2 * scale) >> 8), 2 * ((screenHeight / 2 * scale) >> 8));
    }
}
