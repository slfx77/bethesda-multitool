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
///     climate, else the loaded default climate; the climate's first ungated weather, else its first. The hour's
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
    ///     The ground light of <paramref name="worldspace" /> at <paramref name="hour" />, or null with
    ///     <paramref name="unlitReason" /> when no weather resolves for it.
    /// </summary>
    internal static MapGroundLight? Resolve(WorldViewData data, WorldspaceRecord? worldspace, float hour,
        out string? unlitReason)
    {
        return TryResolveAtmosphere(data, worldspace, hour, out var atmosphere, out unlitReason)
            ? MapGroundLight.FromAtmosphere(atmosphere, data.Game, hour)
            : null;
    }

    /// <summary>
    ///     The hour's atmosphere over <paramref name="worldspace" /> with lighting on, as the 3D view resolves it for the
    ///     same climate and weather (the sun, ambient and sky the map's ground and water are lit by); false with
    ///     <paramref name="unlitReason" /> when no weather resolves.
    /// </summary>
    internal static bool TryResolveAtmosphere(WorldViewData data, WorldspaceRecord? worldspace, float hour,
        out AtmosphereState.Resolved atmosphere, out string? unlitReason)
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

        var climate = ResolveClimate(game, worldspace, data.Worldspaces, data.ClimatesByFormId);
        var weather = ClimateDefaultWeather(climate, data.WeathersByFormId);
        if (climate is null || weather is null)
        {
            unlitReason = climate is null
                ? "Ground drawn unlit: no climate resolves for this worldspace, so no weather gives its light."
                : $"Ground drawn unlit: climate {climate.EditorId ?? climate.FormId.ToString("X8")} lists no " +
                  "loaded weather.";
            return false;
        }

        var settings = data.GameSettingsByEditorId;
        var timing = AtmosphereState.ClimateTiming.FromClimateData(climate.Timing) with
        {
            DaytimeColorExtensionHours = GmstFloat(settings, "fDaytimeColorExtension")
        };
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

    /// <summary>
    ///     The climate over an exterior worldspace, as WorldView3DControl.ResolveClimate takes it with no interior
    ///     selected: the worldspace's CNAM (Fallout 3 and New Vegas through the parent use flags), else the loaded
    ///     default climate; null without a worldspace or a resolvable inherited climate.
    /// </summary>
    internal static ClimateRecord? ResolveClimate(BethesdaGame game, WorldspaceRecord? worldspace,
        IReadOnlyList<WorldspaceRecord> worldspaces, IReadOnlyDictionary<uint, ClimateRecord> climates)
    {
        if (worldspace is null)
        {
            return null;
        }

        var preferred = worldspace.ClimateFormId;
        if (game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)
        {
            var route = WorldspaceInheritanceResolver.Resolve(worldspace, worldspaces, WorldspaceComponent.Climate);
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

        return DefaultClimate(climates);
    }

    /// <summary>
    ///     The loaded default climate (WorldView3DControl.ResolveDefaultClimate): EditorID <c>DefaultClimate</c>
    ///     (Oblivion's), else one whose EditorID contains <c>Default</c>, else the first loaded; null when none is.
    /// </summary>
    internal static ClimateRecord? DefaultClimate(IReadOnlyDictionary<uint, ClimateRecord> climates)
    {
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
    ///     The climate's default weather (WorldView3DControl.ResolveClimateDefaultWeather): the first WLST entry with no
    ///     global gate, else the first entry; null without a climate, an entry or the weather record.
    /// </summary>
    internal static WeatherRecord? ClimateDefaultWeather(ClimateRecord? climate,
        IReadOnlyDictionary<uint, WeatherRecord> weathers)
    {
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
