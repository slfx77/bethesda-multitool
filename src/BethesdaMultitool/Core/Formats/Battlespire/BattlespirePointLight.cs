using System.Globalization;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     One BS6 <c>LITD</c> light as GAME.EXE registers it: a type-0 point light (docs/formats/battlespire-bsi-lighting-20261008.md
///     section 8), in BS6 units at its <c>POSI</c> (RE-27), with the record values the light creator stores.
/// </summary>
/// <remarks>
///     <para>
///         Read (the creator <c>sub_72c1c</c>, 49-byte records, read 0x72E2F; verifier v04 50 of 50): an intensity of 0 or
///         less is rejected, I is clamped to 1,024 and r to 16..1,024, I' = f32(I x 2 x 256), r^2 = f32(r x r) and
///         slope = I' / r^2. GAME.EXE runs under the control word 0x0C7F (round toward zero), so that divide truncates:
///         <see cref="Slope" /> is the largest float32 not above I' / r^2. I' and r^2 are exact for every integer input.
///     </para>
///     <para>
///         Assumed, as the lighting doc marks them unverified: the LITD creator (<c>sub_3d724</c>, 0x3DAE8..0x3DB13) passes
///         <c>obj+0x15</c> as I and <c>(obj+0x21 x (256 - (noise &gt;&gt; 4))) &gt;&gt; 8</c> as r, and those object fields
///         hold the LITD's <c>BRIT</c> and <c>RADI</c>; the flicker noise (<c>sub_55858</c>, 241..256 / 256, its tables
///         filled at run time) is taken at its 256 / 256 end, so r = RADI. A <c>BRIT</c> of 0 or less is rejected as the
///         creator rejects I &lt;= 0 (GAME.EXE loads the field zero-extended, so a negative <c>BRIT</c> would reach it as a
///         large positive value and clamp to 1,024 instead; no retail light has one: <c>BRIT</c> runs 11..1,023).
///     </para>
/// </remarks>
internal sealed class BattlespirePointLight
{
    /// <summary>The largest intensity the creator keeps.</summary>
    public const int MaximumIntensity = 1024;

    /// <summary>The smallest radius the creator keeps.</summary>
    public const int MinimumRadius = 16;

    /// <summary>The largest radius the creator keeps.</summary>
    public const int MaximumRadius = 1024;

    /// <summary>I' per unit of intensity: the creator's constants 2.0 (dat_d7c28) and 256.0 (dat_d7c2c).</summary>
    public const float IntensityScale = 512f;

    /// <summary>The rule a LITD light is built by.</summary>
    public const string RuleId = "bmt.battlespire.light.litd-point/1";

    /// <summary>The rule, in words.</summary>
    public const string Rule =
        "every LITD of the level's first LITS group is a type-0 point light at its POSI (BS6 units, RE-27): " +
        "I' = f32(min(BRIT, 1,024) x 512), BRIT <= 0 rejected; r = clamp(RADI, 16, 1,024); r^2 = r x r; " +
        "slope = I' / r^2 truncated toward zero (sub_72c1c under control word 0x0C7F)";

    /// <summary>What the light rule assumes.</summary>
    public const string Assumptions =
        "Assumed: that the LITD creator's obj+0x15 and obj+0x21 hold BRIT and RADI (lighting doc section 8, not verified); " +
        "no flicker (the 256 / 256 end of GAME.EXE's 241..256 / 256 range, whose noise tables fill at run time); every " +
        "LITD light lit at once, in LITD record order (GAME.EXE builds its light list each frame as its walk reaches each " +
        "light, drops a light farther from the camera than its view distance and caps the list at a count set at run " +
        "time; a static view has no camera, and the walk's order over a whole level is not traced)";

    private BattlespirePointLight(int record, Vector3 position, int brightness, int rawRadius, float intensity,
        float radius)
    {
        Record = record;
        Position = position;
        Brightness = brightness;
        RawRadius = rawRadius;
        Intensity = intensity;
        Radius = radius;
        RadiusSquared = radius * radius;
        Slope = TruncatedQuotient(intensity, RadiusSquared);
    }

    /// <summary>The light's ordinal among the LITD records of the level's first LITS group, 0-based.</summary>
    public int Record { get; }

    /// <summary>The light's position, its <c>POSI</c> in BS6 units.</summary>
    public Vector3 Position { get; }

    /// <summary>The LITD's <c>BRIT</c> as stored.</summary>
    public int Brightness { get; }

    /// <summary>The LITD's <c>RADI</c> as stored.</summary>
    public int RawRadius { get; }

    /// <summary>I', the light at its centre in 1/512-row units: min(BRIT, 1,024) x 512.</summary>
    public float Intensity { get; }

    /// <summary>r, clamp(RADI, 16, 1,024), in BS6 units.</summary>
    public float Radius { get; }

    /// <summary>r^2.</summary>
    public float RadiusSquared { get; }

    /// <summary>I' / r^2, truncated toward zero to float32.</summary>
    public float Slope { get; }

    /// <summary>The light a LITD record makes, or null when the creator rejects it (BRIT of 0 or less).</summary>
    /// <param name="record">The LITD's ordinal in the level's first LITS group.</param>
    /// <param name="light">The parsed LITD.</param>
    /// <returns>The light, or null.</returns>
    public static BattlespirePointLight? FromLitd(int record, Bs6Light light)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(record);
        if (light.Brightness <= 0)
        {
            return null;
        }

        var intensity = Math.Min(light.Brightness, MaximumIntensity) * IntensityScale;
        var radius = (float)Math.Clamp(light.Radius, MinimumRadius, MaximumRadius);
        return new BattlespirePointLight(record,
            new Vector3(light.Position.X, light.Position.Y, light.Position.Z), light.Brightness, light.Radius,
            intensity, radius);
    }

    /// <summary>
    ///     The largest float32 not above <paramref name="numerator" /> / <paramref name="denominator" />: the x87 divide
    ///     at 24-bit precision rounding toward zero, for non-negative operands.
    /// </summary>
    /// <param name="numerator">The dividend, zero or more.</param>
    /// <param name="denominator">The divisor, more than zero.</param>
    /// <returns>The truncated quotient.</returns>
    public static float TruncatedQuotient(float numerator, float denominator)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(numerator);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator);
        var nearest = numerator / denominator;

        // A float32 times a float32 is exact in double, so this compares the rounded quotient with the true one exactly.
        return (double)nearest * denominator > numerator ? MathF.BitDecrement(nearest) : nearest;
    }

    /// <summary>A one-line description for notes.</summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"LITD {Record} at ({Position.X}, {Position.Y}, {Position.Z}): BRIT {Brightness}, RADI {RawRadius}, I' {Intensity}, r {Radius}");
    }
}
