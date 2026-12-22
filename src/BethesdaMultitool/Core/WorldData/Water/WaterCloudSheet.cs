using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Water;

/// <summary>
///     One cloud layer of a weather as water seen from above or in parallel mirrors it: on the 2D map
///     (<see cref="MapWaterClouds" />), and in the map's model overlay and the 3D export (water_common.hlsli,
///     MirrorCloudSheets).
/// </summary>
/// <param name="Texture">The layer's texture path, as the weather stores it.</param>
/// <param name="Tint">The layer's color at the hour.</param>
/// <param name="Shift">An offset, in sheets, that keeps two layers of one texture apart.</param>
internal readonly record struct WaterCloudSheet(string Texture, Vector3 Tint, float Shift)
{
    /// <summary>
    ///     The sheets of <paramref name="weather" /> at <paramref name="hour" />, in drawing order: DNAM, CNAM, ANAM and
    ///     BNAM of Fallout 3 and New Vegas. A layer without a texture or on the transparent placeholder (sky\alpha.dds)
    ///     draws nothing, as in the 3D view; every other game gives none.
    /// </summary>
    internal static List<WaterCloudSheet> Of(BethesdaGame game, WeatherRecord? weather, float hour,
        AtmosphereState.ClimateTiming timing)
    {
        var sheets = new List<WaterCloudSheet>();
        if (game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) || weather is null)
        {
            return sheets;
        }

        for (var index = 0; index < 4; index++)
        {
            if (weather.FindCloudLayerBySourceIndex(index) is not { Texture: { Length: > 0 } path } layer ||
                Path.GetFileNameWithoutExtension(path).Equals("alpha", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var color = layer.Color ?? (index < weather.CloudColors.Count ? weather.CloudColors[index] : null);
            var tint = Vector3.One;
            if (color is not null)
            {
                var sampled = AtmosphereState.SampleCloudColor(color, hour, timing, game);
                tint = new Vector3(sampled.X, sampled.Y, sampled.Z);
            }

            sheets.Add(new WaterCloudSheet(path, tint, index * 0.37f));
        }

        return sheets;
    }
}
