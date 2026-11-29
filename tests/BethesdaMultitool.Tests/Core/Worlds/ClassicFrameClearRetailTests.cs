using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the classic frame clears (docs/formats/classic-frame-clears-20261022.md)
///     on retail data, against values an independent Python walk measured from the files
///     (<c>TestOutput/classic-frame-clears-20261022/receipts</c>; it shares no code with BMT).
/// </summary>
/// <remarks>
///     <para>
///         <b>Battlespire</b> (<c>bs_levels_clear.py</c>, LEVELS.TXT sha256 8c237b7b...e930): 17 lines; haze 444 on lines 5
///         (l5.bs6, Lv5), 7 (l8.bs6, Lv7), 11 (dmnn.bs6, Dm4) and 12 (dmkk.bs6, Cf1), so 0x3DEF, (123, 123, 123); 555 on the
///         other 13, so 0x0421, (8, 8, 8); DMKK is named twice, line 12 (444) and line 13 (555).
///         <b>Daggerfall</b> (<c>df_palette_clear.py</c>): PAL.RAW (768 bytes, identical in the Steam install and the 1.0
///         CD) holds (3, 3, 3) at 0xDF, promoted (12, 12, 12); ART_PAL.COL holds (15, 15, 15) there.
///         <b>Shadowkey</b> (<c>sk_zone_clear.py</c>): every one of the 21 zones' <c>.zlu</c> tables inflates to 131,072
///         bytes with entry 0 = 0, and none is the identity (entry 0x0F0F is 0x0545, 0x0546, 0x0331, 0x0268, 0x0433 or 0).
///         <b>Oblivion PSP</b> (<c>psp_czone_clear.py</c>): every CZone of the six builds carries one four-byte command 6;
///         2007-1-31's 72 zones are pinned below (24 distinct colors, 13 black; 22 zones carry a CSkyDome, and 11 of the 50
///         others are black); reading the bytes blue, green, red changes 58 of the 72.
///     </para>
///     <para>
///         Every color is pinned by an <c>Assert.Equal</c> on a literal from those receipts, and that pin is what rules out
///         the near misses each fact names; the <c>Assert.NotEqual</c> and <c>DoesNotContain</c> lines beside it restate
///         them for the reader and cannot fail on their own (the BGR count of 58 is a property of the pinned table).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ClassicFrameClearRetailTests
{
    /// <summary>The LEVELS.TXT lines whose haze is 444 (the receipt's census).</summary>
    private static readonly int[] GrayLines = [5, 7, 11, 12];

    /// <summary>
    ///     The zones whose level scripts draw effects at load, which declare no screen background (the lane's census:
    ///     TestOutput/mobile-20261111/SK-BILLBOARDS/measure/m1.txt, the calls are in crypt1 and twilite only).
    /// </summary>
    private static readonly string[] ZonesWithEffects = ["shadowkey/zone/crypt1", "shadowkey/zone/twilite"];

    /// <summary>Every 2007-1-31 zone's command 6 red, green and blue, by zone key (the receipt's table).</summary>
    private static readonly Dictionary<string, (byte, byte, byte)> January31 = new(StringComparer.Ordinal)
    {
        ["anticlere_1"] = (165, 138, 0), ["anticlere_1_demo"] = (145, 90, 53), ["anticlere_2"] = (165, 138, 0),
        ["anticlere_3"] = (165, 138, 0), ["anticlere_4"] = (165, 138, 0), ["anticlere_5"] = (165, 138, 0),
        ["anticlere_6"] = (55, 56, 32), ["anticlereob_1"] = (118, 44, 31), ["anticlereob_2"] = (0, 0, 0),
        ["anticlereob_3"] = (64, 42, 70), ["anticlereob_4"] = (64, 42, 70), ["anticlereob_5"] = (0, 0, 0),
        ["anticlereob_6"] = (0, 0, 0), ["chartesteight"] = (30, 30, 35), ["chartestfive"] = (30, 30, 35),
        ["chartestgreen"] = (30, 30, 35), ["chartestpink"] = (30, 30, 35), ["chartestred"] = (30, 30, 35),
        ["chartestseven"] = (30, 30, 35), ["chartestsix"] = (30, 30, 35), ["chartestyellow"] = (30, 30, 35),
        ["daggerfallob_1"] = (37, 80, 80), ["daggerfallob_2"] = (37, 80, 80), ["daggerfallob_3"] = (37, 80, 80),
        ["daggerfallob_4"] = (37, 80, 80), ["daggerfallob_5"] = (37, 80, 80), ["glenpoint_1"] = (0, 0, 0),
        ["glenpoint_2"] = (0, 0, 0), ["glenpoint_3"] = (0, 0, 0), ["glenpoint_4"] = (0, 0, 0),
        ["glenpoint_5"] = (0, 0, 0), ["glenpointob_1"] = (0, 0, 0), ["glenpointob_2"] = (0, 0, 0),
        ["glenpointob_3"] = (0, 0, 0), ["glenpointob_4"] = (0, 0, 0), ["glenpointob_5"] = (68, 37, 0),
        ["glenpointob_6"] = (0, 0, 0), ["hub_1"] = (109, 130, 139), ["hub_2"] = (109, 130, 139),
        ["hub_3"] = (82, 48, 8), ["hub_3_demo"] = (91, 59, 21), ["hub_4"] = (82, 48, 8), ["hub_5"] = (29, 95, 5),
        ["hub_5_demo"] = (50, 67, 45), ["hub_6"] = (109, 130, 139), ["hub_7"] = (112, 56, 0),
        ["hub_8"] = (91, 41, 21), ["moonguard_1"] = (156, 89, 0), ["moonguard_2"] = (156, 89, 0),
        ["moonguard_3"] = (156, 89, 0), ["moonguard_4"] = (156, 89, 0), ["moonguard_5"] = (156, 89, 0),
        ["moonguard_6"] = (156, 89, 0), ["moonguard_7"] = (156, 89, 0), ["rhalta_1"] = (30, 30, 35),
        ["rhalta_1_demo"] = (30, 30, 35), ["rhalta_2"] = (30, 30, 35), ["rhalta_3"] = (30, 30, 35),
        ["rhalta_4"] = (30, 30, 35), ["rhalta_4_demo"] = (30, 30, 35), ["rhalta_5"] = (88, 48, 48),
        ["rhalta_6"] = (35, 35, 35), ["rhalta_7"] = (71, 39, 39), ["rhaltaob_1"] = (62, 50, 50),
        ["rhaltaob_2"] = (48, 40, 40), ["rhaltaob_3"] = (62, 50, 50), ["rhaltaob_4"] = (62, 50, 50),
        ["rhaltaob_4_demo"] = (62, 50, 50), ["rhaltaob_5"] = (62, 50, 50), ["rhaltaob_6"] = (62, 50, 50),
        ["rhaltaob_7"] = (75, 50, 50), ["rhaltaob_8"] = (120, 15, 0)
    };

    /// <summary>
    ///     ⚑ Battlespire: the 17 LEVELS.TXT lines clear to (123, 123, 123) on the four haze-444 lines and (8, 8, 8) on the
    ///     other 13; L1 and DMKK's night line scenes clear dark, L5 and DMKK's own entry (its first line, 444) gray. L5's
    ///     line 5 turns on a sky sheet and a water plane, so its scene declares the environment background
    ///     (docs/formats/battlespire-game-exe-sky-water-20261027.md), which clears to the same word wherever neither is
    ///     drawn.
    ///     ⛔ Near misses: shifting the x555 channels left 3 without replication gives (120, 120, 120) on the gray lines;
    ///     taking DMKK's second line for its own entry would clear it dark.
    /// </summary>
    [Fact]
    public async Task Battlespire_SeventeenLines_FourGray_ThirteenNearBlack()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        var token = TestContext.Current.CancellationToken;
        var table = BattlespireLevelTable.Parse(
            await File.ReadAllBytesAsync(Path.Combine(gameData, BattlespireLevelTable.FileName), token));

        Assert.Equal(17, table.Rows.Count);
        var clears = table.Rows.Select(static row => (row.Line, BattlespireWorldSceneBuilder.FrameClear(row).Color))
            .ToArray();
        Assert.Equal(GrayLines, clears.Where(static clear => clear.Color == Rgb(123, 123, 123))
            .Select(static clear => clear.Line));
        Assert.Equal(13, clears.Count(static clear => clear.Color == Rgb(8, 8, 8)));
        Assert.DoesNotContain(clears, static clear => clear.Color == Rgb(120, 120, 120));

        await using var source = BattlespireWorldSource.Open(gameData);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.Equal(Rgb(8, 8, 8), await BattlespireClearAsync(source, catalog, "battlespire/level/L1"));
        Assert.Equal(Rgb(123, 123, 123), await BattlespireClearAsync(source, catalog, "battlespire/level/L5"));
        Assert.Equal(Rgb(123, 123, 123), await BattlespireClearAsync(source, catalog, "battlespire/level/DMKK"));
        Assert.Equal(Rgb(123, 123, 123), await BattlespireClearAsync(source, catalog, "battlespire/levels-txt/12"));
        Assert.Equal(Rgb(8, 8, 8), await BattlespireClearAsync(source, catalog, "battlespire/levels-txt/13"));
    }

    /// <summary>
    ///     ⚑ Daggerfall: Privateer's Hold clears to PAL.RAW's entry 0xDF, (3, 3, 3) in the file (read here), promoted
    ///     (12, 12, 12). ⛔ Near miss: ART_PAL.COL's entry 0xDF, (15, 15, 15) (read here), BMT's usual Daggerfall palette.
    /// </summary>
    [Fact]
    public async Task Daggerfall_PrivateersHold_ClearsToPalRawEntry0xDF()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("The Elder Scrolls II: Daggerfall"));
        var token = TestContext.Current.CancellationToken;
        var palRaw = await File.ReadAllBytesAsync(Path.Combine(arena2, "PAL.RAW"), token);
        var artPal = await File.ReadAllBytesAsync(Path.Combine(arena2, "ART_PAL.COL"), token);
        Assert.Equal(768, palRaw.Length);
        Assert.Equal(new byte[] { 3, 3, 3 }, palRaw.AsSpan(0xDF * 3, 3).ToArray());
        Assert.Equal(new byte[] { 15, 15, 15 }, artPal.AsSpan(8 + 0xDF * 3, 3).ToArray());

        await using var source = DaggerfallWorldSource.Open(arena2);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("daggerfall/location/17/179/dungeon", out var entry));
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(scene);
        var clear = Solid(scene.Document);
        Assert.Equal(Rgb(12, 12, 12), clear.Color);
        Assert.NotEqual(Rgb(15, 15, 15), clear.Color);
        Assert.Contains("through the install's PAL.RAW entry 0xDF", clear.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ Shadowkey: the 19 zones without effects declare the black clear as their screen background, crypt1 and twilite
    ///     (which draw effects) declare none, and every zone's .zlu (read and inflated here) shows a cleared word 0 as 0, so
    ///     black is what the game's no-sky clear displays. ⛔ Near miss: an identity table, which would also map 0 to 0;
    ///     entry 0x0F0F differs from 0x0F0F in every zone, so the tables are not the identity.
    /// </summary>
    [Fact]
    public async Task Shadowkey_EveryZone_ClearsToBlack()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Shadowkey"));
        var token = TestContext.Current.CancellationToken;
        await using var source = ShadowkeyWorldSource.Open(root);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(21, catalog.Entries.Count);
        var withEffects = new List<string>();
        foreach (var entry in catalog.Entries)
        {
            var scene = await source.LoadSceneAsync(entry, token);
            Assert.NotNull(scene);
            if (scene.State.Billboards.Any(static billboard => billboard.IsDrawn))
            {
                Assert.Null(scene.Document.ScreenBackground);
                withEffects.Add(entry.Id);
            }
            else
            {
                Assert.Same(ShadowkeyWorldSceneBuilder.FrameClear, scene.Document.ScreenBackground);
            }

            var name = entry.Id["shadowkey/zone/".Length..] + ".zlu";
            var table = ShadowkeyCompressedFile.Inflate(await File.ReadAllBytesAsync(Path.Combine(root, name), token),
                name);
            Assert.Equal(131_072, table.Length);
            Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(table));
            Assert.NotEqual(0x0F0F, BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan(2 * 0x0F0F)));
        }

        Assert.Equal(ZonesWithEffects, withEffects.Order(StringComparer.Ordinal));
        Assert.Equal(0xFF000000u, ShadowkeyWorldSceneBuilder.FrameClear.Pixel);
    }

    /// <summary>
    ///     ⚑ Oblivion PSP 2007-1-31: every one of the 72 zones reads its pinned command 6 color (none by default, none
    ///     refused); 22 carry a CSkyDome and 11 of the 50 others are black; Anticlere_1 and Rhalta_2 declare their colors,
    ///     Anticlere_6's summary names its dome. ⛔ Near miss: the bytes read blue, green, red, which changes 58 zones.
    /// </summary>
    [Fact]
    public async Task OblivionPsp_January31_EveryZoneClearsToItsCommand6Color()
    {
        await using var source = OpenPsp("2007-1-31");
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var zones = source.CatalogResult!.Zones;

        Assert.Equal(January31.Keys.Order(StringComparer.Ordinal), zones.Keys.Order(StringComparer.Ordinal));
        foreach (var (key, zone) in zones)
        {
            Assert.Equal(January31[key], zone.ClearColor);
            Assert.False(zone.ClearColorIsDefault, key);
            Assert.Null(zone.ClearColorProblem);
        }

        Assert.Equal(58, January31.Values.Count(static color => (color.Item3, color.Item2, color.Item1) != color));
        var domed = zones.Values.Where(HasDome).ToArray();
        Assert.Equal(22, domed.Length);
        Assert.Equal(11, zones.Values.Except(domed).Count(static zone => zone.ClearColor == Rgb(0, 0, 0)));

        Assert.Equal(Rgb(165, 138, 0), (await PspClearAsync(source, catalog, "anticlere_1")).Color);
        Assert.Equal(Rgb(30, 30, 35), (await PspClearAsync(source, catalog, "rhalta_2")).Color);
        var anticlere6 = await PspClearAsync(source, catalog, "anticlere_6");
        Assert.Equal(Rgb(55, 56, 32), anticlere6.Color);
        Assert.EndsWith("the zone's CSkyDome draws over it first (the sky path 0x62474, camera-centered)",
            anticlere6.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The two builds whose CZone reader was not located (Open) read the same way, Assumed: 2006-6-9's 1_1_Prison
    ///     (156, 89, 0) and 1_2_Crypt (19, 81, 62); 2007-4-27's Demo2_Rhalta_3 (35, 35, 35) and both Demo3_Anticlere zones
    ///     (214, 134, 0).
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2007-4-27")]
    public async Task OblivionPsp_OpenBuilds_ReadCommand6TheSameWay(string date)
    {
        await using var source = OpenPsp(date);
        await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
        var colors = source.CatalogResult!.Zones.ToDictionary(static pair => pair.Key, static pair => pair.Value.ClearColor,
            StringComparer.Ordinal);

        Dictionary<string, (byte, byte, byte)?> expected = date == "2006-6-9"
            ? new(StringComparer.Ordinal) { ["1_1_prison"] = (156, 89, 0), ["1_2_crypt"] = (19, 81, 62) }
            : new(StringComparer.Ordinal)
            {
                ["demo2_rhalta_3"] = (35, 35, 35), ["demo3_anticlere_1a"] = (214, 134, 0),
                ["demo3_anticlere_1b"] = (214, 134, 0)
            };
        Assert.Equal(expected.OrderBy(static pair => pair.Key, StringComparer.Ordinal),
            colors.OrderBy(static pair => pair.Key, StringComparer.Ordinal));
    }

    private static async Task<(byte, byte, byte)> BattlespireClearAsync(BattlespireWorldSource source,
        WorldCatalog catalog, string entryId)
    {
        Assert.True(catalog.TryGetEntry(entryId, out var entry), "the catalog lists " + entryId);
        var scene = await source.LoadSceneAsync(entry, TestContext.Current.CancellationToken);
        Assert.NotNull(scene);
        if (scene.Document.ScreenBackground is BattlespireEnvironmentBackground environment)
        {
            ScreenBackgroundClock.Validate(environment);
            return environment.Renderer.ClearColor;
        }

        return Solid(scene.Document).Color;
    }

    private static async Task<ClassicSolidScreenBackground> PspClearAsync(OblivionPspWorldSource source,
        WorldCatalog catalog, string key)
    {
        Assert.True(catalog.TryGetEntry(OblivionPspWorldIds.ZonePrefix + key, out var entry), key);
        var scene = await source.LoadSceneAsync(entry, TestContext.Current.CancellationToken);
        Assert.NotNull(scene);
        return Solid(scene.Document);
    }

    private static OblivionPspWorldSource OpenPsp(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        return OblivionPspWorldSource.Open(root);
    }

    private static bool HasDome(OblivionPspWorldZone zone)
    {
        return zone.Entities.Any(static entity => entity.ClassName == OblivionPspPlacementRules.SkyDomeClass);
    }

    /// <summary>The document's background, which must be a solid frame clear Shared accepts.</summary>
    private static ClassicSolidScreenBackground Solid(WorldSceneDocument document)
    {
        var background = Assert.IsType<ClassicSolidScreenBackground>(document.ScreenBackground);
        ScreenBackgroundClock.Validate(background);
        return background;
    }

    private static (byte, byte, byte) Rgb(byte red, byte green, byte blue)
    {
        return (red, green, blue);
    }
}
