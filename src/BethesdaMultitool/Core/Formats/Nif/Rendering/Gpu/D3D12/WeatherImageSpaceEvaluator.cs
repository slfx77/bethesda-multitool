using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

internal enum WeatherImageSpaceBand
{
    Sunrise,
    Day,
    Sunset,
    Night,
    HighNoon,
    EarlySunrise,
    LateSunrise,
    EarlySunset,
    LateSunset
}

internal readonly record struct WeatherImageSpaceContribution(
    uint WeatherFormId,
    WeatherImageSpaceBand Band,
    uint ModifierFormId,
    float Weight,
    float? TimelineTime);

internal readonly record struct WeatherImageSpaceChannel(float Multiply, float Add);

internal sealed record WeatherImageSpaceEvaluation(
    GpuTonemapSettings Settings,
    IReadOnlyList<WeatherImageSpaceContribution> Contributions,
    IReadOnlyDictionary<ImageSpaceModifierParameter, WeatherImageSpaceChannel> Channels,
    string Telemetry);

/// <summary>
///     CPU reference for the classic Sky::UpdateHDRValues → TESImageSpaceModifier::ApplyWeather path.
///     The recovered manager accumulates absolute multiply/add samples from up to four instances and
///     applies <c>base * sum(weight*multiply) + sum(weight*add)</c>. Midnight is authored by FNV but is
///     not selected by this path.
/// </summary>
internal static class WeatherImageSpaceEvaluator
{
    internal static WeatherImageSpaceEvaluation Evaluate(
        GpuTonemapSettings baseSettings,
        float gameHour,
        AtmosphereState.ClimateTiming timing,
        WeatherRecord? currentWeather,
        WeatherRecord? outgoingWeather,
        float currentWeatherWeight,
        IReadOnlyDictionary<uint, ImageSpaceModifierRecord> modifiersByFormId,
        float? modifierElapsedSeconds = null)
    {
        var currentWeight = outgoingWeather is null ? 1f : Math.Clamp(currentWeatherWeight, 0f, 1f);
        var outgoingWeight = outgoingWeather is null ? 0f : 1f - currentWeight;
        var bands = SelectBands(gameHour, timing);
        var contributions = new List<WeatherImageSpaceContribution>(4);
        AddWeatherContributions(currentWeather, currentWeight, bands, modifiersByFormId,
            modifierElapsedSeconds, contributions);
        AddWeatherContributions(outgoingWeather, outgoingWeight, bands, modifiersByFormId,
            modifierElapsedSeconds, contributions);

        var channels = new Dictionary<ImageSpaceModifierParameter, WeatherImageSpaceChannel>(21);
        for (var parameterIndex = 0; parameterIndex < 21; parameterIndex++)
        {
            var parameter = (ImageSpaceModifierParameter)parameterIndex;
            var multiply = 0f;
            var add = 0f;
            foreach (var contribution in contributions)
            {
                if (contribution.Weight <= 0f) continue;
                if (contribution.ModifierFormId != 0
                    && modifiersByFormId.TryGetValue(contribution.ModifierFormId, out var modifier))
                {
                    var timeline = parameterIndex < modifier.Parameters.Count
                        ? modifier.Parameters[parameterIndex]
                        : null;
                    // The FNV Sky snapshot does not yet recover the separate IMAD elapsed clock.
                    // A genuinely animated curve is neutral instead of being silently fabricated
                    // at t=0. Curves whose authored values are invariant do not depend on that
                    // missing clock, so retain those independently for multiply and add.
                    if (contribution.TimelineTime is { } time)
                    {
                        multiply += contribution.Weight * Sample(
                            timeline?.Multiply, time, 1f);
                        add += contribution.Weight * Sample(
                            timeline?.Add, time, 0f);
                    }
                    else
                    {
                        multiply += contribution.Weight * SampleTimeInvariant(
                            timeline?.Multiply, 1f);
                        add += contribution.Weight * SampleTimeInvariant(
                            timeline?.Add, 0f);
                    }
                }
                else
                {
                    // TESImageSpaceModifier::sDefault supplies the neutral absolute multiply curve.
                    multiply += contribution.Weight;
                }
            }

            // No active weather is also neutral. Contributions normally sum to one, but retain a
            // neutral remainder for malformed transitions rather than darkening every HDR parameter.
            var totalWeight = contributions.Sum(c => c.Weight);
            if (totalWeight < 1f) multiply += 1f - totalWeight;
            channels[parameter] = new WeatherImageSpaceChannel(multiply, add);
        }

        float Apply(ImageSpaceModifierParameter p, float value)
        {
            var c = channels[p];
            return value * c.Multiply + c.Add;
        }

        var settings = baseSettings with
        {
            EyeAdaptSpeed = Apply(ImageSpaceModifierParameter.EyeAdaptSpeed, baseSettings.EyeAdaptSpeed),
            BlurRadius = Apply(ImageSpaceModifierParameter.HdrBlurRadius, baseSettings.BlurRadius),
            EmissiveMult = Apply(ImageSpaceModifierParameter.HdrEmissiveMult, baseSettings.EmissiveMult),
            TargetLum = Apply(ImageSpaceModifierParameter.HdrTargetLum, baseSettings.TargetLum),
            UpperLumClamp = Apply(ImageSpaceModifierParameter.HdrUpperLumClamp,
                baseSettings.UpperLumClamp),
            BrightScale = Apply(ImageSpaceModifierParameter.HdrBrightScale, baseSettings.BrightScale),
            BrightClamp = Apply(ImageSpaceModifierParameter.HdrBrightClamp, baseSettings.BrightClamp),
            SunlightScale = Apply(ImageSpaceModifierParameter.HdrSunlightDimmer,
                baseSettings.SunlightScale),
            // The grass dimmer is a SCENE term, not telemetry: TallGrassShader::SetupGeometryConstants
            // writes it into the grass VS AddlParams.x (c7.x), which GRASS2000/2002 apply as the whole
            // sun-term multiplier (mul oT3.xyz, r1, c7.x).
            GrassScale = Apply(ImageSpaceModifierParameter.HdrGrassDimmer,
                baseSettings.GrassScale),
            Saturation = Apply(ImageSpaceModifierParameter.CinematicSaturation, baseSettings.Saturation),
            ContrastAvgLum = Apply(ImageSpaceModifierParameter.CinematicContrastAvgLum,
                baseSettings.ContrastAvgLum),
            Contrast = Apply(ImageSpaceModifierParameter.CinematicContrast, baseSettings.Contrast),
            Brightness = Apply(ImageSpaceModifierParameter.CinematicBrightness, baseSettings.Brightness)
        };

        settings = ApplyTint(settings, contributions, modifiersByFormId);
        var telemetry = FormatTelemetry(gameHour, contributions, settings, channels);
        return new WeatherImageSpaceEvaluation(settings, contributions, channels, telemetry);
    }

