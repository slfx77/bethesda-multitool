using System.Numerics;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>One RG.EXE sky state: the screen, scale, camera words, counter, <c>sky_move</c>, rotates and background.</summary>
/// <param name="ScreenWidth">Ws, the screen width (any width but 360, whose branch is not transcribed).</param>
/// <param name="ScreenHeight">Hs, the screen height.</param>
/// <param name="Scale">screen_scale, 128 to 256.</param>
/// <param name="Pitch">A, raw.</param>
/// <param name="Yaw">B, raw.</param>
/// <param name="Frame">n, after the dispatcher's increment.</param>
/// <param name="SkyMove">sky_move.</param>
/// <param name="XRotate">The across rotate.</param>
/// <param name="YRotate">The down rotate.</param>
/// <param name="Background">The background index.</param>
internal sealed record SkyState(
    int ScreenWidth,
    int ScreenHeight,
    int Scale,
    int Pitch,
    int Yaw,
    uint Frame,
    int SkyMove,
    int XRotate,
    int YRotate,
    byte Background);

/// <summary>A sky's texels and HAZE table.</summary>
/// <param name="Texels">Size x Size texels, row major.</param>
/// <param name="Size">512 or 256.</param>
/// <param name="Haze">The 64 x 256 table.</param>
internal sealed record SkyImage(byte[] Texels, int Size, byte[] Haze)
{
    /// <summary>The texel mask.</summary>
    public int Mask => Size - 1;

    /// <summary>HAZE[s][T[row][column]].</summary>
    public byte Pixel(int hazeRow, int row, int column)
    {
        return Haze[(hazeRow << 8) | Texels[row * Size + column]];
    }
}

/// <summary>A viewport and its magnifications.</summary>
/// <param name="Width">Vw.</param>
/// <param name="Height">Vh.</param>
/// <param name="Fx">fx.</param>
/// <param name="Fy">fy.</param>
internal sealed record SkyView(int Width, int Height, Fraction Fx, Fraction Fy);

/// <summary>The band constants in the 2026-10-15 design's closed form (CANDIDATE-A section 1.3), computed independently.</summary>
/// <param name="W">The 3D view width.</param>
/// <param name="H">The 3D view height.</param>
/// <param name="V0">256 (p + c).</param>
/// <param name="Dv0">The first row step.</param>
/// <param name="Ddv">The row step's change.</param>
/// <param name="Du0">The column step before the first row.</param>
/// <param name="Ddu">The column step's change.</param>
/// <param name="Uc">256 (B &amp; 2047), halved at 640.</param>
/// <param name="Step">16384 / R.</param>
/// <param name="Mask">The texel mask.</param>
internal sealed record SkyConstants(int W, int H, int V0, int Dv0, int Ddv, int Du0, int Ddu, int Uc, int Step, int Mask)
{
    /// <summary>R = H / 2.</summary>
    public int R => H / 2;
}

/// <summary>Exact fractions over <see cref="BigInteger" />, reduced, with a positive denominator.</summary>
internal readonly record struct Fraction
{
    /// <summary>Reduces numerator / denominator.</summary>
    public Fraction(BigInteger numerator, BigInteger denominator)
    {
        if (denominator.IsZero)
        {
            throw new DivideByZeroException("A fraction's denominator is zero.");
        }

        if (denominator.Sign < 0)
        {
            numerator = -numerator;
            denominator = -denominator;
        }

        var divisor = BigInteger.GreatestCommonDivisor(numerator, denominator);
        Numerator = numerator / divisor;
        Denominator = denominator / divisor;
    }

    public BigInteger Numerator { get; }

    public BigInteger Denominator { get; }

    public int Sign => Numerator.Sign;

    public static implicit operator Fraction(long value)
    {
        return new Fraction(value, BigInteger.One);
    }

    public static Fraction operator +(Fraction left, Fraction right)
    {
        return new Fraction(left.Numerator * right.Denominator + right.Numerator * left.Denominator,
            left.Denominator * right.Denominator);
    }

    public static Fraction operator -(Fraction left, Fraction right)
    {
        return new Fraction(left.Numerator * right.Denominator - right.Numerator * left.Denominator,
            left.Denominator * right.Denominator);
    }

    public static Fraction operator *(Fraction left, Fraction right)
    {
        return new Fraction(left.Numerator * right.Numerator, left.Denominator * right.Denominator);
    }

    public static Fraction operator /(Fraction left, Fraction right)
    {
        return new Fraction(left.Numerator * right.Denominator, left.Denominator * right.Numerator);
    }

    /// <summary>A fraction from integers.</summary>
    public static Fraction Of(long numerator, long denominator)
    {
        return new Fraction(numerator, denominator);
    }

    /// <summary>Whether this is below <paramref name="other" />.</summary>
    public bool IsBelow(Fraction other)
    {
        return (this - other).Sign < 0;
    }

    /// <summary>The largest integer not above the fraction.</summary>
    public BigInteger Floor()
    {
        var quotient = BigInteger.DivRem(Numerator, Denominator, out var remainder);
        return remainder.Sign < 0 ? quotient - 1 : quotient;
    }
}

