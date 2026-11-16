using System.Text;
using BethesdaMultitool.Core.Worlds.OblivionMobile;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionMobileScriptBytes;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;

/// <summary>
///     The script layers of the synthetic Oblivion mobile install (<see cref="OblivionMobileWorldTestData" />) with
///     four more scripts and one more text table written by the test, and startup.scr, lang_0.txt and delta.scr
///     replaced: alpha (3 x 2) is loaded by alpha.scr (LOADMAP only), alpha_a.scr (an actor, an exit region, a pickup
///     and a respawn point) and alpha_b.scr (an actor); delta (2 x 2) by delta.scr, which sets a respawn point; beta
///     (1 x 1) by beta_s.scr, whose region runs past the level; intro.scr selects overlay 2 and hands over to
///     alpha_a.scr. Every expected offset, identity, position and text was derived by hand and is printed by
///     <c>TestOutput/mobile-20261111/OBL-MARKERS/stage/fixtures.py</c> from bytes it builds itself.
/// </summary>
public sealed class OblivionMobileWorldScriptLayerTests
{
    private const string AlphaALayerId = OblivionMobileWorldScriptLayers.LayerIdPrefix + "alpha_a";
    private const string AlphaBLayerId = OblivionMobileWorldScriptLayers.LayerIdPrefix + "alpha_b";
    private const string DeltaLayerId = OblivionMobileWorldScriptLayers.LayerIdPrefix + "delta";
    private const string BetaSLayerId = OblivionMobileWorldScriptLayers.LayerIdPrefix + "beta_s";

    /// <summary>alpha_a's actor: family 3, script 1, category 2 (actor), occurrence 0, SPAWN at byte 47 (0x2F).</summary>
    private const ulong AlphaAActor = 0x030102000000002F;

    /// <summary>alpha_a's exit: family 3, script 1, category 4 (exit), TRIGRECT at byte 56 (0x38).</summary>
    private const ulong AlphaAExit = 0x0301040000000038;

    /// <summary>alpha_a's pickup: family 3, script 1, category 5 (pickup), PLACELOOT at byte 64 (0x40).</summary>
    private const ulong AlphaAPickup = 0x0301050000000040;

    /// <summary>alpha_a's respawn point: family 3, script 1, category 6, SETRESPAWN at byte 68 (0x44).</summary>
    private const ulong AlphaARespawn = 0x0301060000000044;

    /// <summary>alpha_b's actor: family 3, script 2, category 2, SPAWN at byte 30 (0x1E).</summary>
    private const ulong AlphaBActor = 0x030202000000001E;

    /// <summary>delta's respawn point: family 3, script 0, category 6, SETRESPAWN at byte 32 (0x20).</summary>
    private const ulong DeltaRespawn = 0x0300060000000020;

    /// <summary>beta_s's region: family 3, script 0, category 3 (region), TRIGRECT at byte 31 (0x1F).</summary>
    private const ulong BetaSRegion = 0x030003000000001F;

    /// <summary>LOADMAP /alpha.jtm /alpha.cml: 23 bytes.</summary>
    private static readonly byte[] AlphaMap = LoadMap("/alpha.jtm", "/alpha.cml");

    /// <summary>A kind-6 row: key 0 = 1, key 2 = 25 gold.</summary>
    private static readonly byte[] GoldRow = [0x1E, 0x06, 0x00, 0x01, 0x02, 0x00, 0x19, 0x1F];

    /// <summary>
    ///     alpha_a.scr, 104 bytes. Label 1 (at 24): LOADMAP (24), SPAWN lang 414 slot 0 template 1 at (300, 128) (47),
    ///     TRIGRECT 0 0 1 0 labels 2 3 4 (56), PLACELOOT item 1 at 1 1 (64), SETRESPAWN 64 64 (68), RET (73). Label 2: MSG
    ///     lang 349. Label 3: MSGCLR. Label 4: LOADSCR /beta.scr.
    /// </summary>
    private static readonly byte[] AlphaAScript = Build(
    [
        Chunk(1, [.. AlphaMap, .. Spawn(0xF19E, 0, 1, 300, 128), 0x32, 0x00, 0x00, 0x01, 0x00, 0x02, 0x03, 0x04, 0x31,
            0x01, 0x01, 0x01, 0x47, 0x00, 0x40, 0x00, 0x40, 0x02]),
        Chunk(2, 0x27, 0xF1, 0x5D, 0x3C, 0x02, 0x00, 0x02),
        Chunk(3, 0x28, 0x02),
        Chunk(4, [0x1D, .. Text8("/beta.scr"), 0x02])
    ], GoldRow);