    /// <summary>
    ///     Modern WTHR IMSP references point at IMGS (not IMAD) records. FO4 Sky::UpdateHDRValues (0x140651CF0)
    ///     zeroes an ImageSpaceBaseData and WeightedAdd's (0x14284C6F0, linear on every float) the two selected
    ///     bands x current/outgoing weather, so blend every authored scalar directly and retain each LUT path/weight
    ///     in telemetry. For a game whose <see cref="AtmosphereProfile.ImageSpaceBandsUseColorWindows" /> is set
    ///     (Fallout 4) the band windows run from GetBeginSunriseColors to GetEndSunsetColors, and a band whose IMSP is 0
    ///     or names no held record takes <see cref="AtmosphereProfile.ImageSpaceBandFallbackFormId" />
    ///     (TESWeather::GetImageSpace 0x140658330; FO4-NIGHT C9, C11).
    /// </summary>
    /// <param name="game">The records' game: selects the band windows and the missing-band fallback.</param>
    internal static WeatherImageSpaceEvaluation EvaluateModern(
        GpuTonemapSettings baseSettings,
        float gameHour,
        AtmosphereState.ClimateTiming timing,
        WeatherRecord? currentWeather,
        WeatherRecord? outgoingWeather,
        float currentWeatherWeight,
        IReadOnlyDictionary<uint, ImageSpaceRecord> imageSpacesByFormId,
        BethesdaGame game)
    {
        var profile = AtmosphereProfile.ForGame(game);
        var currentWeight = outgoingWeather is null ? 1f : Math.Clamp(currentWeatherWeight, 0f, 1f);
        var outgoingWeight = outgoingWeather is null ? 0f : 1f - currentWeight;
        var bands = SelectModernBands(gameHour, timing,
            currentWeather?.ImageSpaceModifiers?.HasModernTransitions == true
            || outgoingWeather?.ImageSpaceModifiers?.HasModernTransitions == true,
            game);
        var contributions = new List<WeatherImageSpaceContribution>(4);
        AddModernContributions(currentWeather, currentWeight, bands, profile.ImageSpaceBandFallbackFormId,
            imageSpacesByFormId, contributions);
        AddModernContributions(outgoingWeather, outgoingWeight, bands, profile.ImageSpaceBandFallbackFormId,
            imageSpacesByFormId, contributions);

        var weighted = new List<(GpuTonemapSettings Settings, float Weight, string? Lut)>(contributions.Count);
        foreach (var contribution in contributions)
        {
            var s = baseSettings;
            string? lut = null;
            if (contribution.ModifierFormId != 0
                && imageSpacesByFormId.TryGetValue(contribution.ModifierFormId, out var imgs))
            {
                s = GpuTonemapSettings.ApplyModernImageSpace(s, imgs);
                lut = imgs.LutTexturePath;
                if (game == BethesdaGame.Fallout4)
                {
                    // SA-10 (FO4-NIGHT design review DR-02, review PB-02): an authored SkyScale of 0 (19 of
                    // Fallout4.esm's 292 HNAM IMGS, DefaultImageSpace 0x167 among them) would black out the sky under
                    // BMT's encoded multiplier (owner call 7.2 (a)), which the game's own sky is not. Its consumer
                    // (BSSkyShader::SetupGeometry) is unread, so each such band contribution blends as SkyScale 1,
                    // like the no-record defaults, before the bands are weighted.
                    s = s with { SkyScale = GpuTonemapSettings.SubstituteFallout4ZeroSkyScale(s.SkyScale) };
                }
            }

            weighted.Add((s, contribution.Weight, lut));
        }

        // No contribution: the base settings stand, their color-table blend included (the telemetry names its first
        // slot's table). Otherwise the contributions fill the four slots in the game's order (L6).
        var lutBlend = weighted.Count == 0 ? baseSettings.Fallout4Luts : FillFallout4LutSlots(weighted);
        if (weighted.Count == 0) weighted.Add((baseSettings, 1f, baseSettings.Fallout4Luts?.Path0));
        var settings = BlendModernSettings(baseSettings, weighted, lutBlend);
        var channels = NeutralChannels();
        var telemetry = FormatModernTelemetry(gameHour, contributions, settings, weighted);
        return new WeatherImageSpaceEvaluation(settings, contributions, channels, telemetry);
    }

