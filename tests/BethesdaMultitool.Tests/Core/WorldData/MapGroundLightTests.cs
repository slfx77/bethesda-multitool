using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     The 2D map's ground light (owner decision of December 2): each game's sun and ambient at the chosen hour through
///     the lit branch of the 3D terrain shader, <c>max(ambient(N) * AmbientLightScale + SunColor * saturate(N . L), 0)</c>
///     (terrain_textured.frag.hlsl AtmosphereLight), the weather picked as the 3D view picks it, and no placeholder
///     palette when none resolves.
/// </summary>
public sealed class MapGroundLightTests
{
    private const float Tolerance = 1e-5f;

    [Fact]
    public void FlatAmbientPlusTheSunOnTheNormalAsTheTerrainShaderLights()
    {
        // Near misses: the old 2D hillshade (0.5 floor, fixed north-west sun), a clamp at 1 (the shader has none), the
        // ambient left out where the sun is behind the slope.
        var game = BethesdaGame.FalloutNewVegas;
        var light = MapGroundLight.FromAtmosphere(Atmosphere(new Vector3(0f, 0f, 1f), new Vector3(0.9f, 0.8f, 0.7f),
            new Vector3(0.6f, 0.5f, 0.4f)), game, 12f);
        var scale = GameProfiles.For(game).AmbientLightScale;

        AssertClose(new Vector3(0.6f, 0.5f, 0.4f) * scale + new Vector3(0.9f, 0.8f, 0.7f), light.ShadeAt(Vector3.UnitZ));
        var slope = Vector3.Normalize(new Vector3(1f, 0f, 1f));
        AssertClose(new Vector3(0.6f, 0.5f, 0.4f) * scale + new Vector3(0.9f, 0.8f, 0.7f) * slope.Z,
            light.ShadeAt(new Vector3(1f, 0f, 1f)));
        AssertClose(new Vector3(0.6f, 0.5f, 0.4f) * scale, light.ShadeAt(-Vector3.UnitX));
        Assert.True(light.ShadeAt(Vector3.UnitZ).X > 1f);
        Assert.Equal(12f, light.Hour);
        Assert.False(light.IsDiagnosticFlatShade);
    }

    [Fact]
    public void TheShadeIsFlooredAtZeroAsTheShaderMaxIs()
    {
        var light = MapGroundLight.FromAtmosphere(
            Atmosphere(Vector3.UnitZ, Vector3.Zero, new Vector3(-0.5f, 0.2f, -0.1f)), BethesdaGame.Oblivion, 0f);
        var scale = GameProfiles.For(BethesdaGame.Oblivion).AmbientLightScale;

        AssertClose(new Vector3(0f, 0.2f * scale, 0f), light.ShadeAt(Vector3.UnitZ));
    }

    [Fact]
    public void SkyrimLightsItsAmbientThroughTheRetailDalcRows()
    {
        // AtmosphereConstants12.From uploads Skyrim's cube as the affine rows (SkyrimDirectionalAmbientTransform); another
        // game keeps the flat ambient unless the authored-sky override uploads its cube. Near miss: the flat ambient.
        Assert.SkipWhen(AuthoredSkyArchitecture.ExplicitOverride is not null,
            "The authored-sky override is set in this environment.");
        var cube = new AtmosphereState.ResolvedAmbientCube(new Vector3(0.9f, 0.1f, 0.1f), new Vector3(0.1f, 0.9f, 0.1f),
            new Vector3(0.2f, 0.2f, 0.6f), new Vector3(0.3f, 0.3f, 0.3f), new Vector3(0.5f, 0.6f, 0.7f),
            new Vector3(0.05f, 0.05f, 0.05f));
        var atmosphere = Atmosphere(Vector3.UnitZ, Vector3.Zero, new Vector3(0.25f)) with { DirectionalAmbient = cube };
        var skyrim = MapGroundLight.FromAtmosphere(atmosphere, BethesdaGame.Skyrim, 12f);
        var rows = SkyrimDirectionalAmbientTransform.Create(cube);
        var normal = Vector3.Normalize(new Vector3(0.3f, -0.4f, 0.8f));
        var homogeneous = new Vector4(normal, 1f);
        var expected = new Vector3(Vector4.Dot(rows.Row0, homogeneous), Vector4.Dot(rows.Row1, homogeneous),
            Vector4.Dot(rows.Row2, homogeneous)) * GameProfiles.For(BethesdaGame.Skyrim).AmbientLightScale;

        AssertClose(Vector3.Max(expected, Vector3.Zero), skyrim.ShadeAt(normal));
        var fallout = MapGroundLight.FromAtmosphere(atmosphere, BethesdaGame.FalloutNewVegas, 12f);
        AssertClose(new Vector3(0.25f) * GameProfiles.For(BethesdaGame.FalloutNewVegas).AmbientLightScale,
            fallout.ShadeAt(normal));
    }