    /// <summary>alpha_b.scr: label 1 (at 7): LOADMAP, SPAWN slot 4 template 1 at (0, 0) (30), RET.</summary>
    private static readonly byte[] AlphaBScript = Build([Chunk(1, [.. AlphaMap, .. Spawn(0, 4, 1, 0, 0), 0x02])]);

    /// <summary>delta.scr: label 1 (at 7): LOADMAP /delta.jtm /missing.cml, SETRESPAWN 383 128 (32), RET.</summary>
    private static readonly byte[] DeltaScript = Build(
    [
        Chunk(1, [.. LoadMap("/delta.jtm", "/missing.cml"), 0x47, 0x01, 0x7F, 0x00, 0x80, 0x02])
    ]);

    /// <summary>
    ///     beta_s.scr, 40 bytes: label 1 (at 7): LOADMAP /beta.jtm /missing.cml, TRIGRECT 0 0 0 1 labels 5 0 0 (31), RET
    ///     (39). The atlas is absent, as delta's, so beta keeps the map without tile art it has with no script.
    /// </summary>
    private static readonly byte[] BetaSScript = Build(
    [
        Chunk(1, [.. LoadMap("/beta.jtm", "/missing.cml"), 0x32, 0x00, 0x00, 0x00, 0x01, 0x05, 0x00, 0x00, 0x02])
    ]);

    /// <summary>intro.scr: label 1: LOADLANG "x" 2, LOADSCR /alpha_a.scr, RET.</summary>
    private static readonly byte[] IntroScript = Build(
    [
        Chunk(1, [0x38, .. Text8("x"), 0x02, 0x1D, .. Text8("/alpha_a.scr"), 0x02])
    ]);

    private static readonly string[] AlphaLayerIds =
    [
        OblivionMobileWorldMapBuilder.ArtLayerId, OblivionMobileWorldMapBuilder.PassabilityLayerId,
        OblivionMobileWorldMapBuilder.LiveArtLayerId, OblivionMobileWorldMapBuilder.GridLayerId,
        OblivionMobileWorldMapBuilder.HalfBlockersLayerId, OblivionMobileWorldMapBuilder.LiveTilesLayerId,
        AlphaALayerId, AlphaBLayerId
    ];

    private static readonly string[] DeltaLayerIds =
    [
        OblivionMobileWorldMapBuilder.PassabilityLayerId, OblivionMobileWorldMapBuilder.GridLayerId,
        OblivionMobileWorldMapBuilder.HalfBlockersLayerId, OblivionMobileWorldMapBuilder.LiveTilesLayerId, DeltaLayerId
    ];

    private static readonly string[] BetaLayerIds =
    [
        OblivionMobileWorldMapBuilder.PassabilityLayerId, OblivionMobileWorldMapBuilder.GridLayerId,
        OblivionMobileWorldMapBuilder.HalfBlockersLayerId, OblivionMobileWorldMapBuilder.LiveTilesLayerId, BetaSLayerId
    ];

    /// <summary>beta_s's one cell (0, 0) as its diamond: FromCell (0, 0), (1, 0), (1, 1), (0, 1).</summary>
    private static readonly MapPoint[] BetaSDiamond = [new(0, 0), new(16, 8), new(0, 16), new(-16, 8)];

    /// <summary>alpha_a's markers in drawing order: the region, the pickup, the respawn point, the actor.</summary>
    private static readonly ulong[] AlphaAMarkerIds = [AlphaAExit, AlphaAPickup, AlphaARespawn, AlphaAActor];

    /// <summary>The exit's rectangle, cells (0, 0) to (1, 0): FromCell (0, 0), (2, 0), (2, 1), (0, 1).</summary>
    private static readonly MapPoint[] ExitPolygon = [new(0, 0), new(32, 16), new(16, 24), new(-16, 8)];

