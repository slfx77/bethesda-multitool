using System.Buffers.Text;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Synthesizes WTHR/CLMT-equivalent records for Morrowind from <c>Morrowind.ini</c> — unlike every
///     TES4-era game, Morrowind authors its ENTIRE weather/sky model as INI data (per-weather
///     Sky/Fog/Ambient/Sun colors × Sunrise/Day/Sunset/Night keyframes, fog depths, cloud texture,
///     wind/glare), not as records. Mapping those keyframes onto the NAM0 band model lets the whole
///     existing atmosphere stack — <c>AtmosphereState</c>'s windowed band blend, the weather picker,
///     scene captures, the 2D map lighting — work for Morrowind unchanged. Derivation + TO-CONFIRM
///     items: <c>docs/research/morrowind_atmosphere_water_model.md</c>.
///     <para>
///         Morrowind uses different INI pre/post offsets for each color channel and an independent
///         duration for land-fog depth. Their float-hour windows travel with the synthetic weather.
///     </para>
/// </summary>
internal static class MorrowindWeatherIni
{
    /// <summary>
    ///     Synthetic FormID base for the INI weathers, in the cross-plugin SHARED range
    ///     (<see cref="Tes3FormIdScheme.SharedNamespaceByte" /> high byte — the INI is install-level data,
    ///     not per-plugin). Disjoint from the shared exterior worldspace (0xFF000000).
    /// </summary>
    public const uint WeatherFormIdBase = 0xFF00D000u;

    /// <summary>Synthetic FormID of the one INI-derived climate.</summary>
    public const uint ClimateFormId = 0xFF00DFFFu;

    /// <summary>
    ///     The viewer's exterior weather horizon. Morrowind.exe 0x6B8A55 transforms the fog depth using
    ///     the difference between the far and near clip distances. This viewer scales the original
    ///     range to its weather horizon and uses its classic-unit camera near distance.
    /// </summary>
    private const float FogViewDistance = 98304f;

    /// <summary>
    ///     Vanilla <c>[Weather]</c> schedule + <c>[Weather Clear]</c> (identical in every
    ///     unmodded install; dumped from the Steam Morrowind.ini) — the fallback when no INI is found.
    /// </summary>
    private const string VanillaClearFallback = """
                                                [Weather]
                                                Sunrise Time=6
                                                Sunset Time=18
                                                Sunrise Duration=2
                                                Sunset Duration=2
                                                Sun Pre-Sunset Time=1
                                                [Weather Clear]
                                                Sky Sunrise Color=117,141,164
                                                Sky Day Color=095,135,203
                                                Sky Sunset Color=056,089,129
                                                Sky Night Color=009,010,011
                                                Fog Sunrise Color=255,189,157
                                                Fog Day Color=206,227,255
                                                Fog Sunset Color=255,189,157
                                                Fog Night Color=009,010,011
                                                Ambient Sunrise Color=047,066,096
                                                Ambient Day Color=137,140,160
                                                Ambient Sunset Color=068,075,096
                                                Ambient Night Color=032,035,042
                                                Sun Sunrise Color=242,159,119
                                                Sun Day Color=255,252,238
                                                Sun Sunset Color=255,114,079
                                                Sun Night Color=059,097,176
                                                Sun Disc Sunset Color=255,189,157
                                                Wind Speed=.1
                                                Cloud Speed=1.25
                                                Glare View=1
                                                Cloud Texture=Tx_Sky_Clear.tga
                                                """;

    /// <summary>
    ///     The ten vanilla weather section names, in a fixed order so synthetic FormIDs are
    ///     stable across runs (Snow/Blizzard are Bloodmoon's and may be absent from a base install).
    /// </summary>
    private static readonly string[] WeatherNames =
    [
        "Clear", "Cloudy", "Foggy", "Overcast", "Rain",
        "Thunderstorm", "Ashstorm", "Blight", "Snow", "Blizzard"
    ];

    /// <summary>
    ///     Synthesizes the weather + climate records for the install that
    ///     <paramref name="pluginPath" /> belongs to: <c>Morrowind.ini</c> sits beside the install's
    ///     <c>Data Files</c> directory. Falls back to embedded vanilla-Clear constants when the INI
    ///     is missing/unreadable (the values are identical in every unmodded install).
    /// </summary>
    public static (List<WeatherRecord> Weathers, ClimateRecord Climate) SynthesizeFromInstall(string? pluginPath)
    {
        return SynthesizeFromIniText(TryReadInstallIni(pluginPath) ?? VanillaClearFallback);
    }