    /// <summary>Maps all 21 recovered IMAD channels onto the corresponding modern semantic slots.</summary>
    internal static GpuTonemapSettings ApplyModernChannels(
        GpuTonemapSettings settings,
        IReadOnlyDictionary<ImageSpaceModifierParameter, WeatherImageSpaceChannel> channels)
    {
        float Apply(ImageSpaceModifierParameter p, float value)
        {
            return channels.TryGetValue(p, out var c)
                ? value * c.Multiply + c.Add
                : value;
        }

        settings = settings with
        {
            EyeAdaptSpeed = Apply(ImageSpaceModifierParameter.EyeAdaptSpeed, settings.EyeAdaptSpeed),
            BlurRadius = Apply(ImageSpaceModifierParameter.HdrBlurRadius, settings.BlurRadius),
            EmissiveMult = Apply(ImageSpaceModifierParameter.HdrEmissiveMult, settings.EmissiveMult),
            BrightClamp = Apply(ImageSpaceModifierParameter.HdrBrightClamp, settings.BrightClamp),
            BrightScale = Apply(ImageSpaceModifierParameter.HdrBrightScale, settings.BrightScale),
            SunlightScale = Apply(ImageSpaceModifierParameter.HdrSunlightDimmer, settings.SunlightScale),
            GrassScale = Apply(ImageSpaceModifierParameter.HdrGrassDimmer, settings.GrassScale),
            Saturation = Apply(ImageSpaceModifierParameter.CinematicSaturation, settings.Saturation),
            ContrastAvgLum = Apply(ImageSpaceModifierParameter.CinematicContrastAvgLum,
                settings.ContrastAvgLum),
            Contrast = Apply(ImageSpaceModifierParameter.CinematicContrast, settings.Contrast),
            Brightness = Apply(ImageSpaceModifierParameter.CinematicBrightness, settings.Brightness)
        };
        return settings.ModernFamily == ImageSpaceModernFamily.Skyrim
            ? settings with
            {
                ReceiveBloomThreshold = Apply(ImageSpaceModifierParameter.HdrTargetLum,
                    settings.ReceiveBloomThreshold),
                White = Apply(ImageSpaceModifierParameter.HdrUpperLumClamp, settings.White),
                EyeAdaptStrength = Apply(ImageSpaceModifierParameter.HdrLumRampNoTex,
                    settings.EyeAdaptStrength)
            }
            : settings with
            {
                TonemapE = Apply(ImageSpaceModifierParameter.HdrBlurRadius, settings.TonemapE),
                AutoExposureMax = Apply(ImageSpaceModifierParameter.HdrTargetLum,
                    settings.AutoExposureMax),
                AutoExposureMin = Apply(ImageSpaceModifierParameter.HdrUpperLumClamp,
                    settings.AutoExposureMin),
                MiddleGray = Apply(ImageSpaceModifierParameter.HdrLumRampNoTex, settings.MiddleGray)
            };
    }

