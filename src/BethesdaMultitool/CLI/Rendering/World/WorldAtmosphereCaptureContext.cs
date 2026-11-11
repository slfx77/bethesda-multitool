// SPDX-License-Identifier: 0BSD
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
#if WINDOWS_GUI
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
#endif

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>
///     The 3D view's atmosphere at one hour for a windowless world capture (<c>render world --hour</c> and
///     <c>render world-terrain --hour</c>): the same <see cref="AtmosphereState.ResolveWeatherTransition" /> inputs
///     the viewer passes (the hour, one weather with no transition, the world's climate timing, the load order's
///     sun GMSTs), packed into the same b3 constants. Lighting is on; fog, sky, shadows and placed lights are off
///     (stated approximation A-11), and there is no weather transition or modifier clock.
/// </summary>
/// <param name="Game">Fallout 3, New Vegas or Fallout 4, each with its own atmosphere rules.</param>
/// <param name="GameHour">The requested hour, in [0, 24).</param>
/// <param name="Climate">The climate timing of the capture's world, after component inheritance.</param>
/// <param name="Weather">The climate's first ungated default weather, or the <c>--weather</c> selection.</param>
/// <param name="SunXExtreme">The selected source's fSunXExtreme GMST, or null for the profile fallback.</param>
/// <param name="SunYExtreme">The selected source's fSunYExtreme GMST, or null for the profile fallback.</param>
/// <param name="SunZExtreme">The selected source's fSunZExtreme GMST, or null for the profile fallback.</param>
/// <param name="SunAlphaTransitionHours">The selected source's fSunAlphaTransTime GMST, or null.</param>
/// <param name="ClimateFormId">The climate's identity, for the receipt.</param>
/// <param name="WeatherFormId">The weather's identity, for the receipt.</param>
/// <param name="WeatherSource">The route label (for example climate-default-noon or explicit-weather-19.5h).</param>
internal sealed record WorldAtmosphereCaptureContext(
    BethesdaGame Game,
    float GameHour,
    AtmosphereState.ClimateTiming Climate,
    WeatherRecord Weather,
    float? SunXExtreme,
    float? SunYExtreme,
    float? SunZExtreme,
    float? SunAlphaTransitionHours,
    uint ClimateFormId,
    uint WeatherFormId,
    string WeatherSource)
{
    /// <summary>
    ///     The b3 HDR lane. The capture always renders through the HDR target and display pass (it refuses
    ///     FALLOUT_VIEWER_HDR=0), as the 3D view does in its HDR state, and the neutral constants it replaces also
    ///     upload 1. Lighting30 therefore keeps its HDR ambient route (no SDR ambient clamp), and the exterior
    ///     sunlight scale is the selected imagespace's SunlightDimmer (1 for <c>--imagespace none</c>).
    /// </summary>
    internal const bool HdrActive = true;

    /// <summary>Admits an hour before any source is opened.</summary>
    /// <param name="hour">The requested game hour.</param>
    /// <exception cref="ArgumentOutOfRangeException">The hour is not finite or lies outside [0, 24).</exception>
    internal static void ValidateHour(float hour)
    {
        if (!float.IsFinite(hour) || hour < 0f || hour >= 24f)
        {
            throw new ArgumentOutOfRangeException(nameof(hour), hour,
                "--hour must be a finite game hour from 0 up to, but not including, 24.");
        }
    }

    /// <summary>
    ///     Resolves the capture's climate, weather and sun GMSTs from the same records and the same route as the
    ///     automatic display grade, so one hour and one weather drive both.
    /// </summary>
    /// <param name="route">The capture's display-grade context (game, world, climates, weathers, selector).</param>
    /// <param name="gameHour">The requested hour.</param>
    /// <param name="gameSettings">The selected source's GMST records; matched by EditorID as the viewer does.</param>
    /// <returns>The admitted context.</returns>
    /// <exception cref="NotSupportedException">The game is not Fallout 3, New Vegas or Fallout 4.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The hour is not finite or lies outside [0, 24).</exception>
    /// <exception cref="InvalidDataException">The world authors no climate, or its climate lists no weather.</exception>
    internal static WorldAtmosphereCaptureContext Create(
        WorldTerrainImageSpaceContext route,
        float gameHour,
        IReadOnlyList<GameSettingRecord> gameSettings)
    {
        ArgumentNullException.ThrowIfNull(route);
        ArgumentNullException.ThrowIfNull(gameSettings);
        if (route.Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Fallout4))
        {
            throw new NotSupportedException(
                "--hour lighting supports Fallout 3, New Vegas and Fallout 4; other games' daylight has not been read for the capture.");
        }

        ValidateHour(gameHour);
        var weatherRoute = route.ResolveWeatherRoute(route.WeatherSelector);
        if (weatherRoute.Climate is not { } climate)
        {
            throw new InvalidDataException(
                $"--hour needs an authored climate; world 0x{weatherRoute.SourceWorld.FormId:X8} authors none ({weatherRoute.Source}).");
        }

        if (weatherRoute.Weather is not { } weather)
        {
            throw new InvalidDataException(
                $"--hour needs a weather; climate 0x{climate.FormId:X8} lists none and --weather was not given ({weatherRoute.Source}).");
        }

        var settings = GameSettingRegistry.BuildIndex(gameSettings);
        float? Gmst(string editorId)
        {
            return settings.TryGetValue(editorId, out var setting) ? setting.FloatValue : null;
        }

        return new WorldAtmosphereCaptureContext(
            route.Game,
            gameHour,
            route.Game == BethesdaGame.Fallout4
                ? (route with { GameSettings = gameSettings }).ResolveClimateTiming(climate)
                : AtmosphereState.ClimateTiming.FromClimateData(climate.Timing),
            weather,
            Gmst("fSunXExtreme"),
            Gmst("fSunYExtreme"),
            Gmst("fSunZExtreme"),
            Gmst("fSunAlphaTransTime"),
            climate.FormId,
            weather.FormId,
            WorldTerrainImageSpaceContext.WeatherSourceLabel(weatherRoute.Source, gameHour));
    }

    /// <summary>Resolves the atmosphere exactly as the 3D view's ResolveSceneAtmosphere does for one weather.</summary>
    /// <returns>The resolved atmosphere with lighting enabled.</returns>
    internal AtmosphereState.Resolved Resolve()
    {
        return AtmosphereState.ResolveWeatherTransition(
            GameHour, Weather, null, 1f, Climate, true, Game,
            SunXExtreme, SunYExtreme, SunAlphaTransitionHours, SunZExtreme);
    }

    /// <summary>The exterior directional-light multiplier the capture uploads for the given display grade.</summary>
    /// <param name="imageSpace">The capture's resolved display grade.</param>
    /// <returns>The IMGS SunlightDimmer under HDR in an exterior, as the viewer's ResolveSceneSunlightScale.</returns>
    internal float ResolveSunlightScale(WorldTerrainImageSpace imageSpace)
    {
        ArgumentNullException.ThrowIfNull(imageSpace);
        return GpuTonemapSettings.ResolveSceneSunlightScale(imageSpace.Settings, Game, HdrActive, isInterior: false);
    }

    /// <summary>The receipt line's values: hour, CLMT, WTHR, route, L, sun color, sunlight scale, ambient, visibility.</summary>
    /// <param name="imageSpace">The capture's resolved display grade.</param>
    /// <returns>Invariant-culture strings in the order of <c>Cli_WorldTerrain_AtmosphereResult</c>.</returns>
    internal object[] DescribeLighting(WorldTerrainImageSpace imageSpace)
    {
        var resolved = Resolve();
        return
        [
            GameHour.ToString("0.####", CultureInfo.InvariantCulture),
            ClimateFormId.ToString("X8", CultureInfo.InvariantCulture),
            WeatherFormId.ToString("X8", CultureInfo.InvariantCulture),
            WeatherSource,
            FormatVector(resolved.SunWorldDirection),
            FormatVector(resolved.SunColor),
            ResolveSunlightScale(imageSpace).ToString("0.####", CultureInfo.InvariantCulture),
            FormatVector(resolved.AmbientColor),
            resolved.SunIntensity.ToString("0.####", CultureInfo.InvariantCulture)
        ];
    }

    /// <summary>Formats a vector with six decimals, invariant culture.</summary>
    /// <param name="value">The vector.</param>
    /// <returns>For example (0.628539, 0.549972, 0.549972).</returns>
    internal static string FormatVector(Vector3 value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"({value.X:0.######}, {value.Y:0.######}, {value.Z:0.######})");
    }

