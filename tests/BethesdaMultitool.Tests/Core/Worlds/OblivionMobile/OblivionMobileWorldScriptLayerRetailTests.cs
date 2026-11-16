using BethesdaMultitool.Core.Worlds.OblivionMobile;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion mobile script layers on the three staged JARs, against figures
///     measured outside the C# code.
/// </summary>
/// <remarks>
///     Figures Measured on 2026-11-12 by an independent Python reading of the scripts over the three builds' Unpacked
///     folders (<c>TestOutput/mobile-20261111/OBL-MARKERS/design/measure/markers.py</c> and <c>pins.py</c>; outputs
///     <c>measure/out/markers-*.txt</c>, <c>pins.txt</c>, <c>out-totals.txt</c>); the JARs hold the same entries. The
///     l02_1 Player's walk target is Measured by the design review (<c>review/design/rev_l02_2-out.txt</c>).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionMobileWorldScriptLayerRetailTests
{
    private const string LevelPrefix = "oblivion-mobile/level/";

    /// <summary>Per level, the script layers of the 2006 and China 2007-9-20 builds, in LoadedBy order.</summary>
    private static readonly Dictionary<string, string[]> EnglishLayers = new(StringComparer.Ordinal)
    {
        ["l01_1"] = ["l01_1", "l01_1b", "l01_1c"],
        ["l02_1"] = ["l02_2"],
        ["l03_1"] = ["l02_2_1", "l03_3"],
        ["l04_1"] = ["l04_4", "l04_4b"],
        ["l05_1"] = ["l05_5"],
        ["l06_1"] = ["l06_6", "l06_6a", "l06_6b"],
        ["l07_1"] = ["l07_7"],
        ["l08_1"] = ["l08_8"],
        ["l09_1"] = ["l09_9"],
        ["l10_1"] = ["l10_10"],
        ["l11_1"] = ["l11_11"],
        ["l12_1"] = ["l12_12"],
        ["l13_clrl"] = ["end_15", "l06_6_cr", "l07_7_cr", "l08_8_cr", "l09_9_cr", "l10_10_cr", "l11_11_cr"],
        ["l14_1"] = ["l06_6_ba"]
    };

    /// <summary>China 2007-9-10: the English layers plus end_1's.</summary>
    private static readonly Dictionary<string, string[]> China0910Layers = new(EnglishLayers, StringComparer.Ordinal)
    {
        ["end_1"] = ["end_16"]
    };

    /// <summary>The 2006 and 2007-9-20 marker counts by legend category 2 to 6.</summary>
    private static readonly int[] EnglishCategoryCounts = [178, 61, 9, 40, 18];

    /// <summary>The 2007-9-10 marker counts by legend category 2 to 6.</summary>
    private static readonly int[] China0910CategoryCounts = [216, 61, 8, 40, 19];

    /// <summary>l02_1's script markers, in drawing order (Measured, <c>pins.txt</c> lines 59 to 71).</summary>
    private static readonly (ulong Id, double X, double Y, string Label)[] L02Markers =
    [
        (0x030003000000028D, -16, 176, "Jump"),
        (0x0300030000000295, 176, 304, "Jump"),
        (0x030003000000029D, -64, 152, "Jump"),
        (0x03000300000002A5, 128, 328, "Jump"),
        (0x03000300000002AD, 64, 344, "Labels 13, 254, 254"),
        (0x03000300000002BD, 232, 148, "Deactivate Stone"),
        (0x03000300000002C5, 32, 48, "Deactivate Stone"),
        (0x03000300000002CD, -288, 192, "Deactivate Stone"),
        (0x0300030000000661, 88, 236, "Talk"),
        (0x03000500000002B5, 288, 232, "Elven Bracer"),
        (0x03000500000002B9, -32, 88, "Iron Boots"),
        (0x030006000000012B, 2, 214, "Respawn point"),
        (0x0300020000000257, 2, 214, "Player")
    ];

    /// <summary>l02_1's first region, TRIGRECT 10 10 10 12: FromCell (10, 10), (11, 10), (11, 13), (10, 13).</summary>
    private static readonly MapPoint[] L02FirstShape = [new(0, 160), new(16, 168), new(-32, 192), new(-48, 184)];

    /// <summary>
    ///     Every level of each build: the script layers per level in LoadedBy order (a GENLEVEL script gets none: l06_a,
    ///     l06_b, l01_r; and l01_1r in 2007-9-10), their count, the levels that have one, the layers visible when the map
    ///     opens (the level's only one), the markers per category and the region shapes. Near miss: placing a GENLEVEL
    ///     script's SPAWNs would add layers on l06_a and l06_b.
    /// </summary>
    [Theory]
    [InlineData("2006-7-14")]
    [InlineData("2007-9-20")]
    [InlineData("2007-9-10")]
    public async Task EveryBuild_ScriptLayers_MatchTheMeasuredCounts(string date)
    {
        await using var source = Open(date);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var china0910 = date == "2007-9-10";
        var expected = china0910 ? China0910Layers : EnglishLayers;
        var layers = 0;
        var levels = 0;
        var visible = 0;
        var shapes = 0;
        var categories = new int[5];
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            var scriptLayers = map.Document.Layers
                .Where(static layer => layer.Id.StartsWith(OblivionMobileWorldScriptLayers.LayerIdPrefix,
                    StringComparison.Ordinal))
                .ToList();
            var stem = entry.Id[LevelPrefix.Length..];
            var want = expected.TryGetValue(stem, out var ids) ? ids : Array.Empty<string>();
            Assert.Equal(want.Select(static id => OblivionMobileWorldScriptLayers.LayerIdPrefix + id),
                scriptLayers.Select(static layer => layer.Id));
            layers += scriptLayers.Count;
            levels += scriptLayers.Count > 0 ? 1 : 0;
            visible += scriptLayers.Count(static layer => layer.Visible);
            shapes += scriptLayers.Sum(static layer => layer.Shapes.Count);
            foreach (var marker in scriptLayers.SelectMany(static layer => layer.Markers))
            {
                categories[marker.CategoryIndex - OblivionMobileWorldLegend.ScriptActor]++;
            }
        }

        Assert.Equal(china0910 ? 27 : 26, layers);
        Assert.Equal(china0910 ? 15 : 14, levels);
        Assert.Equal(china0910 ? 10 : 9, visible);
        Assert.Equal(china0910 ? China0910CategoryCounts : EnglishCategoryCounts, categories);
        Assert.Equal(china0910 ? 69 : 70, shapes);
    }

    /// <summary>
    ///     The 2006 build's l02_1: one script layer, l02_2.scr's, visible; its 13 markers (nine regions, two pickups, the
    ///     respawn point and the player) and its first region's rectangle; the Player's facts. Near miss: the player's
    ///     SPAWN at (4265, 2828) lies one cell past the 33-cell edge; the TELEPORT moves it to (1722, 1704) before the
    ///     level is playable, and a later MOVETO is a walk target, not its position.
    /// </summary>
    [Fact]
    public async Task English_L02_1_ScriptLayer_InFull()
    {
        await using var source = Open("2006-7-14");
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(LevelPrefix + "l02_1", out var entry));
        var map = await source.LoadMapAsync(entry, token);
        Assert.NotNull(map);

        var layer = Assert.Single(map.Document.Layers, static layer =>
            layer.Id.StartsWith(OblivionMobileWorldScriptLayers.LayerIdPrefix, StringComparison.Ordinal));
        Assert.Equal(OblivionMobileWorldScriptLayers.LayerIdPrefix + "l02_2", layer.Id);
        Assert.True(layer.Visible);
        Assert.Equal("l02_2.scr at level start", layer.Label);
        Assert.Equal(L02Markers.Select(static marker => marker.Id), layer.Markers.Select(static marker => marker.Id));
        Assert.Equal(L02Markers.Select(static marker => new MapPoint(marker.X, marker.Y)),
            layer.Markers.Select(static marker => marker.Position));
        Assert.Equal(L02Markers.Select(static marker => marker.Label),
            layer.Markers.Select(static marker => marker.Label));
        Assert.Equal(L02FirstShape, layer.Shapes[0].Points);

        var elements = map.ResolveElements();
        Assert.NotNull(elements);
        Assert.True(elements.TryGetTarget(0x0300020000000257, out var target));
        var player = map.Describe!(target).Properties;
        Assert.Contains(Property("Name", "Champion (lang 414)"), player);
        Assert.Contains(Property("Template", "1: sprite set /oh_pc.cml (actor template 1 of startup.scr)"), player);
        Assert.Contains(Property("World position", "1722, 1704 (cell 13, 13; 128 units a cell)"), player);
        Assert.Contains(Property("Moved by", "TELEPORT in label 5 at byte 639"), player);
        Assert.Contains(Property("Walk target at start",
            "1722, 1934 (cell 13, 15) from MOVETO in label 4 at byte 622; the dot marks where the actor was placed, " +
            "not where this walk ends"), player);
        Assert.Contains(Property("Read from", "l02_2.scr, label 3 at byte 599 (SPAWN)"), player);
        Assert.Contains(Property("Not drawn at start", "CAMFOLLOW 2, EFFECTLOOP 1, SETTILE 1, MOVETO 1"), player);
        Assert.Contains(Property("Texts from",
            "lang_0.txt, then lang_2.txt (selected by the scripts that load this one: l02_2_1.scr)"), player);
    }

    private static OblivionMobileWorldDocumentSource Open(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = date == "2006-7-14"
            ? RealAssetPaths.Travels.OblivionMobileJar()
            : RealAssetPaths.Travels.OblivionMobileChinaJar(date);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage($"the Oblivion mobile {date} JAR"));
        return OblivionMobileWorldDocumentSource.Open(jar, 0);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