    /// <summary>
    ///     The text of the <c>Morrowind.ini</c> beside the install's <c>Data Files</c> directory that
    ///     <paramref name="pluginPath" /> sits in; null when it is missing or unreadable. Shared with
    ///     <see cref="MorrowindWaterIni" />.
    /// </summary>
    internal static string? TryReadInstallIni(string? pluginPath)
    {
        try
        {
            var dataDir = Path.GetDirectoryName(pluginPath);
            if (dataDir is not null)
            {
                var iniPath = Path.GetFullPath(Path.Combine(dataDir, "..", "Morrowind.ini"));
                if (File.Exists(iniPath))
                {
                    return File.ReadAllText(iniPath);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // Unreadable INI: the caller falls back to its vanilla constants.
        }

        return null;
    }

    /// <summary>Synthesizes from raw INI text (separated from the file probe for testability).</summary>
    public static (List<WeatherRecord> Weathers, ClimateRecord Climate) SynthesizeFromIniText(string iniText)
    {
        var sections = ParseSections(iniText);
        var schedule = sections.TryGetValue("Weather", out var sched) ? sched : [];

        var windows = ReadWindows(schedule);
        var weathers = new List<WeatherRecord>();
        for (var i = 0; i < WeatherNames.Length; i++)
        {
            if (sections.TryGetValue($"Weather {WeatherNames[i]}", out var section))
            {
                weathers.Add(BuildWeather(WeatherNames[i], WeatherFormIdBase + (uint)i, section, windows));
            }
        }

        // A degenerate INI (no weather sections at all) still yields the vanilla Clear so the
        // atmosphere always has an authored palette.
        if (weathers.Count == 0 && !ReferenceEquals(iniText, VanillaClearFallback))
        {
            return SynthesizeFromIniText(VanillaClearFallback);
        }

        return (weathers, BuildClimate(windows.Daylight, weathers));
    }

    private sealed record WeatherWindows(MorrowindWeatherWindow Sky, MorrowindWeatherWindow Fog,
        MorrowindWeatherWindow Ambient, MorrowindWeatherWindow Sun, MorrowindWeatherWindow FogDepth,
        MorrowindStarSettings Stars, MorrowindWeatherWindow Daylight);

    private static WeatherWindows ReadWindows(Dictionary<string, string> schedule)
    {
        var rise = Hour("Sunrise Time", 6f);
        var set = Hour("Sunset Time", 18f);
        var riseDuration = Hour("Sunrise Duration", 2f);
        var setDuration = Hour("Sunset Duration", 2f);
        var fogDuration = Hour("Fog Depth Change Speed", 1f);

        return new WeatherWindows(Color("Sky", 0f), Color("Fog", 2f), Color("Ambient", 2f), Color("Sun", 0f),
            new MorrowindWeatherWindow(rise, rise + fogDuration, set, set + fogDuration),
            new MorrowindStarSettings(rise - Hour("Stars Pre-Sunrise Finish", 2f),
                set + Hour("Stars Post-Sunset Start", 1f), Hour("Stars Fading Duration", 2f), 1f),
            new MorrowindWeatherWindow(rise, rise + riseDuration, set, set + setDuration));

        float Hour(string key, float missing) => ReadProfileFloat(schedule, key, missing);

        MorrowindWeatherWindow Color(string channel, float postRiseAndPreSetDefault)
        {
            // 0x43E000, 0x43EF80 and 0x43F5F0 use (start - pre) .. (start + duration + post).
            return new MorrowindWeatherWindow(
                rise - Hour($"{channel} Pre-Sunrise Time", 0f),
                rise + riseDuration + Hour($"{channel} Post-Sunrise Time", postRiseAndPreSetDefault),
                set - Hour($"{channel} Pre-Sunset Time", postRiseAndPreSetDefault),
                set + setDuration + Hour($"{channel} Post-Sunset Time", 0f));
        }
    }

    private static WeatherRecord BuildWeather(string name, uint formId, Dictionary<string, string> s,
        WeatherWindows windows)
    {
        var sky = ReadKeyframes(s, "Sky") with { MorrowindWindow = windows.Sky };
        var fog = ReadKeyframes(s, "Fog") with { MorrowindWindow = windows.Fog };
        var ambient = ReadKeyframes(s, "Ambient") with { MorrowindWindow = windows.Ambient };
        var sun = ReadKeyframes(s, "Sun") with { MorrowindWindow = windows.Sun };

        // The two sun billboards start white, then take their separate sunset colour (0x43FBB4).
        var white = new WeatherRgba(255, 255, 255, 255);
        var discSunset = ReadColor(s, "Sun Disc Sunset Color") ?? white;
        var sunDisc = new WeatherColor(white, white, discSunset, discSunset, white, discSunset);

        // NAM0 category mapping (see WeatherColorType): Morrowind authors ONE sky color (no
        // upper/lower split) → SkyUpper = SkyLower = Sky; the dome's horizon warmth comes from the
        // Horizon band ← Fog (Clear's Fog Sunrise = (255,189,157) IS the warm sunrise glow, exactly
        // what AtmosphereState folds into the dome horizon when the sun is low).
        var colors = new WeatherColor[10];
        colors[(int)WeatherColorType.SkyUpper] = sky;
        colors[(int)WeatherColorType.Fog] = fog;
        colors[(int)WeatherColorType.Unused2] = Solid(default);
        colors[(int)WeatherColorType.Ambient] = ambient;
        colors[(int)WeatherColorType.Sunlight] = sun;
        colors[(int)WeatherColorType.Sun] = sunDisc;
        colors[(int)WeatherColorType.Stars] = Solid(new WeatherRgba(255, 255, 255, 255));
        colors[(int)WeatherColorType.SkyLower] = sky;
        colors[(int)WeatherColorType.Horizon] = fog;
        colors[(int)WeatherColorType.Unused9] = Solid(default);

        // Each stock weather constructor supplies its own missing-key value to both independent reads.
        // Steam Morrowind.exe: Clear at 0x446B55 and 0x446B81, Blizzard at 0x4510F9 and 0x451125.
        var missingDepth = name switch
        {
            "Clear" => 0.75f,
            "Cloudy" => 0.9f,
            "Foggy" => 2.75f,
            "Rain" => 1.5f,
            "Thunderstorm" => 1.75f,
            "Ashstorm" => 3f,
            "Overcast" or "Blight" or "Snow" or "Blizzard" => 2f,
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
        var missingGlare = name switch
        {
            "Clear" => 1f,
            "Cloudy" => 0.85f,
            "Foggy" => 0.30f,
            _ => 0f
        };
        var glare = ReadProfileFloat(s, "Glare View", missingGlare);
        var dayDepth = ReadProfileFloat(s, "Land Fog Day Depth", missingDepth);
        var nightDepth = ReadProfileFloat(s, "Land Fog Night Depth", missingDepth);

        // An archive-relative ENGINE path (textures\<name>), spelled with the engine's backslash on
        // every host: Path.Combine would write textures/... on a Unix host.
        var cloudTexture = s.TryGetValue("Cloud Texture", out var cloud) && !string.IsNullOrWhiteSpace(cloud)
            ? "textures\\" + cloud.Trim()
            : null;

        return new WeatherRecord
        {
            FormId = formId,
            EditorId = name,
            MorrowindFogDepthWindow = windows.FogDepth,
            MorrowindCloudMaximumPercent = ReadProfileFloat(s, "Clouds Maximum Percent", 1f),
            MorrowindStars = windows.Stars with { GlareView = glare },
            MorrowindSunDisc = new MorrowindSunDiscSettings(windows.Daylight, windows.Sun.SunsetBegin, discSunset, glare),
            Colors = colors,
            // Default DX8 multiplier 1: FOGSTART = F - depth * (F - N), FOGEND = F.
            // Depths above one move the start through the camera; the start is signed.
            FogDistances =
            [
                FogStart(dayDepth), FogViewDistance,
                FogStart(nightDepth), FogViewDistance,
                1f, 1f
            ],
            CloudLayerTextures = cloudTexture is null ? [] : [cloudTexture],
            Data = new WeatherData
            {
                // Engine wind scale: weather wind-speed byte / 255 (the SpeedTree wind profile's
                // input). Glare View gates the sun-glare fader per weather.
                WindSpeed = (byte)Math.Clamp((ReadFloat(s, "Wind Speed") ?? 0f) * 255f, 0f, 255f),
                SunGlare = (byte)Math.Clamp(glare * 255f, 0f, 255f)
            }
        };
    }

    private static float FogStart(float depth)
    {
        return FogViewDistance - Math.Max(0f, depth) * (FogViewDistance - CameraState.DefaultNearPlane);
    }

    internal static float ReadProfileFloat(Dictionary<string, string> entries, string key, float missing)
    {
        foreach (var (name, text) in entries)
        {
            if (name.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                // GetPrivateProfileStringA followed by atof; a present nonnumeric value gives zero.
                return Utf8Parser.TryParse(Encoding.UTF8.GetBytes(text.Trim().Trim('"')), out double value, out _)
                    ? (float)value : 0f;
            }
        }

        return missing;
    }

    private static ClimateRecord BuildClimate(MorrowindWeatherWindow daylight, List<WeatherRecord> weathers)
    {
        // CLMT TNAM stores hours × 6 (10-minute units — the decompiled Sky::GetSunriseBegin scale).
        static byte Hours(float h)
        {
            return (byte)Math.Clamp(MathF.Round(h * 6f), 0f, 255f);
        }

        return new ClimateRecord
        {
            FormId = ClimateFormId,
            EditorId = "MorrowindIniClimate",
            // Engine-hardcoded sun assets (strings in Morrowind.exe beside their "Sun texture not
            // found" errors: Textures\tx_sun_05.tga + tx_sun_flash_grey_05.tga); the BSA ships .dds.
            SunTexture = @"textures\tx_sun_05.dds",
            SunGlareTexture = @"textures\tx_sun_flash_grey_05.dds",
            Timing = new ClimateTimingData(
                Hours(daylight.SunriseBegin), Hours(daylight.SunriseEnd),
                Hours(daylight.SunsetBegin), Hours(daylight.SunsetEnd), 0, 0)
            {
                MorrowindDaylight = daylight
            },
            // Clear first + ungated so ResolveClimateDefaultWeather picks it as the default; the
            // rest populate the weather picker.
            WeatherTypes = weathers
                .Select(w => new ClimateWeatherEntry(w.FormId, 100 / Math.Max(weathers.Count, 1), 0))
                .ToList()
        };
    }

    /// <summary>
    ///     Reads a channel's four keyframes (<c>{channel} Sunrise/Day/Sunset/Night Color</c>).
    ///     HighNoon/Midnight are authored = Day/Night so the 6-band blend stays on authored values
    ///     (a zero peak would read as unauthored, which is FNV-specific semantics).
    /// </summary>
    private static WeatherColor ReadKeyframes(Dictionary<string, string> s, string channel)
    {
        var sunrise = ReadColor(s, $"{channel} Sunrise Color") ?? default;
        var day = ReadColor(s, $"{channel} Day Color") ?? default;
        var sunset = ReadColor(s, $"{channel} Sunset Color") ?? default;
        var night = ReadColor(s, $"{channel} Night Color") ?? default;
        return new WeatherColor(sunrise, day, sunset, night, day, night);
    }

    private static WeatherColor Solid(WeatherRgba c)
    {
        return new WeatherColor(c, c, c, c, c, c);
    }

    private static WeatherRgba? ReadColor(Dictionary<string, string> s, string key)
    {
        if (!s.TryGetValue(key, out var value)) return null;
        var parts = value.Split(',');
        if (parts.Length < 3) return null;
        return byte.TryParse(parts[0].Trim(), out var r) &&
               byte.TryParse(parts[1].Trim(), out var g) &&
               byte.TryParse(parts[2].Trim(), out var b)
            ? new WeatherRgba(r, g, b, 255)
            : null;
    }

    private static float? ReadFloat(Dictionary<string, string> s, string key)
    {
        return s.TryGetValue(key, out var value) &&
               float.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var f)
            ? f
            : null;
    }

    /// <summary>Case-insensitive section → (key → value) parse; `;` comments stripped.</summary>
    internal static Dictionary<string, Dictionary<string, string>> ParseSections(string iniText)
    {
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string>? current = null;
        foreach (var raw in iniText.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] == ';') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                current = [];
                sections[line[1..^1]] = current;
                continue;
            }

            var eq = line.IndexOf('=');
            if (current is null || eq <= 0) continue;
            current[line[..eq].Trim()] = line[(eq + 1)..].Trim();
        }

        return sections;
    }
}