#if WINDOWS_GUI
    /// <summary>
    ///     Packs the b3 constants the viewer's BindAtmosphereConstants would upload for this hour and weather, for an
    ///     orthographic, absolute-world frame: lighting on, sky, fog and placed lights off, no shadow constants, the
    ///     camera origin at zero and the shading camera at the orthographic eye (as the viewer's ortho path passes
    ///     its eye), the game profile's ambient scale, the grade's EmissiveMult, sunlight and grass scales, and the
    ///     neutral clip plane (0, 0, 0, 1) the viewer sets after <see cref="AtmosphereConstants12.From" />.
    /// </summary>
    /// <param name="imageSpace">The capture's resolved display grade.</param>
    /// <param name="eye">The capture camera's world-space eye.</param>
    /// <returns>The constants to bind in place of the neutral ones.</returns>
    internal AtmosphereConstants12 Pack(WorldTerrainImageSpace imageSpace, Vector3 eye)
    {
        ArgumentNullException.ThrowIfNull(imageSpace);
        var sky = GpuTonemapSettings.ResolveSceneSkyColorTransform(imageSpace.Settings, Game, HdrActive, isInterior: false);
        var resolved = AtmosphereState.ApplySkyColorTransform(Resolve(), sky.Scale, sky.Bias);
        var constants = AtmosphereConstants12.From(
            resolved, Game, GameHour, eye, lightingEnabled: 1f, skyEnabled: 0f, fogEnabled: 0f,
            placedLightCount: 0f, cameraOrigin: Vector3.Zero,
            ambientScale: GameProfiles.For(Game).AmbientLightScale,
            emissiveMult: imageSpace.Settings.EmissiveMult, hdrActive: HdrActive,
            sunlightScale: ResolveSunlightScale(imageSpace),
            grassScale: GpuTonemapSettings.ResolveSceneGrassScale(imageSpace.Settings, Game, HdrActive, isInterior: false));
        constants.ClipPlane = new Vector4(0f, 0f, 0f, 1f);
        return constants;
    }
#endif
}
