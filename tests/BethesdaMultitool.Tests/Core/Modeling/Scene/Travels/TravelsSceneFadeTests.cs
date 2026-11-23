using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The fade of the Stormhold and Dawnstar models (D9): the row table's codes, the palettizing of a picture, the
///     program against Shared's evaluator, the one environment, and the lit document with its plain and faded copies.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values</b> are worked by hand on the plain synthetic pictures
///         (<see cref="TravelsSceneTestPictures" />): Dawnstar's dungeon sheet darkens to 0.8 three cells ahead and 0.5
///         four cells ahead (<see cref="TravelsSceneShadeTests" />), and its wall face, the far wall, is (70, 30, 30)
///         with P = 0.5. A code is (R' &gt;&gt; 3) x 1024 + (G' &gt;&gt; 3) x 32 + (B' &gt;&gt; 3), c' = min(255,
///         floor(c f + 0.5)) per channel; Shared's output shows field v as (v &lt;&lt; 3) | (v &gt;&gt; 2). Pinned
///         products avoid ending in exactly .5, where a floating tie could round either way.
///     </para>
///     <para>
///         <b>The lit document</b> is fixture G (<see cref="TravelsSceneGeometryTests" />) as Dawnstar map 2, whose
///         plain document holds images and materials 0 to 4 (wall face, closing face, floor, ceiling, gate), meshes 0 to
///         2 and nodes 0 to 3; the lit one appends images and materials 5 to 9, meshes 3 to 5, the plain group node 4,
///         the faded group node 5 and its children 6 to 8.
///     </para>
/// </remarks>
public sealed class TravelsSceneFadeTests
{
    // Dawnstar map 2's fog diagnostic, worked by hand: the dungeon sheet's levels 0.8 and 0.5 and its wall face's P
    // 0.5 (TravelsSceneShadeTests), and the camera's lens F = 267.3103 (TravelsSceneCameraTests), whose stops F,
    // 4 F / 3, 2 F and 4 F print as 267, 356, 535 and 1069, and 1069.2411 / 144 = 7.425 cells as 7.4.
    private const string FogDiagnostic =
        "Fog, DERIVED (bmt.travels.distance-fade/2), not the game's: the games have no fog or light; they draw darker " +
        "pictures for far walls and nothing past four cells. Every picture is drawn twice, as it is (layer set " +
        "travels.fog.plain) and faded by its depth along the camera's forward axis (layer set travels.fog.faded), one " +
        "of the two shown. The fade is wallsi.png's own darkening by distance, keyed to the size on screen: full " +
        "brightness where the lens draws a face one cell wide 144 pixels wide or more, 0.8 at 108, 0.5 at 72 and " +
        "black at 36 or less, the widths the game gives that face two, three and four cells ahead and at the far " +
        "edge of the fourth, linear in the width between; in depth from the eye full to 267 units, 0.8 at 356, 0.5 " +
        "at 535 and black from 1069, 7.4 cells, in steps of 4 units, so walls show past the game's four cells, dark " +
        "where the game shows darkness; the wall picture is drawn at 2 times its colors to 267 units, so that it " +
        "shows its own colors at 535 units of depth. With the camera tilted a face's top is a little brighter than " +
        "its bottom, and the fade moves when the view pitches (the depth runs along the tilted forward axis). Faded " +
        "colors keep 5 bits a channel. Not drawn: the ice's far blue (the fade goes to black) and the background " +
        "picture's painted floor gradient.";

    private static readonly ScenePaletteEntry[] ThreeColors =
        [new(70, 30, 30, 255), new(120, 200, 250, 255), new(200, 100, 40, 255)];

    private static readonly TravelsPicture[] NoCards = [];

    private static readonly byte[] KeyedRgba = [5, 6, 7, 0, 10, 20, 30, 255, 10, 20, 30, 255];

    private static readonly byte[] KeyedIndices = [0, 1, 1];

    private static readonly int[] PlainAndFadedGroups = [4, 5];

    private static readonly int[] PlainLeaves = [1, 2, 3];

    private static readonly int[] FadedLeaves = [6, 7, 8];

    private static readonly int?[] FadedWallMaterials = [5, 6, 9];

    private static readonly int[] TerrainMembers = [2, 7];

    private static readonly int[] CeilingMembers = [3, 8];

    private static readonly int[] PlainGroupMember = [4];

    private static readonly int[] FadedGroupMember = [5];

    private static readonly string[] EditorAndPlain = ["scene.editor", "travels.fog.plain"];

    private static readonly string[] EditorAndFaded = ["scene.editor", "travels.fog.faded"];

    private static readonly string[] EditorOnly = ["scene.editor"];

    private static readonly string[] BothFogSets = ["travels.fog.faded", "travels.fog.plain"];

    private static readonly string[] FadedOnly = ["travels.fog.faded"];

    private static readonly string[] HidePlain = ["travels.fog.plain"];

    private static readonly string[] HidePlainAndTerrain = ["travels.fog.plain", "scene.terrain"];

    private static readonly string[] HideFadedAndCeilings = ["travels.fog.faded", "scene.ceilings"];

    private static readonly string[] HideTerrain = ["scene.terrain"];

    private static readonly int[] FadedWallsAndCeiling = [6, 8];

    private static readonly int[] PlainWallsAndFloor = [1, 2];

    private static readonly int[] NoFloors = [1, 3, 6, 8];

    private static readonly Dictionary<string, string> NoneUnread = new(StringComparer.Ordinal);

    private static readonly TravelsMonsterRecord Bandit = new(2, 0, 2, 1, 2, "Bandit", (byte)7, (short)1);

    private static readonly TravelsChestRecord Chest = new(2, 0, 3, 1, 2, 1, 1, 12, "Iron Dagger", (short)1, 1);