/// <summary>The rational rule's variants: the rule and the near misses of the 2026-10-19 verdict, C10d.</summary>
internal enum SkyRuleVariant
{
    /// <summary>[R] 4.1: q = (k + 1/2) / fy, y = q + 1/2, p + 1/2 = (x + 1/2 - Vw/2) / fx + 1/2.</summary>
    Rule,

    /// <summary>Edge sampling: y = (k + 1) / fy and p + 1/2 = (x + 1 - Vw/2) / fx.</summary>
    Edge,

    /// <summary>The HAZE step 16384 / R' recomputed at the viewport.</summary>
    HazeViewport,

    /// <summary>No half-pixel terms: q = k / fy and p = (x - Vw/2) / fx.</summary>
    NoPhase
}

/// <summary>The engine-form near misses of the 2026-10-19 verdict, C10d ([R] 4.2's recurrence with one change each).</summary>
internal enum SkyEngineFormVariant
{
    /// <summary>Every increment divided once by its magnification, no half-pixel terms.</summary>
    Naive,

    /// <summary>ddu divided by fx only.</summary>
    DduRow,

    /// <summary>ddv divided by fy, not fy squared.</summary>
    DdvFy
}

/// <summary>
///     Test-side references for the Redguard sky, written from the binding verdicts' statements and independent of the
///     production code: RG.EXE's 32-bit band loop (the 2026-10-15 verdict's closed form, [RE] Q3 with [V] C1 and C2, which
///     matched 288 of 288 emulated retail frames), the adaptive rule in exact fractions ([R] 4.1, which matched RG.EXE's
///     frames 141 of 141 at magnification 1, the 2026-10-19 verdict C10a), and the near misses of C10d. Fractions keep every
///     value exact; only the per-pixel division runs in 64-bit integers when it fits.
/// </summary>
internal static class RedguardSkyReference
{
    /// <summary>The constants of a state ([RE] Q3 in the design's form; "/" truncates toward zero, "&gt;&gt;" is sar).</summary>
    public static SkyConstants Constants(SkyState state, int size)
    {
        unchecked
        {
            var m = size - 1;
            int ws = state.ScreenWidth, hs = state.ScreenHeight, scale = state.Scale;
            var w = 2 * ((ws / 2 * scale) >> 8);
            var h = 2 * ((hs / 2 * scale) >> 8);
            var p = ws == 640 ? ((-state.Pitch & 2047) >> 1) & m : ((state.Pitch & 2047) / 2) & m;
            var c = 0;
            if (state.SkyMove == 1)
            {
                c = ws == 640 ? (int)(state.Frame & (uint)m) : (int)((state.Frame >> 1) & (uint)m);
            }

            var dv = 524288 / (8 * scale);
            var ddv = 4096 * state.YRotate / (16 * scale);
            var ddu = 512 * state.XRotate / (2 * scale);
            var du = 256 + (hs - h) / 2 * ddu;
            var uc = 256 * (state.Yaw & 2047);
            if (ws == 640)
            {
                du >>= 1;
                dv >>= 1;
                ddv >>= 1;
                uc >>= 1;
                ddu >>= 1;
            }
            else if (hs == 400)
            {
                dv >>= 1;
                ddv >>= 1;
            }

            return new SkyConstants(w, h, 256 * (p + c), dv, ddv, du, ddu, uc, 16384 / (h / 2), m);
        }
    }

