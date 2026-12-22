using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     The light of one exterior worldspace at one hour for the 2D map (owner decision of December 2: the map is lit
///     like the game at a chosen hour, noon unless the user sets one, with each game's own sun and ambient from its
///     weather at that hour). The climate and weather are picked as the 3D view picks them for an exterior with its
///     weather list at "(Climate default)" (WorldView3DControl.Atmosphere.cs, ResolveClimate and
///     ResolveClimateDefaultWeather): the worldspace's CNAM, Fallout 3 and New Vegas through the parent's inherited
///     climate, else the loaded default climate; the climate's first ungated weather, else its first. A weather the
///     user picks from the map's own Weather list (owner request of December 18: weather for the view and the export)
///     replaces that default, as a pick from the 3D view's list does there. The hour's
///     atmosphere is <see cref="AtmosphereState.Resolve" /> with the climate's timing and the sun GMSTs, and for
///     Fallout 76 the sky term the 3D view adds (<see cref="Fallout76ExteriorAmbient" />). Without a weather there is
///     no game light to draw: <see cref="Resolve" /> returns null and says why, rather than fall back to
///     AtmosphereState's placeholder palette (PAL-01).
///     <para>
///         Not followed, since the map has no camera: the deterministic region weather the 3D view may pick at its
///         camera (Fallout 3, New Vegas) and a memory dump's runtime weather transition.
///     </para>
/// </summary>
internal static class MapDaylightResolver
{
    /// <summary>The map's hour until the user sets one: noon.</summary>
    internal const float DefaultHour = 12f;

    /// <summary>
    ///     The ground light of <paramref name="worldspace" /> at <paramref name="hour" /> under
    ///     <paramref name="chosenWeather" /> (the map's Weather choice; null is the climate default), or null with
    ///     <paramref name="unlitReason" /> when no weather resolves for it.
    /// </summary>
    internal static MapGroundLight? Resolve(WorldViewData data, WorldspaceRecord? worldspace, float hour,
        WeatherRecord? chosenWeather, out string? unlitReason)
    {
        return TryResolveAtmosphere(data, worldspace, hour, chosenWeather, out var atmosphere, out unlitReason)
            ? MapGroundLight.FromAtmosphere(atmosphere, data.Game, hour)
            : null;
    }

    /// <summary>
    ///     The weather the map is lit by over <paramref name="worldspace" />: <paramref name="chosenWeather" /> when the
    ///     user picked one, else the climate's default weather; null for Starfield (its planet weather is the 3D view's
    ///     environment route) or when none resolves. The Rendered models overlay is lit by this same weather
    ///     (<c>ITopDownSceneRenderer</c>'s mapWeather), so the ground, the water and the models share one weather.
    /// </summary>
    internal static WeatherRecord? ResolveWeather(WorldViewData data, WorldspaceRecord? worldspace,
        WeatherRecord? chosenWeather)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Game == BethesdaGame.Starfield)
        {
            return null;
        }

        if (chosenWeather is not null)
        {
            return chosenWeather;
        }

        var climate = ResolveClimate(data.Game, worldspace, data.Worldspaces, data.ClimatesByFormId,
            data.WeathersByFormId);
        return ClimateDefaultWeather(climate, data.WeathersByFormId, data.Game, data.WeatherGlobalValues);
    }

    /// <summary>
    ///     The hour's atmosphere over <paramref name="worldspace" /> with lighting on under <paramref name="chosenWeather" />
    ///     (null: the climate's default weather), as the 3D view resolves it for the same climate and weather (the sun,
    ///     ambient and sky the map's ground and water are lit by), with the climate's timing (no climate: the default
    ///     timing, as the 3D view takes it); false with <paramref name="unlitReason" /> when no weather resolves.
    /// </summary>
    internal static bool TryResolveAtmosphere(WorldViewData data, WorldspaceRecord? worldspace, float hour,
        WeatherRecord? chosenWeather, out AtmosphereState.Resolved atmosphere, out string? unlitReason)
    {
        ArgumentNullException.ThrowIfNull(data);
        atmosphere = default;
        var game = data.Game;
        if (game == BethesdaGame.Starfield)
        {
            // The 3D view takes a planet's climate only from its PNDT to ATMO environment route, never from WRLD CNAM.
            unlitReason = "Starfield ground drawn unlit: its planet weather comes from the environment route " +
                          "only the 3D view resolves.";
            return false;
        }

        var climate = ResolveClimate(game, worldspace, data.Worldspaces, data.ClimatesByFormId, data.WeathersByFormId);
        var weather = chosenWeather ?? ClimateDefaultWeather(climate, data.WeathersByFormId, game, data.WeatherGlobalValues);
        if (weather is null)
        {
            unlitReason = climate is null
                ? "Ground drawn unlit: no climate resolves for this worldspace, so no weather gives its light."
                : $"Ground drawn unlit: climate {climate.EditorId ?? climate.FormId.ToString("X8")} lists no " +
                  "loaded weather.";
            return false;
        }

        var settings = data.GameSettingsByEditorId;
        var timing = TimingOf(data, climate);
        atmosphere = AtmosphereState.Resolve(hour, weather, timing, true, game,
            GmstFloat(settings, "fSunXExtreme"), GmstFloat(settings, "fSunYExtreme"),
            GmstFloat(settings, "fSunAlphaTransTime"), GmstFloat(settings, "fSunZExtreme"));
        if (Fallout76ExteriorAmbient.AppliesTo(game, weather))
        {
            var scales = Fallout76ExteriorAmbient.ResolveScales(hour, timing, weather, null, 1f,
                data.ImageSpacesByFormId, out _);
            atmosphere = Fallout76ExteriorAmbient.Apply(atmosphere, game, weather, null, scales);
        }

        unlitReason = null;
        return true;
    }

    /// <summary>The sunrise and sunset hours over <paramref name="worldspace" />, as its atmosphere is resolved with.</summary>
    internal static AtmosphereState.ClimateTiming ResolveTiming(WorldViewData data, WorldspaceRecord? worldspace)
    {
        ArgumentNullException.ThrowIfNull(data);
        return TimingOf(data,
            ResolveClimate(data.Game, worldspace, data.Worldspaces, data.ClimatesByFormId, data.WeathersByFormId));
    }

    private static AtmosphereState.ClimateTiming TimingOf(WorldViewData data, ClimateRecord? climate)
    {
        return AtmosphereState.ClimateTiming.FromClimateData(climate?.Timing) with
        {
            DaytimeColorExtensionHours = GmstFloat(data.GameSettingsByEditorId, "fDaytimeColorExtension")
        };
    }

    /// <summary>
    ///     The climate over an exterior worldspace, as WorldView3DControl.ResolveClimate takes it with no interior
    ///     selected: the worldspace's CNAM (Fallout 3 and New Vegas through the parent use flags), else the loaded
    ///     default climate; null without a worldspace or a resolvable inherited climate.
    /// </summary>
    internal static ClimateRecord? ResolveClimate(BethesdaGame game, WorldspaceRecord? worldspace,
        IReadOnlyList<WorldspaceRecord> worldspaces, IReadOnlyDictionary<uint, ClimateRecord> climates,
        IReadOnlyDictionary<uint, WeatherRecord>? weathers = null)
    {
        if (worldspace is null)
        {
            return null;
        }

        var preferred = worldspace.ClimateFormId;
        if (game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim or BethesdaGame.Fallout4)
        {
            var route = WorldspaceInheritanceResolver.Resolve(worldspace, worldspaces, WorldspaceComponent.Climate,
                useLocalWithoutParentId: game is BethesdaGame.Skyrim or BethesdaGame.Fallout4);
            if (route.Source is null)
            {
                return null;
            }

            preferred = route.Source.ClimateFormId;
        }

        if (preferred is { } climateFormId && climates.TryGetValue(climateFormId, out var climate))
        {
            return climate;
        }

        return DefaultClimate(game, climates, weathers);
    }

    /// <summary>Resolves the default climate for a fresh exterior selection after CELL and WRLD routing.</summary>
    internal static ClimateRecord? DefaultClimate(BethesdaGame game, IReadOnlyDictionary<uint, ClimateRecord> climates,
        IReadOnlyDictionary<uint, WeatherRecord>? weathers = null)
    {
        if (game == BethesdaGame.Oblivion)
        {
            return OblivionDefaultClimate.Resolve(climates, weathers);
        }

        // These games use the loaded CLMT 0000015F. A partial capture may omit its override.
        if (game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim or BethesdaGame.Fallout4)
        {
            return climates.TryGetValue(0x0000015F, out var climate) ? climate : null;
        }

        if (climates.Count == 0)
        {
            return null;
        }

        var all = climates.Values;
        return all.FirstOrDefault(c => string.Equals(c.EditorId, "DefaultClimate", StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(c => c.EditorId?.Contains("Default", StringComparison.OrdinalIgnoreCase) == true)
               ?? all.First();
    }

    /// <summary>
    ///     Selects the climate weather for the map and viewport. Qualified previews choose the highest-weight entry in
    ///     the weighted list. Other games retain their first ungated entry selection.
    /// </summary>
    internal static WeatherRecord? ClimateDefaultWeather(ClimateRecord? climate,
        IReadOnlyDictionary<uint, WeatherRecord> weathers, BethesdaGame game = BethesdaGame.Unknown,
        IReadOnlyDictionary<uint, float>? globals = null)
    {
        if (climate is not null && WeatherPreviewSelection.Applies(game))
        {
            var entries = climate.WeatherTypes.Select(entry =>
                new RegionWeatherType(entry.WeatherFormId, unchecked((uint)entry.Chance), entry.GlobalFormId));
            var selected = WeatherPreviewSelection.HighestWeightFormId(game, entries, globals);
            if (!selected.HasValue) return null;
            // An empty climate roll resolves the typed DefaultWeather in these games.
            var id = selected.Value == 0 ? 0x15Eu : selected.Value;
            return weathers.TryGetValue(id, out var chosen) ? chosen : null;
        }

        if (climate is null || climate.WeatherTypes.Count == 0)
        {
            return null;
        }

        var entry = climate.WeatherTypes.FirstOrDefault(w => w.GlobalFormId == 0) ?? climate.WeatherTypes[0];
        return weathers.TryGetValue(entry.WeatherFormId, out var weather) ? weather : null;
    }

    private static float? GmstFloat(IReadOnlyDictionary<string, GameSettingRecord> settings, string editorId)
    {
        return settings.TryGetValue(editorId, out var setting) ? setting.FloatValue : null;
    }
}