    [Fact]
    public void TheFlatDiagnosticIsTheShadersLightingOffBranch()
    {
        // 0.4 + 0.6 * saturate(N . normalize(0.5, 0.5, 1)): labelled a diagnostic, no game's light.
        var light = MapGroundLight.FlatDiagnostic;

        Assert.True(light.IsDiagnosticFlatShade);
        AssertClose(new Vector3(0.4f + 0.6f / MathF.Sqrt(1.5f)), light.ShadeAt(Vector3.UnitZ));
        AssertClose(Vector3.One, light.ShadeAt(new Vector3(0.5f, 0.5f, 1f)));
        AssertClose(new Vector3(0.4f), light.ShadeAt(new Vector3(-1f, -1f, 0f)));
    }

    /// <summary>
    ///     Shaded relief (owner request of December 21) is the same light on slopes <c>ReliefSteepness</c> times steeper.
    ///     A slope of 1 in 8 is shaded as the plain light shades 5.12 in 8, level ground keeps its shade, and moving the
    ///     sun from east to west swaps the bright side. Near misses: a relief that darkens level ground, one with a fixed
    ///     light, one that ignores the sun's colour.
    /// </summary>
    [Fact]
    public void ReliefIsTheSameLightOnSteeperSlopes()
    {
        var game = BethesdaGame.FalloutNewVegas;
        var sun = new Vector3(0.9f, 0.8f, 0.7f);
        var ambient = new Vector3(0.3f, 0.25f, 0.2f);
        var toEast = Vector3.Normalize(new Vector3(1f, 0f, 1f));
        var morning = MapGroundLight.FromAtmosphere(Atmosphere(toEast, sun, ambient), game, 8f);
        var evening = MapGroundLight.FromAtmosphere(
            Atmosphere(toEast with { X = -toEast.X }, sun, ambient), game, 18f);
        var eastSlope = new Vector3(1f, 0f, 8f);
        var westSlope = new Vector3(-1f, 0f, 8f);

        AssertClose(morning.ShadeAt(new Vector3(MapGroundLight.ReliefSteepness, 0f, 8f)),
            morning.WithRelief().ShadeAt(eastSlope));
        AssertClose(morning.ShadeAt(Vector3.UnitZ), morning.WithRelief().ShadeAt(Vector3.UnitZ));
        Assert.Equal(8f, morning.WithRelief().Hour);

        float Contrast(MapGroundLight light) => light.ShadeAt(eastSlope).X - light.ShadeAt(westSlope).X;
        Assert.True(Contrast(morning.WithRelief()) > 3f * Contrast(morning));
        Assert.True(Contrast(evening.WithRelief()) < -3f * Contrast(morning));
        // No sun (a night's ambient alone): nothing to cast a relief, so the ground is not shaded by an invented light.
        var dark = MapGroundLight.FromAtmosphere(Atmosphere(toEast, Vector3.Zero, ambient), game, 0f);
        AssertClose(dark.ShadeAt(eastSlope), dark.WithRelief().ShadeAt(eastSlope));
        // Lighting off keeps the flat diagnostic's fixed sun, on the steeper slope.
        AssertClose(MapGroundLight.FlatDiagnostic.ShadeAt(new Vector3(MapGroundLight.ReliefSteepness, 0f, 8f)),
            MapGroundLight.FlatDiagnostic.WithRelief().ShadeAt(eastSlope));
        Assert.True(MapGroundLight.FlatDiagnostic.WithRelief().IsDiagnosticFlatShade);
    }