    /// <summary>
    ///     alpha is loaded by alpha.scr, alpha_a.scr and alpha_b.scr (ordinal-ignore-case name order: '.' before '_');
    ///     alpha.scr places nothing and gets no layer; the two that place get one plain layer each, after the builder's
    ///     six, both hidden (the level has two), neither in an exclusive group. Markers: 3 cell markers, 4 of alpha_a,
    ///     1 of alpha_b. The legend gains five categories.
    /// </summary>
    [Fact]
    public async Task Alpha_TwoPlacingScripts_GiveTwoHiddenLayers()
    {
        var document = (await LoadAsync("alpha")).Document;

        Assert.Equal(AlphaLayerIds, document.Layers.Select(static layer => layer.Id));
        var a = Layer(document, AlphaALayerId);
        var b = Layer(document, AlphaBLayerId);
        Assert.False(a.Visible);
        Assert.False(b.Visible);
        Assert.Null(a.ExclusiveGroupId);
        Assert.Null(b.ExclusiveGroupId);
        Assert.Equal("alpha_a.scr at level start", a.Label);
        Assert.Equal("alpha_b.scr at level start", b.Label);
        Assert.Equal(8, document.Domain.TargetCount);
        Assert.Equal(7, document.Legend.Categories.Count);
    }

    /// <summary>
    ///     delta has one placing script, so its layer is visible when the map opens. Its respawn point (383, 128) is
    ///     ((383 - 128) &gt;&gt; 3, (383 + 128) &gt;&gt; 4) = (31, 31), cell (2, 1): one unit before the boundary at 384,
    ///     where a rounding reader would say cell 3 and put the marker at (32, 32), and exact division (31.875, 31.9375).
    /// </summary>
    [Fact]
    public async Task Delta_OnePlacingScript_IsVisibleWhenTheMapOpens()
    {
        var presentation = await LoadAsync("delta");
        var document = presentation.Document;

        Assert.Equal(DeltaLayerIds, document.Layers.Select(static layer => layer.Id));
        var layer = Layer(document, DeltaLayerId);
        Assert.True(layer.Visible);
        var marker = Assert.Single(layer.Markers);
        Assert.Equal(DeltaRespawn, marker.Id);
        Assert.Equal(new MapPoint(31, 31), marker.Position);
        Assert.Equal("Respawn point", marker.Label);
        Assert.Equal(6, marker.CategoryIndex);
        Assert.Contains(Property("World position", "383, 128 (cell 2, 1; 128 units a cell)"),
            Describe(presentation, DeltaRespawn).Properties);
    }

    /// <summary>
    ///     beta (1 x 1) is loaded by beta_s.scr alone, whose TRIGRECT 0 0 0 1 writes cell (0, 0) and then reaches (0, 1),
    ///     m = 1, past the level's one cell: the walk stops and the layer's label says so; the layer is visible (the
    ///     level's only one); the region keeps the one cell it wrote, incomplete, drawn as that cell's diamond with its
    ///     marker at the cell's center (0, 8) and named by its labels; its facts list the cell of the span it holds and
    ///     where the walk stopped.
    /// </summary>
    [Fact]
    public async Task BetaS_StoppedWalk_DrawsItsIncompleteRegionCellByCell()
    {
        var presentation = await LoadAsync("beta");
        var document = presentation.Document;

        Assert.Equal(BetaLayerIds, document.Layers.Select(static layer => layer.Id));
        var layer = Layer(document, BetaSLayerId);
        Assert.True(layer.Visible);
        Assert.Equal("beta_s.scr at level start (walk stopped)", layer.Label);
        var shape = Assert.Single(layer.Shapes);
        Assert.Equal(MapShapeKind.Polygon, shape.Kind);
        Assert.Equal(BetaSDiamond, shape.Points);
        var marker = Assert.Single(layer.Markers);
        Assert.Equal(BetaSRegion, marker.Id);
        Assert.Equal(new MapPoint(0, 8), marker.Position);
        Assert.Equal("Labels 5, 0, 0", marker.Label);
        Assert.Equal(3, marker.CategoryIndex);
        var facts = Describe(presentation, BetaSRegion).Properties;
        Assert.Contains(Property("Cells (column i, row j)", "1 of the 2 cells of 0, 0 to 0, 1: 0, 0"), facts);
        Assert.Contains(
            Property("Start ends", "stopped: TRIGRECT at byte 31 writes cell (0, 1), past the level's 1 cell"),
            facts);
    }