    /// <summary>
    ///     RG.EXE's band 0xA2571 / 0xA2293 as the 2026-10-15 verdict states it, in 32-bit registers: per row V += dv,
    ///     dv += ddv, du += ddu; s = acc &gt;&gt; 8; u = Uc - ((W du) &gt;&gt; 1); per pixel u += du before the fetch; then
    ///     acc = max(0, acc - step); the next R rows are the background. Returns the W x H view.
    /// </summary>
    public static byte[] Engine(SkyState state, SkyImage image)
    {
        var k = Constants(state, image.Size);
        var frame = new byte[k.W * k.H];
        unchecked
        {
            int v = k.V0, dv = k.Dv0, du = k.Du0, acc = 16128;
            for (var row = 0; row < k.R; row++)
            {
                v += dv;
                dv += k.Ddv;
                du += k.Ddu;
                var s = acc >> 8;
                var textureRow = (v >> 8) & k.Mask;
                var u = k.Uc - ((k.W * du) >> 1);
                for (var x = 0; x < k.W; x++)
                {
                    u += du;
                    frame[row * k.W + x] = image.Pixel(s, textureRow, (u >> 8) & k.Mask);
                }

                acc = Math.Max(0, acc - k.Step);
            }
        }

        frame.AsSpan(k.R * k.W).Fill(state.Background);
        return frame;
    }

    /// <summary>The rational rule (or one of its variants) at the given viewport rows and columns, row major.</summary>
    public static byte[] Rule(SkyConstants k, SkyImage image, byte background, SkyView view, SkyRuleVariant variant,
        int[] rows, int[] columns)
    {
        var output = new byte[rows.Length * columns.Length];
        Fraction half = Fraction.Of(1, 2), fx = view.Fx, fy = view.Fy;
        var viewportRows = 0;
        for (var j = 0; j < view.Height; j++)
        {
            if ((Fraction.Of(2L * j + 1, 2) / fy).IsBelow(k.R))
            {
                viewportRows++;
            }
        }

        for (var i = 0; i < rows.Length; i++)
        {
            var kp = rows[i];
            Fraction y;
            Fraction acc;
            bool band;
            if (variant == SkyRuleVariant.Edge)
            {
                y = Fraction.Of(kp + 1L, 1) / fy;
                band = !((Fraction)k.R).IsBelow(y);
                acc = (Fraction)16128 - (y - 1) * k.Step;
            }
            else
            {
                var q = variant == SkyRuleVariant.NoPhase ? Fraction.Of(kp, 1) / fy : Fraction.Of(2L * kp + 1, 2) / fy;
                band = q.IsBelow(k.R);
                y = q + half;
                acc = (Fraction)16128 - (q - half) * k.Step;
            }

            var target = output.AsSpan(i * columns.Length, columns.Length);
            if (!band)
            {
                target.Fill(background);
                continue;
            }

            if (variant == SkyRuleVariant.HazeViewport)
            {
                acc = (Fraction)16128 - Fraction.Of(kp * (16384L / viewportRows), 1);
            }

            var v = (Fraction)k.V0 + y * k.Dv0 + (Fraction)k.Ddv * y * (y - 1) / 2;
            var du = (Fraction)k.Du0 + y * k.Ddu;
            Fraction a = variant switch
            {
                SkyRuleVariant.Edge => ((Fraction)1 - Fraction.Of(view.Width, 2)) / fx,
                SkyRuleVariant.NoPhase => Fraction.Of(-view.Width, 2) / fx + half,
                _ => (half - Fraction.Of(view.Width, 2)) / fx + half
            };
            Pixels(k, image, HazeRow(acc), TextureRow(v, k.Mask), a * du, du / fx, columns, target);
        }

        return output;
    }

