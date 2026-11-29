using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The climate set an RMB exterior scene draws its climate-dependent textures from (RE-31, read from FALL.EXE 1.07 and
///     the 1.0 CD and independently verified, 2026-10-08): a CLIMATE.PAK value (223 to 232) and a ground variant, which
///     give the ground TEXTURE set the block's ground tiles name records of and the nature TEXTURE set its scenery and its
///     remapped block flats (archives 502 to 504 and 510) take their records from.
/// </summary>
/// <remarks>
///     <para>
///         The tables (<see cref="Evidence" />): for the climate index i = value - 224 (the ocean value 223 read as 228),
///         the ground archive is 100 x byte[0x17CA0A + i] + 2, which is 2, 2, 102, 402, 402, 2, 302, 302, 302 for the values
///         224 to 232, and the nature archive is REGFLAT.BIN record i's i16 at +0, which is 503, 503, 510, 500, 502, 501, 504,
///         504, 508 on the retail file. Winter adds 1 to both; rain adds 2 to the ground archive only
///         (<see cref="DaggerfallRmbGroundVariant" />). The nature table is REGFLAT.BIN's retail content restated here,
///         not read from the install (a stated choice: one table of nine values, measured on the retail file). The digit
///         (byte 0x17CA0A) and class (byte 0x179D74) tables are <see cref="DaggerfallTextureVariants" />', the one place BMT
///         keeps them, since the model texture remap reads the same two tables (B5).
///     </para>
///     <para>
///         The season and the weather are run-time state (FALL.EXE derives winter from the month and a weather byte per
///         climate class), and a block alone states no climate at all, so a reader takes the set as an input and declares a
///         presentation default when none is given: <see cref="Default" />, the value 231 (the letter I, the most common
///         stored climate letter, 6,090 of the 15,251 retail locations) in its dry variant, which draws ground TEXTURE.302
///         and nature TEXTURE.504.
///     </para>
///     <para>
///         A world adapter that shows a moment takes the variant FALL.EXE's sub_88A68 picks for it (<see cref="AtMoment" />,
///         <see cref="MomentRuleId" />): the Daggerfall world source's exteriors and wildernesses draw the owner's default
///         moment (noon of day 363, clear weather: owner decisions O1 and O-W4, 2026-10-26 and 2026-10-27), which is winter
///         for climate classes 1, 3 and 5 (226, 228 and the ocean read as 228, 230 to 232) and dry elsewhere.
///     </para>
/// </remarks>
internal sealed record DaggerfallRmbClimate
{
    /// <summary>The CLIMATE.PAK value FALL.EXE reads as <see cref="OceanReadAs" />.</summary>
    public const int Ocean = 223;

    /// <summary>The value the ocean is read as (0x2017A).</summary>
    public const int OceanReadAs = 228;

    /// <summary>The smallest climate value a set takes.</summary>
    public const int FirstClimate = 223;

    /// <summary>The largest climate value a set takes.</summary>
    public const int LastClimate = 232;

    /// <summary>The climate of <see cref="Default" />.</summary>
    public const int DefaultClimate = 231;

    /// <summary>The climate rule the tables follow.</summary>
    public const string RuleId = "bmt.daggerfall.rmb.climate/1";

    /// <summary>The evidence of <see cref="RuleId" />.</summary>
    public const string Evidence =
        "read from FALL.EXE 1.07 and the 1.0 CD (RE-31, 2026-10-08, independently verified, V20): sub_88a68 " +
        "(0x88AD0..0x88B87) sets the ground archive [0x1A94CC] to 100 x byte[0x17CA0A + climate index] + 2 (+1 in winter, " +
        "+2 in rain) and the nature archive [0x1A94D0] to REGFLAT.BIN record [climate index]'s i16 at +0 (+1 in winter), " +
        "REGFLAT.BIN loaded by sub_1fe74; climate index = CLIMATE.PAK value - 224, the ocean value 223 read as 228 " +
        "(0x2017A); the 1.0 table (0x16C8DE) is identical; ground 2, 2, 102, 402, 402, 2, 302, 302, 302 and nature (the " +
        "retail REGFLAT.BIN, sha256 181706bd...ddaa) 503, 503, 510, 500, 502, 501, 504, 504, 508 for the values 224 to 232; " +
        "winter when the weather byte of the climate's class is 5 or in a winter month for classes 1, 3 and 5 (classes 0, " +
        "0, 1, 2, 3, 4, 5, 5, 5); otherwise weather 4 is rain";

    /// <summary>The evidence of the CLIMATE.PAK lookup (<see cref="PakCell" />).</summary>
    public const string PakLookupEvidence =
        "read from FALL.EXE (RE-31, sub_866b4 -> sub_2001f, the RLE walk sub_201b8; RE-30's verifier: the lookup " +
        "sub_2010f -> sub_201b8 reads 0-based column (X >> 15) + 1 and row 499 - (Z >> 15) clamped to 1..499, and with it " +
        "a location's stored climate letter agrees with the map on 15,157 of 15,251 locations); FALL.EXE reads it at the " +
        "player object [0x195AA4] (inferred), which inside a location lies in the location's map pixel, so the scene reads " +
        "it at the location's origin (X, Z)";

    /// <summary>The rule of <see cref="VariantAt" /> and <see cref="AtMoment" />.</summary>
    public const string MomentRuleId = "bmt.daggerfall.climate-moment/1";

    /// <summary>The evidence of <see cref="MomentRuleId" />.</summary>
    public const string MomentEvidence =
        "read and emulated from FALL.EXE 1.07 and the 1.0 CD (claim surface-11, verified 2026-10-27; 720 of 720 emulated " +
        "states in both builds): sub_88a68 (0x88B01..0x88B87) takes the class c = 0x179D74[climate] (sub_1fff1), the weather " +
        "w = 0x195E2A[c] & 0x7F and the month (clock mod 518,400) / 43,200, and adds 1 to both sets (winter) when w is 5 or " +
        "when 0x17A288[month] is 0 and c is 1, 3 or 5, else 2 to the ground set (rain) when w is 4; near misses (states of " +
        "720 that agree): winter for every class in a winter month 660, rain moving the nature set too 618";

    /// <summary>The game clock's minutes in a month (30 days).</summary>
    private const uint MinutesPerMonth = 43_200;

    /// <summary>The game clock's minutes in a year (12 months).</summary>
    private const uint MinutesPerYear = 12 * MinutesPerMonth;

    /// <summary>The weather byte of snow, which makes winter in any month.</summary>
    private const int SnowWeather = 5;

    /// <summary>The weather byte of rain.</summary>
    private const int RainWeather = 4;

    private static readonly int[] NatureArchives = [503, 503, 510, 500, 502, 501, 504, 504, 508];

    /// <summary>Creates a validated set.</summary>
    /// <param name="climate">The CLIMATE.PAK value, 223 to 232.</param>
    /// <param name="variant">The ground variant.</param>
    /// <exception cref="ArgumentOutOfRangeException">The value or the variant is out of range.</exception>
    public DaggerfallRmbClimate(int climate, DaggerfallRmbGroundVariant variant)
    {
        if (climate is < FirstClimate or > LastClimate)
        {
            throw new ArgumentOutOfRangeException(nameof(climate), climate, string.Create(CultureInfo.InvariantCulture,
                $"A Daggerfall climate value is {FirstClimate} to {LastClimate}."));
        }

        if (!Enum.IsDefined(variant))
        {
            throw new ArgumentOutOfRangeException(nameof(variant), variant, "Not a ground variant.");
        }

        Climate = climate;
        Variant = variant;
    }

    /// <summary>The presentation default (see the type remarks): 231, dry.</summary>
    public static DaggerfallRmbClimate Default { get; } = new(DefaultClimate, DaggerfallRmbGroundVariant.Dry);

    /// <summary>The CLIMATE.PAK value.</summary>
    public int Climate { get; }

    /// <summary>The ground variant.</summary>
    public DaggerfallRmbGroundVariant Variant { get; }

    /// <summary>Whether this is <see cref="Default" />.</summary>
    public bool IsDefault => Equals(Default);

    /// <summary>The climate index FALL.EXE looks its tables up by: the value - 224, the ocean read as 228.</summary>
    public int ClimateIndex => DaggerfallTextureVariants.ClimateIndex(Climate);

    /// <summary>The climate class (the weather byte's index, and the winter-month rule's key).</summary>
    public int ClimateClass => DaggerfallTextureVariants.ClassOf(Climate);

    /// <summary>The ground TEXTURE set: 100 x the climate's digit + 2, + 1 in winter, + 2 in rain.</summary>
    public int GroundArchive => 100 * DaggerfallTextureVariants.DigitOf(Climate) + 2 + Variant switch
    {
        DaggerfallRmbGroundVariant.Winter => 1,
        DaggerfallRmbGroundVariant.Rain => 2,
        _ => 0
    };

    /// <summary>The nature TEXTURE set: the REGFLAT.BIN value, + 1 in winter.</summary>
    public int NatureArchive => NatureArchives[ClimateIndex] + (Variant == DaggerfallRmbGroundVariant.Winter ? 1 : 0);

    /// <summary>The set's stable token, <c>&lt;value&gt;-&lt;variant&gt;</c> (for example <c>231-dry</c>).</summary>
    public string Token => Climate.ToString(CultureInfo.InvariantCulture) + "-" + VariantToken(Variant);

    /// <summary>The set parsed back from its token.</summary>
    /// <param name="token">A token of <see cref="Token" />'s form.</param>
    /// <param name="climate">The set on success.</param>
    /// <returns>True for a value 223 to 232 and a known variant.</returns>
    public static bool TryParseToken(string token, [NotNullWhen(true)] out DaggerfallRmbClimate? climate)
    {
        ArgumentNullException.ThrowIfNull(token);
        climate = null;
        var dash = token.IndexOf('-', StringComparison.Ordinal);
        if (dash <= 0 || !int.TryParse(token.AsSpan(0, dash), NumberStyles.None, CultureInfo.InvariantCulture,
                out var value) || value is < FirstClimate or > LastClimate)
        {
            return false;
        }

        var name = token[(dash + 1)..];
        foreach (var variant in Enum.GetValues<DaggerfallRmbGroundVariant>())
        {
            if (string.Equals(name, VariantToken(variant), StringComparison.Ordinal))
            {
                climate = new DaggerfallRmbClimate(value, variant);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     The CLIMATE.PAK cell FALL.EXE reads for an engine position (<see cref="PakLookupEvidence" />): the 0-based
    ///     column (X &gt;&gt; 15) + 1 and the row H - 1 - (Z &gt;&gt; 15) of the overlay's own H rows, clamped to the
    ///     overlay (the row to 1..H - 1): on retail's 1,001 x 500 the row 499 - (Z &gt;&gt; 15) clamped to 1..499, as
    ///     before; on the 1996 demos' 29 x 25 the row 24 - (Z &gt;&gt; 15), which puts each of their 27 and 1 locations
    ///     on its own map pixel (measured, DF-DEMO-DETECT; ⚠ Assumed: the demo FALL.EXE's lookup was not read).
    /// </summary>
    /// <param name="pak">The decoded overlay, whose size bounds the cell.</param>
    /// <param name="x">The engine X (a location's header X).</param>
    /// <param name="z">The engine Z (a location's header Z).</param>
    /// <returns>The column and the row of the decoded overlay.</returns>
    public static (int Column, int Row) PakCell(DaggerfallPakFile pak, int x, int z)
    {
        ArgumentNullException.ThrowIfNull(pak);
        var column = Math.Clamp((x >> 15) + 1, 0, pak.Width - 1);
        var row = Math.Clamp(pak.Height - 1 - (z >> 15), Math.Min(1, pak.Height - 1), pak.Height - 1);
        return (column, row);
    }

    /// <summary>The climate set FALL.EXE reads from CLIMATE.PAK at an engine position, or false for a value outside 223..232.</summary>
    /// <param name="pak">The decoded CLIMATE.PAK.</param>
    /// <param name="x">The engine X.</param>
    /// <param name="z">The engine Z.</param>
    /// <param name="variant">The ground variant to pair the value with.</param>
    /// <param name="climate">The set on success.</param>
    /// <param name="value">The value read at the cell.</param>
    /// <returns>True when the value is a climate.</returns>
    public static bool TryFromPak(DaggerfallPakFile pak, int x, int z, DaggerfallRmbGroundVariant variant,
        [NotNullWhen(true)] out DaggerfallRmbClimate? climate, out byte value)
    {
        ArgumentNullException.ThrowIfNull(pak);
        var (column, row) = PakCell(pak, x, z);
        value = pak[column, row];
        climate = value is >= FirstClimate and <= LastClimate ? new DaggerfallRmbClimate(value, variant) : null;
        return climate is not null;
    }

    /// <summary>
    ///     The variant sub_88A68 picks at a moment (see <see cref="MomentEvidence" />): winter when the zone weather (&amp; 0x7F)
    ///     is 5, or in a winter month (season 0 of <see cref="DaggerfallTerrainTables.MonthSeason" />) for climate classes 1,
    ///     3 and 5; else rain when the weather is 4; else dry.
    /// </summary>
    /// <param name="climate">The CLIMATE.PAK value, 223 to 232 (the ocean is read as 228).</param>
    /// <param name="clock">The game clock in minutes.</param>
    /// <param name="zoneWeather">The weather byte of the climate's zone (0x195E2A[class]).</param>
    /// <returns>The variant.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is no climate.</exception>
    public static DaggerfallRmbGroundVariant VariantAt(int climate, uint clock, byte zoneWeather)
    {
        var climateClass = DaggerfallTextureVariants.ClassOf(climate);
        var weather = zoneWeather & 0x7F;
        var month = (int)(clock % MinutesPerYear / MinutesPerMonth);
        if (weather == SnowWeather ||
            (DaggerfallTerrainTables.MonthSeason[month] == 0 && climateClass is 1 or 3 or 5))
        {
            return DaggerfallRmbGroundVariant.Winter;
        }

        return weather == RainWeather ? DaggerfallRmbGroundVariant.Rain : DaggerfallRmbGroundVariant.Dry;
    }

    /// <summary>The set sub_88A68 draws for a climate at a moment (<see cref="VariantAt" />).</summary>
    /// <param name="climate">The CLIMATE.PAK value, 223 to 232.</param>
    /// <param name="clock">The game clock in minutes.</param>
    /// <param name="zoneWeather">The weather byte of the climate's zone.</param>
    /// <returns>The set.</returns>
    public static DaggerfallRmbClimate AtMoment(int climate, uint clock, byte zoneWeather)
    {
        return new DaggerfallRmbClimate(climate, VariantAt(climate, clock, zoneWeather));
    }

    /// <summary>A one-line description: the value, the variant and the two sets.</summary>
    public string Describe()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"climate {Climate}{(Climate == Ocean ? " (read as 228)" : string.Empty)}, {VariantToken(Variant)}: ground TEXTURE.{GroundArchive:D3}, nature TEXTURE.{NatureArchive:D3}");
    }

    /// <summary>The lower-case token of a variant.</summary>
    private static string VariantToken(DaggerfallRmbGroundVariant variant)
    {
        return variant switch
        {
            DaggerfallRmbGroundVariant.Winter => "winter",
            DaggerfallRmbGroundVariant.Rain => "rain",
            _ => "dry"
        };
    }
}
