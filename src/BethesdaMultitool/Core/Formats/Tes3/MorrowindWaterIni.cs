using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The <c>Morrowind.ini [Water]</c> values the plain (non-pixel-shader) sea is built from, as
///     <see cref="MorrowindWaterIni" /> reads them.
/// </summary>
/// <param name="SurfaceTileCount">Tiles per side of the sea (0x51bb30: default 8, 0 read as 1).</param>
/// <param name="TileTextureDivisor">The integer the engine reads (0x51bb30: default 2, 0 read as 1; "4.75" reads as 4).</param>
/// <param name="SurfaceFps">Frames a second of the water animation (0x51bb30: default 15).</param>
/// <param name="SurfaceTexture">
///     The frame name (frames are <c>%s00.TGA</c> then <c>%s%02d.TGA</c>, 0x7b136c and 0x7b11bc). Null when the key
///     is absent or empty: the engine then uses its own string at 0x7b10cc, which is not read.
/// </param>
/// <param name="SurfaceFrameCount">
///     Frames in the animation (0x51bb30 at 0x51bc8e, through sscanf). Null when the key is absent: the field's default
///     is not read.
/// </param>
/// <param name="WorldAlpha">The sea's alpha in the 3D world (written to the material by 0x421100).</param>
/// <param name="MapAlpha">The sea's alpha while the game renders its own local map (written by 0x420db0).</param>
internal sealed record MorrowindWaterSettings(
    int SurfaceTileCount,
    int TileTextureDivisor,
    int SurfaceFps,
    string? SurfaceTexture,
    int? SurfaceFrameCount,
    float WorldAlpha,
    float MapAlpha);

/// <summary>
///     Reads <c>Morrowind.ini [Water]</c> as Morrowind.exe reads it. Source: 0x51bb30
///     (<c>morrowind-land-re/water/0051bb30-water-init-system-select.c</c>) reads SurfaceFPS, SurfaceTileCount and
///     TileTextureDivisor with GetPrivateProfileIntA, SurfaceTexture and SurfaceFrameCount with
///     GetPrivateProfileStringA; 0x41da30 reads Map Alpha and World Alpha into the globals 0x777740 and 0x777744
///     (water/NOTES.md 2.5). The ini file is found as <see cref="MorrowindWeatherIni" /> finds it.
/// </summary>
internal static class MorrowindWaterIni
{
    /// <summary>SurfaceTileCount's default, <c>GetPrivateProfileIntA(..., 8, ...)</c> at 0x51bb88.</summary>
    internal const int DefaultSurfaceTileCount = 8;

    /// <summary>TileTextureDivisor's default, <c>GetPrivateProfileIntA(..., 2, ...)</c> at 0x51bbb2.</summary>
    internal const int DefaultTileTextureDivisor = 2;

    /// <summary>SurfaceFPS's default, <c>PUSH 0xf</c> at 0x51bb74.</summary>
    internal const int DefaultSurfaceFps = 15;

    /// <summary>
    ///     World Alpha when the key is absent. The engine's default (0x41da30) is not read; this is the value the
    ///     Steam install's Morrowind.ini ships (map-0.md section 1).
    /// </summary>
    internal const float ShippedWorldAlpha = 0.75f;

    /// <summary>
    ///     Map Alpha when the key is absent. The engine's default (0x41da30) is not read; this is the value the Steam
    ///     install's Morrowind.ini ships (map-0.md section 1).
    /// </summary>
    internal const float ShippedMapAlpha = 0.4f;

    /// <summary>
    ///     The shipped <c>[Water]</c> keys the sea uses, as found in the Steam install's Morrowind.ini (map-0.md
    ///     section 1): the fallback when no ini is found beside the install, as the weather fallback does.
    /// </summary>
    private const string VanillaWaterFallback = """
                                                [Water]
                                                Map Alpha=0.4
                                                World Alpha=0.75
                                                SurfaceTextureSize=128
                                                SurfaceTileCount=10
                                                SurfaceFPS=12
                                                SurfaceTexture=water
                                                SurfaceFrameCount=32
                                                TileTextureDivisor=4.75
                                                """;

