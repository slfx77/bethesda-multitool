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

public sealed class SkyrimLoadedWeatherPaletteTests
{
    private static readonly WeatherRgba White = new(255, 255, 255, 0);

    [Fact]
    public void LoadedWeatherWithoutNam0UsesInitializedColoursAndRebasesWithoutAuthoringThem()
    {
        var weather = Parse(BethesdaGame.Skyrim, 40, ("EDID", NullTermString("NoPalette")));
        Assert.Empty(weather.Colors);
        Assert.Equal(17, weather.RenderColors.Count);
        Assert.Equal(default(WeatherRgba), weather.RenderColors[4].Day);
        Assert.Equal(White, weather.RenderColors[14].Night);
        Assert.Equal(White, weather.RenderColors[15].Sunrise);
        Assert.Equal(White, weather.RenderColors[16].Sunset);
        var noon = AtmosphereState.Resolve(12f, weather, game: BethesdaGame.Skyrim);
        Assert.Equal(Vector3.Zero, noon.SunColor);
        Assert.Equal(Vector3.Zero, noon.FogColor);

        var rebased = RecordCollectionFormIdRebaser.Rebase(new RecordCollection
        {
            Weather = [weather], Game = BethesdaGame.Skyrim
        }, id => id + 1);
        var clone = Assert.Single(rebased.Weather);
        Assert.Equal(weather.FormId + 1, clone.FormId);
        Assert.Empty(clone.Colors);
        Assert.Equal(17, clone.RenderColors.Count);
        Assert.Equal(White, clone.RenderColors[16].Night);
        Assert.Empty(Parse(BethesdaGame.Fallout4, 40, ("EDID", NullTermString("OtherTitle"))).RenderColors);
    }

    [Theory]
    [InlineData(31, 208, true)]
    [InlineData(35, 224, true)]
    [InlineData(36, 224, false)]
    [InlineData(40, 272, false)]
    public void ShortNam0ClearsTailAndAppliesFormVersionFixup(ushort version, int size, bool expectedWhite)
    {
        var bytes = new byte[size];
        // TESTCloudyRain's four physical sunlight colours, present in both Skyrim masters.
        Convert.FromHexString("C4844100BEB4AA00D46F31001A3A5100").CopyTo(bytes, 64);
        // A zero RGB triplet with a nonzero fourth byte is a nonzero packed effect colour.
        bytes[151] = 7;
        var weather = Parse(BethesdaGame.Skyrim, version, ("NAM0", bytes));
        Assert.Equal(size / 16, weather.Colors.Count);
        Assert.Equal(default(WeatherRgba), weather.Colors[9].Sunrise);
        Assert.Equal(new WeatherRgba(196, 132, 65, 0), weather.RenderColors[9].Sunrise);
        Assert.Equal(new WeatherRgba(0, 0, 0, 7), weather.RenderColors[9].Day);
        Assert.Equal(expectedWhite ? White : default, weather.RenderColors[14].Night);
        Assert.Equal(default(WeatherRgba), weather.RenderColors[15].Day);
    }

    [Fact]
    public void PresentNam0UsesTheExactByteBoundaryAndLaterGlareSubrecordsWin()
    {
        var near = new byte[192];
        near[16] = 59;
        var glare = Enumerable.Repeat((byte)33, 16).ToArray();
        var weather = Parse(BethesdaGame.Skyrim, 40, ("NAM2", glare), ("NAM0", near), ("NAM3", glare));
        Assert.Equal(new WeatherRgba(59, 0, 0, 0), weather.RenderColors[12].Sunrise);
        Assert.Equal(default(WeatherRgba), weather.RenderColors[16].Day);
        Assert.Equal(new WeatherRgba(33, 33, 33, 33), weather.RenderColors[15].Night);
        Assert.NotNull(weather.MoonGlareColor); // raw NAM2 remains available to the record view
        var resolved = AtmosphereState.Resolve(12f, weather, game: BethesdaGame.Skyrim);
        Assert.Equal(33 / 255f, resolved.SunGlareColor.X, 6);
        Assert.Equal(0f, resolved.MoonGlareColor.X);
        var moonOnly = Parse(BethesdaGame.Skyrim, 40, ("NAM2", glare));
        Assert.Null(moonOnly.SunGlareColor);
        Assert.Equal(new WeatherRgba(33, 33, 33, 33), moonOnly.MoonGlareColor!.Day);
        var partial = near.Concat(new byte[] { 86 }).ToArray();
        weather = Parse(BethesdaGame.Skyrim, 40, ("NAM0", partial));
        Assert.Equal(12, weather.Colors.Count);
        Assert.Equal(new WeatherRgba(86, 0, 0, 0), weather.RenderColors[12].Sunrise);
    }

    private static WeatherRecord Parse(BethesdaGame game, ushort version, params (string, byte[])[] subs)
    {
        const uint id = 0x0002E7AB;
        var bytes = BuildRecordBytes(id, "WTHR", false, subs);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(20), version);
        var record = new DetectedMainRecord("WTHR", (uint)(bytes.Length - 24), 0, id, 0, false) { FormVersion = version };
        var context = new RecordParserContext(new EsmRecordScanResult { Game = game, MainRecords = [record] },
            null, new ByteArrayMemoryAccessor(bytes), bytes.Length, null);
        return Assert.Single(new MiscEnvironmentHandler(context).ParseWeather());
    }
}
