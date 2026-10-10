using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     The light RG.EXE shades one WORLD.INI world's terrain (its "scape") under, read from that world's entry (B6,
///     2026-10-10, docs/formats/redguard-rg-exe-scape-shading-20261010.md): <c>world_ambient[n]</c>, the SHADE row every
///     polygon starts from; <c>world_sun[n] = x, y, z, brightness</c>, the one light the scape is drawn with, in RG.EXE's
///     frame (+X right, +Y down, +Z forward); and <c>world_shade[n]</c>, the number of the 64-row <c>SHADE.nnn</c> table
///     the rows index (<see cref="RedguardShadeTable" />).
/// </summary>
/// <remarks>
///     <para>
///         Read from RG.EXE and confirmed by an independent verifier: the frame setup stores <c>world_ambient &lt;&lt; 8</c>
///         (0xAF8B4..0xAF8BC), RenderMapList adds the <c>world_sun</c> light every frame when its brightness is positive
///         (0xAFAC6..0xAFB20), and the scape's light list keeps only that type-8 light (0x35F74A, the test at 0x35F769),
///         so no point light reaches the terrain. The light is keyed by the WORLD.INI world, not by the WLD: ISLAND.WLD
///         serves worlds 1, 27, 28 and 30 under three different lights.
///     </para>
///     <para>
///         Retail (29 worlds, measured): every world declares all three keys; ambient 7 to 36; brightness 6 to 36; the sun
///         is (-63000, 30000, -10000) on 25 worlds, (-63000, 10000, -10000) on worlds 0, 28 and 30 and (63000, 30000,
///         10000) on world 13. A world missing a key, or with a negative ambient or a SHADE number outside 0 to 999, has no
///         light here: nothing in the retail data says what RG.EXE would draw then.
///     </para>
/// </remarks>
/// <param name="WorldIndex">The world's bracketed WORLD.INI index.</param>
/// <param name="Ambient"><c>world_ambient</c>: the row a polygon starts from (nonnegative).</param>
/// <param name="SunX"><c>world_sun</c> x.</param>
/// <param name="SunY"><c>world_sun</c> y (Y down: a positive y shines downward).</param>
/// <param name="SunZ"><c>world_sun</c> z.</param>
/// <param name="Brightness"><c>world_sun</c>'s fourth value; RG.EXE adds no sun light when it is not positive.</param>
/// <param name="ShadeNumber"><c>world_shade</c>: the number of the SHADE table (0 to 999).</param>
internal sealed record RedguardScapeLight(
    int WorldIndex,
    int Ambient,
    int SunX,
    int SunY,
    int SunZ,
    int Brightness,
    int ShadeNumber)
{
    /// <summary>The WORLD.INI key of the ambient row.</summary>
    public const string AmbientKey = "world_ambient";

    /// <summary>The WORLD.INI key of the sun (x, y, z, brightness).</summary>
    public const string SunKey = "world_sun";

    /// <summary>The WORLD.INI key of the SHADE table's number.</summary>
    public const string ShadeKey = "world_shade";

    /// <summary>The largest SHADE number a three-digit extension can name.</summary>
    public const int MaximumShadeNumber = 999;

    /// <summary>The SHADE table's file name (<see cref="RedguardShadeTable.FileName" />).</summary>
    public string ShadeFileName => RedguardShadeTable.FileName(ShadeNumber);

    /// <summary>A one-line description: the world, its ambient, its sun and its SHADE table.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"WORLD.INI world {WorldIndex}: ambient {Ambient}, sun ({SunX}, {SunY}, {SunZ}) brightness {Brightness}, {ShadeFileName}");
    }

    /// <summary>Reads a world's terrain light from its WORLD.INI entry, or says why it has none.</summary>
    /// <param name="world">The world.</param>
    /// <param name="reason">Why the world has no light, or null.</param>
    /// <returns>The light, or null with <paramref name="reason" />.</returns>
    public static RedguardScapeLight? TryRead(RedguardWorld world, out string? reason)
    {
        ArgumentNullException.ThrowIfNull(world);
        var culture = CultureInfo.InvariantCulture;
        if (!TryValue(world, AmbientKey, out var ambientText, out reason) ||
            !TryValue(world, SunKey, out var sunText, out reason) ||
            !TryValue(world, ShadeKey, out var shadeText, out reason))
        {
            return null;
        }

        if (!int.TryParse(ambientText, NumberStyles.Integer, culture, out var ambient) || ambient < 0)
        {
            reason = string.Create(culture,
                $"WORLD.INI world {world.Index} declares {AmbientKey} '{ambientText}', not a nonnegative row");
            return null;
        }

        if (!TryParseSun(sunText, out var sun))
        {
            reason = string.Create(culture,
                $"WORLD.INI world {world.Index} declares {SunKey} '{sunText}', not four integers (x, y, z, brightness)");
            return null;
        }

        if (!int.TryParse(shadeText, NumberStyles.Integer, culture, out var shade) || shade is < 0 or > MaximumShadeNumber)
        {
            reason = string.Create(culture,
                $"WORLD.INI world {world.Index} declares {ShadeKey} '{shadeText}', not a SHADE number from 0 to {MaximumShadeNumber}");
            return null;
        }

        reason = null;
        return new RedguardScapeLight(world.Index, ambient, sun[0], sun[1], sun[2], sun[3], shade);
    }

    /// <summary>The four comma-separated integers of a <c>world_sun</c> value.</summary>
    private static bool TryParseSun(string text, out int[] sun)
    {
        sun = new int[4];
        var parts = text.Split(',');
        if (parts.Length != sun.Length)
        {
            return false;
        }

        for (var k = 0; k < parts.Length; k++)
        {
            if (!int.TryParse(parts[k].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out sun[k]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TryValue(RedguardWorld world, string key, out string value, out string? reason)
    {
        if (world.Values.TryGetValue(key, out var found) && found.Trim().Length > 0)
        {
            value = found.Trim();
            reason = null;
            return true;
        }

        value = string.Empty;
        reason = string.Create(CultureInfo.InvariantCulture, $"WORLD.INI world {world.Index} declares no {key}");
        return false;
    }
}