    private static Dictionary<ImageSpaceModifierParameter, WeatherImageSpaceChannel> NeutralChannels()
    {
        var result = new Dictionary<ImageSpaceModifierParameter, WeatherImageSpaceChannel>(21);
        for (var i = 0; i < 21; i++) result[(ImageSpaceModifierParameter)i] = new WeatherImageSpaceChannel(1f, 0f);
        return result;
    }

    private static void AddModernContributions(
        WeatherRecord? weather, float weatherWeight, IReadOnlyList<BandWeight> bands,
        uint? fallbackFormId, IReadOnlyDictionary<uint, ImageSpaceRecord> imageSpacesByFormId,
        List<WeatherImageSpaceContribution> destination)
    {
        if (weather?.ImageSpaceModifiers is not { } ids || weatherWeight <= 0f) return;
        foreach (var band in bands)
        {
            var id = ResolveModifierId(ids, band.Band);
            // TESWeather::GetImageSpace (0x140658330) reads weather+0xDF8 + 8 idx and falls back to form 0x167
            // (FO4-NIGHT C9); the contribution records the IMGS actually blended.
            if (fallbackFormId is { } defaultId
                && (id == 0 || !imageSpacesByFormId.ContainsKey(id))
                && imageSpacesByFormId.ContainsKey(defaultId))
            {
                id = defaultId;
            }

            destination.Add(new WeatherImageSpaceContribution(weather.FormId, band.Band,
                id, weatherWeight * band.Weight, 0f));
        }
    }

    /// <summary>
    ///     Sky::UpdateHDRValues (0x140652006..0x140652350; FO4-IMGSPACE2 L6) fills the four LUT slots in contribution
    ///     order: the current weather's band A, its band B when weighted, then the outgoing weather's bands. Each slot
    ///     keeps its WeightedAdd weight as computed (no renormalization, no dominant pick); an IMGS without a TX00 (0x167
    ///     among them) or a band with no held IMGS is an empty slot that keeps its weight. Unused slots are empty with
    ///     weight 0.
    ///     <para>
    ///         Two departures from L6, both BMT's contribution list as it was before the slots existed, open for S3 or
    ///         RD-1: (a) a weather with no IMSP subrecord adds no contribution (<c>AddModernContributions</c> returns
    ///         before the 0x167 fallback), where L6 gives its bands 0x167, empty slots whose weights sum to that
    ///         weather's weight, so the four weights then sum below 1; (b) at T = 0 the current weather is skipped (weight 0), so the outgoing
    ///         bands take slots 0 and 1, where L6 keeps the current band A in slot 0 with weight 0 (only the summation
    ///         order differs).
    ///     </para>
    /// </summary>
    private static Fallout4LutBlend FillFallout4LutSlots(
        IReadOnlyList<(GpuTonemapSettings Settings, float Weight, string? Lut)> sources)
    {
        string? PathAt(int slot)
        {
            return slot < sources.Count && sources[slot].Lut is { Length: > 0 } path ? path : null;
        }

        float WeightAt(int slot)
        {
            return slot < sources.Count ? sources[slot].Weight : 0f;
        }

        return new Fallout4LutBlend(
            PathAt(0), WeightAt(0),
            PathAt(1), WeightAt(1),
            PathAt(2), WeightAt(2),
            PathAt(3), WeightAt(3));
    }

    private static GpuTonemapSettings BlendModernSettings(
        GpuTonemapSettings template,
        IReadOnlyList<(GpuTonemapSettings Settings, float Weight, string? Lut)> sources,
        Fallout4LutBlend? lutBlend)
    {
        float W(Func<GpuTonemapSettings, float> select)
        {
            return sources.Sum(s => select(s.Settings) * s.Weight);
        }

        return template with
        {
            EyeAdaptSpeed = W(static s => s.EyeAdaptSpeed),
            BlurRadius = W(static s => s.BlurRadius),
            BrightClamp = W(static s => s.BrightClamp),
            BrightScale = W(static s => s.BrightScale),
            TonemapE = W(static s => s.TonemapE),
            AutoExposureMin = W(static s => s.AutoExposureMin),
            AutoExposureMax = W(static s => s.AutoExposureMax),
            MiddleGray = W(static s => s.MiddleGray),
            White = W(static s => s.White),
            EyeAdaptStrength = W(static s => s.EyeAdaptStrength),
            ReceiveBloomThreshold = W(static s => s.ReceiveBloomThreshold),
            SunlightScale = W(static s => s.SunlightScale),
            GrassScale = W(static s => s.GrassScale),
            SkyScale = W(static s => s.SkyScale),
            Saturation = W(static s => s.Saturation),
            Brightness = W(static s => s.Brightness),
            Contrast = W(static s => s.Contrast),
            ContrastAvgLum = W(static s => s.ContrastAvgLum),
            TintAmount = W(static s => s.TintAmount),
            TintR = W(static s => s.TintR),
            TintG = W(static s => s.TintG),
            TintB = W(static s => s.TintB),
            Fallout4Luts = lutBlend,
            // The blended Oldrim IMGS values feed its recovered blur route. Special Edition and
            // FO4/FO76 remain unverified, so the latter family stays neutral here (Fallout 4's EngineFallout4
            // stage draws no bloom: FO4-NIGHT SA-3).
            BloomEnabled = template.ModernFamily == ImageSpaceModernFamily.Skyrim
        };
    }

