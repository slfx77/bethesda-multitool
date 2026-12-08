// SPDX-License-Identifier: 0BSD
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Resolves an optional terrain display grade from the same records and precedence as the viewer.</summary>
/// <param name="Game">The selected source's game family.</param>
/// <param name="World">The explicitly selected world.</param>
/// <param name="Worlds">Retained worlds used for parent inheritance.</param>
/// <param name="ImageSpaces">Retained IMGS records in the selected source namespace.</param>
/// <param name="Selector">None (the existing neutral default), automatic, or an exact FormID/EditorID.</param>
internal sealed record WorldTerrainImageSpaceContext(BethesdaGame Game, WorldspaceRecord World,
    IReadOnlyList<WorldspaceRecord> Worlds, IReadOnlyList<ImageSpaceRecord> ImageSpaces, string Selector)
{
    /// <summary>Default display-grade preview hour (noon); scene lighting remains neutral without <c>--hour</c>.</summary>
    internal const float PreviewGameHour = 12f;

    internal bool UsesSkyrimSeStockDisplay { get; init; }

    /// <summary>
    ///     The game hour the automatic weather grade evaluates at. <c>--hour</c> sets it, so the display grade and
    ///     the capture's lighting share one hour; without it the noon preview stays.
    /// </summary>
    internal float GameHour { get; init; } = PreviewGameHour;

    /// <summary>
    ///     An exact WTHR FormID or EditorID (<c>--weather</c>) that replaces the climate's first ungated default
    ///     weather for both the grade and the lighting; null keeps the climate default. A plugin-qualified FormID is
    ///     translated into the load order's namespace by the command before it reaches this context.
    /// </summary>
    internal string? WeatherSelector { get; init; }

    /// <summary>Retained climates in the selected source namespace.</summary>
    internal IReadOnlyList<ClimateRecord> Climates { get; init; } = [];

    /// <summary>Retained weather records in the selected source namespace.</summary>
    internal IReadOnlyList<WeatherRecord> Weathers { get; init; } = [];

    /// <summary>Selected-source GMST records used by the viewer's authored weather-color windows.</summary>
    internal IReadOnlyList<GameSettingRecord> GameSettings { get; init; } = [];

    /// <summary>Retained classic weather modifiers; runtime instances are not simulated.</summary>
    internal IReadOnlyList<ImageSpaceModifierRecord> Modifiers { get; init; } = [];

    /// <summary>Selects the projected focus CELL, then resolves authored or shipped fallback display settings.</summary>
    /// <param name="cells">Selected exterior cells and their context halo.</param>
    /// <param name="focus">Center of visible terrain, also used by the fitted projection.</param>
    /// <returns>Display parameters and source identity, including authored default-weather grading at the selected game hour. Runtime state is not synthesized.</returns>
    internal WorldTerrainImageSpace Resolve(IReadOnlyDictionary<(int X, int Y), CellRecord> cells, Vector3 focus)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(Selector);
        if (string.Equals(Selector, "none", StringComparison.OrdinalIgnoreCase))
        {
            return new(GpuTonemapSettings.GammaAcesDefaults, null, null, "neutral", null, false);
        }
        if (Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim or BethesdaGame.Fallout4))
        {
            throw new NotSupportedException("Terrain imagespace selection supports Fallout 3, New Vegas, Skyrim and Fallout 4.");
        }
        if (Game == BethesdaGame.Fallout4) { WorldAtmosphereCaptureContext.ValidateHour(GameHour); }
        var cell = ImageSpaceSelectionResolver.ResolveExteriorCell(cells, focus.X, focus.Y, 4096f,
            ImageSpaceCellContextSource.ProjectionFocusGrid);
        var automatic = string.Equals(Selector, "automatic", StringComparison.OrdinalIgnoreCase);
        var selection = ImageSpaceSelectionResolver.Resolve(cell, World, Worlds, interior: false,
            useClassicDefault: Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas);
        var settings = GpuTonemapSettings.ForGame(Game, skyrimSeStockDisplay: UsesSkyrimSeStockDisplay);
        ImageSpaceRecord? imageSpace;
        uint? id;
        if (automatic)
        {
            if (selection.WorldspaceRouteStatus is "missing-parent" or "ambiguous-parent" or "parent-cycle")
            {
                throw new InvalidDataException($"Terrain imagespace inheritance is unresolved: {selection.WorldspaceRouteStatus}.");
            }
            id = selection.ImageSpaceFormId;
            var matches = ImageSpaces.Where(record => record.FormId == id).Take(2).ToArray();
            if (matches.Length > 1) { throw new InvalidDataException($"Terrain imagespace 0x{id:X8} is ambiguous."); }
            imageSpace = matches.SingleOrDefault();
            if (id is not null && imageSpace is null && selection.Source != ImageSpaceSelectionSource.DefaultExterior)
            {
                throw new InvalidDataException($"Authored terrain imagespace 0x{id:X8} is not retained in the selected source.");
            }
        }
        else
        {
            var requested = CliHelpers.ParseFormId(Selector);
            var matches = ImageSpaces.Where(record => requested is { } formId ? record.FormId == formId :
                string.Equals(record.EditorId, Selector, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            imageSpace = matches.Length switch
            {
                1 => matches[0],
                0 => throw new ArgumentException($"No imagespace matches the exact selector '{Selector}'."),
                _ => throw new ArgumentException($"The imagespace selector '{Selector}' is ambiguous; use an exact unique FormID.")
            };
            id = imageSpace.FormId;
        }
        if (imageSpace is not null)
        {
            settings = GpuTonemapSettings.ApplyImageSpace(settings, imageSpace, hdrEnabled: true);
        }
        var result = new WorldTerrainImageSpace(settings, id, imageSpace?.EditorId,
            automatic ? selection.SourceTelemetry : "explicit", cell.CellFormId, imageSpace is null);
        if (automatic) { result = ApplyAutomaticWeather(result); }
        // One offscreen image starts with fresh adaptation history. No elapsed gameplay is invented.
        return result with { Settings = GpuTonemapSettings.ApplyOverrides(result.Settings) };
    }

    /// <summary>
    ///     Resolves the climate and the weather a capture uses: the world's climate through component inheritance,
    ///     then either the first ungated default weather or the exact selected WTHR.
    /// </summary>
    /// <param name="weatherSelector">Null for the climate default, else an exact FormID or case-insensitive EditorID.</param>
    /// <returns>
    ///     The route. Its climate is null when the source world authors none (<c>no-authored-climate</c>), and its
    ///     weather is null when the climate lists none and no weather was selected (<c>no-authored-weather</c>).
    /// </returns>
    /// <exception cref="InvalidDataException">Climate inheritance or an authored CLMT or WTHR reference is missing or ambiguous.</exception>
    /// <exception cref="NotSupportedException">Every default weather entry requires runtime global values unavailable to this capture.</exception>
    /// <exception cref="ArgumentException">The weather selector matches no retained WTHR, or more than one.</exception>
    internal WeatherRoute ResolveWeatherRoute(string? weatherSelector)
    {
        var route = WorldspaceInheritanceResolver.Resolve(World, Worlds, WorldspaceComponent.Climate);
        if (route.Source is not { } sourceWorld)
            throw new InvalidDataException($"Terrain climate inheritance is unresolved: {route.Status}.");
        if (sourceWorld.ClimateFormId is not > 0)
            return new(sourceWorld, null, null, "no-authored-climate");
        var climate = Required(Climates, sourceWorld.ClimateFormId.Value, static record => record.FormId, "CLMT");
        if (weatherSelector is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(weatherSelector);
            var requested = CliHelpers.ParseFormId(weatherSelector);
            var matches = Weathers.Where(record => requested is { } formId ? record.FormId == formId :
                string.Equals(record.EditorId, weatherSelector, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
            var selected = matches.Length switch
            {
                1 => matches[0],
                0 => throw new ArgumentException($"No weather matches the exact selector '{weatherSelector}'."),
                _ => throw new ArgumentException($"The weather selector '{weatherSelector}' is ambiguous; use an exact unique FormID.")
            };
            return new(sourceWorld, climate, selected, "explicit-weather");
        }
        if (climate.WeatherTypes.Count == 0)
            return new(sourceWorld, climate, null, "no-authored-weather");
        // Prefer the same first ungated entry as the viewer. Unlike the GUI fallback, capture
        // rejects conditional-only lists because no runtime global values are available.
        var entry = climate.WeatherTypes.FirstOrDefault(candidate => candidate.GlobalFormId == 0)
            ?? throw new NotSupportedException("The selected climate has only conditional weather; runtime global values are unavailable.");
        return new(sourceWorld, climate, Required(Weathers, entry.WeatherFormId, static record => record.FormId, "WTHR"),
            "climate-default");
    }

    /// <summary>
    ///     The receipt label of an applied weather grade: the route's source plus the hour, kept
    ///     <c>climate-default-noon</c> at the default 12:00 (existing receipts), else for example
    ///     <c>climate-default-18.5h</c> or <c>explicit-weather-noon</c>.
    /// </summary>
    /// <param name="routeSource">The route's source, climate-default or explicit-weather.</param>
    /// <param name="hour">The evaluated hour.</param>
    /// <returns>The label.</returns>
    internal static string WeatherSourceLabel(string routeSource, float hour)
    {
        return routeSource + (hour.Equals(PreviewGameHour)
            ? "-noon"
            : "-" + hour.ToString("0.####", CultureInfo.InvariantCulture) + "h");
    }

    /// <summary>Uses the viewer's climate timing and selected-source daylight-window GMST.</summary>
    /// <param name="climate">The uniquely resolved authored climate.</param>
    /// <returns>The same timing supplied to both scene lighting and modern weather imagespace evaluation.</returns>
    internal AtmosphereState.ClimateTiming ResolveClimateTiming(ClimateRecord climate)
    {
        var settings = GameSettingRegistry.BuildIndex(GameSettings);
        return AtmosphereState.ClimateTiming.FromClimateData(climate.Timing) with
        {
            DaytimeColorExtensionHours = settings.TryGetValue("fDaytimeColorExtension", out var setting)
                ? setting.FloatValue : null
        };
    }

    /// <summary>Applies authored classic or Fallout 4 weather grading at <see cref="GameHour" /> (noon by default).</summary>
    /// <param name="result">Resolved base imagespace before final display overrides.</param>
    /// <returns>The weather-adjusted grade and provenance, or a labeled route without an authored weather grade.</returns>
    /// <exception cref="InvalidDataException">Climate inheritance or an authored CLMT, WTHR or IMAD reference is missing or ambiguous.</exception>
    /// <exception cref="NotSupportedException">Every weather entry requires runtime global values unavailable to this capture.</exception>
    private WorldTerrainImageSpace ApplyAutomaticWeather(WorldTerrainImageSpace result)
    {
        if (Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Fallout4))
            return result with { WeatherSource = "unsupported-family" };
        var route = ResolveWeatherRoute(WeatherSelector);
        if (route.Climate is not { } climate)
            return result with { WeatherSource = route.Source, ClimateWorldFormId = route.SourceWorld.FormId };
        result = result with { ClimateWorldFormId = route.SourceWorld.FormId, ClimateFormId = climate.FormId };
        if (route.Weather is not { } weather)
            return result with { WeatherSource = route.Source };
        if (Game == BethesdaGame.Fallout4)
        {
            // The GUI applies WTHR IMSP only in Automatic mode. These are IMGS references,
            // not classic IMADs; one still has one weather and no invented outgoing transition.
            if (weather.ImageSpaceModifiers is null)
            {
                return result with { WeatherSource = WeatherSourceLabel(route.Source, GameHour), WeatherFormId = weather.FormId };
            }
            var imageSpaces = new Dictionary<uint, ImageSpaceRecord>();
            foreach (var record in ImageSpaces)
            {
                if (!imageSpaces.TryAdd(record.FormId, record))
                {
                    throw new InvalidDataException($"Terrain weather IMGS 0x{record.FormId:X8} is ambiguous.");
                }
            }
            var modern = WeatherImageSpaceEvaluator.EvaluateModern(result.Settings, GameHour,
                ResolveClimateTiming(climate), weather, null, 1f, imageSpaces, Game);
            foreach (var contribution in modern.Contributions)
            {
                // EvaluateModern implements the measured missing-band fallback to DefaultImageSpace.
                // If neither the band nor that fallback is retained, do not capture an invented grade.
                if (!imageSpaces.TryGetValue(contribution.ModifierFormId, out var record)
                    || record.ModernHdr?.Family != ImageSpaceModernFamily.Fallout4)
                {
                    throw new InvalidDataException($"Terrain weather IMGS 0x{contribution.ModifierFormId:X8} has no retained Fallout 4 HDR data.");
                }
            }
            return result with
            {
                Settings = modern.Settings, WeatherSource = WeatherSourceLabel(route.Source, GameHour),
                WeatherFormId = weather.FormId, WeatherEvaluation = modern
            };
        }
        var modifiers = new Dictionary<uint, ImageSpaceModifierRecord>();
        if (weather.ImageSpaceModifiers is { } bands)
        {
            var ids = new[] { bands.Sunrise, bands.Day, bands.Sunset, bands.Night, bands.HighNoon ?? bands.Day };
            foreach (var modifierId in ids.Where(value => value != 0).Distinct())
                modifiers.Add(modifierId, Required(Modifiers, modifierId, static record => record.FormId, "IMAD"));
        }
        var evaluation = WeatherImageSpaceEvaluator.Evaluate(Game, result.Settings, GameHour,
            AtmosphereState.ClimateTiming.FromClimateData(climate.Timing), weather, null, 1f, modifiers,
            modifierElapsedSeconds: null);
        // A missing runtime clock stays unknown for animated modifiers. Non-animated records use
        // their authored first values in the existing evaluator, including TranquilityLaneISFX.
        return result with
        {
            Settings = evaluation.Settings, WeatherSource = WeatherSourceLabel(route.Source, GameHour),
            WeatherFormId = weather.FormId, WeatherEvaluation = evaluation
        };
    }

    /// <summary>Resolves one authored record identity without accepting a missing or duplicate occurrence.</summary>
    /// <typeparam name="T">Retained climate, weather or modifier record type.</typeparam>
    /// <param name="records">Records in the selected source namespace.</param>
    /// <param name="id">Required authored FormID.</param>
    /// <param name="formId">Retrieves a candidate record's FormID.</param>
    /// <param name="signature">Record signature used to identify an unresolved reference.</param>
    /// <returns>The unique matching record.</returns>
    /// <exception cref="InvalidDataException">No record or multiple records have the requested identity.</exception>
    private static T Required<T>(IReadOnlyList<T> records, uint id, Func<T, uint> formId, string signature)
    {
        var matches = records.Where(record => formId(record) == id).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : throw new InvalidDataException(
            $"Authored terrain weather {signature} 0x{id:X8} is {(matches.Length == 0 ? "missing" : "ambiguous")} in the selected source.");
    }

    /// <summary>The climate and weather a capture uses, and how they were chosen.</summary>
    /// <param name="SourceWorld">The world that supplies the climate after component inheritance.</param>
    /// <param name="Climate">The authored climate, or null when the source world authors none.</param>
    /// <param name="Weather">The selected or first ungated default weather, or null when there is none.</param>
    /// <param name="Source">climate-default, explicit-weather, no-authored-climate or no-authored-weather.</param>
    internal readonly record struct WeatherRoute(
        WorldspaceRecord SourceWorld, ClimateRecord? Climate, WeatherRecord? Weather, string Source);
}