    /// <summary>
    ///     269 rows under the camera's lens: the black stop is 4 F = 1069.2411 units and ceil(1069.2411 / 4) = 268, so
    ///     row r stands for depth (268 - r) x 4: row 268 the eye, 201 the depth 268 (just past the near stop F =
    ///     267.31), 1 the depth 1068 and 0 the depth 1072. Row 0 is the first whose whole span is black (level 0 at
    ///     1072) and row 1 is not (w 36.04 at 1068, level 0.00058); the declared encoding follows the count,
    ///     u16le[269][256] x555. Controls that must fail: rule /1's 181 rows, which ended at 720, where the level is
    ///     now 0.2425 (w 53.46); one row fewer, whose row 0 (1068) is not black; row 269 and row -1 are refused.
    /// </summary>
    [Fact]
    public void Rows_RunFromTheEyeToTheFirstWhollyBlackRow()
    {
        var (pictures, art) = Plain();
        var shade = TravelsSceneShade.Measure(pictures, art);

        Assert.Equal(269, TravelsSceneFadeTable.Rows);
        Assert.Equal("u16le[269][256] x555", TravelsSceneFadeTable.Encoding);
        Assert.Equal(0, TravelsSceneFadeTable.DepthOfRow(268));
        Assert.Equal(268, TravelsSceneFadeTable.DepthOfRow(201));
        Assert.Equal(1068, TravelsSceneFadeTable.DepthOfRow(1));
        Assert.Equal(1072, TravelsSceneFadeTable.DepthOfRow(0));
        Assert.Equal(0.0, shade.Level(TravelsSceneFadeTable.DepthOfRow(0)));
        Assert.True(shade.Level(TravelsSceneFadeTable.DepthOfRow(1)) > 0, "row 1 is not wholly black");
        Assert.True(shade.Level(720) > 0.2, "the fade reaches past rule /1's 720");
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneFadeTable.DepthOfRow(269));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneFadeTable.DepthOfRow(-1));
    }

    /// <summary>
    ///     The table of the palette (70, 30, 30), (120, 200, 250), (200, 100, 40) over the dungeon shade with P = 0.5,
    ///     row r at depth (268 - r) x 4 under the camera's lens (F x 144 = 38,492.68): 137,728 bytes (269 rows of 512);
    ///     row 268 (depth 0, f 2) the codes 17639 (140, 60, 60), 31743 (240, 255, 255) and 32554 (255, 200, 80: red
    ///     clamped alone); row 193 (300, w 128.309, f 1.825655) 16582 (128, 55, 55) and entry 2 32457 (255, 183, 73);
    ///     row 179 (356, w 108.126, f 1.601395) 14534 (112, 48, 48); row 157 (444, w 86.695, f 1.244920) 10372 (87, 37,
    ///     37); row 134 (536, w 71.815, f 0.994853) 8291 (70, 30, 30), stored 0x63, 0x20; row 90 (712, w 54.063, f
    ///     0.501743) 4129 (35, 15, 15) and entry 1 7567 (60, 100, 125); row 18 (1000, w 38.493, f 0.069241) entry 1
    ///     1058 (8, 14, 17); row 0 all 0; columns 3 to 255 hold 0 in every row. Controls that must fail: P = 1 (8291
    ///     at row 268); a line in depth between the stops (16615 at row 193, 11396 at row 157, 5186 at row 90, 2148 at
    ///     row 18 entry 1); rule /1, black from 720 (0 at row 18); a clamp that keeps the hue (32230 or 32262 at row
    ///     268 entry 2).
    /// </summary>
    [Fact]
    public void Codes_HoldTheCurveOverThePicture()
    {
        var (pictures, art) = Plain();
        var shade = TravelsSceneShade.Measure(pictures, art);

        var table = TravelsSceneFadeTable.Codes(ThreeColors, null, shade, 0.5);

        Assert.Equal(137_728, table.Length);
        Assert.Equal(17639, CodeAt(table, 268, 0));
        Assert.Equal(31743, CodeAt(table, 268, 1));
        Assert.Equal(32554, CodeAt(table, 268, 2));
        Assert.Equal(16582, CodeAt(table, 193, 0));
        Assert.Equal(32457, CodeAt(table, 193, 2));
        Assert.Equal(14534, CodeAt(table, 179, 0));
        Assert.Equal(10372, CodeAt(table, 157, 0));
        Assert.Equal(8291, CodeAt(table, 134, 0));
        Assert.Equal(0x63, table[134 * 256 * 2]);
        Assert.Equal(0x20, table[134 * 256 * 2 + 1]);
        Assert.Equal(4129, CodeAt(table, 90, 0));
        Assert.Equal(7567, CodeAt(table, 90, 1));
        Assert.Equal(1058, CodeAt(table, 18, 1));
        Assert.Equal(0, CodeAt(table, 0, 0));
        Assert.Equal(0, CodeAt(table, 0, 1));
        Assert.Equal(0, CodeAt(table, 0, 2));
        var unused = 0;
        for (var row = 0; row < TravelsSceneFadeTable.Rows; row++)
        {
            for (var column = 3; column < 256; column++)
            {
                unused |= CodeAt(table, row, column);
            }
        }

        Assert.Equal(0, unused);
        Assert.Equal(8291, CodeAt(TravelsSceneFadeTable.Codes(ThreeColors, null, shade, 1), 268, 0));
        Assert.NotEqual(16615, CodeAt(table, 193, 0));
        Assert.NotEqual(11396, CodeAt(table, 157, 0));
        Assert.NotEqual(5186, CodeAt(table, 90, 0));
        Assert.NotEqual(2148, CodeAt(table, 18, 1));
        Assert.NotEqual(0, CodeAt(table, 18, 1));
        Assert.NotEqual(32230, CodeAt(table, 268, 2));
        Assert.NotEqual(32262, CodeAt(table, 268, 2));
    }

    /// <summary>
    ///     The ice's far mean color (16, 82, 238) times 1 / 0.63: (25, 130, 255), each channel clamped alone, code 3615,
    ///     shown as (24, 132, 255). Control that must fail: the whole color scaled down to fit (17, 88, 255), code 2431.
    ///     A negative factor is refused.
    /// </summary>
    [Fact]
    public void Code_ClampsEachChannelAlone()
    {
        var code = TravelsSceneFadeTable.Code(16, 82, 238, 1 / 0.63);

        Assert.Equal(3615, code);
        Assert.Equal((24, 132, 255), Shown(code));
        Assert.NotEqual(2431, code);
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsSceneFadeTable.Code(1, 2, 3, -1));
    }

    /// <summary>
    ///     A 3 x 1 picture (5, 6, 7, 0), (10, 20, 30, 255) twice: keyed, indices [0, 1, 1] over [(0, 0, 0, 0),
    ///     (10, 20, 30, 255)], transparent index 0, the PNG decoding by Shared's reader to the same indices and its
    ///     digest the SHA-256 of the PNG; unkeyed, [0, 1, 1] over [(5, 6, 7, 255), (10, 20, 30, 255)], no transparent
    ///     index. At the 256 boundary: 256 colors unkeyed are accepted; the same with one transparent pixel, keyed (257
    ///     entries), and 257 colors are refused, and <c>TryIndex</c> gives null for both. Control that must fail: the
    ///     transparent entry anywhere but index 0 (Shared's validation keys exactly the program's index).
    /// </summary>
    [Fact]
    public void Index_KeysTheTransparentEntryAtZero()
    {
        var keyed = TravelsSceneFadeTable.Index("keyed", 3, 1, KeyedRgba, true);
        Assert.Equal(KeyedIndices, keyed.Indices);
        Assert.Equal(new ScenePaletteEntry(0, 0, 0, 0), keyed.Palette[0]);
        Assert.Equal(new ScenePaletteEntry(10, 20, 30, 255), keyed.Palette[1]);
        Assert.Equal(2, keyed.Palette.Length);
        Assert.Equal(0, keyed.TransparentIndex);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(keyed.Png)), keyed.Sha256);
        Assert.Equal(keyed.Sha256, keyed.Decoded.PngSha256);
        Assert.Equal(3, keyed.Decoded.Width);
        Assert.Equal(1, keyed.Decoded.Height);
        Assert.Equal(KeyedIndices, keyed.Decoded.Indices.ToArray());
        Assert.Equal(0, keyed.Decoded.Palette[0].A);
        Assert.Equal(255, keyed.Decoded.Palette[1].A);

        var unkeyed = TravelsSceneFadeTable.Index("unkeyed", 3, 1, KeyedRgba, false);
        Assert.Equal(KeyedIndices, unkeyed.Indices);
        Assert.Equal(new ScenePaletteEntry(5, 6, 7, 255), unkeyed.Palette[0]);
        Assert.Equal(new ScenePaletteEntry(10, 20, 30, 255), unkeyed.Palette[1]);
        Assert.Null(unkeyed.TransparentIndex);

        var full = Colors(256, false);
        Assert.Equal(256, TravelsSceneFadeTable.Index("full", 256, 1, full, false).Palette.Length);
        Assert.NotNull(TravelsSceneFadeTable.TryIndex("full", 256, 1, full, false));
        var keyedFull = Colors(256, true);
        Assert.Null(TravelsSceneFadeTable.TryIndex("keyed full", 257, 1, keyedFull, true));
        var refused = Assert.Throws<InvalidDataException>(() =>
            TravelsSceneFadeTable.Index("keyed full", 257, 1, keyedFull, true));
        Assert.Equal("keyed full needs 257 palette entries; a palette holds 256.", refused.Message);
        var over = Colors(257, false);
        Assert.Null(TravelsSceneFadeTable.TryIndex("over", 257, 1, over, false));
        Assert.Throws<InvalidDataException>(() => TravelsSceneFadeTable.Index("over", 257, 1, over, false));
    }

    /// <summary>
    ///     The dungeon wall face's program, evaluated by Shared's evaluator over the built environment: the row is
    ///     268 - floor(floor(z) / 4) clamped to 0 to 268 (z 300.0 row 193, 299.9 row 194, 1069 row 1, 1072 row 0, 2000
    ///     row 0, 3.9 row 268), and the far wall's (70, 30, 30) shows (140, 57, 57) at depth 100 (f 2), (74, 33, 33)
    ///     at 504 (w 76.374, f 1.072906), (66, 24, 24) at 536 (f 0.994853, its own color in 5 bits), (24, 8, 8) at 760
    ///     (w 50.648, f 0.406896), where rule /1 drew black, and black at 1072. Controls that must fail: radial
    ///     distance (a point 5,000 units to the side at view depth 100 still shows the depth-100 color) and the depth
    ///     taken from the position (a point at Z 100 with view depth 600 shows the depth-600 color (49, 16, 16), w
    ///     64.154, f 0.782069).
    /// </summary>
    [Fact]
    public void Program_RowsFollowPlanarDepth()
    {
        var (pictures, art) = Plain();
        var fade = Fade(pictures, art, NoCards);
        var wallFace = fade.Sheet(art).WallFace;
        Assert.NotNull(wallFace);
        var program = wallFace.Program;
        var evaluator = new ScenePaletteLightEvaluator(fade.Environment);

        Assert.Equal(193L, evaluator.Light(program.Row, Point(Vector3.Zero, 300f), 0));
        Assert.Equal(194L, evaluator.Light(program.Row, Point(Vector3.Zero, 299.9f), 0));
        Assert.Equal(1L, evaluator.Light(program.Row, Point(Vector3.Zero, 1069f), 0));
        Assert.Equal(0L, evaluator.Light(program.Row, Point(Vector3.Zero, 1072f), 0));
        Assert.Equal(0L, evaluator.Light(program.Row, Point(Vector3.Zero, 2000f), 0));
        Assert.Equal(268L, evaluator.Light(program.Row, Point(Vector3.Zero, 3.9f), 0));
        Assert.Equal(new ScenePaletteEntry(140, 57, 57, 255), evaluator.Shade(program, 0, Point(Vector3.Zero, 100f), 0));
        Assert.Equal(new ScenePaletteEntry(74, 33, 33, 255), evaluator.Shade(program, 0, Point(Vector3.Zero, 504f), 0));
        Assert.Equal(new ScenePaletteEntry(66, 24, 24, 255), evaluator.Shade(program, 0, Point(Vector3.Zero, 536f), 0));
        Assert.Equal(new ScenePaletteEntry(24, 8, 8, 255), evaluator.Shade(program, 0, Point(Vector3.Zero, 760f), 0));
        Assert.Equal(new ScenePaletteEntry(0, 0, 0, 255), evaluator.Shade(program, 0, Point(Vector3.Zero, 1072f), 0));
        Assert.Equal(new ScenePaletteEntry(140, 57, 57, 255),
            evaluator.Shade(program, 0, Point(new Vector3(5000, 0, 0), 100f), 0));
        Assert.Equal(new ScenePaletteEntry(49, 16, 16, 255),
            evaluator.Shade(program, 0, Point(new Vector3(0, 0, 100), 600f), 0));
    }

    /// <summary>
    ///     Dawnstar's town and dungeon arts build one environment: two sheets (<c>wallsr.png</c>, <c>wallsi.png</c>),
    ///     ten tables (five surfaces each: wall face, closing face, floor, ceiling, gate), one decoded image per distinct
    ///     image digest, one state "fog", the identity engine frame, an id of the prefix and 16 hex digits that a second
    ///     build repeats, and every program naming that id. Control that must fail: piece 2 of <c>wallsi.png</c>
    ///     recolored (100, 48, 48) changes the id.
    /// </summary>
    [Fact]
    public void Build_OneEnvironmentCoversBothSheets()
    {
        var token = TestContext.Current.CancellationToken;
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false);
        TravelsSceneArt[] arts = [TravelsSceneArt.Cut(pictures, 1), TravelsSceneArt.Cut(pictures, 2)];
        IReadOnlyList<TravelsPicture>[] cards = [NoCards, NoCards];

        var fade = TravelsSceneFade.Build(pictures, arts, cards, token);

        Assert.Equal(2, fade.Sheets.Count);
        Assert.Equal("wallsr.png", fade.Sheets[0].Sheet);
        Assert.Equal("wallsi.png", fade.Sheets[1].Sheet);
        Assert.Equal(10, fade.Environment.Tables.Count);
        var materials = fade.Sheets.SelectMany(static sheet => sheet.All).ToList();
        Assert.Equal(10, materials.Count);
        Assert.Equal(materials.Select(static material => material.Image.Sha256).Distinct(StringComparer.Ordinal)
            .Count(), fade.Environment.Images.Count);
        Assert.StartsWith(TravelsSceneFade.IdPrefix, fade.Id, StringComparison.Ordinal);
        var digits = fade.Id[TravelsSceneFade.IdPrefix.Length..];
        Assert.Equal(16, digits.Length);
        Assert.All(digits, static digit => Assert.True(char.IsAsciiHexDigitLower(digit) || char.IsAsciiDigit(digit)));
        Assert.Equal(fade.Id, fade.Environment.Id);
        Assert.Equal(fade.Id, TravelsSceneFade.Build(pictures, arts, cards, token).Id);
        Assert.Equal("fog", Assert.Single(fade.Environment.States).Id);
        Assert.Equal(Matrix4x4.Identity, fade.Environment.EngineFromWorld);
        Assert.All(materials, material => Assert.Equal(fade.Id, material.Program.Environment));
        Assert.StartsWith("fade/wallsr.png/", fade.Sheets[0].WallFace!.TableId, StringComparison.Ordinal);
        Assert.StartsWith("fade/wallsi.png/", fade.Sheets[1].WallFace!.TableId, StringComparison.Ordinal);

        var recolored = TravelsSceneTestPictures.Dawnstar(named: false,
            change: static (name, x, y) => Recolor(name, x, y));
        TravelsSceneArt[] recoloredArts = [TravelsSceneArt.Cut(recolored, 1), TravelsSceneArt.Cut(recolored, 2)];
        Assert.NotEqual(fade.Id, TravelsSceneFade.Build(recolored, recoloredArts, cards, token).Id);
    }

    /// <summary>
    ///     The lit document of Dawnstar map 2 validates against its environment (Shared's palette light validation,
    ///     contents read): ten images and materials, the faded five (5 to 9) programmed and the plain five not; nine
    ///     nodes, node 0's children the plain group 4 and the faded group 5, node 4's [1, 2, 3], node 5's [6, 7, 8] on
    ///     meshes 3 to 5; mesh 3 binds the faded walls, closing faces and gates to materials 5, 6 and 9; eight layer
    ///     sets, the terrain [2, 7], the ceilings [3, 8], <c>travels.fog.plain</c> [4] and <c>travels.fog.faded</c> [5],
    ///     each default on in its own group; the payload's fog names the environment, the stops and the levels. Controls
    ///     that must fail: validating with no environment, and the unlit document's six layer sets.
    /// </summary>
    [Fact]
    public void TheLitDocument_Validates()
    {
        var (plain, lit, fade) = PlainAndLit();

        Assert.Equal(10, lit.Images.Count);
        Assert.Equal(10, lit.Materials.Count);
        for (var index = 0; index < 10; index++)
        {
            Assert.Equal(index >= 5, lit.Materials[index].Source?.PaletteLight is not null);
        }

        Assert.Equal(9, lit.Nodes.Count);
        Assert.Equal(PlainAndFadedGroups, lit.Nodes[0].Children);
        Assert.Equal(PlainLeaves, lit.Nodes[4].Children);
        Assert.Equal(FadedLeaves, lit.Nodes[5].Children);
        Assert.Equal(3, lit.Nodes[6].MeshIndex);
        Assert.Equal(4, lit.Nodes[7].MeshIndex);
        Assert.Equal(5, lit.Nodes[8].MeshIndex);
        Assert.Equal(6, lit.Meshes.Count);
        Assert.Equal(FadedWallMaterials, lit.Meshes[3].Primitives.Select(static primitive => primitive.MaterialIndex));
        Assert.Equal(8, lit.LayerSets.Count);
        Assert.Equal(TerrainMembers, lit.LayerSets[4].Members);
        Assert.Equal(CeilingMembers, lit.LayerSets[5].Members);
        AssertFogSet(lit.LayerSets[6], "travels.fog.plain", PlainGroupMember);
        AssertFogSet(lit.LayerSets[7], "travels.fog.faded", FadedGroupMember);

        var payload = JsonNode.Parse(Assert.Single(lit.NativeStates).PayloadJson);
        Assert.NotNull(payload);
        var fog = payload["fog"]!;
        Assert.Equal("bmt.travels.distance-fade/2", fog["rule"]!.GetValue<string>());
        Assert.Equal(fade.Id, fog["environment"]!.GetValue<string>());
        Assert.Equal(534.6206, fog["stops"]![2]!.GetValue<double>(), 1e-3);
        Assert.Equal(1069.2411, fog["stops"]![3]!.GetValue<double>(), 1e-3);
        Assert.Equal(72, fog["widths"]![2]!.GetValue<int>());
        Assert.Equal(36, fog["widths"]![3]!.GetValue<int>());
        Assert.Equal(0.8, fog["levels"]![1]!.GetValue<double>(), 1e-12);
        Assert.Equal(0.5, fog["wallFacePicture"]!.GetValue<double>(), 1e-12);
        Assert.Equal(269, fog["rows"]!.GetValue<int>());

        ScenePaletteLightValidation.Validate(lit, id => id == fade.Id ? fade.Environment : null);
        Assert.Throws<InvalidDataException>(() => ScenePaletteLightValidation.Validate(lit, static _ => null));
        Assert.Equal(6, plain.LayerSets.Count);
        Assert.Equal(5, plain.Materials.Count);
    }

    /// <summary>
    ///     The fog diagnostic of Dawnstar map 2 (the dungeon sheet, levels 0.8 and 0.5, P 0.5), pinned whole
    ///     (<see cref="FogDiagnostic" />): rule /2, the four widths and the four depths the camera's lens gives them
    ///     (267, 356, 535 and 1069 units, 7.4 cells), that walls show past the game's four cells, dark where it shows
    ///     darkness, and the wall picture drawn at 2 times its colors to the near stop. Catches a text left on rule
    ///     /1's stops (288, 432, 576, 720) or on a count of cells, and a stop printed unrounded.
    /// </summary>
    [Fact]
    public void TheFogDiagnostic_StatesTheFadeBySizeOnScreen()
    {
        var (_, lit, _) = PlainAndLit();

        Assert.Equal(FogDiagnostic, FogText(lit));
    }

    /// <summary>
    ///     The plain copy is today's document: images and materials 0 to 4 keep their names, payload bytes, alpha
    ///     modes and bindings, nodes 1 to 3 their names and meshes, meshes 0 to 2 their primitives, vertices, indices
    ///     and materials; the faded images are legacy palettized PNGs named "&lt;plain name&gt; (fog)". Control that
    ///     must fail: a faded copy that replaced the plain images (image 0's payload would be the palettized PNG).
    /// </summary>
    [Fact]
    public void PlainCopy_IsTodaysDocument()
    {
        var (plain, lit, _) = PlainAndLit();

        for (var index = 0; index < 5; index++)
        {
            Assert.Equal(plain.Images[index].Name, lit.Images[index].Name);
            Assert.Equal(PayloadOf(plain, index), PayloadOf(lit, index));
            Assert.Equal(plain.Materials[index].Name, lit.Materials[index].Name);
            Assert.Equal(plain.Materials[index].AlphaMode, lit.Materials[index].AlphaMode);
            Assert.Equal(plain.Materials[index].Texture, lit.Materials[index].Texture);
            Assert.Equal(plain.Images[index].Name + " (fog)", lit.Images[index + 5].Name);
            Assert.Null(lit.Images[index + 5].Source);
            Assert.NotEqual(PayloadOf(lit, index), lit.Images[index + 5].LegacyContent.ToArray());
        }

        for (var node = 1; node <= 3; node++)
        {
            Assert.Equal(plain.Nodes[node].Name, lit.Nodes[node].Name);
            Assert.Equal(plain.Nodes[node].MeshIndex, lit.Nodes[node].MeshIndex);
        }

        for (var mesh = 0; mesh < 3; mesh++)
        {
            var expected = plain.Meshes[mesh].Primitives;
            var actual = lit.Meshes[mesh].Primitives;
            Assert.Equal(expected.Count, actual.Count);
            for (var index = 0; index < expected.Count; index++)
            {
                Assert.Equal(expected[index].Name, actual[index].Name);
                Assert.Equal(expected[index].MaterialIndex, actual[index].MaterialIndex);
                Assert.True(expected[index].Vertices.SequenceEqual(actual[index].Vertices));
                Assert.True(expected[index].Indices.SequenceEqual(actual[index].Indices));
            }
        }
    }

    /// <summary>
    ///     With two cards (a keyed bandit picture and an unkeyed chest picture of three colors each), every faded
    ///     material binds its own surface: materials 7 to 13 carry, in order, the wall face's, closing face's, floor's,
    ///     ceiling's, gate's, bandit's and chest's image digest and table id; the cards' rows are Instance rows (they
    ///     stand on billboard nodes) and every other row a Pixel row; the cards sample through sampler 1, every other
    ///     faded material through sampler 0; each table holds its picture's codes over P = 0.5 for the wall face and
    ///     P = 1 for every other surface (ruling 4: its table id ends in the digest of those codes). Controls that must
    ///     fail: the closing face bound to the wall face's table (their image digests and their P differ), any surface
    ///     but the wall face built with the wall face's P (the floor would show twice its colors), a card with a Pixel
    ///     row, a card on sampler 0.
    /// </summary>
    [Fact]
    public void TheFadedMaterials_AreBoundToTheirOwnSurfaces()
    {
        var (pictures, art) = Plain();
        var bandit = Few("ban_male_mid.png", 6, 8, true, 30);
        var chest = Few("chestmidclosed.png", 5, 4, false, 31);
        TravelsPicture[] cardPictures = [bandit, chest];
        var fade = Fade(pictures, art, cardPictures);
        var sheet = fade.Sheet(art);
        var lit = TravelsSceneDocuments.Build(Inputs(art, sheet, Cards(bandit, chest)),
            TestContext.Current.CancellationToken);

        TravelsSceneFadeMaterial?[] expected =
        [
            sheet.WallFace, sheet.Closing, sheet.Floor, sheet.Ceiling, sheet.Gate, sheet.Card("ban_male_mid.png"),
            sheet.Card("chestmidclosed.png")
        ];
        Assert.Equal(14, lit.Materials.Count);
        for (var index = 0; index < expected.Length; index++)
        {
            var part = expected[index];
            Assert.NotNull(part);
            var material = lit.Materials[7 + index];
            var program = material.Source?.PaletteLight;
            Assert.NotNull(program);
            Assert.Equal(part.Image.Sha256, program.BaseImageDigest);
            Assert.Equal(part.TableId, program.RowTable);
            var picture = index == 0 ? sheet.Shade.WallFacePicture : 1;
            Assert.Equal(TableIdOf(part, sheet.Shade, picture), part.TableId);
            if (index > 0)
            {
                Assert.NotEqual(TableIdOf(part, sheet.Shade, sheet.Shade.WallFacePicture), part.TableId);
            }

            var card = index >= 5;
            Assert.Equal(card ? ScenePaletteLightEvaluation.Instance : ScenePaletteLightEvaluation.Pixel,
                program.Row.Evaluation);
            Assert.Equal(card ? TravelsSceneCards.SamplerIndex : 0, material.Texture?.SamplerIndex);
        }

        Assert.NotEqual(sheet.WallFace!.TableId, sheet.Closing!.TableId);
        Assert.Equal(0, sheet.Card("ban_male_mid.png")!.Image.TransparentIndex);
        Assert.Null(sheet.Card("chestmidclosed.png")!.Image.TransparentIndex);
        Assert.Throws<KeyNotFoundException>(() => sheet.Card("never offered.png"));
        ScenePaletteLightValidation.Validate(lit, id => id == fade.Id ? fade.Environment : null);
    }

    /// <summary>
    ///     The world view's lowering of the lit document: with <c>travels.fog.plain</c> hidden the plain leaves 1 to 3
    ///     are suppressed and the faded 6 to 8 drawn; with <c>travels.fog.faded</c> hidden the reverse; with the plain
    ///     copy and <c>scene.terrain</c> hidden the faded floor 7 is suppressed too and the faded ceiling 8 drawn; with
    ///     the faded copy and <c>scene.ceilings</c> hidden the plain ceiling 3 is suppressed and the plain floor 2 drawn.
    ///     Control that must fail: <c>scene.terrain</c> alone suppresses both floors, so a floor copy left out of the
    ///     terrain set would stay drawn.
    /// </summary>
    [Fact]
    public void LayerSwitches_TurnBothCopiesOff()
    {
        var (_, lit, _) = PlainAndLit();

        AssertLowered(lit, HidePlain, FadedLeaves, PlainLeaves);
        AssertLowered(lit, FadedOnly, PlainLeaves, FadedLeaves);
        AssertLowered(lit, HidePlainAndTerrain, FadedWallsAndCeiling, TerrainMembers);
        AssertLowered(lit, HideFadedAndCeilings, PlainWallsAndFloor, CeilingMembers);
        AssertLowered(lit, HideTerrain, NoFloors, TerrainMembers);
    }

    /// <summary>
    ///     The sets to hide: a list naming a fog set loses both and gains the one the choice hides; a list naming
    ///     neither is returned as it is. Control that must fail: a choice that is ignored keeps
    ///     <c>travels.fog.plain</c> for the fog turned off.
    /// </summary>
    [Fact]
    public void HiddenSets_SwapThePlainForTheFaded()
    {
        Assert.Equal(EditorAndFaded, TravelsSceneFog.HiddenSets(EditorAndPlain, false));
        Assert.Equal(EditorAndPlain, TravelsSceneFog.HiddenSets(EditorAndPlain, true));
        Assert.Same(EditorOnly, TravelsSceneFog.HiddenSets(EditorOnly, false));
        Assert.Equal(FadedOnly, TravelsSceneFog.HiddenSets(BothFogSets, false));
        Assert.Equal("travels.fog.faded", TravelsSceneFog.ShownSet(true));
        Assert.Equal("travels.fog.plain", TravelsSceneFog.HiddenSet(true));
        Assert.DoesNotContain("travels.fog.plain", TravelsSceneFog.HiddenSets(EditorAndPlain, false));
    }

    /// <summary>
    ///     A card picture of 300 colors (20 x 15, every pixel its own) does not palettize: the fade builds, the card's
    ///     faded material is null and the sheet lists it as unfaded; in the lit document the faded card node's mesh
    ///     binds the card's plain material 5, no "(fog)" image of it exists, the fog diagnostic ends naming it, and the
    ///     document validates. Forty such pictures with 56-character names keep the diagnostic within Shared's 2,048
    ///     characters, the rest counted and every name in the payload. Controls that must fail: the same picture with
    ///     200 colors is faded; an implementation that throws for the 300-color card.
    /// </summary>
    [Fact]
    public void APictureThatDoesNotPalettize_StaysPlainInTheFadedCopy()
    {
        var (pictures, art) = Plain();
        var many = Many("ban_male_mid.png", 20, 15);
        TravelsPicture[] cardPictures = [many];
        var fade = Fade(pictures, art, cardPictures);
        var sheet = fade.Sheet(art);
        Assert.Null(sheet.Card("ban_male_mid.png"));
        Assert.Equal("ban_male_mid.png", Assert.Single(sheet.Unfaded));

        var lit = TravelsSceneDocuments.Build(Inputs(art, sheet, Cards(many, null)),
            TestContext.Current.CancellationToken);
        Assert.Equal(11, lit.Materials.Count);
        Assert.Equal(3, lit.Nodes[4].MeshIndex);
        Assert.Equal(7, lit.Nodes[10].MeshIndex);
        Assert.Equal(5, Assert.Single(lit.Meshes[3].Primitives).MaterialIndex);
        Assert.Equal(5, Assert.Single(lit.Meshes[7].Primitives).MaterialIndex);
        Assert.DoesNotContain(lit.Images, static image => image.Name == "card ban_male_mid.png (fog)");
        Assert.EndsWith("Not faded (more colors than a palette holds): ban_male_mid.png.", FogText(lit),
            StringComparison.Ordinal);
        ScenePaletteLightValidation.Validate(lit, id => id == fade.Id ? fade.Environment : null);

        TravelsPicture[] fewer = [Many("ban_male_mid.png", 20, 10)];
        var faded = Fade(pictures, art, fewer).Sheet(art);
        Assert.NotNull(faded.Card("ban_male_mid.png"));
        Assert.Empty(faded.Unfaded);

        var longNames = new TravelsPicture[40];
        for (var index = 0; index < longNames.Length; index++)
        {
            longNames[index] = Many(string.Create(CultureInfo.InvariantCulture,
                $"{new string('n', 50)}{index:D2}.png"), 20, 15);
        }

        var crowded = Fade(pictures, art, longNames).Sheet(art);
        var listed = TravelsSceneDocuments.Build(Inputs(art, crowded, null), TestContext.Current.CancellationToken);
        var text = FogText(listed);
        Assert.True(text.Length <= 2048, "the fog diagnostic holds " + text.Length + " characters");
        Assert.EndsWith("more (the payload's fog.unfaded lists every one).", text, StringComparison.Ordinal);
        var payload = JsonNode.Parse(Assert.Single(listed.NativeStates).PayloadJson);
        Assert.Equal(40, payload!["fog"]!["unfaded"]!.AsArray().Count);
    }

    /// <summary>
    ///     239 one-pixel card pictures of distinct colors under one sheet give 5 + 239 = 244 tables of 137,728 bytes
    ///     (269 rows of 512), 33,605,632 bytes, over Shared's 33,554,432: the fade is refused with its numbers, and a
    ///     document given the refusal states it in the fog diagnostic and declares no fog set. Control that must fail:
    ///     238 pictures (243 tables, 33,467,904 bytes) build.
    /// </summary>
    [Fact]
    public void TooManyTables_RefuseTheFadeNotTheScene()
    {
        var (pictures, art) = Plain();

        var refused = Assert.Throws<NotSupportedException>(() => Fade(pictures, art, OnePixelCards(239)));
        Assert.Equal("The fog's 244 tables of 33605632 bytes exceed one palette light environment's bounds (4096 " +
                     "tables, 33554432 bytes); the scene is drawn without its fog.", refused.Message);
        Assert.Equal(243, Fade(pictures, art, OnePixelCards(238)).Environment.Tables.Count);

        var unlit = TravelsSceneDocuments.Build(Inputs(art, null, null) with { FadeRefusal = refused.Message },
            TestContext.Current.CancellationToken);
        Assert.Equal("Fog, DERIVED (bmt.travels.distance-fade/2), not drawn: " + refused.Message, FogText(unlit));
        Assert.Equal(6, unlit.LayerSets.Count);
    }

    /// <summary>The plain synthetic Dawnstar pictures and their map 2 art.</summary>
    private static (TravelsViewPictures Pictures, TravelsSceneArt Art) Plain()
    {
        var pictures = TravelsSceneTestPictures.Dawnstar(named: false);
        return (pictures, TravelsSceneArt.Cut(pictures, 2));
    }

    /// <summary>The fade of one art with its card pictures.</summary>
    private static TravelsSceneFade Fade(TravelsViewPictures pictures, TravelsSceneArt art,
        IReadOnlyList<TravelsPicture> cards)
    {
        return TravelsSceneFade.Build(pictures, [art], [cards], TestContext.Current.CancellationToken);
    }

    /// <summary>The plain and the lit document of fixture G as Dawnstar map 2, and the fade.</summary>
    private static (ModelDocument Plain, ModelDocument Lit, TravelsSceneFade Fade) PlainAndLit()
    {
        var (pictures, art) = Plain();
        var fade = Fade(pictures, art, NoCards);
        var token = TestContext.Current.CancellationToken;
        return (TravelsSceneDocuments.Build(Inputs(art, null, null), token),
            TravelsSceneDocuments.Build(Inputs(art, fade.Sheet(art), null), token), fade);
    }

    /// <summary>Fixture G as Dawnstar map 2 with an art, a fade and a card set.</summary>
    private static TravelsSceneInputs Inputs(TravelsSceneArt art, TravelsSceneFadeSheet? fade,
        TravelsSceneCardSet? cards)
    {
        return new TravelsSceneInputs(TravelsViewGame.Dawnstar, 2, "Dungeon 2",
            TravelsSceneGeometryTests.FixtureGrid(), new TravelsInteriorProvenance("test-rule", 16000, 1234, 20, null),
            new TravelsDungeonLink(2, 3, 0, 1, 0, 1, 3), TravelsSceneGeometryTests.FixtureOutside().Read, art)
        {
            Cards = cards,
            Fade = fade
        };
    }

    /// <summary>The bandit's card and, when given, the chest's, as a new game places them in map 2.</summary>
    private static TravelsSceneCardSet Cards(TravelsPicture bandit, TravelsPicture? chest)
    {
        var pictures = new List<TravelsPicture> { bandit };
        var chests = ImmutableArray<TravelsChestRecord>.Empty;
        if (chest is not null)
        {
            pictures.Add(chest);
            chests = [Chest];
        }

        var objects = new TravelsMapObjects(2, TravelsObjectState.NewGame, [Bandit], chests, [], null,
            new TravelsObjectProvenance("dawnstar.objects.1", 58, 5, null));
        return TravelsSceneCards.For(objects, TravelsObjectArt.Dawnstar, new TravelsObjectPictures(pictures),
            NoneUnread);
    }

    /// <summary>
    ///     A picture of three colors, (40 + 50 k, tag, 10 k) with k = (u + v) mod 3, its pixel (0, 0) transparent when
    ///     keyed.
    /// </summary>
    private static TravelsPicture Few(string name, int width, int height, bool keyed, byte tag)
    {
        var rgba = new byte[4 * width * height];
        for (var v = 0; v < height; v++)
        {
            for (var u = 0; u < width; u++)
            {
                if (keyed && u == 0 && v == 0)
                {
                    continue;
                }

                var at = 4 * (v * width + u);
                var k = (u + v) % 3;
                rgba[at] = (byte)(40 + 50 * k);
                rgba[at + 1] = tag;
                rgba[at + 2] = (byte)(10 * k);
                rgba[at + 3] = 255;
            }
        }

        return new TravelsPicture(name, width, height, rgba);
    }

    /// <summary>A picture whose every pixel is its own color: (x, y, 7, 255).</summary>
    private static TravelsPicture Many(string name, int width, int height)
    {
        var rgba = new byte[4 * width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var at = 4 * (y * width + x);
                rgba[at] = (byte)x;
                rgba[at + 1] = (byte)y;
                rgba[at + 2] = 7;
                rgba[at + 3] = 255;
            }
        }

        return new TravelsPicture(name, width, height, rgba);
    }

    /// <summary>One-pixel pictures of the colors (k mod 256, k / 256, 9), k from 0.</summary>
    private static TravelsPicture[] OnePixelCards(int count)
    {
        var cards = new TravelsPicture[count];
        for (var k = 0; k < count; k++)
        {
            byte[] pixel = [(byte)(k % 256), (byte)(k / 256), 9, 255];
            cards[k] = new TravelsPicture(string.Create(CultureInfo.InvariantCulture, $"card{k:D3}.png"), 1, 1,
                pixel);
        }

        return cards;
    }

    /// <summary>RGBA of a row of distinct colors (k, 0, 0), a transparent pixel after them when keyed.</summary>
    private static byte[] Colors(int count, bool keyed)
    {
        var pixels = count + (keyed ? 1 : 0);
        var rgba = new byte[4 * pixels];
        for (var k = 0; k < count; k++)
        {
            rgba[4 * k] = (byte)(k % 256);
            rgba[4 * k + 1] = (byte)(k / 256);
            rgba[4 * k + 3] = 255;
        }

        return rgba;
    }

    /// <summary>A pixel of wallsi.png's piece 2 recolored (100, 48, 48) where it is opaque, else the pattern's.</summary>
    private static (byte, byte, byte, byte)? Recolor(string name, int x, int y)
    {
        if (name == "wallsi.png" && x is >= 36 and <= 71 && y is >= 20 and <= 110)
        {
            return (100, 48, 48, 255);
        }

        return null;
    }

    private static ScenePaletteLightPoint Point(Vector3 position, float depth)
    {
        return new ScenePaletteLightPoint(position, depth, Vector3.Zero);
    }

    /// <summary>
    ///     The table id a faded surface takes when its codes are built over P: the sheet, 16 hex of the image digest and
    ///     16 hex of the codes' SHA-256.
    /// </summary>
    private static string TableIdOf(TravelsSceneFadeMaterial part, TravelsSceneShade shade, double picture)
    {
        var codes = TravelsSceneFadeTable.Codes(part.Image.Palette, part.Image.TransparentIndex, shade, picture);
        return "fade/" + shade.Sheet + "/" + part.Image.Sha256[..16] + "/" +
               Convert.ToHexStringLower(SHA256.HashData(codes))[..16];
    }

    private static int CodeAt(byte[] table, int row, int column)
    {
        return BinaryPrimitives.ReadUInt16LittleEndian(table.AsSpan((row * 256 + column) * 2));
    }

    /// <summary>A code as Shared's X555 output shows it: each field widened (v &lt;&lt; 3) | (v &gt;&gt; 2).</summary>
    private static (int R, int G, int B) Shown(int code)
    {
        static int Widen(int field)
        {
            return (field << 3) | (field >> 2);
        }

        return (Widen((code >> 10) & 31), Widen((code >> 5) & 31), Widen(code & 31));
    }

    private static byte[] PayloadOf(ModelDocument document, int image)
    {
        var payload = document.Images[image].Source?.Derivation?.Payload;
        Assert.NotNull(payload);
        return payload.CopyContent();
    }

    private static string FogText(ModelDocument document)
    {
        var diagnostic = Assert.Single(document.Diagnostics,
            static candidate => candidate.Code == TravelsSceneFog.Diagnostic);
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static void AssertFogSet(SceneLayerSet set, string id, int[] members)
    {
        Assert.Equal(id, set.Id);
        Assert.Equal(members, set.Members);
        Assert.Equal(id, set.ExclusiveGroup);
        Assert.True(set.DefaultOn);
    }

    /// <summary>Lowers the lit document with sets hidden and checks which leaves are drawn and which suppressed.</summary>
    private static void AssertLowered(ModelDocument lit, string[] hidden, int[] drawn, int[] suppressed)
    {
        var lowered = WorldSceneLayerLowering.Lower(lit, null, new HashSet<string>(hidden, StringComparer.Ordinal),
            TestContext.Current.CancellationToken).Document;
        foreach (var node in drawn)
        {
            Assert.True(lowered.Nodes[node].Visible, "node " + node + " is drawn");
            Assert.NotNull(lowered.Nodes[node].MeshIndex);
        }

        foreach (var node in suppressed)
        {
            Assert.False(lowered.Nodes[node].Visible, "node " + node + " is suppressed");
            Assert.Null(lowered.Nodes[node].MeshIndex);
        }
    }
}
