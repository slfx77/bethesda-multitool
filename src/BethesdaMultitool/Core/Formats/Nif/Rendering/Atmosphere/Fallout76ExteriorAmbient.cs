using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>Which scale fields fell back to the engine's default image-space slot, and why.</summary>
[Flags]
internal enum Fallout76SkyLightDefaults
{
    None = 0,
    SunlightScale = 1,
    SkyScale = 2,
    SkyEmittanceScale = 4,

    /// <summary>A contribution named no record, or a record without Fallout 76 sky-light floats; or none contributed.</summary>
    NoImageSpace = 8,

    /// <summary>A nonfinite or negative field, a nonfinite weight, or a level that overflowed.</summary>
    Invalid = 16,

    /// <summary>
    ///     The blended Sunlight Scale was 0: K is a ratio to BMT's unscaled sun, so no ratio exists and the record's
    ///     other, valid fields are discarded with it (all three take the slot defaults).
    /// </summary>
    ZeroSunlight = 32
}

/// <summary>The hour's blended sky-light floats of the weather's image spaces (IMGS floats 6, 7, 11), all valid.</summary>
internal readonly record struct Fallout76SkyLightScales(
    float SunlightScale,
    float SkyScale,
    float SkyEmittanceScale,
    Fallout76SkyLightDefaults Defaulted)
{
    /// <summary>K: the sky term's level relative to BMT's sun, which stays Sunlight / 255. Finite and not negative.</summary>
    internal float Level => SkyScale * SkyEmittanceScale / SunlightScale;
}

/// <summary>The game's sky term relative to the sun, LINEAR, factor 1: Constant + UpCoefficient * n.z.</summary>
internal readonly record struct Fallout76SkyAmbientTerm(Vector3 Constant, Vector3 UpCoefficient);

/// <summary>
///     Fallout 76 exterior fill light (docs/formats/reference/fallout4-fallout76.md, Fallout 76 exterior ambient).
///     Fallout76.exe renders the "Sky" node's children into a 16 x 16 x 6 cubemap from the camera: the dome
///     meshes\sky\Atmosphere.nif, whose vertex colors weight Horizon, Sky-Lower and Sky-Upper (NAM0 rows 8, 7, 0,
///     pow 2.2, x Sky Scale, uncapped outdoors) above and below the horizon; a ground square is added only where the
///     Enlighten grid holds data. Each texel x IMGS float 11; the projection is a cosine-convolved L1 set; terrain
///     takes 0.6 x EnvSH(n) where it has no lightmap (else 0.6 x the lightmap); the composite multiplies indirect by
///     1.2 and direct by 0.85 (Read, Emulated). The DALC cube is packed but lights nothing (Measured). BMT keeps its
///     sun at Sunlight / 255, so the term is divided by Sunlight Scale and carries 1.2 / 0.85 as a ratio. BMT draws no
///     Enlighten data: the term is the game's no-data state, the dome alone.
///     APPROXIMATIONS, stated: no Enlighten bounce; the dome seen from its origin (the Sky node's placement unread);
///     the composite floor not carried (it needs the unread exposure); one factor for terrain and objects; BMT's
///     stored-unit sum; the rows exact at up and walls only.
/// </summary>
internal static class Fallout76ExteriorAmbient
{
    // Moments of the retail Atmosphere.nif weights (Horizon, Sky-Lower, Sky-Upper), seen from the NIF origin:
    // alpha = (1/4pi) Integral w dOmega, beta = (2/3)(3/4pi) Integral w z dOmega = (1/2pi) Integral w z dOmega.
    // Measured (FO76-SKY-LEVEL 1c, 40,000 rays; the lower half is the verifier's correction). Their use by the
    // cube is Read; the dome's placement against the camera is Open.
    // Fallout76AuthoredAtmosphereRetailTests re-derives all four under Bucket B.
    internal static readonly Vector3 UpperConstantMoments = new(0.0164f, 0.1843f, 0.2983f);
    internal static readonly Vector3 UpperUpMoments = new(0.0013f, 0.0973f, 0.4003f);
    internal static readonly Vector3 LowerConstantMoments = new(0.0273f, 0.4720f, 0.0006f);
    internal static readonly Vector3 LowerUpMoments = new(-0.0019f, -0.4981f, -0.0001f);

