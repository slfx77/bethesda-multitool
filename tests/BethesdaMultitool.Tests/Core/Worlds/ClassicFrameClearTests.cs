using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using BethesdaMultitool.Tests.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Worlds.Shadowkey;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     The frame clear each classic adapter declares as its scene document's screen background
///     (docs/formats/classic-frame-clears-20261022.md), over the adapters' synthetic installs: Battlespire by the haze of
///     the LEVELS.TXT line a key draws, a Daggerfall dungeon by PAL.RAW's entry 0xDF, every Shadowkey zone black (a zone
///     without effects as its screen background, one with effects as the view's ordinary clear), an Oblivion PSP zone by
///     its CZone command 6; each with its Inspection line. ⛔ The near miss common to all: no
///     background at all, which shows the presenter's linear 0.04 gray, sRGB (56, 56, 56), where nothing is drawn.
/// </summary>
/// <remarks>
///     Every color is pinned by an <c>Assert.Equal</c> on a literal worked out from the formats, and that pin is what rules
///     out the near misses each fact names; the <c>Assert.NotEqual</c> lines beside it restate those near misses for the
///     reader and cannot fail on their own.
/// </remarks>
public sealed class ClassicFrameClearTests
{
    /// <summary>The presenter's clear color as a pixel: what a document without a background shows.</summary>
    private static readonly uint PresenterGray = ScreenBackgroundPixels.Pack(56, 56, 56);

