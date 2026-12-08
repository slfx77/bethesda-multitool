using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>Deterministic TES3 preview using the earliest maximum in a complete REGN WEAT distribution.</summary>
internal static class MorrowindRegionWeather
{

    internal static IReadOnlyDictionary<string, uint> BuildIndex(IEnumerable<GenericEsmRecord> records, BethesdaGame game)
    {
        var byRegion = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);
        if (game != BethesdaGame.Morrowind) return byRegion;
        // Namespaced TES3 synthetic IDs encode plugin load order in the high byte.
        foreach (var region in records.Where(r => r.RecordType == "REGN" && !string.IsNullOrEmpty(r.EditorId))
                     .OrderBy(r => r.FormId >> 24).ThenBy(r => r.Offset))
        {
            var id = region.EditorId!;
            var chances = region.Tes3?.RegionWeatherChances;
            if (region.Tes3?.Deleted != false || chances is not { Length: 8 or 10 } ||
                chances.Sum(chance => (int)chance) != 100)
            {
                byRegion.Remove(id);
                continue;
            }
            var slot = Array.IndexOf(chances, chances.Max());
            byRegion[id] = MorrowindWeatherIni.WeatherFormIdBase + (uint)slot;
        }
        return byRegion;
    }

    internal static WeatherRecord? Resolve(CellRecord? cell, IReadOnlyDictionary<string, uint> byRegion,
        IReadOnlyDictionary<uint, WeatherRecord> weathers)
    {
        if (cell?.Tes3WeatherRegion is not { Length: > 0 } region || (cell.IsInterior && !cell.BehavesLikeExterior))
            return null;
        return byRegion.TryGetValue(region, out var id) ? weathers.GetValueOrDefault(id) : null;
    }
}