    /// <summary>DFPrePass#802: 0.6 x EnvSH(n) without a lightmap, at every distance (Read).</summary>
    internal const float TerrainFactor = 0.6f;

    /// <summary>DFComposite#33 exterior cb12[55].y: indirect x 1.2 (the constant Read, its index Emulated).</summary>
    internal const float CompositeIndirectScale = 1.2f;

    /// <summary>DFComposite#33 exterior cb12[55].z: direct x 0.85 (the constant Read, its index Emulated).</summary>
    internal const float CompositeDirectScale = 0.85f;

    /// <summary>The ambient's factor against BMT's unscaled sun: 0.6 x 1.2 / 0.85.</summary>
    internal const float ExteriorFactor = TerrainFactor * CompositeIndirectScale / CompositeDirectScale;

    // The engine's default image-space slot 0 (dumped from the running game's memory, Measured; their use for a
    // missing field Inferred).
    internal const float DefaultSunlightScale = 1f;
    internal const float DefaultSkyScale = 0.15f;
    internal const float DefaultSkyEmittanceScale = 2f;

    /// <summary>The engine slot's defaults (1, 0.15, 2), flagged NoImageSpace.</summary>
    internal static Fallout76SkyLightScales DefaultScales { get; } = new(
        DefaultSunlightScale, DefaultSkyScale, DefaultSkyEmittanceScale, Fallout76SkyLightDefaults.NoImageSpace);

    /// <summary>A Fallout 76 weather with NAM0 colors: an exterior the sky term lights.</summary>
    internal static bool AppliesTo(BethesdaGame game, WeatherRecord? weather)
    {
        return game == BethesdaGame.Fallout76 && weather is { Colors.Count: > 0 };
    }

    /// <summary>
    ///     Section 5 of the FO76-AMBIENT-FIX design, "Validity and fallbacks", steps 1 to 6, over EvaluateModern's
    ///     contributions: the three floats are blended by weight, then K is formed from the blended floats. No upper
    ///     clamp anywhere; a zero Sky Scale or float 11 is valid and stays zero.
    /// </summary>
    internal static Fallout76SkyLightScales ResolveScales(
        float gameHour,
        AtmosphereState.ClimateTiming timing,
        WeatherRecord? currentWeather,
        WeatherRecord? outgoingWeather,
        float currentWeatherWeight,
        IReadOnlyDictionary<uint, ImageSpaceRecord> imageSpacesByFormId,
        out IReadOnlyList<WeatherImageSpaceContribution> contributions)
    {
        contributions = WeatherImageSpaceEvaluator.EvaluateModern(GpuTonemapSettings.GammaAcesDefaults, gameHour,
            timing, currentWeather, outgoingWeather, currentWeatherWeight, imageSpacesByFormId,
            BethesdaGame.Fallout76).Contributions;
        var flags = Fallout76SkyLightDefaults.None;
        double sun = 0;
        double sky = 0;
        double emittance = 0;
        double total = 0;
        foreach (var c in contributions)
        {
            // Step 1: a weight must be finite and above 0. A nonfinite weight is skipped and sets Invalid; a weight
            // of 0 or below is skipped silently (a band weight of 0 is legitimate).
            if (!float.IsFinite(c.Weight))
            {
                flags |= Fallout76SkyLightDefaults.Invalid;
                continue;
            }

            if (c.Weight <= 0f)
            {
                continue;
            }

            // Step 2: no record, or a record without the member: all three fields take the defaults.
            var lighting = c.ModifierFormId != 0 && imageSpacesByFormId.TryGetValue(c.ModifierFormId, out var r)
                ? r.Fallout76SkyLighting
                : null;
            if (lighting is null)
            {
                flags |= Fallout76SkyLightDefaults.NoImageSpace;
            }

            // Steps 3 and 4: each field checked, then summed by weight.
            sun += c.Weight * Field(lighting?.SunlightScale, lighting is null, DefaultSunlightScale,
                Fallout76SkyLightDefaults.SunlightScale, ref flags);
            sky += c.Weight * Field(lighting?.SkyScale, lighting is null, DefaultSkyScale,
                Fallout76SkyLightDefaults.SkyScale, ref flags);
            emittance += c.Weight * Field(lighting?.SkyEmittanceScale, lighting is null, DefaultSkyEmittanceScale,
                Fallout76SkyLightDefaults.SkyEmittanceScale, ref flags);
            total += c.Weight;
        }

        // Step 4: no used contribution.
        if (total <= 0)
        {
            return DefaultScales with { Defaulted = DefaultScales.Defaulted | flags };
        }

        var scales = new Fallout76SkyLightScales((float)(sun / total), (float)(sky / total),
            (float)(emittance / total), flags);

        // Step 5: a blended Sunlight Scale of 0 gives no ratio to BMT's sun; the division is never formed.
        if (!(scales.SunlightScale > 0f))
        {
            return DefaultScales with { Defaulted = flags | Fallout76SkyLightDefaults.ZeroSunlight };
        }

        // Step 6: a level that overflowed.
        if (!float.IsFinite(scales.Level))
        {
            return DefaultScales with { Defaulted = flags | Fallout76SkyLightDefaults.Invalid };
        }

        return scales;
    }