    private static IReadOnlyList<BandWeight> SelectModernBands(
        float gameHour, AtmosphereState.ClimateTiming timing, bool eightBands, BethesdaGame game)
    {
        var hour = gameHour % 24f;
        if (hour < 0f) hour += 24f;
        var srB = timing.SunriseBeginHour;
        var srE = Math.Max(srB, timing.SunriseEndHour);
        var ssB = Math.Max(srE, timing.SunsetBeginHour);
        var ssE = Math.Max(ssB, timing.SunsetEndHour);
        if (AtmosphereProfile.ForGame(game).ImageSpaceBandsUseColorWindows)
        {
            // Sky::UpdateHDRValues takes the outer window ends from GetBeginSunriseColors and GetEndSunsetColors
            // (Fallout4.exe 0x140651CF0; FO4-NIGHT C9, C11): max(srB - ext, 0) and min(ssE + ext, 23.99), ext the
            // load order's fDaytimeColorExtension (Fallout4.esm 2.0; that the GMST replaces the exe's 0.5 is
            // Inferred, SA-14).
            (srB, ssE) = AtmosphereState.ExtendWeatherColorWindow(game, timing, srB, ssE);
        }

        if (!eightBands)
        {
            // Modern four-band WTHR records have no FNV HighNoon slot. Interpolate through the
            // authored Night/Sunrise/Day and Day/Sunset/Night triplets without inventing one.
            if (hour < srB || hour >= ssE)
                return [new BandWeight(WeatherImageSpaceBand.Night, 1f)];
            if (hour < srE && srE > srB)
            {
                var midpoint = (srB + srE) * 0.5f;
                if (hour <= midpoint)
                {
                    var risingWeight = (hour - srB) / Math.Max(midpoint - srB, float.Epsilon);
                    return Pair(WeatherImageSpaceBand.Sunrise, risingWeight, WeatherImageSpaceBand.Night);
                }

                var fallingWeight = (srE - hour) / Math.Max(srE - midpoint, float.Epsilon);
                return Pair(WeatherImageSpaceBand.Sunrise, fallingWeight, WeatherImageSpaceBand.Day);
            }

            if (hour < ssB) return [new BandWeight(WeatherImageSpaceBand.Day, 1f)];
            if (ssE > ssB)
            {
                var midpoint = (ssB + ssE) * 0.5f;
                if (hour <= midpoint)
                {
                    var risingWeight = (hour - ssB) / Math.Max(midpoint - ssB, float.Epsilon);
                    return Pair(WeatherImageSpaceBand.Sunset, risingWeight, WeatherImageSpaceBand.Day);
                }

                var fallingWeight = (ssE - hour) / Math.Max(ssE - midpoint, float.Epsilon);
                return Pair(WeatherImageSpaceBand.Sunset, fallingWeight, WeatherImageSpaceBand.Night);
            }

            return [new BandWeight(WeatherImageSpaceBand.Night, 1f)];
        }

        if (hour < srB || hour >= ssE) return [new BandWeight(WeatherImageSpaceBand.Night, 1f)];
        if (hour < srE && srE > srB)
        {
            return SelectFive([
                WeatherImageSpaceBand.Night, WeatherImageSpaceBand.EarlySunrise,
                WeatherImageSpaceBand.Sunrise, WeatherImageSpaceBand.LateSunrise,
                WeatherImageSpaceBand.Day
            ], (hour - srB) / (srE - srB));
        }

        if (hour < ssB) return [new BandWeight(WeatherImageSpaceBand.Day, 1f)];
        if (ssE > ssB)
        {
            return SelectFive([
                WeatherImageSpaceBand.Day, WeatherImageSpaceBand.EarlySunset,
                WeatherImageSpaceBand.Sunset, WeatherImageSpaceBand.LateSunset,
                WeatherImageSpaceBand.Night
            ], (hour - ssB) / (ssE - ssB));
        }

        return [new BandWeight(WeatherImageSpaceBand.Night, 1f)];
    }

    private static IReadOnlyList<BandWeight> SelectFive(WeatherImageSpaceBand[] values, float t)
    {
        var x = Math.Clamp(t, 0f, 1f) * 4f;
        var first = Math.Min((int)MathF.Floor(x), 3);
        var nextWeight = x - first;
        return Pair(values[first + 1], nextWeight, values[first]);
    }

