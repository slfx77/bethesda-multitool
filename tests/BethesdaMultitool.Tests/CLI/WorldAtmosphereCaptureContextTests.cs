// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     The platform-neutral half of <c>render world --hour</c>: admission, the climate/weather/GMST route and the
///     resolved atmosphere. Packing into the b3 bytes and the native capture are WINDOWS_GUI code.
/// </summary>
public sealed class WorldAtmosphereCaptureContextTests
{
    /// <summary>
    ///     --hour is admitted for Fallout 3, New Vegas and Fallout 4. This is the test the command cannot
    ///     carry: on the portable build the command returns 2 for every valid request (design review DR-05). Near
    ///     miss: Skyrim and Oblivion remain unsupported for capture lighting.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Skyrim, false)]
    [InlineData(BethesdaGame.Oblivion, false)]
    [InlineData(BethesdaGame.Fallout4, true)]
    [InlineData(BethesdaGame.Fallout3, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    public void Create_AdmitsQualifiedFalloutFamiliesOnly(BethesdaGame game, bool admitted)
    {
        var route = Route() with { Game = game };
        if (admitted)
        {
            Assert.Equal(game, WorldAtmosphereCaptureContext.Create(route, 12f, Settings()).Game);
        }
        else
        {
            Assert.Throws<NotSupportedException>(() => WorldAtmosphereCaptureContext.Create(route, 12f, Settings()));
        }
    }

    /// <summary>The hour is a finite game hour in [0, 24); 0 and 23.99 are admitted (near miss).</summary>
    [Theory]
    [InlineData(24f)]
    [InlineData(-0.01f)]
    [InlineData(float.NaN)]
    [InlineData(float.NegativeInfinity)]
    public void Create_RefusesHoursOutsideTheDay(float hour)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => WorldAtmosphereCaptureContext.Create(Route(), hour, Settings()));
        Assert.Equal(0f, WorldAtmosphereCaptureContext.Create(Route(), 0f, Settings()).GameHour);
        Assert.Equal(23.99f, WorldAtmosphereCaptureContext.Create(Route(), 23.99f, Settings()).GameHour);
    }

    /// <summary>Lighting needs an authored climate and weather; the display grade only labels their absence.</summary>
    [Fact]
    public void Create_RefusesAMissingClimateOrWeather()
    {
        var noClimate = Route() with { World = Route().World with { ClimateFormId = 0 } };
        var noWeather = Route() with { Climates = [Route().Climates[0] with { WeatherTypes = [] }] };

        Assert.Throws<InvalidDataException>(() => WorldAtmosphereCaptureContext.Create(noClimate, 12f, Settings()));
        Assert.Throws<InvalidDataException>(() => WorldAtmosphereCaptureContext.Create(noWeather, 12f, Settings()));
        // Near miss: an explicit --weather supplies the weather a climate does not list.
        var selected = noWeather with { WeatherSelector = "SyntheticClear" };
        Assert.Equal(0x400u, WorldAtmosphereCaptureContext.Create(selected, 12f, Settings()).WeatherFormId);
    }

    /// <summary>
    ///     The context resolves exactly what AtmosphereState.ResolveWeatherTransition gives for the same hour,
    ///     weather, climate and GMSTs (the viewer's call), and reads the GMSTs by EditorID, ignoring case.
    /// </summary>
    [Fact]
    public void Resolve_EqualsTheViewersResolveWithTheSameInputs()
    {
        var context = WorldAtmosphereCaptureContext.Create(Route(), 19.5f, Settings());
        var climate = AtmosphereState.ClimateTiming.FromClimateData(Route().Climates[0].Timing);
        var expected = AtmosphereState.ResolveWeatherTransition(19.5f, Route().Weathers[0], null, 1f, climate, true,
            BethesdaGame.FalloutNewVegas, 600f, 300f, 2f, 50f);

        Assert.Equal((600f, 300f, 50f, 2f),
            (context.SunXExtreme, context.SunYExtreme, context.SunZExtreme, context.SunAlphaTransitionHours));
        Assert.Equal(0x300u, context.ClimateFormId);
        Assert.Equal(0x400u, context.WeatherFormId);
        Assert.Equal("climate-default-19.5h", context.WeatherSource);
        Assert.Equal(expected, context.Resolve());
    }

    /// <summary>
    ///     Fallout 3 and New Vegas light from the same vector at 12:00, normalize(x, 100, 100) (FO3-SUN:
    ///     Fallout3_PC.exe runs New Vegas's Sun::Update; its float32 model gives (0.628539, 0.549972, 0.549972) on
    ///     this route). The GMSTs fall back to the masters' 800 / -100 / -100. Near miss: Fallout 3's former light,
    ///     the disc's direction (0.162724, -0.142384, 0.976344), which it keeps as its billboard.
    /// </summary>
    [Fact]
    public void Resolve_GivesFallout3NewVegasSunRule()
    {
        var newVegas = WorldAtmosphereCaptureContext.Create(Route(), 12f, []).Resolve();
        var fallout3 = WorldAtmosphereCaptureContext.Create(Route() with { Game = BethesdaGame.Fallout3 }, 12f, []).Resolve();

        VectorAssert.Equal(new Vector3(0.628539f, 0.549972f, 0.549972f), newVegas.SunWorldDirection, 1e-5f);
        VectorAssert.Equal(new Vector3(0.628539f, 0.549972f, 0.549972f), fallout3.SunWorldDirection, 1e-5f);
        VectorAssert.Equal(new Vector3(0.162724f, -0.142384f, 0.976344f), fallout3.SunBillboardDirection, 1e-5f);
    }