    // A field is used when it is finite and not negative; a missing one (null, record present) takes the default and
    // its flag; an invalid one also sets Invalid. With no record (noRecord) the default is used and only NoImageSpace,
    // already set, says so.
    private static float Field(float? value, bool noRecord, float fallback, Fallout76SkyLightDefaults flag,
        ref Fallout76SkyLightDefaults flags)
    {
        if (noRecord)
        {
            return fallback;
        }

        if (value is not { } v)
        {
            flags |= flag;
            return fallback;
        }

        if (!float.IsFinite(v) || v < 0f)
        {
            flags |= flag | Fallout76SkyLightDefaults.Invalid;
            return fallback;
        }

        return v;
    }

    /// <summary>The linear term at factor 1 from the three sky colors (stored 0..1) and the level K.</summary>
    internal static Fallout76SkyAmbientTerm CreateTerm(Vector3 horizon, Vector3 skyLower, Vector3 skyUpper, float level)
    {
        var alpha = UpperConstantMoments + LowerConstantMoments;
        var beta = UpperUpMoments + LowerUpMoments;
        var h = Linear(horizon);
        var sl = Linear(skyLower);
        var su = Linear(skyUpper);
        return new Fallout76SkyAmbientTerm(
            level * (alpha.X * h + alpha.Y * sl + alpha.Z * su),
            level * (beta.X * h + beta.Y * sl + beta.Z * su));
    }

    /// <summary>
    ///     The mode-1 rows in BMT's stored units, exact at n.z = 1 and n.z = 0: (0, 0, s1 - s0, s0) per channel.
    ///     Stored maps a nonfinite or non-positive value to 0, so these rows never hold NaN.
    /// </summary>
    internal static SkyrimDirectionalAmbientTransform StoredRows(Fallout76SkyAmbientTerm term, float factor)
    {
        var s0 = Stored(factor * term.Constant);
        var s1 = Stored(factor * (term.Constant + term.UpCoefficient));
        return new SkyrimDirectionalAmbientTransform(
            new Vector4(0f, 0f, s1.X - s0.X, s0.X),
            new Vector4(0f, 0f, s1.Y - s0.Y, s0.Y),
            new Vector4(0f, 0f, s1.Z - s0.Z, s0.Z));
    }

    /// <summary>
    ///     The flat stored value for AmbientColor: the term at a wall (n.z = 0), with ExteriorFactor. Stored maps a
    ///     nonfinite or non-positive value to 0, so this value never holds NaN.
    /// </summary>
    internal static Vector3 StoredFlat(Fallout76SkyAmbientTerm term)
    {
        return Stored(ExteriorFactor * term.Constant);
    }

