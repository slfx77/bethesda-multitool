using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Arena exterior background through the world source on the retail
///     Steam install: the generated cities declare ACD.EXE's sky from their own records, a wilderness window takes its
///     city's, map levels and interiors opened by file declare none, and the default moment's census.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaSkyWorldRetailTests
{
    /// <summary>The golden resource's retail picks: the name in its rows and the city's CITYDATA slot.</summary>
    private static readonly (string Pick, int Province, int Local)[] Picks =
    [
        ("north", 2, 0), ("south", 6, 2), ("highrock", 0, 0), ("blackmarsh", 7, 0), ("mw_near", 3, 18),
        ("mw_far", 3, 6), ("desert", 1, 2), ("temperate", 1, 1)
    ];

    /// <summary>
    ///     ⚑ Solitude (2:0), Senchal (6:2), North Point (0:0, seed 0), Stormhold (7:0), Markgran Forest (3:18, VOLCANO2),
    ///     Tear (3:6, VOLCANO3), Gilane (1:2, desert) and Hegathe (1:1) declare an <see cref="ArenaSkyBackground" /> whose
    ///     state is the resource row's inputs (latitude word, climate, province, point, seed; the resource took them from the
    ///     checked-in generation vectors through the record formulas) at the default moment, and whose native frame at every
    ///     default heading of the pick is ACD.EXE's own (index and colors). ⛔ Near miss: a state from another city's record,
    ///     or the record's first dword as the seed.
    /// </summary>
    [Fact]
    public async Task Cities_DeclareTheSkyFromTheirRecords()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        var rows = ArenaSkyTestData.GoldenRows();
        foreach (var (pick, province, local) in Picks)
        {
            Assert.True(catalog.TryGetEntry(ArenaWorldIds.Location(province, local), out var entry));
            var scene = await source.LoadSceneResultAsync(entry, token);
            Assert.NotNull(scene);
            var background = Assert.IsType<ArenaSkyBackground>(scene.Document.ScreenBackground);
            Assert.Same(scene.Sky, background.Renderer);
            var state = background.Renderer.State;
            var defaults = rows.Where(row => row.Name.StartsWith("default_" + pick + "_h", StringComparison.Ordinal))
                .ToList();
            Assert.NotEmpty(defaults);
            foreach (var row in defaults)
            {
                Assert.Equal((row.Minutes, row.Weather, row.Fog, row.SkyWord, row.Climate, row.Province, row.X, row.Y,
                        row.Seed),
                    (state.Minutes, state.Weather, state.Fog, state.SkyWord, state.Climate, state.Province, state.LocalX,
                        state.LocalY, state.Seed));
                var frame = background.Renderer.NativeFrame(row.Heading);
                Assert.True(row.IndexDigest == ArenaSkyTestData.IndexSha256(frame), row.Name + ": index");
                Assert.True(row.RgbDigest == ArenaSkyTestData.RgbSha256(frame.AsSpan(0, ArenaSkyTestData.GoldenBytes),
                    background.Renderer.Colors), row.Name + ": colors");
            }

            Assert.Equal(ArenaSkyState.RecommendedProvenance, state.Provenance);
        }
    }

    /// <summary>
    ///     A wilderness window keeps its city's record (review R-7): Solitude's default wilderness entry
    ///     (<c>arena/location/2:0/wilderness</c>) and one listed window of its plan both draw Solitude's state.
    ///     ⛔ Near miss: the window's own chunk as the location would change the seed and the latitude.
    /// </summary>
    [Fact]
    public async Task Wilderness_TakesItsCitysSky()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.Location(2, 0), out var city));
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.LocationWilderness(2, 0), out var wilderness));
        var window = catalog.GetChildren(wilderness.Id).First(static child =>
            child.HasScene3D && child.Id.Contains("/wilderness/window/", StringComparison.Ordinal));

        var cityState = (await source.LoadSceneResultAsync(city, token))?.Sky?.State;
        var wildernessState = (await source.LoadSceneResultAsync(wilderness, token))?.Sky?.State;
        var windowState = (await source.LoadSceneResultAsync(window, token))?.Sky?.State;

        Assert.NotNull(cityState);
        Assert.Equal(cityState, wildernessState);
        Assert.Equal(cityState, windowState);
    }

    /// <summary>
    ///     START.MIF (an interior) and IMPERIAL.MIF (a city map opened by file: one level and no INFO chunk, so City kind,
    ///     design D9) declare no background, with <see cref="ArenaWorldSky.InteriorReason" /> and
    ///     <see cref="ArenaWorldSky.NoLocationReason" /> (owner call O3). ⛔ Near miss: IMPERIAL.MIF borrowing the Imperial
    ///     City's record (the design's variant, not taken).
    /// </summary>
    [Fact]
    public async Task MapLevelsAndInteriors_HaveNoSky()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        foreach (var (id, reason) in new[]
                 {
                     ("arena/mif/START.MIF", ArenaWorldSky.InteriorReason),
                     ("arena/mif/IMPERIAL.MIF", ArenaWorldSky.NoLocationReason)
                 })
        {
            Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
            var scene = await source.LoadSceneResultAsync(entry, token);
            Assert.NotNull(scene);
            Assert.Null(scene.Document.ScreenBackground);
            Assert.Equal(reason, scene.SkyReason);
        }
    }

    /// <summary>
    ///     The census section 7 of the design told the owner (the review's check R3 recomputed it; finding R-9 defines the
    ///     criterion): at minute 346,320, over the 256 cities of provinces 0 to 7, an object is in view when, at any of the
    ///     512 headings, its rectangle passes 0000:E4D2's test in the play view (x &lt; 319, x + w &gt; 0, y + h &gt; 0,
    ///     y &lt; 73; moon 1 also needs its top-left x &gt;= 0) or, for the volcano, its horizontal extent overlaps columns 0
    ///     to 318 in front of the viewer. The noon sun is in view in 5 (0:6, 0:7, 2:0, 2:1, 2:2), moon 1 in 39, VOLCANO2 is
    ///     placed in 30 and VOLCANO3 in 2 (all 32 in view at some heading), and 32 seeds are 0 (High Rock). The Imperial City
    ///     (8:0) is not counted: its checked-in vector carries no global position (review R-27). This census pins the figures
    ///     the owner was told, not the rule (the golden states pin the rule): the other readings the review scored, moon 1
    ///     without its x &gt;= 0 test and the sun at the 64 headings of step 8, give the same 39 and 5. ⛔ Near misses: the
    ///     record's first dword (the wilderness seed) as the sky's seed leaves no seed at 0, and a latitude word other than
    ///     the record's +0x2C moves the sun's cities.
    /// </summary>
    [Fact]
    public void DefaultMoment_ShowsWhatTheOwnerWasTold()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        using var generator = ArenaWorldGenerator.Open(ArchiveReader.Opener, root);
        Assert.NotNull(generator.SkyTables);
        var trig = new ArenaSkyTrig(generator.SkyTables);
        var sun = ArenaImgDecoder.Decode(Read(generator, ArenaSkyRules.SunFileName), ArenaSkyRules.SunFileName).Image;
        var moon = ArenaDfaDecoder.Decode(Read(generator, ArenaSkyRules.Moon1FileName))[0];
        var volcano2Width = ArenaDfaDecoder.Decode(Read(generator, ArenaSkyRules.Volcano2FileName))[0].Width;
        var volcano3Width = ArenaImgDecoder.Decode(Read(generator, ArenaSkyRules.Volcano3FileName),
            ArenaSkyRules.Volcano3FileName).Image.Width;
        Assert.Equal((122, 179), (volcano2Width, volcano3Width));
        int sunCities = 0, moonCities = 0, volcano2 = 0, volcano3 = 0, volcanoInView = 0, seedZero = 0;
        var sunNames = new List<string>();
        for (var province = 0; province < 8; province++)
        {
            for (var local = 0; local < 32; local++)
            {
                var state = ArenaSkyState.Recommended(generator.Cities.Record(province, local));
                var (sunSeen, moonSeen) = SunAndMoonInView(trig, state, sun, moon);
                if (sunSeen)
                {
                    sunCities++;
                    sunNames.Add(FormattableString.Invariant($"{province}:{local}"));
                }

                moonCities += moonSeen ? 1 : 0;
                seedZero += state.Seed == 0 ? 1 : 0;
                if (ArenaSkyRules.Volcano(state.Province, state.LocalX, state.LocalY) is not { } volcano)
                {
                    continue;
                }

                var near = volcano.FileName == ArenaSkyRules.Volcano2FileName;
                volcano2 += near ? 1 : 0;
                volcano3 += near ? 0 : 1;
                volcanoInView += VolcanoInView(trig, volcano.Angle, near ? volcano2Width : volcano3Width) ? 1 : 0;
            }
        }

        Assert.Equal(new[] { "0:6", "0:7", "2:0", "2:1", "2:2" }, sunNames);
        Assert.Equal((5, 39, 30, 2, 32, 32), (sunCities, moonCities, volcano2, volcano3, volcanoInView, seedZero));
    }

    private static (bool Sun, bool Moon) SunAndMoonInView(ArenaSkyTrig trig, ArenaSkyState state, IndexedBitmap sun,
        IndexedBitmap moon)
    {
        bool sunSeen = false, moonSeen = false;
        var (y1, z1, _) = trig.RotateYz(ArenaSkyRules.Moon1Y, 0, (state.Date & 31) << 4);
        for (var heading = 0; heading < 512; heading++)
        {
            var (sx, sy, sunHidden) = trig.SkyPoint(0, ArenaSkyRules.SunY, 0, state.Ccfe, state.SkyWord,
                ArenaSkyRules.SunTilt, heading);
            sunSeen |= !sunHidden && InRectangle(159 + sx, 73 + sy, sun.Width, sun.Height);
            var (mx, my, moonHidden) = trig.SkyPoint(0, y1, z1, state.Ccfe, state.SkyWord, ArenaSkyRules.Moon1Tilt,
                heading);
            moonSeen |= !moonHidden && 159 + mx >= 0 && InRectangle(159 + mx, 73 + my, moon.Width, moon.Height);
        }

        return (sunSeen, moonSeen);
    }

    private static bool InRectangle(int x, int y, int width, int height)
    {
        return x < 319 && x + width > 0 && y + height > 0 && y < 73;
    }

    private static bool VolcanoInView(ArenaSkyTrig trig, int angle, int width)
    {
        var (dx, dz) = trig.Ring(angle);
        for (var heading = 0; heading < 512; heading++)
        {
            var (screen, visible) = trig.ProjectRing(dx, dz, heading);
            var left = screen - (width >> 1);
            if (visible && left < 319 && left + width > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static byte[] Read(ArenaWorldGenerator generator, string name)
    {
        var bytes = generator.Library.ReadFile(name, out _);
        Assert.True(bytes is not null, "the install holds no " + name);
        return bytes;
    }

    private static ArenaWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        return ArenaWorldSource.Open(root);
    }
}