    /// <summary>
    ///     The settings of the install that <paramref name="pluginPath" /> belongs to; the shipped values when its
    ///     Morrowind.ini is missing or unreadable.
    /// </summary>
    internal static MorrowindWaterSettings ReadFromInstall(string? pluginPath)
    {
        return ReadFromIniText(MorrowindWeatherIni.TryReadInstallIni(pluginPath) ?? VanillaWaterFallback);
    }

    /// <summary>
    ///     Reads raw ini text. A missing <c>[Water]</c> section or key gives the engine's default, as
    ///     GetPrivateProfileIntA does.
    /// </summary>
    internal static MorrowindWaterSettings ReadFromIniText(string iniText)
    {
        var sections = MorrowindWeatherIni.ParseSections(iniText);
        var water = sections.TryGetValue("Water", out var section)
            ? section
            : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // 0x51bb30: a tile count or divisor of 0 is stored as 1.
        var tileCount = ReadProfileInt(Lookup(water, "SurfaceTileCount"), DefaultSurfaceTileCount);
        var divisor = ReadProfileInt(Lookup(water, "TileTextureDivisor"), DefaultTileTextureDivisor);
        var texture = Lookup(water, "SurfaceTexture");
        return new MorrowindWaterSettings(
            tileCount == 0 ? 1 : tileCount,
            divisor == 0 ? 1 : divisor,
            ReadProfileInt(Lookup(water, "SurfaceFPS"), DefaultSurfaceFps),
            string.IsNullOrEmpty(texture) ? null : texture,
            TryReadLeadingInt(Lookup(water, "SurfaceFrameCount"), out var frames) ? frames : null,
            ReadFloat(Lookup(water, "World Alpha")) ?? ShippedWorldAlpha,
            ReadFloat(Lookup(water, "Map Alpha")) ?? ShippedMapAlpha);
    }

    /// <summary>
    ///     What GetPrivateProfileIntA returns for <paramref name="value" />: <paramref name="defaultValue" /> when
    ///     the key is absent or empty, else the leading signed decimal integer after any leading white space, 0 when
    ///     there is none. So "4.75" reads as 4. This is the Win32 leading-digit rule; it was not tested in-process,
    ///     and the API's 0x/0o/0b base prefixes are not reproduced.
    /// </summary>
    internal static int ReadProfileInt(string? value, int defaultValue)
    {
        if (string.IsNullOrEmpty(value))
        {
            return defaultValue;
        }

        return TryReadLeadingInt(value, out var parsed) ? parsed : 0;
    }

    // The leading signed decimal integer (sscanf "%d" and the Win32 integer read agree on it); false when no digit.
    private static bool TryReadLeadingInt(string? value, out int result)
    {
        result = 0;
        if (value is null)
        {
            return false;
        }

        var i = 0;
        while (i < value.Length && value[i] <= ' ')
        {
            i++;
        }

        var negative = false;
        if (i < value.Length && (value[i] == '+' || value[i] == '-'))
        {
            negative = value[i] == '-';
            i++;
        }

        long total = 0;
        var digits = 0;
        while (i < value.Length && value[i] is >= '0' and <= '9')
        {
            total = Math.Min(total * 10 + (value[i] - '0'), int.MaxValue);
            digits++;
            i++;
        }

        if (digits == 0)
        {
            return false;
        }

        result = (int)(negative ? -total : total);
        return true;
    }

    // How 0x41da30 turns the alpha text into a float is not read; BMT reads it as an invariant float.
    private static float? ReadFloat(string? value)
    {
        return value is not null &&
               float.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var f)
            ? f
            : null;
    }

    // Windows matches ini keys without regard to case; the shared section parser keeps each key as written.
    private static string? Lookup(Dictionary<string, string> section, string key)
    {
        if (section.TryGetValue(key, out var exact))
        {
            return exact;
        }

        foreach (var (name, value) in section)
        {
            if (string.Equals(name, key, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        return null;
    }
}