    private static void AddWeatherContributions(
        WeatherRecord? weather,
        float weatherWeight,
        IReadOnlyList<BandWeight> bands,
        IReadOnlyDictionary<uint, ImageSpaceModifierRecord> modifiersByFormId,
        float? modifierElapsedSeconds,
        List<WeatherImageSpaceContribution> destination)
    {
        if (weather is null || weatherWeight <= 0f) return;
        foreach (var band in bands)
        {
            var id = ResolveModifierId(weather.ImageSpaceModifiers, band.Band);
            float? normalizedTime = 0f;
            if (id != 0 && modifiersByFormId.TryGetValue(id, out var modifier)
                        && modifier.Data is { IsAnimatable: true, Duration: > 0f } data)
            {
                normalizedTime = modifierElapsedSeconds is { } elapsed
                    ? Math.Clamp(elapsed / data.Duration, 0f, 1f)
                    : null;
            }

            destination.Add(new WeatherImageSpaceContribution(
                weather.FormId, band.Band, id, weatherWeight * band.Weight, normalizedTime));
        }
    }

    private static uint ResolveModifierId(WeatherTimeBands<uint>? bands, WeatherImageSpaceBand band)
    {
        if (bands is null) return 0;
        return band switch
        {
            WeatherImageSpaceBand.Sunrise => bands.Sunrise,
            WeatherImageSpaceBand.Day => bands.Day,
            WeatherImageSpaceBand.Sunset => bands.Sunset,
            WeatherImageSpaceBand.Night => bands.Night,
            WeatherImageSpaceBand.HighNoon => bands.HighNoon ?? bands.Day,
            WeatherImageSpaceBand.EarlySunrise => bands.EarlySunrise ?? bands.Sunrise,
            WeatherImageSpaceBand.LateSunrise => bands.LateSunrise ?? bands.Sunrise,
            WeatherImageSpaceBand.EarlySunset => bands.EarlySunset ?? bands.Sunset,
            WeatherImageSpaceBand.LateSunset => bands.LateSunset ?? bands.Sunset,
            _ => 0
        };
    }

    private static IReadOnlyList<BandWeight> SelectBands(float gameHour, AtmosphereState.ClimateTiming timing)
    {
        var hour = gameHour % 24f;
        if (hour < 0f) hour += 24f;
        var sunriseBegin = timing.SunriseBeginHour;
        var sunriseEnd = Math.Max(sunriseBegin, timing.SunriseEndHour);
        var sunsetBegin = Math.Max(sunriseEnd, timing.SunsetBeginHour);
        var sunsetEnd = Math.Max(sunsetBegin, timing.SunsetEndHour);
        var highNoon = 12f;

        if (hour >= sunriseBegin && hour <= sunriseEnd && sunriseEnd > sunriseBegin)
        {
            var midpoint = (sunriseBegin + sunriseEnd) * 0.5f;
            if (hour <= midpoint)
            {
                var sunrise = (hour - sunriseBegin) / Math.Max(midpoint - sunriseBegin, float.Epsilon);
                return Pair(WeatherImageSpaceBand.Sunrise, sunrise, WeatherImageSpaceBand.Night);
            }
            else
            {
                var sunrise = (sunriseEnd - hour) / Math.Max(sunriseEnd - midpoint, float.Epsilon);
                return Pair(WeatherImageSpaceBand.Sunrise, sunrise, WeatherImageSpaceBand.Day);
            }
        }

        if (hour >= sunriseEnd && hour <= highNoon && highNoon > sunriseEnd)
        {
            // Sky::UpdateHDRValues deliberately uses the inverse endpoint identity from
            // Sky::FillColorBlend here: HighNoon is the daylight shoulder and Day reaches
            // full weight at noon.
            var dayWeight = (hour - sunriseEnd) / (highNoon - sunriseEnd);
            return Pair(WeatherImageSpaceBand.Day, dayWeight, WeatherImageSpaceBand.HighNoon);
        }

        if (hour >= highNoon && hour < sunsetBegin && sunsetBegin > highNoon)
        {
            var highNoonWeight = (hour - highNoon) / (sunsetBegin - highNoon);
            return Pair(WeatherImageSpaceBand.HighNoon, highNoonWeight, WeatherImageSpaceBand.Day);
        }

        if (hour >= sunsetBegin && hour <= sunsetEnd && sunsetEnd > sunsetBegin)
        {
            var midpoint = (sunsetBegin + sunsetEnd) * 0.5f;
            if (hour <= midpoint)
            {
                var sunset = (hour - sunsetBegin) / Math.Max(midpoint - sunsetBegin, float.Epsilon);
                return Pair(WeatherImageSpaceBand.Sunset, sunset, WeatherImageSpaceBand.Day);
            }
            else
            {
                var sunset = (sunsetEnd - hour) / Math.Max(sunsetEnd - midpoint, float.Epsilon);
                return Pair(WeatherImageSpaceBand.Sunset, sunset, WeatherImageSpaceBand.Night);
            }
        }

        return [new BandWeight(WeatherImageSpaceBand.Night, 1f)];
    }

