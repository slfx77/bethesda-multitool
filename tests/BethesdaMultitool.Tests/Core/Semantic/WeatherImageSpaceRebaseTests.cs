using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Semantic;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Semantic;

/// <summary>
///     FO3-WEATHER-STRUCTS: a load-order view shows rebased clones, so a weather's Image Space Modifiers links (the
///     WeatherStructRows band rows) must carry the rebased FormIDs. RecordCollectionFormIdRebaser rebases a
///     WeatherTimeBands of FormIDs only for a property EsmFormIdPropertyRegistry names. Near miss: without
///     "ImageSpaceModifiers" in the registry the arm is skipped and the clone keeps the source bands (the same object,
///     unmapped), so every assertion on a band below fails; the Day projection ImageSpaceModifier was mapped already.
///     Values: Fallout 3's MegatonFalloutDecay (FO3-WEATHER-STRUCTS/measure/fo3-pc.txt).
/// </summary>
public sealed class WeatherImageSpaceRebaseTests
{
    [Fact]
    public void A_rebased_weather_maps_its_image_space_band_form_ids()
    {
        var sourceBands = new WeatherTimeBands<uint>(0x0006A082, 0x0006A085, 0x0006A07A, 0x0006A084)
        {
            HighNoon = 0
        };
        var source = new RecordCollection
        {
            Weather =
            [
                new WeatherRecord
                {
                    FormId = 0x0006A076,
                    EditorId = "MegatonFalloutDecay",
                    ImageSpaceModifier = 0x0006A085,
                    ImageSpaceModifiers = sourceBands
                }
            ]
        };

        var mappedInputs = new List<uint>();
        var rebased = RecordCollectionFormIdRebaser.Rebase(source, value =>
        {
            mappedInputs.Add(value);
            return value + 0x0100_0000;
        });

        var weather = Assert.Single(rebased.Weather);
        Assert.Equal(0x0106A085u, weather.ImageSpaceModifier);
        var bands = Assert.IsType<WeatherTimeBands<uint>>(weather.ImageSpaceModifiers);
        Assert.NotSame(sourceBands, bands);
        Assert.Equal(0x0106A082u, bands.Sunrise);
        Assert.Equal(0x0106A085u, bands.Day);
        Assert.Equal(0x0106A07Au, bands.Sunset);
        Assert.Equal(0x0106A084u, bands.Night);
        // An authored zero stays zero and is never mapped; an absent band stays absent.
        Assert.Equal(0u, bands.HighNoon);
        Assert.Null(bands.Midnight);
        Assert.DoesNotContain(0u, mappedInputs);
        // The source is untouched.
        Assert.Equal(0x0006A082u, sourceBands.Sunrise);
        Assert.True(EsmFormIdPropertyRegistry.IsFormIdProperty(nameof(WeatherRecord.ImageSpaceModifiers)));
    }
}