    /// <summary>
    ///     Replaces AmbientColor and sets Resolved.Fallout76SkyAmbient from the resolved (transition-blended) sky
    ///     colors. Unchanged unless AppliesTo holds for the current OR the outgoing weather.
    /// </summary>
    internal static AtmosphereState.Resolved Apply(
        AtmosphereState.Resolved resolved,
        BethesdaGame game,
        WeatherRecord? currentWeather,
        WeatherRecord? outgoingWeather,
        Fallout76SkyLightScales scales)
    {
        if (!AppliesTo(game, currentWeather) && !AppliesTo(game, outgoingWeather))
        {
            return resolved;
        }

        var term = CreateTerm(resolved.AuthoredHorizonColor, resolved.SkyLowerColor, resolved.SkyTopColor, scales.Level);
        return resolved with { AmbientColor = StoredFlat(term), Fallout76SkyAmbient = term };
    }

    private static Vector3 Linear(Vector3 c)
    {
        return new Vector3(Linear(c.X), Linear(c.Y), Linear(c.Z));
    }

    // lin(c): a nonfinite color channel counts as 0.
    private static float Linear(float c)
    {
        return float.IsFinite(c) ? MathF.Pow(MathF.Max(c, 0f), 2.2f) : 0f;
    }

    private static Vector3 Stored(Vector3 x)
    {
        return new Vector3(Stored(x.X), Stored(x.Y), Stored(x.Z));
    }

    // S(x): a nonfinite or non-positive linear value is 0 before the 1/2.2.
    private static float Stored(float x)
    {
        return float.IsFinite(x) && x > 0f ? MathF.Pow(x, 1f / 2.2f) : 0f;
    }
}

/// <summary>
///     The world view's per-frame cache of the hour's Fallout 76 sky-light scales and its change-keyed log line.
///     The cache key holds the two weather records and the image-space dictionary BY REFERENCE (a reload or a plugin
///     change builds a new dictionary: WorldMapOverlayBuilder), plus the hour, the weight and the timing. The log key
///     is the dictionary's identity, the contributing (weather FormID, band, IMGS FormID) records and the Defaulted
///     flags: never the blended floats, which move every frame during a transition.
///     Single-threaded: it has no lock, and its key and scales are multi-field writes. The world view calls it from
///     ResolveSceneAtmosphere on the UI thread (the frame runs from CompositionTarget.Rendering; that the capture's
///     callers do too is Inferred, not traced). A second thread needs a lock or its own instance.
///     It keeps the last Fallout 76 dictionary and weather records referenced until the next Fallout 76 miss, also
///     after a load of another game; nothing else is retained.
/// </summary>
internal sealed class Fallout76SkyLightResolver
{
    private bool _hasKey;
    private float _gameHour;
    private AtmosphereState.ClimateTiming _timing;
    private WeatherRecord? _current;
    private WeatherRecord? _outgoing;
    private float _weight;
    private IReadOnlyDictionary<uint, ImageSpaceRecord>? _imageSpaces;
    private Fallout76SkyLightScales _scales;
    private object? _logSource;
    private string? _logKey;

    /// <summary>How many times the scales were evaluated (a cache miss); for tests.</summary>
    internal int EvaluationCount { get; private set; }