    private static IReadOnlyList<BandWeight> Pair(
        WeatherImageSpaceBand primary, float primaryWeight, WeatherImageSpaceBand secondary)
    {
        primaryWeight = Math.Clamp(primaryWeight, 0f, 1f);
        if (primaryWeight <= 0f) return [new BandWeight(secondary, 1f)];
        if (primaryWeight >= 1f) return [new BandWeight(primary, 1f)];
        return [new BandWeight(primary, primaryWeight), new BandWeight(secondary, 1f - primaryWeight)];
    }

    internal static float Sample(
        IReadOnlyList<ImageSpaceModifierFloatKey>? keys, float time, float neutral)
    {
        if (keys is null || keys.Count == 0) return neutral;
        if (keys.Count == 1 || time <= keys[0].Time) return keys[0].Value;
        for (var i = 1; i < keys.Count; i++)
        {
            var next = keys[i];
            if (time > next.Time) continue;
            var previous = keys[i - 1];
            var span = next.Time - previous.Time;
            if (span <= 0f) return next.Value;
            var t = (time - previous.Time) / span;
            return previous.Value + (next.Value - previous.Value) * t;
        }

        return keys[^1].Value;
    }

    private static float SampleTimeInvariant(
        IReadOnlyList<ImageSpaceModifierFloatKey>? keys, float neutral)
    {
        if (keys is null || keys.Count == 0) return neutral;
        var value = keys[0].Value;
        for (var i = 1; i < keys.Count; i++)
        {
#pragma warning disable S1244 // exact same-source identity: any authored difference means the curve animates
            if (keys[i].Value != value) return neutral;
#pragma warning restore S1244
        }

        return value;
    }

    private static ImageSpaceModifierColorKey SampleColor(
        IReadOnlyList<ImageSpaceModifierColorKey> keys, float time)
    {
        if (keys.Count == 0) return default;
        if (keys.Count == 1 || time <= keys[0].Time) return keys[0];
        for (var i = 1; i < keys.Count; i++)
        {
            var next = keys[i];
            if (time > next.Time) continue;
            var previous = keys[i - 1];
            var span = next.Time - previous.Time;
            if (span <= 0f) return next;
            var t = (time - previous.Time) / span;
            return new ImageSpaceModifierColorKey(time,
                Lerp(previous.Red, next.Red, t), Lerp(previous.Green, next.Green, t),
                Lerp(previous.Blue, next.Blue, t), Lerp(previous.Alpha, next.Alpha, t));
        }

        return keys[^1];
    }

    private static bool TryGetTimeInvariantColor(
        IReadOnlyList<ImageSpaceModifierColorKey> keys,
        out ImageSpaceModifierColorKey color)
    {
        if (keys.Count == 0)
        {
            color = default;
            return false;
        }

        color = keys[0];
        for (var i = 1; i < keys.Count; i++)
        {
            var next = keys[i];
#pragma warning disable S1244 // exact same-source identity: any authored difference means the curve animates
            if (next.Red != color.Red || next.Green != color.Green
                                      || next.Blue != color.Blue || next.Alpha != color.Alpha)
                return false;
#pragma warning restore S1244
        }

        return true;
    }

