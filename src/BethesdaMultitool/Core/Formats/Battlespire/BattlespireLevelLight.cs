using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     The light GAME.EXE gives a Battlespire level's mesh faces and flats when no point light reaches them, and the HTBL
///     row each selects (docs/formats/battlespire-bsi-lighting-20261008.md; GAME.EXE read, emulated and independently
///     verified 2026-10-08).
/// </summary>
/// <remarks>
///     <para>
///         <b>Ambient</b> (section 6). The LEVELS.TXT parser <c>sub_69311</c> stores the 7th token's <c>atoi</c> at record
///         +0x23 (0x69408); <c>sub_1109a</c> loads it with <c>fild</c> and the clamp code 0x6F20D..0x6F247 keeps
///         <b>A = trunc(clamp(ambient, 0, 16128))</b>. Every float-to-integer step truncates (section 3: GAME.EXE installs
///         x87 control word 0x0C7F, round toward zero, and <c>__CHP</c> truncates whatever the control word). Retail: L1
///         1,024 (row 2), L2 and L3 4,000 (row 7), L4 and L6 3,500 (row 6), L5 and L8 31,000 (A 16,128, row 31), the
///         deathmatch levels 2,048 (row 4). The underwater (6,144) and zone (<c>(zone + 0x12) &lt;&lt; 8</c>) overrides are
///         not modelled here.
///     </para>
///     <para>
///         <b>Mesh face</b> (section 7, <c>sub_8d000</c>, emulated 600 of 600). <b>L = min((b &lt;&lt; 8) + A, 0x3F00)</b>,
///         b the plane header byte at +1 (0..63 on all 265,934 retail planes, so 63 &lt;&lt; 8 = 0x3F00 is full light). The
///         lighting doc writes "(plane header byte +1) &lt;&lt; 8": the +1 is the byte's OFFSET in the header, not an
///         addition; the emulation (v04) writes the byte at +1 and checks <c>(b &lt;&lt; 8) + A</c>. Near misses scored
///         there: b &lt;&lt; 9 (196 of 600), no ambient (61), a clamp at 0x3E00 (410). At L = 0x3F00 GAME.EXE registers no
///         point light (variant 0), so a saturated face is exactly full light.
///     </para>
///     <para>
///         <b>FLAT</b> (section 9, <c>sub_8bc56</c>, emulated 1,500 of 1,500 under the retail control word).
///         <b>L = ((instance + 0x48) &lt;&lt; 8) + A</b>, saturating at 0x3F00. The FLAT submit passes 0 for that byte
///         (0x3DBBC; that the zero is the byte reaching +0x48 was not independently traced), so a drawn BS6 flat takes
///         <b>L = min(A, 0x3F00)</b>, one L per sprite.
///     </para>
///     <para>
///         <b>Row</b> (section 5). Texel t draws word t / 2 of HTBL row <c>L &gt;&gt; 9</c>, L clamped to 0..0x3F00
///         (<see cref="BsiLightRamp.RowForLight" />); no Gouraud shading and no dithering.
///     </para>
///     <para>
///         Not part of this type: point lights (the level's LITD lights, the player light and object-carried lights add
///         to L per face, sampled every 8 pixels with up to 5 lights and the 5-light d^2 swap, and per FLAT at its
///         position; the lit world view applies the LITD lights through <see cref="BattlespirePointLighting" />) and haze
///         (a colour remap by depth through HAZE.nnn, which never changes the row).
///     </para>
/// </remarks>
internal sealed class BattlespireLevelLight
{
    /// <summary>The highest level ambient GAME.EXE keeps: 16,128 (0x3F00), the light cap, which alone selects row 31.</summary>
    public const int MaximumAmbient = BsiLightRamp.MaximumLight;

    /// <summary>How far a plane header byte is shifted into a light: 8 bits, so one byte step is half an HTBL row.</summary>
    public const int PlaneByteShift = 8;

    /// <summary>The identity of the rule this type states, as the scene's lighting row and notes name it.</summary>
    public const string RuleId = "bmt.battlespire.light.ambient-face-flat-row/1";

    /// <summary>The rule, as the scene's lighting row and notes state it.</summary>
    public const string Rule =
        "A = trunc(clamp(LEVELS.TXT 7th token by atoi, 0, 16128)); a mesh face of plane header byte b (at +1) draws HTBL " +
        "row min((b << 8) + A, 0x3F00) >> 9 and a drawn flat row min(A, 0x3F00) >> 9 (the FLAT submit passes byte 0); " +
        "texel t is word t / 2 of that row; every float-to-integer step truncates (GAME.EXE sub_69311, sub_6ee1c " +
        "0x6F20D..0x6F247, sub_8d000, sub_8bc56; read, emulated and independently verified 2026-10-08)";

    /// <summary>Creates the light of a level whose ambient is already GAME.EXE's A.</summary>
    /// <param name="ambient">A, in 0..<see cref="MaximumAmbient" /> (use <see cref="AmbientOf" /> on a raw ambient).</param>
    /// <param name="source">Where the ambient came from, for notes (for example the LEVELS.TXT line).</param>
    /// <exception cref="ArgumentOutOfRangeException">The ambient is outside 0..16,128.</exception>
    /// <exception cref="ArgumentException">The source is blank.</exception>
    public BattlespireLevelLight(int ambient, string source)
    {
        CheckAmbient(ambient);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        Ambient = ambient;
        Source = source;
    }

    /// <summary>GAME.EXE's level ambient A, 0..16,128.</summary>
    public int Ambient { get; }

    /// <summary>Where the ambient came from.</summary>
    public string Source { get; }

    /// <summary>The LEVELS.TXT line the ambient was read from, or null.</summary>
    public int? Line { get; init; }