    /// <summary>
    ///     ⚑ Battlespire clears by the haze of the LEVELS.TXT line a scene is drawn with, as GAME.EXE's level load compares
    ///     it with 444: ONE (line 1, haze 555) and TWO's night line (line 3, 555) clear to 0x0421, (8, 8, 8); TWO's own
    ///     entry, which draws its first line, and that foggy line's entry (line 2, 444) to 0x3DEF, (123, 123, 123); OTHER,
    ///     which no line names, to 0x0421 and says why. ⛔ Near misses: the x555 channels shifted left 3 without bit
    ///     replication give (120, 120, 120) for 0x3DEF (they agree on 0x0421, so only the gray lines discriminate); a
    ///     builder that ignored the line would give TWO's two lines one color; no background shows (56, 56, 56). None of
    ///     these lines turns on a sky sheet or a water plane, so each keeps its solid clear (owner call O-5 (a)), whose
    ///     summary names the under-water clear GAME.EXE would give and no sky sheet.
    /// </summary>
    [Fact]
    public async Task Battlespire_ClearsEachLineByItsHaze()
    {
        using var install = BattlespireWorldTestData.CreateInstall();
        await using var source = BattlespireWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        var one = Solid(await BattlespireSceneAsync(source, catalog, "battlespire/level/ONE"));
        var two = Solid(await BattlespireSceneAsync(source, catalog, "battlespire/level/TWO"));
        var foggy = Solid(await BattlespireSceneAsync(source, catalog, "battlespire/levels-txt/2"));
        var night = Solid(await BattlespireSceneAsync(source, catalog, "battlespire/levels-txt/3"));
        var other = Solid(await BattlespireSceneAsync(source, catalog, "battlespire/level/OTHER"));

        Assert.Equal(Rgb(8, 8, 8), one.Color);
        Assert.Equal(Rgb(123, 123, 123), two.Color);
        Assert.Equal(Rgb(123, 123, 123), foggy.Color);
        Assert.Equal(Rgb(8, 8, 8), night.Color);
        Assert.Equal(Rgb(8, 8, 8), other.Color);
        Assert.NotEqual(foggy.Color, night.Color);
        Assert.NotEqual(Rgb(120, 120, 120), two.Color);
        Assert.NotEqual(PresenterGray, one.Pixel);
        Assert.StartsWith("(8, 8, 8), GAME.EXE's frame clear", one.Summary, StringComparison.Ordinal);
        Assert.Contains("LEVELS.TXT line 1 (Lv1) has haze 555, so the level load writes 0x0421", one.Summary,
            StringComparison.Ordinal);
        Assert.Contains("LEVELS.TXT line 2 (Cf1) has haze 444, so the level load writes 0x3DEF", two.Summary,
            StringComparison.Ordinal);
        Assert.Contains("LEVELS.TXT line 3 (Cf1) has haze 555", night.Summary, StringComparison.Ordinal);
        Assert.Contains("no LEVELS.TXT line names this level, so it takes 0x0421", other.Summary,
            StringComparison.Ordinal);
        Assert.Contains("the under-water clear (33, 33, 214) GAME.EXE gives when the eye is below the water level",
            one.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("sky sheet", one.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The word GAME.EXE's level load writes, and the sky sheet the line turns on: haze 444 gives 0x3DEF, every other
    ///     haze (555, 666) and a line with no sixth column 0x0421, as does no line; a fifth column not starting with 'x'
    ///     names the sheet, which the environment background draws (<see cref="BattlespireEnvironmentBackground" />), so
    ///     the solid clear's summary no longer names it. ⛔ Near miss: <c>xxxx</c> taken as a sheet name.
    /// </summary>
    [Fact]
    public void Battlespire_ClearWord_And_SkySheet_FollowTheLine()
    {
        var table = BattlespireLevelTable.Parse(
            "l5.bs6\tLv5\t1336\tNYF\tl5sky.bsi\t444\t31000\r\n" +
            "l1.bs6\tLv1\t1336\tNNF\txxxx\t555\t1024\r\n" +
            "l6.bs6\tLv6\t1336\tNYF\tl6sky.bsi\t666\t3500\r\n" +
            "dm.bs6\tDm9\t1500\r\n");
        var rows = table.Rows;

        Assert.Equal(4, rows.Count);
        Assert.Equal((444, (string?)"l5sky.bsi"), (rows[0].Haze, rows[0].SkySheet));
        Assert.Equal((555, (string?)null), (rows[1].Haze, rows[1].SkySheet));
        Assert.Equal(0, rows[3].Haze);
        Assert.Equal((ushort)0x3DEF, BattlespireWorldSceneBuilder.ClearWord(rows[0]));
        Assert.Equal((ushort)0x0421, BattlespireWorldSceneBuilder.ClearWord(rows[1]));
        Assert.Equal((ushort)0x0421, BattlespireWorldSceneBuilder.ClearWord(rows[2]));
        Assert.Equal((ushort)0x0421, BattlespireWorldSceneBuilder.ClearWord(rows[3]));
        Assert.Equal((ushort)0x0421, BattlespireWorldSceneBuilder.ClearWord(null));
        var sheet = BattlespireWorldSceneBuilder.FrameClear(rows[0]);
        Assert.Equal(Rgb(123, 123, 123), sheet.Color);
        Assert.EndsWith("(10,000 on a line without water, which no retail level reaches)", sheet.Summary,
            StringComparison.Ordinal);
        Assert.DoesNotContain("l5sky.bsi", sheet.Summary, StringComparison.Ordinal);
        Assert.Equal(Rgb(8, 8, 8), BattlespireWorldSceneBuilder.FrameClear(rows[2]).Color);
        var later = BattlespireWorldSceneBuilder.FrameClear(null, laterOfTakenName: true);
        Assert.Equal(Rgb(8, 8, 8), later.Color);
        Assert.Contains("LEVELS.TXT does not reach this level (a later level of a name a line already names), so it " +
                        "takes 0x0421", later.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("no LEVELS.TXT line names", later.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ A Daggerfall dungeon clears to palette index 0xDF through the install's PAL.RAW: the synthetic PAL.RAW's entry
    ///     0xDF is (31, 55, 32), promoted (125, 223, 130). ⛔ Near misses: the entries beside it, 0xDE (121, 223, 134) and
    ///     0xE0 (130, 227, 125), and the retail fallback (12, 12, 12), which an install with a PAL.RAW must not take. The
    ///     Inspection panel's Background line is the clear's summary.
    /// </summary>
    [Fact]
    public async Task Daggerfall_DungeonClearsToPalRawEntry0xDF()
    {
        using var install = DaggerfallWorldTestData.CreateInstall(palRaw: DaggerfallWorldTestData.PalRaw());
        await using var documents = DaggerfallWorldDocumentSource.Open(install.Root, 4);
        var token = TestContext.Current.CancellationToken;
        var catalog = await documents.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("daggerfall/location/17/0/dungeon", out var entry));

        var presentation = await documents.LoadSceneAsync(entry, token);

        Assert.NotNull(presentation);
        var clear = Solid(presentation.Document);
        Assert.Equal(Rgb(125, 223, 130), clear.Color);
        Assert.Equal(DaggerfallWorldTestData.PalRawColor(0xDF), clear.Color);
        Assert.NotEqual(DaggerfallWorldTestData.PalRawColor(0xDE), clear.Color);
        Assert.NotEqual(DaggerfallWorldTestData.PalRawColor(0xE0), clear.Color);
        Assert.NotEqual(DaggerfallDungeonSceneBuilder.RetailClearColor, clear.Color);
        Assert.Contains("through the install's PAL.RAW entry 0xDF", clear.Summary, StringComparison.Ordinal);
        Assert.Equal(clear.Summary, Background(presentation, DaggerfallDungeonLegend.GeometryElement));
    }

    /// <summary>
    ///     Without a PAL.RAW the dungeon clears to retail PAL.RAW's entry 0xDF, (12, 12, 12), and says why. ⛔ Near miss:
    ///     ART_PAL.COL's entry 0xDF, (15, 15, 15) on retail, which BMT's other Daggerfall images draw through.
    /// </summary>
    [Fact]
    public async Task Daggerfall_WithoutPalRaw_ClearsToRetailsEntry()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("daggerfall/location/17/0/dungeon", out var entry));

        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(scene);
        var clear = Solid(scene.Document);
        Assert.Equal(Rgb(12, 12, 12), clear.Color);
        Assert.NotEqual(Rgb(15, 15, 15), clear.Color);
        Assert.Contains("retail PAL.RAW's entry 0xDF, (3, 3, 3), because this install's does not read: the install " +
                        "holds no PAL.RAW", clear.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ A Shadowkey zone without effects clears to black, 6r51.app's no-sky clear: the scene declares the one shared
    ///     clear, opaque black 0xFF000000, and the Inspection line is its summary (a zone with effects declares none:
    ///     ShadowkeyDisplayBlendsTests).
    /// </summary>
    [Fact]
    public async Task Shadowkey_ZoneClearsToBlack()
    {
        using var install = ShadowkeyWorldTestData.CreateInstall();
        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("shadowkey/zone/alpha", out var entry));

        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(scene);
        Assert.Same(ShadowkeyWorldSceneBuilder.FrameClear, scene.Document.ScreenBackground);
        Assert.Equal(Rgb(0, 0, 0), ShadowkeyWorldSceneBuilder.FrameClear.Color);
        Assert.Equal(0xFF000000u, ShadowkeyWorldSceneBuilder.FrameClear.Pixel);
        var presentation = ShadowkeyWorldInspection.ScenePresentation(entry, scene);
        Assert.Equal(ShadowkeyWorldSceneBuilder.FrameClearSummary,
            Background(presentation, ShadowkeyWorldLegend.GeometryElement));
    }

    /// <summary>
    ///     ⚑ An Oblivion PSP zone clears to its CZone command 6's red, green and blue: Alpha's bytes 165, 138, 0, 77 give
    ///     opaque (165, 138, 0), 0xFF008AA5; Beta, which carries no command 6, keeps the CZone set-up's default black;
    ///     Delta's eight-byte command 6 gives no color, so its scene declares none and its Inspection line says why.
    ///     ⛔ Near misses: the bytes read blue, green, red, (0, 138, 165); the alpha byte kept, which would not be opaque.
    /// </summary>
    [Fact]
    public async Task OblivionPsp_ZoneClearsToItsCommand6Color()
    {
        using var install = OblivionPspWorldTestData.CreateInstall();
        await using var documents = OblivionPspWorldDocumentSource.Open(install.Root, 0);
        var token = TestContext.Current.CancellationToken;
        var catalog = await documents.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/alpha", out var alphaEntry));
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/beta", out var betaEntry));
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/delta", out var deltaEntry));

        var alpha = await documents.LoadSceneAsync(alphaEntry, token);
        var beta = await documents.LoadSceneAsync(betaEntry, token);
        var delta = await documents.LoadSceneAsync(deltaEntry, token);

        Assert.NotNull(alpha);
        Assert.NotNull(beta);
        Assert.NotNull(delta);
        var gold = Solid(alpha.Document);
        Assert.Equal(Rgb(165, 138, 0), gold.Color);
        Assert.Equal(0xFF008AA5u, gold.Pixel);
        Assert.NotEqual(Rgb(0, 138, 165), gold.Color);
        Assert.Contains("CZone command 6's red, green and blue, its alpha ignored", gold.Summary, StringComparison.Ordinal);
        Assert.Contains("Open in 2006-6-9 and 2007-4-27", gold.Summary, StringComparison.Ordinal);
        Assert.Equal(gold.Summary, Background(alpha, OblivionPspWorldLegend.GeometryElement));

        var black = Solid(beta.Document);
        Assert.Equal(Rgb(0, 0, 0), black.Color);
        Assert.Contains("the CZone set-up's default 0, 0, 0, 0 (0x87D74)", black.Summary, StringComparison.Ordinal);

        var zones = documents.Source.CatalogResult!.Zones;
        Assert.Equal(Rgb(165, 138, 0), zones["alpha"].ClearColor);
        Assert.False(zones["alpha"].ClearColorIsDefault);
        Assert.Null(zones["alpha"].ClearColorProblem);
        Assert.True(zones["beta"].ClearColorIsDefault);
        Assert.Null(zones["delta"].ClearColor);
        Assert.Null(delta.Document.ScreenBackground);
        Assert.Equal("its CZone command 6 holds 8 bytes, not the 4 (R, G, B, A) the game reads",
            zones["delta"].ClearColorProblem);
        Assert.Equal("none: its CZone command 6 holds 8 bytes, not the 4 (R, G, B, A) the game reads; the view's own " +
                     "clear color shows where nothing is drawn",
            Background(delta, OblivionPspWorldLegend.GeometryElement));
    }

    /// <summary>
    ///     ⚑ The EBOOT's CZone reader handles commands in stored order and each command 6 overwrites zone+0x154, so the
    ///     LAST command 6 across the entity's CZone sections is the clear: 1, 2, 3, 4 then 9, 8, 7, 6 give (9, 8, 7).
    ///     ⛔ Near miss: <see cref="OblivionPspEntity.TryGetCommand" />, which returns the first (1, 2, 3). A last command of
    ///     another length gives no color, even after a good one.
    /// </summary>
    [Fact]
    public void OblivionPsp_TheLastCommand6Wins()
    {
        var two = Parse(OblivionPspFixtures.Entity("CZone", Guid.NewGuid(), 0,
            OblivionPspFixtures.Section("CZone", (6u, new byte[] { 1, 2, 3, 4 })),
            OblivionPspFixtures.Section("CZone", (1u, OblivionPspFixtures.Padded("Z")), (6u, new byte[] { 9, 8, 7, 6 }))));
        var badLast = Parse(OblivionPspFixtures.Entity("CZone", Guid.NewGuid(), 0,
            OblivionPspFixtures.Section("CZone", (6u, new byte[] { 9, 8, 7, 6 }),
                (6u, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }))));

        var color = OblivionPspWorldZone.ClearColorOf(two, out var isDefault, out var problem);
        var refused = OblivionPspWorldZone.ClearColorOf(badLast, out var badDefault, out var badProblem);

        Assert.Equal(Rgb(9, 8, 7), color);
        Assert.False(isDefault);
        Assert.Null(problem);
        Assert.True(two.TryGetCommand(OblivionPspWorldZone.ZoneClass, 6, out var first));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, first.ToArray());
        Assert.Null(refused);
        Assert.False(badDefault);
        Assert.Equal("its CZone command 6 holds 8 bytes, not the 4 (R, G, B, A) the game reads", badProblem);
    }

    /// <summary>An entity chunk's body (after its 12-byte chunk header) parsed strictly.</summary>
    private static OblivionPspEntity Parse(byte[] chunk)
    {
        var entity = OblivionPspEntity.TryParse(chunk.AsSpan(12), 0, out var error);
        Assert.Null(error);
        Assert.NotNull(entity);
        return entity;
    }

    private static async Task<WorldSceneDocument> BattlespireSceneAsync(BattlespireWorldSource source,
        WorldCatalog catalog, string entryId)
    {
        Assert.True(catalog.TryGetEntry(entryId, out var entry), "the catalog lists " + entryId);
        var scene = await source.LoadSceneAsync(entry, TestContext.Current.CancellationToken);
        Assert.NotNull(scene);
        return scene.Document;
    }

    /// <summary>The document's background, which must be a solid frame clear.</summary>
    private static ClassicSolidScreenBackground Solid(WorldSceneDocument document)
    {
        var background = Assert.IsType<ClassicSolidScreenBackground>(document.ScreenBackground);
        ScreenBackgroundClock.Validate(background);
        return background;
    }

    /// <summary>The Background line of a scene presentation's geometry element.</summary>
    private static string Background(WorldScenePresentation presentation, ulong element)
    {
        var describe = presentation.DescribeElement;
        Assert.NotNull(describe);
        var details = describe(element);
        Assert.NotNull(details);
        return Assert.Single(details.Properties, static property => property.Key == "Background").Value;
    }

    private static (byte Red, byte Green, byte Blue) Rgb(byte red, byte green, byte blue)
    {
        return (red, green, blue);
    }
}