    private static GpuTonemapSettings ApplyTint(
        GpuTonemapSettings settings,
        IReadOnlyList<WeatherImageSpaceContribution> contributions,
        IReadOnlyDictionary<uint, ImageSpaceModifierRecord> modifiersByFormId)
    {
        var weatherRed = 0f;
        var weatherGreen = 0f;
        var weatherBlue = 0f;
        var weatherAlpha = 0f;
        foreach (var contribution in contributions)
        {
            if (contribution.Weight <= 0f || contribution.ModifierFormId == 0
                                          || !modifiersByFormId.TryGetValue(contribution.ModifierFormId,
                                              out var modifier)) continue;
            ImageSpaceModifierColorKey color;
            if (contribution.TimelineTime is { } timelineTime)
            {
                color = SampleColor(modifier.TintColorTimeline, timelineTime);
            }
            else if (!TryGetTimeInvariantColor(modifier.TintColorTimeline, out color))
            {
                continue;
            }

            // ApplyWeather scales all four sampled channels by the instance weight and the weather
            // accumulator sums that raw RGBA. EndWeatherModifiers then passes the aggregate through
            // ApplyTintColorParamModifier, which premultiplies RGB by the aggregate alpha once.
            weatherRed += color.Red * contribution.Weight;
            weatherGreen += color.Green * contribution.Weight;
            weatherBlue += color.Blue * contribution.Weight;
            weatherAlpha += color.Alpha * contribution.Weight;
        }

        weatherRed *= weatherAlpha;
        weatherGreen *= weatherAlpha;
        weatherBlue *= weatherAlpha;

        var denominator = settings.TintAmount + weatherAlpha;
        var red = 0f;
        var green = 0f;
        var blue = 0f;
        if (denominator > 0f)
        {
            red = (settings.TintR * settings.TintAmount + weatherRed) / denominator;
            green = (settings.TintG * settings.TintAmount + weatherGreen) / denominator;
            blue = (settings.TintB * settings.TintAmount + weatherBlue) / denominator;
        }

        return settings with
        {
            TintR = red,
            TintG = green,
            TintB = blue,
            TintAmount = Math.Max(settings.TintAmount, weatherAlpha)
        };
    }

    private static float Lerp(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    private static string FormatTelemetry(
        float hour,
        List<WeatherImageSpaceContribution> contributions,
        GpuTonemapSettings settings,
        Dictionary<ImageSpaceModifierParameter, WeatherImageSpaceChannel> channels)
    {
        static string F(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        static string Time(float? value)
        {
            return value is { } time ? F(time) : "unknown";
        }

        var selected = contributions.Count == 0
            ? "neutral"
            : string.Join(",", contributions.Select(c =>
                $"W{c.WeatherFormId:X8}:{c.Band}=I{c.ModifierFormId:X8}@{F(c.Weight)}[t={Time(c.TimelineTime)}]"));
        var sun = channels[ImageSpaceModifierParameter.HdrSunlightDimmer];
        var grass = channels[ImageSpaceModifierParameter.HdrGrassDimmer];
        var tree = channels[ImageSpaceModifierParameter.HdrTreeDimmer];
        return $"hour={F(hour)} bands=[{selected}] eye={F(settings.EyeAdaptSpeed)} " +
               $"bloom(r={F(settings.BlurRadius)},th={F(settings.BrightClamp)},s={F(settings.BrightScale)}) " +
               $"lum={F(settings.TargetLum)}..{F(settings.UpperLumClamp)} " +
               $"cin={F(settings.Saturation)}/{F(settings.Brightness)}/{F(settings.Contrast)} " +
               $"tint={F(settings.TintR)},{F(settings.TintG)},{F(settings.TintB)},{F(settings.TintAmount)} " +
               $"scene(sun={F(settings.SunlightScale)}[{F(sun.Multiply)}+{F(sun.Add)}]," +
               $"grass={F(settings.GrassScale)}[{F(grass.Multiply)}+{F(grass.Add)}]) " +
               $"unmapped(tree={F(tree.Multiply)}+{F(tree.Add)})";
    }

    private static string FormatModernTelemetry(
        float hour,
        List<WeatherImageSpaceContribution> contributions,
        GpuTonemapSettings settings,
        IReadOnlyList<(GpuTonemapSettings Settings, float Weight, string? Lut)> sources)
    {
        static string F(float value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        var selected = contributions.Count == 0
            ? "neutral"
            : string.Join(",", contributions.Select(c =>
                $"W{c.WeatherFormId:X8}:{c.Band}=S{c.ModifierFormId:X8}@{F(c.Weight)}"));
        var luts = string.Join(",", sources.Where(s => !string.IsNullOrWhiteSpace(s.Lut))
            .Select(s => $"{s.Lut}@{F(s.Weight)}"));
        if (luts.Length == 0) luts = "none";
        var bloomStatus = settings.ModernFamily == ImageSpaceModernFamily.Skyrim
            ? "oldrim-recovered/sse-unverified"
            : "neutral";
        return $"modern hour={F(hour)} bands=[{selected}] family={settings.ModernFamily} " +
               $"eye={F(settings.EyeAdaptSpeed)} bloom(th={F(settings.BrightClamp)},s={F(settings.BrightScale)},{bloomStatus}) " +
               $"exposure={F(settings.AutoExposureMin)}..{F(settings.AutoExposureMax)} middle={F(settings.MiddleGray)} " +
               $"tonemapE={F(settings.TonemapE)} sun={F(settings.SunlightScale)} sky={F(settings.SkyScale)} " +
               $"cin={F(settings.Saturation)}/{F(settings.Brightness)}/{F(settings.Contrast)} luts=[{luts}](retained-only)";
    }

    private readonly record struct BandWeight(WeatherImageSpaceBand Band, float Weight);
}