    /// <summary>
    ///     The hour's scales, evaluated only when an input of the cache key changed. <paramref name="logLine" /> is one
    ///     <c>[FO76SkyLight]</c> line when the log key changed on this call, else null.
    /// </summary>
    internal Fallout76SkyLightScales Resolve(
        float gameHour,
        AtmosphereState.ClimateTiming timing,
        WeatherRecord? currentWeather,
        WeatherRecord? outgoingWeather,
        float currentWeatherWeight,
        IReadOnlyDictionary<uint, ImageSpaceRecord> imageSpacesByFormId,
        out string? logLine)
    {
        logLine = null;
        if (_hasKey && _gameHour.Equals(gameHour) && _timing == timing && ReferenceEquals(_current, currentWeather)
            && ReferenceEquals(_outgoing, outgoingWeather) && _weight.Equals(currentWeatherWeight)
            && ReferenceEquals(_imageSpaces, imageSpacesByFormId))
        {
            return _scales;
        }

        EvaluationCount++;
        _scales = Fallout76ExteriorAmbient.ResolveScales(gameHour, timing, currentWeather, outgoingWeather,
            currentWeatherWeight, imageSpacesByFormId, out var contributions);
        (_hasKey, _gameHour, _timing, _current, _outgoing, _weight, _imageSpaces) =
            (true, gameHour, timing, currentWeather, outgoingWeather, currentWeatherWeight, imageSpacesByFormId);

        var logKey = string.Join(";", contributions
                         .Where(static c => float.IsFinite(c.Weight) && c.Weight > 0f)
                         .Select(static c => string.Create(CultureInfo.InvariantCulture,
                             $"{c.WeatherFormId:X8}/{c.Band}/{c.ModifierFormId:X8}")))
                     + "|" + _scales.Defaulted;
        if (!ReferenceEquals(_logSource, imageSpacesByFormId) || logKey != _logKey)
        {
            (_logSource, _logKey) = (imageSpacesByFormId, logKey);
            logLine = FormatLogLine(currentWeather, outgoingWeather, contributions, imageSpacesByFormId, _scales);
        }

        return _scales;
    }

    // "[FO76SkyLight] NewWeatherClear_i | Day NewWeather_ClearDAY_i x1 | Sun 300 Sky 100 Emittance 1 K 0.3333 |
    //  defaulted None | scales from the weather's image spaces" (invariant culture; EditorID, else the FormID as X8;
    //  the outgoing weather after " <- " when present, and then each band names its weather).
    private static string FormatLogLine(WeatherRecord? current, WeatherRecord? outgoing,
        IReadOnlyList<WeatherImageSpaceContribution> contributions,
        IReadOnlyDictionary<uint, ImageSpaceRecord> imageSpaces, Fallout76SkyLightScales scales)
    {
        var weathers = outgoing is null
            ? WeatherName(current)
            : WeatherName(current) + " <- " + WeatherName(outgoing);
        var used = contributions
            .Where(static c => float.IsFinite(c.Weight) && c.Weight > 0f)
            .Select(c =>
            {
                var prefix = outgoing is null
                    ? string.Empty
                    : (c.WeatherFormId == current?.FormId ? WeatherName(current) : WeatherName(outgoing)) + " ";
                return string.Create(CultureInfo.InvariantCulture,
                    $"{prefix}{c.Band} {ImageSpaceName(c.ModifierFormId, imageSpaces)} x{c.Weight:0.####}");
            })
            .ToList();
        var bands = used.Count == 0 ? "no contribution" : string.Join(", ", used);
        var values = string.Create(CultureInfo.InvariantCulture,
            $"Sun {scales.SunlightScale:0.####} Sky {scales.SkyScale:0.####} " +
            $"Emittance {scales.SkyEmittanceScale:0.####} K {scales.Level:0.####}");
        return string.Create(CultureInfo.InvariantCulture,
            $"[FO76SkyLight] {weathers} | {bands} | {values} | " +
            $"defaulted {scales.Defaulted} | scales from the weather's image spaces");
    }

    private static string WeatherName(WeatherRecord? weather)
    {
        if (weather is null)
        {
            return "none";
        }

        return string.IsNullOrEmpty(weather.EditorId)
            ? weather.FormId.ToString("X8", CultureInfo.InvariantCulture)
            : weather.EditorId;
    }

    private static string ImageSpaceName(uint formId, IReadOnlyDictionary<uint, ImageSpaceRecord> imageSpaces)
    {
        if (formId == 0)
        {
            return "none";
        }

        return imageSpaces.TryGetValue(formId, out var record) && !string.IsNullOrEmpty(record.EditorId)
            ? record.EditorId
            : formId.ToString("X8", CultureInfo.InvariantCulture);
    }
}