    /// <summary>
    ///     alpha_a's markers stand where the engine's projection puts them: the exit at the middle of its two cells
    ///     (8, 12), the pickup at cell (1, 1)'s center (0, 24), the respawn point (64, 64) at (0, 8), the player (300, 128)
    ///     at ((300 - 128) &gt;&gt; 3, (300 + 128) &gt;&gt; 4) = (21, 26), not at its cell's corner (16, 24), its center
    ///     (16, 32) or the exact (21.5, 26.75); one polygon over the exit's cells. alpha_b's actor is named by its sprite
    ///     set's stem.
    /// </summary>
    [Fact]
    public async Task AlphaA_Markers_StandWhereTheEngineProjectionPutsThem()
    {
        var document = (await LoadAsync("alpha")).Document;

        var a = Layer(document, AlphaALayerId);
        Assert.Equal(AlphaAMarkerIds, a.Markers.Select(static marker => marker.Id));
        Assert.Equal(new MapPoint(8, 12), a.Markers[0].Position);
        Assert.Equal("Exit to beta.scr", a.Markers[0].Label);
        Assert.Equal(4, a.Markers[0].CategoryIndex);
        Assert.Equal(new MapPoint(0, 24), a.Markers[1].Position);
        Assert.Equal("25 Gold", a.Markers[1].Label);
        Assert.Equal(5, a.Markers[1].CategoryIndex);
        Assert.Equal(new MapPoint(0, 8), a.Markers[2].Position);
        Assert.Equal(6, a.Markers[2].CategoryIndex);
        Assert.Equal(new MapPoint(21, 26), a.Markers[3].Position);
        Assert.Equal("Player", a.Markers[3].Label);
        Assert.Equal(2, a.Markers[3].CategoryIndex);
        var shape = Assert.Single(a.Shapes);
        Assert.Equal(MapShapeKind.Polygon, shape.Kind);
        Assert.Equal(ExitPolygon, shape.Points);

        var actor = Assert.Single(Layer(document, AlphaBLayerId).Markers);
        Assert.Equal(AlphaBActor, actor.Id);
        Assert.Equal(new MapPoint(0, 0), actor.Position);
        Assert.Equal("oh_pc", actor.Label);
    }

    /// <summary>
    ///     The Inspection panel reads a placement's facts: the exit's exactly, its enter label resolved through overlay 2,
    ///     which alpha_a.scr inherits from intro.scr, the only script that loads it (the base table alone would say
    ///     "lang 349"); the actor's name, template, position and source. A family-3 identity never decodes as a cell.
    /// </summary>
    [Fact]
    public async Task AlphaA_Inspection_SaysWhereEachFactComesFrom()
    {
        var presentation = await LoadAsync("alpha");

        var exit = Describe(presentation, AlphaAExit);
        Assert.Equal("Exit to beta.scr", exit.DisplayName);
        Assert.Equal(
        [
            Property("Category", "Exits: trigger regions whose labels load another script"),
            Property("Cells (column i, row j)", "0, 0 to 1, 0 (2 cells)"),
            Property("Enter label", "2: shows \"Stone\"; 1 instruction"),
            Property("Leave label", "3: clears the message; 1 instruction"),
            Property("Action label", "4: loads beta.scr; 1 instruction"),
            Property("Exit", "beta.scr (from the action label)"),
            Property("Triggered by",
                "the player only: when the enter label under its footprint changes value, the game runs the old " +
                "leave label and the new enter label (stepping between cells with the same enter label runs " +
                "neither); the action label runs on the action key when the value found differs from the one " +
                "before the press"),
            Property("Read from", "alpha_a.scr, label 1 at byte 56 (TRIGRECT)"),
            Property("When", "before the level becomes playable"),
            Property("Start ends", "at label 1's RET"),
            Property("Not drawn at start", "nothing"),
            Property("Texts from",
                "lang_0.txt, then lang_2.txt (selected by the scripts that load this one: intro.scr)"),
            Property("Reading",
                "BMT's walk of the script from label 1 through the labels it CALLs, in order (scripts have no jumps " +
                "or conditions); not game art"),
            Property("Element ID", "0x0301040000000038")
        ], exit.Properties);

        var actor = Describe(presentation, AlphaAActor);
        Assert.Equal("Player", actor.DisplayName);
        Assert.Contains(Property("Slot", "0 (the player)"), actor.Properties);
        Assert.Contains(Property("Name", "Champion (lang 414)"), actor.Properties);
        Assert.Contains(Property("Template", "1: sprite set /oh_pc.cml (actor template 1 of startup.scr)"),
            actor.Properties);
        Assert.Contains(Property("World position", "300, 128 (cell 2, 1; 128 units a cell)"), actor.Properties);
        Assert.Contains(Property("Read from", "alpha_a.scr, label 1 at byte 47 (SPAWN)"), actor.Properties);
        Assert.False(OblivionMobileWorldLegend.TryDecode(AlphaAExit, out _, out _));
    }

