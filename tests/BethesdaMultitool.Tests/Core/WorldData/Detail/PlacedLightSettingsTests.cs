using System.Globalization;
using BethesdaMultitool.Core.WorldData.Detail;
using Slfx77.Multitool.Core.Settings;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The Performance card's Placed lighting values (the Placed lights switch, the light draw distance and the
///     largest number of placed lights) in the settings file: their three keys in a temporary <c>workflows.json</c>,
///     read back through a second, independent <see cref="WorkflowSettingsStore" />. The key names and the stored
///     values are written here as literals: they are persisted, so a rename must fail a test. The values are saved
///     with the rows but are not preset rows: a preset pick keeps them and they are never a changed row.
/// </summary>
public sealed class PlacedLightSettingsTests : IDisposable
{
    private const string PresetKey = "Viewer.Detail.Preset";
    private const string MergedModelsKey = "Viewer.Detail.MergedModels";
    private const string PlacedLightsKey = "Viewer.Detail.PlacedLights";
    private const string PlacedLightDistanceKey = "Viewer.Detail.PlacedLightDistance";
    private const string PlacedLightLimitKey = "Viewer.Detail.PlacedLightLimit";

    /// <summary>Every key of the store in the order a preset pick writes them: the rows' keys, then these three.</summary>
    private static readonly string[] _everyKeyInWriteOrder =
    [
        PresetKey,
        MergedModelsKey,
        "Viewer.Detail.DrawDistance",
        "Viewer.Detail.LodDistance",
        "Viewer.Detail.CellLods",
        "Viewer.Detail.GroundDetail",
        PlacedLightsKey,
        PlacedLightDistanceKey,
        PlacedLightLimitKey
    ];

    private static readonly string[] _mergedModelsThenLimit = [MergedModelsKey, PlacedLightLimitKey];
    private static readonly string[] _mergedModelsChangedRows = ["MergedModels"];