    [Fact]
    public void StarfieldIsDrawnUnlitWithItsReason()
    {
        var light = MapDaylightResolver.Resolve(Data(BethesdaGame.Starfield), null, 12f, null, out var reason);

        Assert.Null(light);
        Assert.Contains("Starfield", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void NoClimateMeansNoLightNotThePlaceholderPalette()
    {
        // Near miss: AtmosphereState.Resolve with weather null, which draws the invented clear-day palette (PAL-01).
        var world = new WorldspaceRecord { FormId = 0x3C };
        var light = MapDaylightResolver.Resolve(Data(BethesdaGame.Skyrim, [world]), world, 12f, null, out var reason);

        Assert.Null(light);
        Assert.Contains("no climate", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TheClimatesFirstUngatedWeatherLightsTheMap()
    {
        const BethesdaGame game = BethesdaGame.Fallout3;
        var gated = new WeatherRecord { FormId = 0x101 };
        var clear = new WeatherRecord { FormId = 0x102 };
        var climate = new ClimateRecord
        {
            FormId = 0x200, EditorId = "WastelandClimate",
            WeatherTypes = [new ClimateWeatherEntry(0x101, 20, 0x999), new ClimateWeatherEntry(0x102, 80, 0)]
        };
        var weathers = new Dictionary<uint, WeatherRecord> { [0x101] = gated, [0x102] = clear };

        Assert.Same(clear, MapDaylightResolver.ClimateDefaultWeather(climate, weathers, game));
        var allGated = climate with { WeatherTypes = [new ClimateWeatherEntry(0x101, 20, 0x999)] };
        Assert.Same(gated, MapDaylightResolver.ClimateDefaultWeather(allGated, weathers, game));
        Assert.Null(MapDaylightResolver.ClimateDefaultWeather(null, weathers, game));

        var world = new WorldspaceRecord { FormId = 0x3C, ClimateFormId = 0x200 };
        var light = MapDaylightResolver.Resolve(Data(game, [world],
            new Dictionary<uint, ClimateRecord> { [0x200] = climate }, weathers), world, 6.5f, null, out var reason);

        Assert.NotNull(light);
        Assert.Null(reason);
        Assert.Equal(6.5f, light.Hour);
        Assert.Equal(game, light.Game);
    }

    [Fact]
    public void TheMapsWeatherChoiceReplacesTheClimateDefault()
    {
        // Owner request of December 18: the map's Weather list lights the ground, the water and the overlay. Near
        // misses: the choice ignored (the climate default's light), the choice applied to Starfield (no weather route),
        // a world without a climate left unlit although a weather was picked.
        const BethesdaGame game = BethesdaGame.Fallout3;
        var red = Weather(0x102, new WeatherRgba(200, 40, 40, 255));
        var blue = Weather(0x103, new WeatherRgba(40, 40, 200, 255));
        var climate = new ClimateRecord
        {
            FormId = 0x200,
            EditorId = "WastelandClimate",
            WeatherTypes = [new ClimateWeatherEntry(0x102, 100, 0)]
        };
        var weathers = new Dictionary<uint, WeatherRecord> { [0x102] = red, [0x103] = blue };
        var world = new WorldspaceRecord { FormId = 0x3C, ClimateFormId = 0x200 };
        var data = Data(game, [world], new Dictionary<uint, ClimateRecord> { [0x200] = climate }, weathers);

        Assert.Same(red, MapDaylightResolver.ResolveWeather(data, world, null));
        Assert.Same(blue, MapDaylightResolver.ResolveWeather(data, world, blue));
        Assert.Null(MapDaylightResolver.ResolveWeather(Data(BethesdaGame.Starfield, [world],
            new Dictionary<uint, ClimateRecord> { [0x200] = climate }, weathers), world, blue));

        var byDefault = MapDaylightResolver.Resolve(data, world, 12f, null, out _);
        var pickedDefault = MapDaylightResolver.Resolve(data, world, 12f, red, out _);
        var picked = MapDaylightResolver.Resolve(data, world, 12f, blue, out var reason);
        Assert.NotNull(byDefault);
        Assert.NotNull(pickedDefault);
        Assert.NotNull(picked);
        Assert.Null(reason);
        var up = Vector3.UnitZ;
        AssertClose(byDefault.ShadeAt(up), pickedDefault.ShadeAt(up));
        var blueShade = picked.ShadeAt(up);
        Assert.True(blueShade.Z > blueShade.X + 0.1f, $"the picked blue sun lights the ground: {blueShade}");
        Assert.True(byDefault.ShadeAt(up).X > byDefault.ShadeAt(up).Z + 0.1f,
            $"the climate default's red sun lights it: {byDefault.ShadeAt(up)}");

        var noClimate = new WorldspaceRecord { FormId = 0x3D };
        var noClimateData = Data(game, [noClimate], weathers: weathers);
        Assert.Null(MapDaylightResolver.Resolve(noClimateData, noClimate, 12f, null, out _));
        Assert.NotNull(MapDaylightResolver.Resolve(noClimateData, noClimate, 12f, blue, out _));
    }

    [Fact]
    public void ClimatesArePickedAsTheThreeDViewPicksThem()
    {
        // CNAM first; without one the loaded default (DefaultClimate, then *Default*, then the first); Fallout 3 and New
        // Vegas through the parent's inherited climate (PNAM bit 4).
        var own = new ClimateRecord { FormId = 0x201, EditorId = "OwnClimate" };
        var fallback = new ClimateRecord { FormId = 0x202, EditorId = "NVDefaultClimate" };
        var exact = new ClimateRecord { FormId = 0x203, EditorId = "DefaultClimate" };
        var climates = new Dictionary<uint, ClimateRecord> { [0x201] = own, [0x202] = fallback, [0x203] = exact };
        var withClimate = new WorldspaceRecord { FormId = 0x10, ClimateFormId = 0x201 };
        var without = new WorldspaceRecord { FormId = 0x11 };

        Assert.Same(own, MapDaylightResolver.ResolveClimate(BethesdaGame.Skyrim, withClimate, [withClimate], climates));
        Assert.Null(MapDaylightResolver.ResolveClimate(BethesdaGame.Skyrim, without, [without], climates));
        Assert.Same(fallback, MapDaylightResolver.DefaultClimate(BethesdaGame.Unknown,
            new Dictionary<uint, ClimateRecord> { [0x201] = own, [0x202] = fallback }));
        Assert.Null(MapDaylightResolver.ResolveClimate(BethesdaGame.Skyrim, null, [], climates));

        var parent = new WorldspaceRecord { FormId = 0x20, ClimateFormId = 0x201 };
        var child = new WorldspaceRecord
        {
            FormId = 0x21, ClimateFormId = 0x203, ParentWorldspaceFormId = 0x20, ParentUseFlags = 1 << 4
        };
        Assert.Same(own,
            MapDaylightResolver.ResolveClimate(BethesdaGame.FalloutNewVegas, child, [parent, child], climates));
        Assert.Same(own, MapDaylightResolver.ResolveClimate(BethesdaGame.Skyrim, child, [parent, child], climates));
    }

    [Fact]
    public void OblivionResolvesItsDefaultByNumericIdentityAndPrefersAnAuthoredCnam()
    {
        var renamed = new ClimateRecord { FormId = 0x15F, EditorId = "RenamedOverride" };
        var decoy = new ClimateRecord { FormId = 0x800, EditorId = "DefaultClimate" };
        var climates = new Dictionary<uint, ClimateRecord> { [decoy.FormId] = decoy, [renamed.FormId] = renamed };
        var world = new WorldspaceRecord { FormId = 0x3C };
        Assert.Same(renamed, MapDaylightResolver.ResolveClimate(BethesdaGame.Oblivion, world, [world], climates));

        var withCnam = world with { ClimateFormId = decoy.FormId };
        Assert.Same(decoy, MapDaylightResolver.ResolveClimate(BethesdaGame.Oblivion, withCnam, [withCnam], climates));
        Assert.Null(MapDaylightResolver.ResolveClimate(BethesdaGame.Oblivion, null, [], climates));
    }

    [Fact]
    public void OblivionBuildsTheExecutableClimateWhenItsReservedFormIsAbsent()
    {
        var world = new WorldspaceRecord { FormId = 0x3C };
        var climates = new Dictionary<uint, ClimateRecord> { [7] = new() { FormId = 7, EditorId = "DefaultClimate" } };
        var weathers = new Dictionary<uint, WeatherRecord> { [0x15E] = new() { FormId = 0x15E } };
        var climate = MapDaylightResolver.ResolveClimate(BethesdaGame.Oblivion, world, [world], climates, weathers);
        Assert.NotNull(climate);
        Assert.Equal(0x15Fu, climate.FormId);
        Assert.Equal(@"Sky\Stars.nif", climate.ModelPath);
        Assert.Equal(@"Sky\Sun.dds", climate.SunTexture);
        Assert.Equal(@"Sky\SunGlare.dds", climate.SunGlareTexture);
        Assert.Equal(new ClimateTimingData(36, 42, 108, 114, 0, 0xC3), climate.Timing);
        Assert.Equal(new ClimateWeatherEntry(0x15E, 100, 0), Assert.Single(climate.WeatherTypes));

        weathers.Clear();
        weathers[8] = new WeatherRecord { FormId = 8, EditorId = "DefaultWeather" };
        Assert.Empty(OblivionDefaultClimate.Resolve(climates, weathers).WeatherTypes);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void FreshFalloutWorldUsesTheRetainedDefaultForm(BethesdaGame game)
    {
        var first = new ClimateRecord { FormId = 0x201, EditorId = "NVDefaultClimate" };
        var named = new ClimateRecord { FormId = 0x202, EditorId = "DefaultClimate" };
        var engineDefault = new ClimateRecord { FormId = 0x15F, EditorId = "RenamedByAnOverride" };
        var picker = new WorldspaceRecord { FormId = 0x10 };
        var climates = new Dictionary<uint, ClimateRecord> { [first.FormId] = first, [named.FormId] = named };

        var weathers = new Dictionary<uint, WeatherRecord> { [0x15E] = new() { FormId = 0x15E } };
        Assert.Null(MapDaylightResolver.ResolveClimate(game, picker, [picker], climates, weathers));
        climates.Add(engineDefault.FormId, engineDefault);
        Assert.Same(engineDefault, MapDaylightResolver.ResolveClimate(game, picker, [picker], climates));

        var authored = picker with { ClimateFormId = first.FormId };
        Assert.Same(first, MapDaylightResolver.ResolveClimate(game, authored, [authored], climates));
        var child = new WorldspaceRecord
        {
            FormId = 0x11, ClimateFormId = named.FormId, ParentWorldspaceFormId = picker.FormId, ParentUseFlags = 1 << 4
        };
        Assert.Same(engineDefault, MapDaylightResolver.ResolveClimate(game, child, [picker, child], climates));
        Assert.Null(MapDaylightResolver.ResolveClimate(game, child, [child], climates));
    }

    [Theory]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Fallout4)]
    public void FreshCreationWorldUsesTheRetainedDefaultForm(BethesdaGame game)
    {
        var first = new ClimateRecord { FormId = 0x201, EditorId = "NVDefaultClimate" };
        var named = new ClimateRecord { FormId = 0x202, EditorId = "DefaultClimate" };
        var engineDefault = new ClimateRecord { FormId = 0x15F, EditorId = "RenamedByAnOverride" };
        var picker = new WorldspaceRecord { FormId = 0x10 };
        var climates = new Dictionary<uint, ClimateRecord> { [first.FormId] = first, [named.FormId] = named };

        var weathers = new Dictionary<uint, WeatherRecord> { [0x15E] = new() { FormId = 0x15E } };
        Assert.Null(MapDaylightResolver.ResolveClimate(game, picker, [picker], climates, weathers));
        climates.Add(engineDefault.FormId, engineDefault);
        Assert.Same(engineDefault, MapDaylightResolver.ResolveClimate(game, picker, [picker], climates));

        var authored = picker with { ClimateFormId = first.FormId };
        Assert.Same(first, MapDaylightResolver.ResolveClimate(game, authored, [authored], climates));
        var absentParent = authored with { ParentUseFlags = 1 << 4 };
        Assert.Same(first, MapDaylightResolver.ResolveClimate(game, absentParent, [absentParent], climates));
        var child = new WorldspaceRecord
        {
            FormId = 0x11, ClimateFormId = named.FormId, ParentWorldspaceFormId = picker.FormId, ParentUseFlags = 1 << 4
        };
        Assert.Same(engineDefault, MapDaylightResolver.ResolveClimate(game, child, [picker, child], climates));
        Assert.Null(MapDaylightResolver.ResolveClimate(game, child, [child], climates));
    }

    private static AtmosphereState.Resolved Atmosphere(Vector3 sunToLight, Vector3 sunColor, Vector3 ambient)
    {
        return AtmosphereState.Resolve(12f, game: BethesdaGame.FalloutNewVegas) with
        {
            SunWorldDirection = sunToLight, SunColor = sunColor, AmbientColor = ambient, DirectionalAmbient = null
        };
    }

    /// <summary>A weather whose ten NAM0 rows are a neutral gray but for its Sunlight row, <paramref name="sun" />.</summary>
    private static WeatherRecord Weather(uint formId, WeatherRgba sun)
    {
        var gray = new WeatherRgba(60, 60, 60, 255);
        var colors = new List<WeatherColor>();
        for (var i = 0; i < 10; i++)
        {
            var c = i == (int)WeatherColorType.Sunlight ? sun : gray;
            colors.Add(new WeatherColor(c, c, c, c));
        }

        return new WeatherRecord { FormId = formId, Colors = colors };
    }

    private static WorldViewData Data(BethesdaGame game, List<WorldspaceRecord>? worldspaces = null,
        IReadOnlyDictionary<uint, ClimateRecord>? climates = null,
        IReadOnlyDictionary<uint, WeatherRecord>? weathers = null)
    {
        return new WorldViewData
        {
            Game = game,
            Worldspaces = worldspaces ?? [],
            InteriorCells = [],
            BoundsIndex = [],
            CategoryIndex = [],
            Resolver = FormIdResolver.Empty,
            MapMarkers = [],
            MarkersByWorldspace = new Dictionary<uint, List<PlacedReference>>(),
            AllCells = [],
            CellByFormId = new Dictionary<uint, CellRecord>(),
            PlacedRefs = PlacedRefIndex.Empty,
            UnlinkedExteriorCells = [],
            UnlinkedMapMarkers = [],
            ClimatesByFormId = climates ?? new Dictionary<uint, ClimateRecord>(),
            WeathersByFormId = weathers ?? new Dictionary<uint, WeatherRecord>()
        };
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) <= Tolerance, $"expected {expected}, got {actual}");
    }
}