    /// <summary>
    ///     The exterior sunlight scale is the grade's SunlightDimmer under the capture's HDR state (1 for
    ///     --imagespace none), and the receipt carries the identities and the resolved light.
    /// </summary>
    [Fact]
    public void SunlightScaleAndReceiptFollowTheGrade()
    {
        var context = WorldAtmosphereCaptureContext.Create(Route(), 12f, []);
        var neutral = new WorldTerrainImageSpace(GpuTonemapSettings.GammaAcesDefaults, null, null, "neutral", null, false);
        var dimmed = neutral with { Settings = GpuTonemapSettings.GammaAcesDefaults with { SunlightScale = 1.21f } };

        Assert.Equal(1f, context.ResolveSunlightScale(neutral));
        Assert.Equal(1.21f, context.ResolveSunlightScale(dimmed));
        var receipt = context.DescribeLighting(dimmed);
        Assert.Equal(["12", "00000300", "00000400", "climate-default-noon", "(0.628539, 0.549972, 0.549972)"],
            receipt.Take(5).Cast<string>());
        Assert.Equal("1.21", (string)receipt[6]);
    }

    /// <summary>
    ///     With --hour the placed objects draw on the material route the 3D view takes at that hour (lighting on, no
    ///     projected sun shadow, fog off, no placed lights): the reference renderer's FNV active ADT gate is set from the
    ///     bound atmosphere, as WorldView3DControl.Frame.cs sets it every frame. A source-contract test, the repo's last
    ///     resort, on the stated exception: WorldReferenceNativeCapture12 and WorldTerrainNativeCapture12 are WINDOWS_GUI
    ///     code that needs a D3D12 device, and the defect is silent (the renderer's flag defaults to false, so a capture
    ///     that never sets it draws every New Vegas material on the "lighting-disabled" fallback and still writes a lit
    ///     PNG). Near miss: the pre-change files, which never called SetFnvActiveAdtBaseState and initialized the
    ///     placed-object pass without the atmosphere.
    /// </summary>
    [Fact]
    public void HourCapture_SetsThePlacedObjectRouteGateFromTheBoundAtmosphere()
    {
        var references = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "CLI", "Rendering", "World", "WorldReferenceNativeCapture12.cs");
        var capture = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "CLI", "Rendering", "World", "WorldTerrainNativeCapture12.cs");

        SourceContract.AssertOrderIgnoringWhitespace(references,
            "_renderer = new ReferenceRenderer12(",
            "_renderer.SetFnvActiveAdtBaseState(" +
            "lightingEnabled: atmosphereLit, projectedSunShadowActive: false, fogEnabled: false);",
            "_renderer.LoadData(context.Cache, context.Cells, null);");
        Assert.Equal(1, SourceContract.CountOccurrences(references, "SetFnvActiveAdtBaseState("));
        SourceContract.AssertContainsIgnoringWhitespace(
            "_references.Initialize(_graphics, references, atmosphereLit: atmosphere is not null);", capture);
    }

    private static List<GameSettingRecord> Settings() =>
    [
        new() { EditorId = "FSUNXEXTREME", FloatValue = 600f },
        new() { EditorId = "fSunYExtreme", FloatValue = 300f },
        new() { EditorId = "fSunZExtreme", FloatValue = 50f },
        new() { EditorId = "fSunAlphaTransTime", FloatValue = 2f }
    ];

    private static WorldTerrainImageSpaceContext Route()
    {
        var day = new WeatherRgba(255, 255, 255, 255);
        var color = new WeatherColor(new WeatherRgba(200, 100, 0, 255), day, new WeatherRgba(180, 60, 20, 255),
            new WeatherRgba(20, 30, 60, 255));
        return new WorldTerrainImageSpaceContext(BethesdaGame.FalloutNewVegas,
            new WorldspaceRecord { FormId = 0x100, ClimateFormId = 0x300 }, [], [], "none")
        {
            Climates =
            [
                new ClimateRecord
                {
                    FormId = 0x300, Timing = new ClimateTimingData(36, 48, 108, 120, 0, 0x83),
                    WeatherTypes = [new(0x400, 100, 0)]
                }
            ],
            Weathers =
            [
                new WeatherRecord { FormId = 0x400, EditorId = "SyntheticClear", Colors = Enumerable.Repeat(color, 10).ToArray() }
            ]
        };
    }
}