    /// <summary>The warnings of <see cref="StoredValuesTheStoreDoesNotTake_ReadAsTheDefaultOrTheNearerEnd" />, in order.</summary>
    private static readonly string[] _unknownValueWarnings =
    [
        "[Performance] Viewer.Detail.PlacedLights = 'maybe' is not 'on' or 'off'; the default 'on' applies",
        "[Performance] Viewer.Detail.PlacedLightDistance = '1000' is outside 1 to 256 cells; 256 applies",
        "[Performance] Viewer.Detail.PlacedLightDistance = '0.5' is outside 1 to 256 cells; 1 applies",
        "[Performance] Viewer.Detail.PlacedLightDistance = 'far' is not a number of cells from 1 to 256; the default " +
        "'16' applies",
        "[Performance] Viewer.Detail.PlacedLightLimit = '70000' is outside 0 to 65536; 65536 applies",
        "[Performance] Viewer.Detail.PlacedLightLimit = '99999999999999999999' is outside 0 to 65536; 65536 applies",
        "[Performance] Viewer.Detail.PlacedLightLimit = '-1' is not a whole number from 0 to 65536; the default '0' " +
        "applies",
        "[Performance] Viewer.Detail.PlacedLightLimit = '12.5' is not a whole number from 0 to 65536; the default " +
        "'0' applies"
    ];

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "bmt-placed-lighting-" + Guid.NewGuid().ToString("N"));

    private readonly List<string> _warnings = [];

    private string StoragePath => Path.Combine(_directory, "workflows.json");

    /// <summary>Deletes only this test instance's temporary directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    /// <summary>
    ///     With nothing saved the lights are on, taken to 16 cells, and none is dropped; the ranges are the card's
    ///     number boxes' (1 to 256 cells, 0 to 65536 lights). Catches a default or a range that drifts from the card's
    ///     markup, whose starting values are these literals.
    /// </summary>
    [Fact]
    public void Defaults_AreOnSixteenCellsAndEveryLight()
    {
        var settings = new ViewerDetailSettings();

        Assert.True(settings.PlacedLights);
        Assert.Equal(16f, settings.PlacedLightDistance);
        Assert.Equal(0, settings.PlacedLightLimit);
        Assert.Equal(1f, PlacedLightDetail.MinDistanceCells);
        Assert.Equal(256f, PlacedLightDetail.MaxDistanceCells);
        Assert.Equal(65536, PlacedLightDetail.MaxLimit);
    }

    /// <summary>
    ///     Saving the switch off, 32.5 cells and 64 lights writes exactly "off", "32.5" and "64" under the three keys,
    ///     the only keys of the file, and a new store reads the same settings back silently. Catches a renamed key, a
    ///     stored "false" or "32,5", a value kept only in memory (today's fault: nothing was written), and a reader
    ///     that does not read what the writer wrote.
    /// </summary>
    [Fact]
    public async Task ChangedValues_RoundTripUnderTheirKeys()
    {
        var saved = new ViewerDetailSettings { PlacedLights = false, PlacedLightDistance = 32.5f, PlacedLightLimit = 64 };
        var store = CreateStore();
        Assert.True(await store.SaveAsync(saved));

        var values = RawValues();
        Assert.Equal(3, values.Count);
        Assert.Equal("off", values[PlacedLightsKey]);
        Assert.Equal("32.5", values[PlacedLightDistanceKey]);
        Assert.Equal("64", values[PlacedLightLimitKey]);
        var reopened = CreateStore();
        Assert.Equal(saved, await reopened.LoadAsync());
        Assert.Equal(saved, reopened.Current);
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     Saving the defaults over stored values removes the three keys instead of writing "on", "16" and "0".
    ///     Catches a store that writes every value, which would pin users to today's defaults if they ever change.
    /// </summary>
    [Fact]
    public async Task DefaultValues_RemoveTheirKeys()
    {
        SeedPlacedLighting();
        var store = CreateStore();
        var loaded = await store.LoadAsync();
        Assert.False(loaded.PlacedLights);

        Assert.True(await store.SaveAsync(
            loaded with { PlacedLights = true, PlacedLightDistance = 16f, PlacedLightLimit = 0 }));

        Assert.Empty(RawValues());
        Assert.Equal(new ViewerDetailSettings(), await CreateStore().LoadAsync());
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     A preset pick keeps the Placed lighting values: the file holds the three keys and Merged models "off";
    ///     picking Performance makes its settings Current at once with the three values kept, then the file holds
    ///     "performance" and the three keys, and no Merged models key. Catches a pick that puts the lights back to
    ///     their defaults (no preset holds a value for them) and one that keeps a row's key.
    /// </summary>
    [Fact]
    public async Task PresetPick_KeepsThePlacedLightingValues()
    {
        SeedPlacedLighting();
        new WorkflowSettingsStore(StoragePath).Set(MergedModelsKey, "off");
        var store = CreateStore();
        await store.LoadAsync();
        var expected = ViewerDetailPresets.Settings(DetailPreset.Performance) with
        {
            PlacedLights = false, PlacedLightDistance = 32.5f, PlacedLightLimit = 64
        };

        var pick = store.SelectPresetAsync(DetailPreset.Performance);
        Assert.Equal(expected, store.Current);
        Assert.True(await pick);

        var values = RawValues();
        Assert.Equal(4, values.Count);
        Assert.Equal("performance", values[PresetKey]);
        Assert.Equal("off", values[PlacedLightsKey]);
        Assert.Equal("32.5", values[PlacedLightDistanceKey]);
        Assert.Equal("64", values[PlacedLightLimitKey]);
        Assert.Equal(expected, await CreateStore().LoadAsync());
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     A save writes only the keys whose stored value changes, these three included: with the three keys in the
    ///     file, turning Merged models off writes that key alone, and a new limit then writes the limit's key alone.
    ///     Catches a save that writes the Placed lighting keys every time (a value another instance saved under one of
    ///     them would be lost) and a limit compared with the settings held when the save was asked for.
    /// </summary>
    [Fact]
    public async Task RowSave_WritesOnlyTheKeysThatChange()
    {
        SeedPlacedLighting();
        var file = new WorkflowSettingsStore(StoragePath);
        var written = new List<string>();
        var store = new ViewerDetailSettingsStore(file, _warnings.Add, (key, value) =>
        {
            written.Add(key);
            file.Set(key, value);
        });
        await store.LoadAsync();

        Assert.True(await store.SaveAsync(store.Current with { MergedModels = false }));
        Assert.Equal(MergedModelsKey, Assert.Single(written));
        Assert.True(await store.SaveAsync(store.Current with { PlacedLightLimit = 128 }));

        Assert.Equal(_mergedModelsThenLimit, written);
        var values = RawValues();
        Assert.Equal("off", values[PlacedLightsKey]);
        Assert.Equal("32.5", values[PlacedLightDistanceKey]);
        Assert.Equal("128", values[PlacedLightLimitKey]);
    }

    /// <summary>
    ///     A preset pick writes every key, the three Placed lighting keys last: a write that fails at a row's key
    ///     leaves them unattempted, as the View keys are left by a failure at Merged models. Catches the new keys
    ///     written before the rows' and a pick that skips them (a value the store does not know would stay in the
    ///     file).
    /// </summary>
    [Fact]
    public async Task PresetPick_WritesThePlacedLightingKeysAfterTheRows()
    {
        var file = new WorkflowSettingsStore(StoragePath);
        var written = new List<string>();
        var store = new ViewerDetailSettingsStore(file, _warnings.Add, (key, value) =>
        {
            written.Add(key);
            file.Set(key, value);
        });
        await store.LoadAsync();

        Assert.True(await store.SelectPresetAsync(DetailPreset.Quality));

        Assert.Equal(_everyKeyInWriteOrder, written);
    }

    /// <summary>
    ///     A file written before these keys (none of the three) reads as the defaults, silently, and the three values
    ///     are never a changed row: the card's changed line counts preset rows only. Catches an absent key read as
    ///     off or as 0 cells, and a count that offers Use preset values for values no preset holds.
    /// </summary>
    [Fact]
    public void FilesWrittenBeforeTheKeys_ReadTheDefaultsAndTheValuesAreNoRows()
    {
        var parsed = Parse((MergedModelsKey, "off"));
        Assert.True(parsed.PlacedLights);
        Assert.Equal(16f, parsed.PlacedLightDistance);
        Assert.Equal(0, parsed.PlacedLightLimit);
        Assert.Equal(_mergedModelsChangedRows, ViewerDetailPresets.ChangedRows(parsed));
        Assert.Empty(_warnings);

        var changed = new ViewerDetailSettings { PlacedLights = false, PlacedLightDistance = 32.5f, PlacedLightLimit = 64 };
        Assert.Empty(ViewerDetailPresets.ChangedRows(changed));
        Assert.Equal(0, DetailCard.ChangedRowCount(changed));
    }

    /// <summary>
    ///     Stored values are read exactly: "on" and "off", cells with up to two decimals, and digits alone. Anything
    ///     else gives the default with one warning; a number outside its range is put to the nearer end with one
    ///     warning. Catches a hand-edited file that reaches the view with a distance of 0 cells, a negative limit, or
    ///     an exception from the parse (every load would then fall back to the defaults for the rows too).
    /// </summary>
    [Fact]
    public void StoredValuesTheStoreDoesNotTake_ReadAsTheDefaultOrTheNearerEnd()
    {
        Assert.True(Parse((PlacedLightsKey, "on")).PlacedLights);
        Assert.False(Parse((PlacedLightsKey, "off")).PlacedLights);
        Assert.Equal(22.46f, Parse((PlacedLightDistanceKey, "22.456")).PlacedLightDistance);
        Assert.Equal(256f, Parse((PlacedLightDistanceKey, "256.004")).PlacedLightDistance);
        Assert.Equal(64, Parse((PlacedLightLimitKey, "64")).PlacedLightLimit);
        Assert.Equal(0, Parse((PlacedLightLimitKey, "0")).PlacedLightLimit);
        Assert.Empty(_warnings);

        Assert.True(Parse((PlacedLightsKey, "maybe")).PlacedLights);
        Assert.Equal(256f, Parse((PlacedLightDistanceKey, "1000")).PlacedLightDistance);
        Assert.Equal(1f, Parse((PlacedLightDistanceKey, "0.5")).PlacedLightDistance);
        Assert.Equal(16f, Parse((PlacedLightDistanceKey, "far")).PlacedLightDistance);
        Assert.Equal(65536, Parse((PlacedLightLimitKey, "70000")).PlacedLightLimit);
        Assert.Equal(65536, Parse((PlacedLightLimitKey, "99999999999999999999")).PlacedLightLimit);
        Assert.Equal(0, Parse((PlacedLightLimitKey, "-1")).PlacedLightLimit);
        Assert.Equal(0, Parse((PlacedLightLimitKey, "12.5")).PlacedLightLimit);
        Assert.Equal(_unknownValueWarnings, _warnings);
    }

    /// <summary>
    ///     The distance is read and written in the invariant culture whatever the current culture: under de-DE "22.5"
    ///     reads as 22.5 cells and 22.5 cells are written "22.5". Catches the current culture in the parse (de-DE
    ///     refuses the point) or in the write ("22,5", which no build would read back).
    /// </summary>
    [Fact]
    public async Task Distance_IsStoredInTheInvariantCulture()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        try
        {
            Assert.Equal(22.5f, Parse((PlacedLightDistanceKey, "22.5")).PlacedLightDistance);
            Assert.Empty(_warnings);

            var store = CreateStore();
            Assert.True(await store.SaveAsync(new ViewerDetailSettings { PlacedLightDistance = 22.5f }));
            var (key, value) = Assert.Single(RawValues());
            Assert.Equal(PlacedLightDistanceKey, key);
            Assert.Equal("22.5", value);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    /// <summary>
    ///     A save of a distance or a limit outside its range throws an ArgumentException naming the settings before
    ///     anything is queued: no file, Current unchanged. Catches the check left out of the save (the chain would
    ///     write "300" and every later load would warn) and a NaN distance that reaches the view.
    /// </summary>
    /// <param name="distance">The light draw distance in cells.</param>
    /// <param name="limit">The largest number of placed lights.</param>
    [Theory]
    [InlineData(0.5f, 0)]
    [InlineData(300f, 0)]
    [InlineData(float.NaN, 0)]
    [InlineData(float.PositiveInfinity, 0)]
    [InlineData(16f, -1)]
    [InlineData(16f, 65537)]
    public async Task ValuesOutsideTheirRanges_AreRefusedBeforeAnyWrite(float distance, int limit)
    {
        var store = CreateStore();
        await store.LoadAsync();

        var refused = Assert.Throws<ArgumentException>(() =>
        {
            _ = store.SaveAsync(new ViewerDetailSettings { PlacedLightDistance = distance, PlacedLightLimit = limit });
        });

        Assert.Equal("settings", refused.ParamName);
        Assert.Equal(new ViewerDetailSettings(), store.Current);
        Assert.False(File.Exists(StoragePath));
    }

    /// <summary>
    ///     A number box's value becomes the distance the store keeps: put to the nearer end of 1 to 256 cells and
    ///     rounded to two decimals; an emptied box (NaN) and an infinity give nothing to save. Catches a NaN saved as
    ///     a distance, a distance past the range that the save would refuse, and more decimals than the file holds
    ///     (the value read back would differ from the one saved).
    /// </summary>
    /// <param name="input">The number box's value.</param>
    /// <param name="expected">The distance in cells, or null.</param>
    [Theory]
    [InlineData(40d, 40f)]
    [InlineData(16.126d, 16.13f)]
    [InlineData(0d, 1f)]
    [InlineData(-3d, 1f)]
    [InlineData(1000d, 256f)]
    [InlineData(double.NaN, null)]
    [InlineData(double.PositiveInfinity, null)]
    public void DistanceOf_ClampsAndRoundsAndRefusesWhatIsNotFinite(double input, float? expected)
    {
        Assert.Equal(expected, PlacedLightDetail.DistanceOf(input));
    }

    /// <summary>
    ///     A number box's value becomes the limit the store keeps: put to the nearer end of 0 to 65536, then its whole
    ///     part; an emptied box (NaN) and an infinity give nothing to save. Catches a NaN cast to a limit, a negative
    ///     limit, and a fraction rounded up (3.7 has kept 3 lights since the box was added).
    /// </summary>
    /// <param name="input">The number box's value.</param>
    /// <param name="expected">The largest number of placed lights, or null.</param>
    [Theory]
    [InlineData(64d, 64)]
    [InlineData(3.7d, 3)]
    [InlineData(-5d, 0)]
    [InlineData(70000d, 65536)]
    [InlineData(double.NaN, null)]
    [InlineData(double.NegativeInfinity, null)]
    public void LimitOf_ClampsAndTruncatesAndRefusesWhatIsNotFinite(double input, int? expected)
    {
        Assert.Equal(expected, PlacedLightDetail.LimitOf(input));
    }

    /// <summary>Writes the three keys as another session left them: off, 32.5 cells, 64 lights.</summary>
    private void SeedPlacedLighting()
    {
        var seed = new WorkflowSettingsStore(StoragePath);
        seed.Set(PlacedLightsKey, "off");
        seed.Set(PlacedLightDistanceKey, "32.5");
        seed.Set(PlacedLightLimitKey, "64");
    }

    /// <summary>
    ///     A snapshot holding exactly <paramref name="entries" />, parsed as the app reads the file; warnings go to the
    ///     test's list.
    /// </summary>
    private ViewerDetailSettings Parse(params (string Key, string Value)[] entries)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in entries)
        {
            values[key] = value;
        }

        return ViewerDetailSettingsStore.Parse(values, _warnings.Add);
    }

    private ViewerDetailSettingsStore CreateStore()
    {
        return new ViewerDetailSettingsStore(new WorkflowSettingsStore(StoragePath), _warnings.Add);
    }

    private IReadOnlyDictionary<string, string> RawValues()
    {
        return new WorkflowSettingsStore(StoragePath).Load();
    }
}
