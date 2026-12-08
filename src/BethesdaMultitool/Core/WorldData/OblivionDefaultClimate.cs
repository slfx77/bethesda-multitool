using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>The TES4 default climate installed at startup and selected when Sky::SetClimate receives null.</summary>
internal static class OblivionDefaultClimate
{
    private const uint ClimateFormId = 0x15F;
    private const uint WeatherFormId = 0x15E;

    // Oblivion.exe 0x44CCBD and 0x4BEE70 build these when the climate form is missing.
    private static readonly ClimateRecord WithoutWeather = new()
    {
        FormId = ClimateFormId,
        EditorId = "DefaultClimate",
        ModelPath = @"Sky\Stars.nif",
        SunTexture = @"Sky\Sun.dds",
        SunGlareTexture = @"Sky\SunGlare.dds",
        Timing = new ClimateTimingData(36, 42, 108, 114, 0, 0xC3)
    };

    private static readonly ClimateRecord WithWeather = WithoutWeather with
    {
        WeatherTypes = [new ClimateWeatherEntry(WeatherFormId, 100, 0)]
    };

    internal static ClimateRecord Resolve(
        IReadOnlyDictionary<uint, ClimateRecord> climates, IReadOnlyDictionary<uint, WeatherRecord>? weathers)
    {
        if (climates.TryGetValue(ClimateFormId, out var authored))
        {
            return authored;
        }

        // MakeDefault appends the 100-chance entry only when lookup and the TESWeather cast succeed.
        return weathers?.ContainsKey(WeatherFormId) == true ? WithWeather : WithoutWeather;
    }
}
