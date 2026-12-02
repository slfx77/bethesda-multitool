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

    [Fact]
    public void StarfieldIsDrawnUnlitWithItsReason()
    {
        var light = MapDaylightResolver.Resolve(Data(BethesdaGame.Starfield), null, 12f, out var reason);

        Assert.Null(light);
        Assert.Contains("Starfield", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void NoClimateMeansNoLightNotThePlaceholderPalette()
    {
        // Near miss: AtmosphereState.Resolve with weather null, which draws the invented clear-day palette (PAL-01).
        var world = new WorldspaceRecord { FormId = 0x3C };
        var light = MapDaylightResolver.Resolve(Data(BethesdaGame.Skyrim, [world]), world, 12f, out var reason);

        Assert.Null(light);
        Assert.Contains("no climate", reason, StringComparison.Ordinal);
    }

    [Fact]
    public void TheClimatesFirstUngatedWeatherLightsTheMap()
    {
        var gated = new WeatherRecord { FormId = 0x101 };
        var clear = new WeatherRecord { FormId = 0x102 };
        var climate = new ClimateRecord
        {
            FormId = 0x200, EditorId = "WastelandClimate",
            WeatherTypes = [new ClimateWeatherEntry(0x101, 20, 0x999), new ClimateWeatherEntry(0x102, 80, 0)]
        };
        var weathers = new Dictionary<uint, WeatherRecord> { [0x101] = gated, [0x102] = clear };

        Assert.Same(clear, MapDaylightResolver.ClimateDefaultWeather(climate, weathers));
        var allGated = climate with { WeatherTypes = [new ClimateWeatherEntry(0x101, 20, 0x999)] };
        Assert.Same(gated, MapDaylightResolver.ClimateDefaultWeather(allGated, weathers));
        Assert.Null(MapDaylightResolver.ClimateDefaultWeather(null, weathers));

        var world = new WorldspaceRecord { FormId = 0x3C, ClimateFormId = 0x200 };
        var light = MapDaylightResolver.Resolve(Data(BethesdaGame.Skyrim, [world],
            new Dictionary<uint, ClimateRecord> { [0x200] = climate }, weathers), world, 6.5f, out var reason);

        Assert.NotNull(light);
        Assert.Null(reason);
        Assert.Equal(6.5f, light.Hour);
        Assert.Equal(BethesdaGame.Skyrim, light.Game);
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
        Assert.Same(exact, MapDaylightResolver.ResolveClimate(BethesdaGame.Skyrim, without, [without], climates));
        Assert.Same(fallback, MapDaylightResolver.DefaultClimate(
            new Dictionary<uint, ClimateRecord> { [0x201] = own, [0x202] = fallback }));
        Assert.Null(MapDaylightResolver.ResolveClimate(BethesdaGame.Skyrim, null, [], climates));

        var parent = new WorldspaceRecord { FormId = 0x20, ClimateFormId = 0x201 };
        var child = new WorldspaceRecord
        {
            FormId = 0x21, ClimateFormId = 0x203, ParentWorldspaceFormId = 0x20, ParentUseFlags = 1 << 4
        };
        Assert.Same(own,
            MapDaylightResolver.ResolveClimate(BethesdaGame.FalloutNewVegas, child, [parent, child], climates));
        Assert.Same(exact, MapDaylightResolver.ResolveClimate(BethesdaGame.Skyrim, child, [parent, child], climates));
    }

    private static AtmosphereState.Resolved Atmosphere(Vector3 sunToLight, Vector3 sunColor, Vector3 ambient)
    {
        return AtmosphereState.Resolve(12f, game: BethesdaGame.FalloutNewVegas) with
        {
            SunWorldDirection = sunToLight, SunColor = sunColor, AmbientColor = ambient, DirectionalAmbient = null
        };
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