    /// <summary>The ambient as the level table states it (the 7th token's atoi), before the clamp; A when not known.</summary>
    public int RawAmbient { get; init; }

    /// <summary>The row every drawn flat of the level takes: <c>min(A, 0x3F00) &gt;&gt; 9</c>.</summary>
    public int FlatRow => BsiLightRamp.RowForLight(FlatLight(Ambient));

    /// <summary>The row a mesh face of plane header byte <paramref name="planeByte" /> draws at under this level's ambient.</summary>
    /// <param name="planeByte">The plane header byte at +1.</param>
    /// <returns><c>min((b &lt;&lt; 8) + A, 0x3F00) &gt;&gt; 9</c>, 0..31.</returns>
    public int FaceRow(byte planeByte)
    {
        return BsiLightRamp.RowForLight(FaceLight(planeByte, Ambient));
    }

    /// <summary>
    ///     GAME.EXE's level ambient from a raw value: <c>trunc(clamp(ambient, 0, 16128))</c> (lighting doc section 6;
    ///     emulated: 31,000 to 16,128, -5 to 0, 1,234.75 to 1,234, 99.5 to 99).
    /// </summary>
    /// <param name="ambient">The raw ambient (LEVELS.TXT's atoi, or an override).</param>
    /// <returns>A, 0..16,128.</returns>
    /// <exception cref="ArgumentException">The ambient is not a number.</exception>
    public static int AmbientOf(double ambient)
    {
        if (double.IsNaN(ambient))
        {
            throw new ArgumentException("The level ambient is not a number.", nameof(ambient));
        }

        return (int)Math.Truncate(Math.Clamp(ambient, 0d, MaximumAmbient));
    }

    /// <summary>A mesh face's light: <c>min((b &lt;&lt; 8) + A, 0x3F00)</c> (lighting doc section 7).</summary>
    /// <param name="planeByte">The plane header byte at +1.</param>
    /// <param name="ambient">A, in 0..16,128.</param>
    /// <returns>The light in 1/512-row units, 0..0x3F00.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The ambient is outside 0..16,128.</exception>
    public static int FaceLight(byte planeByte, int ambient)
    {
        CheckAmbient(ambient);
        return Math.Min((planeByte << PlaneByteShift) + ambient, BsiLightRamp.MaximumLight);
    }

    /// <summary>A drawn flat's light without point lights: <c>min(A, 0x3F00)</c> (lighting doc section 9).</summary>
    /// <param name="ambient">A, in 0..16,128.</param>
    /// <returns>The light in 1/512-row units, 0..0x3F00.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The ambient is outside 0..16,128.</exception>
    public static int FlatLight(int ambient)
    {
        CheckAmbient(ambient);
        return Math.Min(ambient, BsiLightRamp.MaximumLight);
    }

    /// <summary>
    ///     C <c>atoi</c> of a LEVELS.TXT token, the way <c>sub_69311</c> reads the 7th: leading white space skipped, an
    ///     optional sign, then decimal digits up to the first other character; no digit gives 0. A value beyond the int
    ///     range saturates (Assumed: C leaves it undefined, and no retail token comes near it).
    /// </summary>
    /// <param name="token">The token, or null (0).</param>
    /// <returns>The value.</returns>
    public static int ParseAmbientToken(string? token)
    {
        if (token is null)
        {
            return 0;
        }

        var position = 0;
        while (position < token.Length && token[position] is ' ' or '\t' or '\n' or '\v' or '\f' or '\r')
        {
            position++;
        }

        var negative = false;
        if (position < token.Length && token[position] is '+' or '-')
        {
            negative = token[position] == '-';
            position++;
        }

        long value = 0;
        while (position < token.Length && token[position] is >= '0' and <= '9')
        {
            value = Math.Min(value * 10 + (token[position] - '0'), (long)int.MaxValue + 1);
            position++;
        }

        var signed = negative ? -value : value;
        return (int)Math.Clamp(signed, int.MinValue, int.MaxValue);
    }

    /// <summary>The light of a level from its LEVELS.TXT line: A from the 7th token by atoi, clamped and truncated.</summary>
    /// <param name="line">The 1-based LEVELS.TXT line.</param>
    /// <param name="code">The line's short code (<c>Lv1</c>), for notes.</param>
    /// <param name="ambientToken">The line's 7th token, or null when it has none (A 0).</param>
    /// <returns>The light.</returns>
    public static BattlespireLevelLight FromLevelsTxt(int line, string code, string? ambientToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(line);
        ArgumentNullException.ThrowIfNull(code);
        var raw = ParseAmbientToken(ambientToken);
        var source = string.Create(CultureInfo.InvariantCulture,
            $"LEVELS.TXT line {line} ({code}), 7th token '{ambientToken ?? string.Empty}' = {raw}");
        return new BattlespireLevelLight(AmbientOf(raw), source) { Line = line, RawAmbient = raw };
    }

    /// <summary>A one-line description: the ambient, where it came from and the rows it gives.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"A = {Ambient} ({Source}): where no point light reaches, a face of plane byte b draws HTBL row " +
            $"min((b << 8) + {Ambient}, 0x3F00) >> 9 (row {FaceRow(0)} at b = 0, row 31 from b = {FirstTopRowByte()}) " +
            $"and a drawn flat row {FlatRow}");
    }

    /// <summary>The smallest plane byte whose face draws HTBL row 31 (light 0x3E00 or more) under this ambient.</summary>
    private int FirstTopRowByte()
    {
        var shortfall = ((BsiLightRamp.Rows - 1) << 9) - Ambient;
        return shortfall <= 0 ? 0 : (shortfall + (1 << PlaneByteShift) - 1) >> PlaneByteShift;
    }

    private static void CheckAmbient(int ambient)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ambient);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ambient, MaximumAmbient);
    }
}