    /// <summary>One engine-form near miss at the given viewport rows and columns, row major.</summary>
    public static byte[] EngineForm(SkyConstants k, SkyImage image, byte background, SkyView view,
        SkyEngineFormVariant variant, int[] rows, int[] columns)
    {
        Fraction fx = view.Fx, fy = view.Fy, one = 1;
        var viewportRows = 0;
        for (var j = 0; j < view.Height; j++)
        {
            if ((Fraction.Of(2L * j + 1, 2) / fy).IsBelow(k.R))
            {
                viewportRows++;
            }
        }

        Fraction start, dv0, ddv, du0, ddu, acc0, phase;
        if (variant == SkyEngineFormVariant.Naive)
        {
            start = k.V0;
            dv0 = (Fraction)k.Dv0 / fy;
            ddv = (Fraction)k.Ddv / fy;
            du0 = (Fraction)k.Du0 / fx;
            ddu = (Fraction)k.Ddu / fx;
            acc0 = 16128;
            phase = Fraction.Of(view.Width, 2);
        }
        else
        {
            start = (Fraction)k.V0 + (Fraction)k.Dv0 * (fy - one) / (fy * 2) -
                    (Fraction)k.Ddv * (fy * fy - one) / (fy * fy * 8);
            dv0 = (Fraction)k.Dv0 / fy;
            ddv = variant == SkyEngineFormVariant.DdvFy ? (Fraction)k.Ddv / fy : (Fraction)k.Ddv / (fy * fy);
            du0 = ((Fraction)k.Du0 + (Fraction)k.Ddu * (fy - one) / (fy * 2)) / fx;
            ddu = variant == SkyEngineFormVariant.DduRow ? (Fraction)k.Ddu / fx : (Fraction)k.Ddu / (fx * fy);
            acc0 = (Fraction)16128 + (Fraction)k.Step * (fy - one) / (fy * 2);
            phase = (Fraction.Of(view.Width + 1L, 1) - fx) / 2;
        }

        var stepPerRow = (Fraction)k.Step / fy;
        var output = new byte[rows.Length * columns.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var kp = rows[i];
            var target = output.AsSpan(i * columns.Length, columns.Length);
            if (kp >= viewportRows)
            {
                target.Fill(background);
                continue;
            }

            var v = start + Fraction.Of(kp + 1L, 1) * dv0 + ddv * Fraction.Of((long)kp * (kp + 1), 2);
            var du = du0 + Fraction.Of(kp + 1L, 1) * ddu;
            var acc = acc0 - Fraction.Of(kp, 1) * stepPerRow;
            Pixels(k, image, HazeRow(acc), TextureRow(v, k.Mask), (one - phase) * du, du, columns, target);
        }

        return output;
    }

    /// <summary>s: 0 for a negative accumulator, else min(63, floor(acc) &gt;&gt; 8).</summary>
    private static int HazeRow(Fraction acc)
    {
        return acc.Sign < 0 ? 0 : (int)BigInteger.Min(63, acc.Floor() >> 8);
    }

    /// <summary>(floor(V) &gt;&gt; 8) &amp; m.</summary>
    private static int TextureRow(Fraction v, int mask)
    {
        return (int)((v.Floor() >> 8) & mask);
    }

    /// <summary>Pixels at the given columns: u = Uc + floor(offset + x step), column (u &gt;&gt; 8) &amp; m.</summary>
    private static void Pixels(SkyConstants k, SkyImage image, int hazeRow, int textureRow, Fraction offset,
        Fraction step, int[] columns, Span<byte> target)
    {
        var denominator = offset.Denominator * step.Denominator / BigInteger.GreatestCommonDivisor(
            offset.Denominator, step.Denominator);
        var a = offset.Numerator * (denominator / offset.Denominator);
        var b = step.Numerator * (denominator / step.Denominator);
        var limit = BigInteger.One << 61;
        var fits = BigInteger.Abs(a) + BigInteger.Abs(b) * (columns.Max() + 1L) < limit && denominator < limit;
        for (var i = 0; i < columns.Length; i++)
        {
            long floor;
            if (fits)
            {
                var numerator = (long)a + (long)b * columns[i];
                var d = (long)denominator;
                floor = numerator / d - (numerator % d < 0 ? 1 : 0);
            }
            else
            {
                floor = (long)new Fraction(a + b * columns[i], denominator).Floor();
            }

            target[i] = image.Pixel(hazeRow, textureRow, (int)(((k.Uc + floor) >> 8) & k.Mask));
        }
    }
}
