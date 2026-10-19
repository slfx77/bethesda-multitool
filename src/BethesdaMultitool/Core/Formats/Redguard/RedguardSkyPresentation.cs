namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     How many image pixels one pixel of RG.EXE's 3D view covers: fx = <see cref="Nx" /> / <see cref="Dx" /> across and
///     fy = <see cref="Ny" /> / <see cref="Dy" /> down, each reduced (the 2026-10-19 verdict, item 4;
///     docs/formats/redguard-rg-exe-sky-20261015.md section 5).
/// </summary>
/// <remarks>
///     <para>
///         <b>Adaptive</b> (the default, owner ruling 2026-10-16): the mode's 3D view fills the image's height, fy = Vh / H,
///         at the 4:3 display's pixel shape, fx = fy x 4 Hs / (3 Ws); a wider image widens the band past the game's frame
///         by the same rule. For 320 x 400 at 1920 x 1080 that is fx = 9/2 and fy = 27/10.
///     </para>
///     <para>
///         <b>Pixel grid</b>: fx = fy = 1, where the band is RG.EXE's frame bit for bit (the proof frame, the 2026-10-19
///         verdict, item 8), and a wider image is the widened frame of the design, column (W' - W) / 2 + x being the game's
///         column x.
///     </para>
/// </remarks>
internal readonly record struct RedguardSkyPresentation
{
    /// <summary>The largest numerator or denominator <see cref="Magnified" /> accepts.</summary>
    public const long MaximumTerm = 65_536;

    private RedguardSkyPresentation(long nx, long dx, long ny, long dy)
    {
        var across = Gcd(nx, dx);
        var down = Gcd(ny, dy);
        Nx = nx / across;
        Dx = dx / across;
        Ny = ny / down;
        Dy = dy / down;
    }

    /// <summary>fx's numerator.</summary>
    public long Nx { get; }

    /// <summary>fx's denominator.</summary>
    public long Dx { get; }

    /// <summary>fy's numerator.</summary>
    public long Ny { get; }

    /// <summary>fy's denominator.</summary>
    public long Dy { get; }

    /// <summary>Whether every term is positive (false for <c>default</c>).</summary>
    public bool IsValid => Nx > 0 && Dx > 0 && Ny > 0 && Dy > 0;

    /// <summary>fx = fy = 1: RG.EXE's own pixel grid.</summary>
    public static RedguardSkyPresentation PixelGrid { get; } = new(1, 1, 1, 1);

    /// <summary>The adaptive presentation of a mode's 3D view in an image <paramref name="imageHeight" /> pixels tall.</summary>
    /// <param name="mode">The screen mode.</param>
    /// <param name="viewHeight">H, the mode's 3D view height at its screen scale.</param>
    /// <param name="imageHeight">The image's height in pixels.</param>
    /// <returns>fy = imageHeight / H and fx = fy x 4 Hs / (3 Ws), reduced.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A height is not positive.</exception>
    public static RedguardSkyPresentation Adaptive(RedguardScreenMode mode, int viewHeight, int imageHeight)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(viewHeight, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(imageHeight, 1);
        return new RedguardSkyPresentation(4L * imageHeight * mode.Height(), 3L * viewHeight * mode.Width(),
            imageHeight, viewHeight);
    }

    /// <summary>
    ///     An explicit magnification: fx = <paramref name="nx" /> / <paramref name="dx" />, fy =
    ///     <paramref name="ny" /> / <paramref name="dy" />.
    /// </summary>
    /// <param name="nx">fx's numerator, 1 to <see cref="MaximumTerm" />.</param>
    /// <param name="dx">fx's denominator, 1 to <see cref="MaximumTerm" />.</param>
    /// <param name="ny">fy's numerator, 1 to <see cref="MaximumTerm" />.</param>
    /// <param name="dy">fy's denominator, 1 to <see cref="MaximumTerm" />.</param>
    /// <returns>The presentation, reduced.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A term is outside its range.</exception>
    public static RedguardSkyPresentation Magnified(long nx, long dx, long ny, long dy)
    {
        RequireTerm(nx, nameof(nx));
        RequireTerm(dx, nameof(dx));
        RequireTerm(ny, nameof(ny));
        RequireTerm(dy, nameof(dy));
        return new RedguardSkyPresentation(nx, dx, ny, dy);
    }

    private static void RequireTerm(long term, string name)
    {
        if (term is < 1 or > MaximumTerm)
        {
            throw new ArgumentOutOfRangeException(name, "A magnification term is outside 1 to 65,536.");
        }
    }

    private static long Gcd(long a, long b)
    {
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }
}