    /// <summary>
    ///     The same LOADSCR at action label 127 is an exit; at 128 it remains a visible trigger region whose inspection
    ///     explains that the action never runs, without an exit name, category or destination fact.
    /// </summary>
    /// <param name="actionLabel">The action label at the runtime boundary.</param>
    /// <param name="isExit">Whether the action key can reach its LOADSCR.</param>
    /// <returns>The asynchronous map load and assertions.</returns>
    [Theory]
    [InlineData(127, true)]
    [InlineData(128, false)]
    public async Task ActionLabelBoundary_OnlyRunnableLabelIsPresentedAsAnExit(byte actionLabel, bool isExit)
    {
        var files = Files();
        files["beta_s.scr"] = Build(
        [
            Chunk(1, [.. LoadMap("/beta.jtm", "/missing.cml"), 0x10, 0x00, 0x00, 0x00, 0x00, actionLabel, 0x02]),
            Chunk(actionLabel, [0x1D, .. Text8("/next.scr"), 0x02])
        ]);
        var presentation = await LoadAsync("beta", files);
        var layer = Layer(presentation.Document, BetaSLayerId);
        var marker = Assert.Single(layer.Markers);
        var facts = Describe(presentation, marker.Id).Properties;

        Assert.True(layer.Visible);
        Assert.Single(layer.Shapes);
        Assert.Equal(isExit ? 4 : 3, marker.CategoryIndex);
        Assert.Equal(isExit ? "Exit to next.scr" : "Labels 0, 0, 128", marker.Label);
        if (isExit)
        {
            Assert.Contains(Property("Action label", "127: loads next.scr; 1 instruction"), facts);
            Assert.Contains(Property("Exit", "next.scr (from the action label)"), facts);
        }
        else
        {
            Assert.Contains(Property("Action label", "128: never runs (the action key only takes values 0 to 127)"),
                facts);
            Assert.DoesNotContain(facts, static property => property.Key == "Exit");
        }
    }

    /// <summary>
    ///     The install: the synthetic one with startup.scr, lang_0.txt and delta.scr replaced and five files added.
    /// </summary>
    private static Dictionary<string, byte[]> Files()
    {
        var files = OblivionMobileWorldTestData.Files();
        files["startup.scr"] = StartupBytes();
        files["lang_0.txt"] = Encoding.ASCII.GetBytes("24 Leave Area|\r\n38 Gold|\r\n414 Champion|");
        files["lang_2.txt"] = Encoding.ASCII.GetBytes("349 Stone|");
        files["alpha_a.scr"] = AlphaAScript;
        files["alpha_b.scr"] = AlphaBScript;
        files["beta_s.scr"] = BetaSScript;
        files["delta.scr"] = DeltaScript;
        files["intro.scr"] = IntroScript;
        return files;
    }

    /// <summary>Writes the install as a directory, loads one level's map and deletes the directory.</summary>
    /// <param name="stem">The selected level name.</param>
    /// <param name="files">Replacement install files, or null for the shared synthetic install.</param>
    /// <returns>The loaded map presentation.</returns>
    private static async Task<WorldMapPresentation> LoadAsync(string stem, Dictionary<string, byte[]>? files = null)
    {
        var token = TestContext.Current.CancellationToken;
        var root = Directory.CreateTempSubdirectory("bmt-oblivion-mobile-script-layers-").FullName;
        try
        {
            foreach (var (relative, bytes) in files ?? Files())
            {
                var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllBytesAsync(path, bytes, token);
            }

            await using var source = OblivionMobileWorldDocumentSource.Open(root, 1);
            var catalog = await source.LoadCatalogAsync(token);
            Assert.True(catalog.TryGetEntry("oblivion-mobile/level/" + stem, out var entry));
            var presentation = await source.LoadMapAsync(entry, token);
            Assert.NotNull(presentation);
            return presentation;
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // A file still open on a slow machine; the folder is in the temporary directory.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }
    }

    private static MapInspectionDetails Describe(WorldMapPresentation presentation, ulong id)
    {
        var elements = presentation.ResolveElements();
        Assert.NotNull(elements);
        Assert.True(elements.TryGetTarget(id, out var target));
        return presentation.Describe!(target);
    }

    private static MapLayer Layer(MapDocument document, string id)
    {
        return document.Layers.Single(layer => layer.Id == id);
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
