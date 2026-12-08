using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>Chooses one repeatable weather from a weighted list when no runtime weather is available.</summary>
internal static class WeatherPreviewSelection
{
    internal const string Label = "Weather preview (highest-weight entry)";

    internal static bool Applies(BethesdaGame game) => game is BethesdaGame.Oblivion or BethesdaGame.Skyrim or BethesdaGame.Fallout4;

    // Zero means the original list has no positive weight. Null means the available records
    // cannot establish the effective weights or the usable native range.
    internal static uint? HighestWeightFormId(BethesdaGame game, IEnumerable<RegionWeatherType> entries,
        IReadOnlyDictionary<uint, float>? globals)
    {
        uint selected = 0;
        uint maximum = 0;
        ulong total = 0;
        foreach (var entry in entries)
        {
            var weight = entry.Chance;
            if (entry.GlobalFormId != 0)
            {
                if (globals is null || !globals.TryGetValue(entry.GlobalFormId, out var value) ||
                    !float.IsFinite(value) || value < 0f || (double)value > uint.MaxValue) return null;
                weight = (uint)value;
            }

            total += weight;
            if (total > uint.MaxValue) return null;
            if (weight > maximum || (weight != 0 && weight == maximum && entry.WeatherFormId < selected))
            {
                maximum = weight;
                selected = entry.WeatherFormId;
            }
        }

        // With a 15-bit CRT draw, some otherwise positive entries in a large mod list can be unreachable.
        if (game == BethesdaGame.Oblivion && total > 32768) return null;
        return selected;
    }
}
