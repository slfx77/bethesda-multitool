using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

public sealed class FalloutLoadedWeatherPaletteTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    public void CompleteWeatherWithoutNam0RendersItsInitializedRows(BethesdaGame game, bool bigEndian)
    {
        var weather = Parse(game, bigEndian, ("EDID", NullTermString("NoPalette")));
        Assert.Empty(weather.Colors);
        Assert.Equal(10, weather.RenderColors.Count);
        var noon = AtmosphereState.Resolve(12f, weather, game: game);
        Assert.Equal(Vector3.Zero, noon.SunColor);
        Assert.Equal(Vector3.Zero, noon.FogColor);
        Assert.True(noon.SunIntensity > 0);
        var clone = Assert.Single(RecordCollectionFormIdRebaser.Rebase(new RecordCollection
        {
            Weather = [weather], Game = game
        }, id => id + 1).Weather);
        Assert.Equal(weather.FormId + 1, clone.FormId);
        Assert.Empty(clone.Colors);
        Assert.Equal(10, clone.RenderColors.Count);
        Assert.NotEqual(Vector3.Zero, AtmosphereState.Resolve(12f, null, game: game).SunColor);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NewVegasLegacyBlockCopiesFourOfSixSlots(bool bigEndian)
    {
        var legacy = new byte[160];
        // DLC01PittWthrFXEmit01 in FalloutNV.esm, row 4 / Day.
        WriteColor(legacy.AsSpan(68), 0x009EBACF, bigEndian);
        var weather = Parse(BethesdaGame.FalloutNewVegas, bigEndian, ("NAM0", legacy));
        Assert.Equal(new WeatherRgba(207, 186, 158, 0), weather.Colors[4].Day);
        Assert.Null(weather.Colors[4].Bands.HighNoon);
        Assert.Equal(default(WeatherRgba), weather.RenderColors[4].Bands.HighNoon);
        Assert.Equal(Vector3.Zero, AtmosphereState.Resolve(12f, weather, game: BethesdaGame.FalloutNewVegas).SunColor);

        var full = new byte[240];
        WriteColor(full.AsSpan(112), 0x00AAE3FF, bigEndian);
        weather = Parse(BethesdaGame.FalloutNewVegas, bigEndian, ("NAM0", full), ("NAM0", legacy));
        Assert.Equal(10, weather.Colors.Count);
        Assert.Null(weather.Colors[4].Bands.HighNoon);
        Assert.Equal(new WeatherRgba(207, 186, 158, 0), weather.RenderColors[4].Day);
        Assert.Equal(new WeatherRgba(255, 227, 170, 0), weather.RenderColors[4].Bands.HighNoon);
    }

    [Fact]
    public void UnreadableOrUnqualifiedWeatherKeepsItsStoredProjection()
    {
        Assert.Empty(Parse(BethesdaGame.Fallout3, true, ("EDID", NullTermString("NoPalette"))).RenderColors);
        Assert.Empty(Parse(BethesdaGame.Fallout4, false, ("EDID", NullTermString("NoPalette"))).RenderColors);
        // The PC loader ignores a complete NAM0 of the wrong length.
        var ignored = Parse(BethesdaGame.Fallout3, false, ("NAM0", new byte[4]));
        Assert.Empty(ignored.Colors);
        Assert.Equal(10, ignored.RenderColors.Count);
        Assert.Equal(Vector3.Zero, AtmosphereState.Resolve(12f, ignored, game: BethesdaGame.Fallout3).SunColor);
        var truncated = BuildRecordBytes(0x92BC8, "WTHR", false, ("NAM0", new byte[4]));
        BinaryPrimitives.WriteUInt16LittleEndian(truncated.AsSpan(28), 5);
        Assert.Empty(ParseBytes(BethesdaGame.FalloutNewVegas, false, truncated).RenderColors);
    }

    private static void WriteColor(Span<byte> target, uint packed, bool bigEndian)
    {
        if (bigEndian) BinaryPrimitives.WriteUInt32BigEndian(target, packed);
        else BinaryPrimitives.WriteUInt32LittleEndian(target, packed);
    }

    private static WeatherRecord Parse(BethesdaGame game, bool bigEndian, params (string, byte[])[] subs) =>
        ParseBytes(game, bigEndian, BuildRecordBytes(0x92BC8, "WTHR", bigEndian, subs));

    private static WeatherRecord ParseBytes(BethesdaGame game, bool bigEndian, byte[] bytes)
    {
        const ushort version = 15;
        if (bigEndian) BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(20), version);
        else BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(20), version);
        var record = new DetectedMainRecord("WTHR", (uint)(bytes.Length - 24), 0, 0x92BC8, 0, bigEndian)
        {
            FormVersion = version
        };
        var context = new RecordParserContext(new EsmRecordScanResult { Game = game, MainRecords = [record] },
            null, new ByteArrayMemoryAccessor(bytes), bytes.Length, null);
        return Assert.Single(new MiscEnvironmentHandler(context).ParseWeather());
    }
}
