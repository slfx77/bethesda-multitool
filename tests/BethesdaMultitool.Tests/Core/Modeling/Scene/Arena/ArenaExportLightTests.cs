using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     The Arena export light of LIT-EXPORT stage 1 (<see cref="ArenaSceneExport" />) over a synthetic interior: a 16 x 3
///     map holding two solid walls (0x0202, WALL.IMG) at columns 2 and 12 of row 1, a PLAIN.IMG flat with S:2 (MAP1 0x8000)
///     at column 7 row 2, and MHDR start point 0 at (584, 64), read for a conversion and lowered by
///     <see cref="ClassicExportLight" />.
/// </summary>
/// <remarks>
///     <para>
///         The expected values are restated from docs/formats/arena-light-and-walk-20261010.md section 1, not from the
///         production code: native (engine) frame x west, z south, 128 a voxel, voxel (c, r) spanning x 128 c to 128 (c + 1);
///         a document position (X, Y, Z) is engine (128 W - X, -Y, Z) with W = 16; the wall function d = max + min / 4,
///         h = r / 2, v = 0 below h, else 1 + (d - h) / max(1, h / 13), + BB02 8 on the inner side (west face code 1: a
///         light whose x is below the plane), C8E9 13 when no light reaches; the floor function 0 below h, 13 (d - h) / h up
///         to r, the initial 13 beyond; the S:2 flat's light S &lt;&lt; 8 = 512 shrunk to 320 at its voxel center (960,
///         320); the player's light 320 in both passes of an ordinary interior.
///     </para>
///     <para>
///         The synthetic NORMAL.LGT maps index i in row r to i for row 0 and i below 16, else 16 + (i - 16 + 7 r) mod 240;
///         the shared read's table repeats C3C6 0x70 in rows 13 to 15; PAL.COL entry i is (i, 255 - i, i / 2)
///         (<see cref="ArenaSceneTestData.PalCol" />), so 0x70 is (112, 143, 56). WALL.IMG's texels are 70 to 196 and
///         FLOOR.IMG's 1 to 127 (<see cref="ArenaSceneTestData.Wall" />). A baked variant is named
///         <c>&lt;source material&gt; row &lt;row&gt;</c> and its PNG holds the base's indices under the row's colors.
///     </para>
/// </remarks>
public sealed class ArenaExportLightTests
{
    /// <summary>The map's width in voxels.</summary>
    private const int Width = 16;

    /// <summary>The S:2 flat's light, engine (960, 320), radius 320.</summary>
    private static readonly Vector3 FlatLight = new(960, 0, 320);

    /// <summary>PAL.COL's 0x70, the fog color C3C6 with NORMAL.LGT.</summary>
    private static readonly ScenePaletteEntry FogColor = Pal(0x70);

    /// <summary>
    ///     D1 look (b), the level's lights only: no level light reaches either wall (the nearest wall vertex to the flat's
    ///     light, (384, 256), is 576 + 16 = 592 away, past its 320), so every wall triangle bakes at C8E9 13, and every
    ///     WALL.IMG texel (70 to 196) of that variant is the one color 0x70. ⛔ Near miss: a bake that keeps the texture under
    ///     row 12 draws index 70 as 16 + (54 + 84) mod 240 = 154, not 112; the raw texels (row 0) draw it as 70.
    /// </summary>
    [Fact]
    public void LevelLightsOnly_FarWallIsTheFogColor()
    {
        var document = Export(InteriorMap(), Companions(), new ArenaSceneExport(ArenaSceneDungeonLook.LevelLightsOnly));

        var walls = Triangles(document, "WALL.IMG wall light");
        Assert.Equal(16, walls.Count);
        Assert.All(walls, static triangle => Assert.Equal(13, triangle.Row));
        AssertEveryTexel(walls[0].Image, static _ => FogColor);
        Assert.NotEqual(Pal(Lgt(12, 70)), FogColor);
        var row = document.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, row.Code);
        Assert.Contains(ArenaSceneExport.LookLabel(ArenaSceneDungeonLook.LevelLightsOnly), Text(row),
            StringComparison.Ordinal);
        Assert.Contains("0x70", Text(row), StringComparison.Ordinal);

        // Look (b)'s wall and floor programs read the light sets that hold the player's light and the 2,048 eye range,
        // so the row names both as dropped.
        Assert.Contains("eye-attached lights", Text(row), StringComparison.Ordinal);
        Assert.Contains("eye range", Text(row), StringComparison.Ordinal);
    }

    /// <summary>
    ///     D1 look (b): the flat's light brightens the floor near it. A floor triangle whose centroid lies within 150 of
    ///     (960, 320) bakes at row 0 (below h = 160: NORMAL.LGT's row 0, every FLOOR.IMG texel its own PAL.COL color), one
    ///     past 330 at the floor function's initial 13 (the one color 0x70). ⛔ Near miss: a bake that drops the level light
    ///     with the player's (both as eye-attached) draws the whole floor at 13, so no row 0 variant exists.
    /// </summary>
    [Fact]
    public void LevelLight_BrightensTheFloorNearIt()
    {
        var document = Export(InteriorMap(), Companions(), new ArenaSceneExport(ArenaSceneDungeonLook.LevelLightsOnly));

        var floors = Triangles(document, "FLOOR.IMG floor light").Where(static triangle =>
            Math.Abs(triangle.Centroid.Y) < 1).ToList();
        var near = floors.Where(static triangle => Octagonal(triangle.Centroid, FlatLight) < 150).ToList();
        var far = floors.Where(static triangle => Octagonal(triangle.Centroid, FlatLight) > 330).ToList();
        Assert.NotEmpty(near);
        Assert.NotEmpty(far);
        Assert.All(near, static triangle => Assert.Equal(0, triangle.Row));
        Assert.All(far, static triangle => Assert.Equal(13, triangle.Row));
        AssertEveryTexel(near[0].Image, static index => Pal(index));
        AssertEveryTexel(far[0].Image, static _ => FogColor);
    }

    /// <summary>
    ///     D1 look (c) moves the player's light to MHDR start point 0, (584, 64): wall A's west face (x 384, code 1, the light
    ///     on its outer side) is lit, 200 + 64 / 4 = 216 from its north end (row 1 + 56 / 12 = 5) and 200 + 192 / 4 = 248
    ///     from its south end (row 1 + 88 / 12 = 8), split exactly along the rows between by the Perspective export row, so
    ///     its pieces take rows 5, 6 and 7 (and at most 8); under look (b) the same face is 13. Wall B, 952 and more from the
    ///     start and 576 and more from the flat, is 13 under both: the control showing the lantern reaches nothing beyond its
    ///     320. ⛔ Near miss: the world view's ScreenLinear row, which the static bake keeps at each triangle's centroid, gives
    ///     the face's two triangles at most two rows, never 5, 6 and 7.
    /// </summary>
    [Fact]
    public void LanternAtStart_LightsTheWallWithin320_AndNothingBeyond()
    {
        var frozen = Export(InteriorMap(), Companions(), new ArenaSceneExport(ArenaSceneDungeonLook.LanternAtStart));
        var levelOnly = Export(InteriorMap(), Companions(), new ArenaSceneExport(ArenaSceneDungeonLook.LevelLightsOnly));

        var frozenWest = WestFaceRows(frozen);
        Assert.Superset(new HashSet<int> { 5, 6, 7 }, frozenWest.ToHashSet());
        Assert.All(frozenWest, static row => Assert.InRange(row, 5, 8));
        Assert.All(WestFaceRows(levelOnly), static row => Assert.Equal(13, row));
        Assert.All(WallB(frozen), static triangle => Assert.Equal(13, triangle.Row));
        Assert.All(WallB(levelOnly), static triangle => Assert.Equal(13, triangle.Row));
        Assert.Contains("MHDR start point 0 (x 584, z 64)", Text(frozen.Diagnostics[0]), StringComparison.Ordinal);
        Assert.Contains(ArenaSceneExport.LookLabel(ArenaSceneDungeonLook.LanternAtStart), Text(frozen.Diagnostics[0]),
            StringComparison.Ordinal);

        static List<int> WestFaceRows(ModelDocument document)
        {
            var rows = Triangles(document, "WALL.IMG wall light")
                .Where(static triangle => Math.Abs(triangle.Centroid.X - 384) < 0.01f)
                .Select(static triangle => triangle.Row).ToList();
            Assert.NotEmpty(rows);
            return rows;
        }

        static List<BakedTriangle> WallB(ModelDocument document)
        {
            var triangles = Triangles(document, "WALL.IMG wall light")
                .Where(static triangle => triangle.Centroid.X > 1500).ToList();
            Assert.NotEmpty(triangles);
            return triangles;
        }
    }

    /// <summary>
    ///     D1 look (c) falls back to (b) off the starting level: a two-level map (both levels the interior's walls and
    ///     flat, MHDR +18 = 0, start point 0 at (584, 64)) read at level 1 alone draws every wall at (b)'s 13, where the
    ///     lantern at the start point would give wall A's west face rows 5 to 8, and its row says why; the same map read at
    ///     level 0 alone is the control, lit by the lantern at the start point. A header whose start slots hold nothing
    ///     still names start point 0 as (0, 0): a parsed MIF always holds four start points
    ///     (<c>ArenaMifFile.StartPointCount</c>, unused slots (0, 0)) and ACD.EXE copies slot 0 untested, so the row names
    ///     that point. ⛔ Near miss: a start rule without the level check freezes the lantern at (584, 64) on level 1 too.
    /// </summary>
    [Fact]
    public void LanternAtStart_FallsBackToLevelLightsOffTheStartingLevel()
    {
        var map = new ArenaSceneTestData.Map(Width, 3) { StartingLevel = 0 };
        map.StartPoints.Add((584, 64));
        for (var level = 0; level < 2; level++)
        {
            map.AddLevel().SetMap1Voxel(2, 1, 0x0202).SetMap1Voxel(12, 1, 0x0202).SetMap1Voxel(7, 2, 0x8000);
        }

        var bytes = map.Build();
        var second = Export(bytes, Companions(), new ArenaSceneExport(ArenaSceneDungeonLook.LanternAtStart), 1);
        var first = Export(bytes, Companions(), new ArenaSceneExport(ArenaSceneDungeonLook.LanternAtStart), 0);

        var secondWalls = Triangles(second, "WALL.IMG wall light");
        Assert.NotEmpty(secondWalls);
        Assert.All(secondWalls, static triangle => Assert.Equal(13, triangle.Row));
        var secondText = Text(second.Diagnostics[0]);
        Assert.Equal(ClassicExportLight.BakedCode, second.Diagnostics[0].Code);
        Assert.Contains("level 1 is not the map's starting level 0, so " +
                        ArenaSceneExport.LookLabel(ArenaSceneDungeonLook.LevelLightsOnly), secondText,
            StringComparison.Ordinal);
        Assert.DoesNotContain("MHDR start point 0", secondText, StringComparison.Ordinal);
        Assert.Contains(Triangles(first, "WALL.IMG wall light"), static triangle => triangle.Row is >= 5 and <= 8);
        Assert.Contains("MHDR start point 0 (x 584, z 64)", Text(first.Diagnostics[0]), StringComparison.Ordinal);

        var unset = new ArenaSceneTestData.Map(Width, 3);
        unset.AddLevel().SetMap1Voxel(2, 1, 0x0202).SetMap1Voxel(12, 1, 0x0202).SetMap1Voxel(7, 2, 0x8000);
        var corner = Export(unset.Build(), Companions(), new ArenaSceneExport(ArenaSceneDungeonLook.LanternAtStart));
        Assert.Contains("MHDR start point 0 (x 0, z 0)", Text(corner.Diagnostics[0]), StringComparison.Ordinal);
    }

    /// <summary>
    ///     D1 look (a): the row the player's light gives at distance 0 is 0 for every shaded group, as Shared's evaluator
    ///     computes it with the world view's own programs (the eye 8 north of wall A's north face, on its outer side, and on
    ///     the floor itself), and the export draws every wall, floor and flat at that row: every WALL.IMG texel its own
    ///     PAL.COL color, every triangle exact. A light whose half radius is 0 gives the first step (1) on a wall and the
    ///     initial 13 on a floor. ⛔ Near miss: look (b), which draws the same walls at 13
    ///     (<see cref="LevelLightsOnly_FarWallIsTheFogColor" />); a lantern row read on the inner side gives 0 + 8 = 8.
    /// </summary>
    [Fact]
    public void NearPlayer_DrawsEveryFaceAtTheLanternsRowAtDistanceZero()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var worldView = Read(InteriorMap(), Companions(), new ArenaSceneLightRequest(published.Add, null, null),
            ModelReadPurpose.Preview).Document;
        var evaluator = new ScenePaletteLightEvaluator(Assert.Single(published));
        var interior = ArenaSceneLightMoment.Interior(false);
        Assert.Equal(0, Row(evaluator, Program(worldView, "WALL.IMG wall light"), new Vector3(256, 0, 128),
            new Vector3(256, 0, 120), 0, 128));
        Assert.Equal(8, Row(evaluator, Program(worldView, "WALL.IMG wall light"), new Vector3(256, 0, 128),
            new Vector3(256, 0, 136), 0, 128));
        Assert.Equal(0, Row(evaluator, Program(worldView, "FLOOR.IMG floor light"), new Vector3(600, 0, 200),
            new Vector3(600, 0, 200), -1, 0));
        Assert.Equal(0L, ArenaScenePaletteLight.LanternRow(ArenaSceneLightGroup.Wall, interior));
        Assert.Equal(0L, ArenaScenePaletteLight.LanternRow(ArenaSceneLightGroup.Floor, interior));
        Assert.Equal(0L,
            ArenaScenePaletteLight.LanternRow(ArenaSceneLightGroup.Wall, ArenaSceneLightMoment.Interior(true)));
        var degenerate = interior with { WallPlayerRadius = 1, FloorPlayerRadius = 1 };
        Assert.Equal(1L, ArenaScenePaletteLight.LanternRow(ArenaSceneLightGroup.Wall, degenerate));
        Assert.Equal(13L, ArenaScenePaletteLight.LanternRow(ArenaSceneLightGroup.Floor, degenerate));

        var document = Export(InteriorMap(), Companions(), new ArenaSceneExport(ArenaSceneDungeonLook.NearPlayer));

        var walls = Triangles(document, "WALL.IMG wall light");
        Assert.Equal(16, walls.Count);
        Assert.All(walls, static triangle => Assert.Equal(0, triangle.Row));
        AssertEveryTexel(walls[0].Image, static index => Pal(index));
        var floors = Triangles(document, "FLOOR.IMG floor light");
        Assert.NotEmpty(floors);
        Assert.All(floors, static triangle => Assert.Equal(0, triangle.Row));
        var flats = Triangles(document, "PLAIN.IMG light");
        Assert.NotEmpty(flats);
        Assert.All(flats, static triangle => Assert.Equal(0, triangle.Row));
        var row = document.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, row.Severity);
        Assert.Contains("Outcome Exact", Text(row), StringComparison.Ordinal);
        Assert.Contains(ArenaSceneExport.LookLabel(ArenaSceneDungeonLook.NearPlayer), Text(row), StringComparison.Ordinal);

        // Look (a)'s programs read no light set, so the row drops nothing (never "eye-attached lights", which its own
        // description contradicts); the world view's drawn note is gone and its native row is marked as the read's.
        Assert.Contains("Dropped: nothing.", Text(row), StringComparison.Ordinal);
        Assert.DoesNotContain(document.Diagnostics,
            static diagnostic => diagnostic.Code == ArenaScenePaletteLight.DiagnosticCode);
        Assert.Contains(worldView.Diagnostics,
            static diagnostic => diagnostic.Code == ArenaScenePaletteLight.DiagnosticCode);
        var native = document.NativeStates.Where(static state => state.Kind == ArenaScenePaletteLight.RowKind).ToList();
        Assert.NotEmpty(native);
        Assert.All(native, static state => Assert.Contains("\"export\"", state.PayloadJson, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The export programs come from the world view's builder: with its defaults the builder makes the world view's
    ///     program (ScreenLinear walls, no clamp), with the export's choices Perspective walls, and in look (a) one Constant
    ///     row 0 through the group's own table for walls, pit walls, floors and flats, while the water's row and the raw
    ///     groups stay as they are; each program reads back as the group it was built for. ⛔ Near miss: a look (a) that
    ///     keeps the flats' Instance row, or sends a flat through the walls' table.
    /// </summary>
    [Fact]
    public void ExportPrograms_AreTheWorldViewBuildersWithTheExportsChoices()
    {
        var digest = new string('a', 64);
        var interior = ArenaSceneLightMoment.Interior(false);
        var worldWall = ArenaScenePaletteLight.Program(ArenaSceneLightGroup.Wall, interior, "e", digest, null);
        Assert.Equal(ScenePaletteLightInterpolation.ScreenLinear, worldWall.Row.Interpolation);
        Assert.Null(worldWall.Row.Maximum);
        var exportWall = ArenaScenePaletteLight.Program(ArenaSceneLightGroup.Wall, interior, "e", digest, null,
            ScenePaletteLightInterpolation.Perspective);
        Assert.Equal(ScenePaletteLightInterpolation.Perspective, exportWall.Row.Interpolation);
        Assert.Equal(ScenePaletteLightEvaluation.Vertex, exportWall.Row.Evaluation);

        foreach (var group in new[]
                 {
                     ArenaSceneLightGroup.Wall, ArenaSceneLightGroup.PitWall, ArenaSceneLightGroup.Floor,
                     ArenaSceneLightGroup.Flat
                 })
        {
            var near = ArenaScenePaletteLight.Program(group, interior, "e", digest, null,
                ScenePaletteLightInterpolation.Perspective, true);
            Assert.Equal(ScenePaletteLightEvaluation.Constant, near.Row.Evaluation);
            Assert.Equal(0L, Assert.Single(near.Row.Base).Value.Literal);
            Assert.Null(near.Row.RawFrom);
            Assert.Equal(group == ArenaSceneLightGroup.Flat
                ? ArenaScenePaletteLight.FlatTableId
                : ArenaScenePaletteLight.LightTableId, near.RowTable);
            Assert.Equal(group,
                ArenaScenePaletteLight.GroupOfProgram(ArenaScenePaletteLight.Program(group, interior, "e", digest, null)));
        }

        var night = interior with { WaterRow = 10 };
        var water = ArenaScenePaletteLight.Program(ArenaSceneLightGroup.Surface, night, "e", digest, null,
            ScenePaletteLightInterpolation.Perspective, true);
        Assert.Equal(10L, Assert.Single(water.Row.Base).Value.Literal);
        Assert.Equal(ArenaSceneLightGroup.Surface, ArenaScenePaletteLight.GroupOfProgram(water));
        var cap = ArenaScenePaletteLight.Program(ArenaSceneLightGroup.Cap, interior, "e", digest, null,
            ScenePaletteLightInterpolation.Perspective, true);
        Assert.Equal(0, cap.Row.RawFrom);
        Assert.Equal(ArenaSceneLightGroup.Cap, ArenaScenePaletteLight.GroupOfProgram(cap));
    }

    /// <summary>
    ///     An exterior that carries its location's moment (a Maps entry; here a clear day) bakes exact and raw: every
    ///     WALL.IMG texel its own PAL.COL color but the moment's palette entry 0x71, black. ⛔ Near miss: PAL.COL's own 0x71,
    ///     (113, 142, 56), which a bake ignoring the moment's palette entries would keep.
    /// </summary>
    [Fact]
    public void ExteriorWithItsMoment_IsRaw_ButForTheSkysEntries()
    {
        var clearDay = new ArenaSceneLightMoment("clear-day", false, false, 0, 0, 2, 320, 320, false, false, null, false,
            new Dictionary<int, ScenePaletteEntry> { [0x71] = new(0, 0, 0, 255) }, "a clear day");

        var document = Export(ExteriorMap(), Companions(),
            new ArenaSceneExport(ArenaSceneDungeonLook.NearPlayer, clearDay));

        var walls = Triangles(document, "WALL.IMG wall light");
        Assert.NotEmpty(walls);
        Assert.All(walls, static triangle => Assert.Equal(0, triangle.Row));
        AssertEveryTexel(walls[0].Image,
            static index => index == 0x71 ? new ScenePaletteEntry(0, 0, 0, 255) : Pal(index));
        Assert.Contains((byte)0x71, walls[0].Image.Indices.ToArray());
        Assert.NotEqual(new ScenePaletteEntry(0, 0, 0, 255), Pal(0x71));
        var row = document.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, row.Severity);
        Assert.Contains("clear-day", Text(row), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The registered readers follow the export option: <c>bmt.light=game</c> lowers the interior in
    ///     <see cref="ArenaScenePaletteLight.ExportDungeonLook" /> (its light row first, no drawn primitive left on a
    ///     programmed material, every variant sampled Nearest); <c>none</c> and a read without the option are today's read
    ///     (no program, no light row, no palette light row); an exterior map and a wilderness chunk read as files stay raw
    ///     with the not-applied row first, reason "no sky moment for a file without its location". ⛔ Near miss: a reader
    ///     that ignores the option returns programmed materials (the world view's lit read) or none at all, and no light
    ///     row.
    /// </summary>
    [Fact]
    public void RegisteredReaders_FollowTheLightOption()
    {
        var lit = Registered(InteriorMap(), ArenaSceneTestData.MapName, ClassicExportLight.GameValue);
        Assert.Equal(ClassicExportLight.BakedCode, lit.Diagnostics[0].Code);
        Assert.Contains(ArenaSceneExport.LookLabel(ArenaScenePaletteLight.ExportDungeonLook), Text(lit.Diagnostics[0]),
            StringComparison.Ordinal);
        var drawn = Drawn(lit).ToList();
        Assert.Contains(drawn, primitive => lit.Materials[primitive.MaterialIndex!.Value].Name
            .StartsWith("WALL.IMG wall light row ", StringComparison.Ordinal));
        Assert.All(drawn, primitive => Assert.Null(lit.Materials[primitive.MaterialIndex!.Value].Source?.PaletteLight));
        foreach (var triangle in Triangles(lit, "WALL.IMG wall light"))
        {
            Assert.Equal(SceneTextureFilter.Nearest, triangle.Sampler.MagFilter);
            Assert.Equal(SceneTextureFilter.Nearest, triangle.Sampler.MinFilter);
        }

        foreach (var plain in new[]
                 {
                     Registered(InteriorMap(), ArenaSceneTestData.MapName, ClassicExportLight.NoneValue),
                     Registered(InteriorMap(), ArenaSceneTestData.MapName, null)
                 })
        {
            Assert.DoesNotContain(plain.Materials, static material => material.Source?.PaletteLight is not null);
            Assert.DoesNotContain(plain.Diagnostics, static diagnostic => diagnostic.Code is ClassicExportLight.BakedCode
                or ClassicExportLight.NotAppliedCode or ArenaScenePaletteLight.DiagnosticCode);
            Assert.DoesNotContain(plain.NativeStates, static state => state.Kind == ArenaScenePaletteLight.RowKind);
        }

        foreach (var raw in new[]
                 {
                     Registered(ExteriorMap(), ArenaSceneTestData.MapName, ClassicExportLight.GameValue),
                     Registered(ArenaSceneTestData.RawRmd(5), "WILD099.RMD", ClassicExportLight.GameValue)
                 })
        {
            Assert.Equal(ClassicExportLight.NotAppliedCode, raw.Diagnostics[0].Code);
            Assert.Equal(SceneDiagnosticSeverity.Warning, raw.Diagnostics[0].Severity);
            Assert.Contains(ClassicExportLight.NoSkyMomentReason, Text(raw.Diagnostics[0]), StringComparison.Ordinal);
            Assert.DoesNotContain(raw.Materials, static material => material.Source?.PaletteLight is not null);
        }
    }

    /// <summary>One baked triangle: its variant's row, its centroid in the engine frame, its variant image and sampler.</summary>
    /// <param name="Row">The row its variant names.</param>
    /// <param name="Centroid">The centroid, engine (128 W - X, -Y, Z).</param>
    /// <param name="Image">The variant's decoded PNG.</param>
    /// <param name="Sampler">The variant's sampler.</param>
    private sealed record BakedTriangle(int Row, Vector3 Centroid, ScenePaletteIndexImage Image, SceneSampler Sampler);

    /// <summary>Every triangle the nodes draw through a variant of one source material (the level and ceiling at identity).</summary>
    private static List<BakedTriangle> Triangles(ModelDocument document, string sourceMaterial)
    {
        var prefix = sourceMaterial + " row ";
        var triangles = new List<BakedTriangle>();
        foreach (var primitive in Drawn(document))
        {
            var material = document.Materials[primitive.MaterialIndex!.Value];
            if (!material.Name.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            Assert.Null(material.Source);
            var row = int.Parse(material.Name[prefix.Length..], CultureInfo.InvariantCulture);
            var binding = Assert.IsType<SceneTextureBinding>(material.Texture);
            var image = ScenePaletteIndexImage.Decode(document.Images[binding.ImageIndex].LegacyContent);
            for (var corner = 0; corner < primitive.Indices.Count; corner += 3)
            {
                var sum = primitive.Vertices[primitive.Indices[corner]].Position +
                          primitive.Vertices[primitive.Indices[corner + 1]].Position +
                          primitive.Vertices[primitive.Indices[corner + 2]].Position;
                var centroid = sum / 3;
                triangles.Add(new BakedTriangle(row, new Vector3(128f * Width - centroid.X, -centroid.Y, centroid.Z),
                    image, document.Samplers[binding.SamplerIndex]));
            }
        }

        return triangles;
    }

    /// <summary>Every primitive a node draws, once per drawing node.</summary>
    private static IEnumerable<ScenePrimitive> Drawn(ModelDocument document)
    {
        return document.Nodes.Where(static node => node.MeshIndex is not null)
            .SelectMany(node => document.Meshes[node.MeshIndex!.Value].Primitives)
            .Where(static primitive => primitive.MaterialIndex is not null);
    }

    /// <summary>Every texel's color in a variant: its palette entry at each index the image holds.</summary>
    private static void AssertEveryTexel(ScenePaletteIndexImage image, Func<int, ScenePaletteEntry> expected)
    {
        foreach (var index in image.Indices.ToArray().Distinct())
        {
            Assert.Equal(expected(index), image.Palette[index]);
        }
    }

    /// <summary>The octagonal distance on floored engine x and z: max + min / 4.</summary>
    private static long Octagonal(Vector3 point, Vector3 light)
    {
        var dx = Math.Abs((long)Math.Floor(point.X) - (long)light.X);
        var dz = Math.Abs((long)Math.Floor(point.Z) - (long)light.Z);
        return Math.Max(dx, dz) + Math.Min(dx, dz) / 4;
    }

    private static int Row(ScenePaletteLightEvaluator evaluator, ScenePaletteLightProgram program, Vector3 point,
        Vector3 eye, int side, int plane)
    {
        var at = new ScenePaletteLightPoint(point, 0f, eye, (_, component) => component == 0 ? side : plane);
        return (int)evaluator.RowOf(program.Row, evaluator.Light(program.Row, at, 0), at, 0);
    }

    private static ScenePaletteLightProgram Program(ModelDocument document, string material)
    {
        return Assert.Single(document.Materials, candidate => candidate.Name == material).Source!.PaletteLight!;
    }

    private static int Lgt(int row, int index)
    {
        return row == 0 || index < 16 ? index : 16 + (index - 16 + 7 * row) % 240;
    }

    private static ScenePaletteEntry Pal(int index)
    {
        return new ScenePaletteEntry((byte)index, (byte)(255 - index), (byte)(index / 2), 255);
    }

    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    /// <summary>A 13-row LGT whose row r shifts the indices from 16 up by 7 r.</summary>
    private static byte[] LgtFile()
    {
        var bytes = new byte[13 * 256];
        for (var row = 0; row < 13; row++)
        {
            for (var index = 0; index < 256; index++)
            {
                bytes[row * 256 + index] = (byte)Lgt(row, index);
            }
        }

        return bytes;
    }

    private static Dictionary<string, byte[]> Companions()
    {
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(ArenaSceneTestData.InfWithFlats("PLAIN.IMG S:2"));
        companions["PLAIN.IMG"] = ArenaSceneTestData.FlatImg(4, 6, 10);
        companions["NORMAL.LGT"] = LgtFile();
        return companions;
    }

    /// <summary>The interior: walls at (2, 1) and (12, 1), the S:2 flat at (7, 2), start point 0 at (584, 64).</summary>
    private static byte[] InteriorMap()
    {
        var map = new ArenaSceneTestData.Map(Width, 3);
        map.StartPoints.Add((584, 64));
        map.AddLevel().SetMap1Voxel(2, 1, 0x0202).SetMap1Voxel(12, 1, 0x0202).SetMap1Voxel(7, 2, 0x8000);
        return map.Build();
    }

    /// <summary>The interior's walls with a MAP2 chunk, which makes the level an exterior.</summary>
    private static byte[] ExteriorMap()
    {
        var map = new ArenaSceneTestData.Map(Width, 3);
        var level = map.AddLevel().SetMap1Voxel(2, 1, 0x0202).SetMap1Voxel(12, 1, 0x0202);
        level.Map2 = new ushort[Width * 3];
        return map.Build();
    }

    /// <summary>A read through a registered reader for a conversion, with the export option when given.</summary>
    private static ModelDocument Registered(byte[] bytes, string name, string? light)
    {
        var options = light is null
            ? null
            : new Dictionary<string, string> { [ClassicExportLight.AppOption] = light };
        return ArenaSceneTestData.Read(bytes, name, Companions(), ModelReadPurpose.Conversion, options: options)
            .Document;
    }

    /// <summary>
    ///     An export read: the shared read with the export's request for a conversion (of one level when given), then its
    ///     lowering.
    /// </summary>
    private static ModelDocument Export(byte[] map, IReadOnlyDictionary<string, byte[]> companions,
        ArenaSceneExport export, int? level = null)
    {
        var (document, levels, mif) = Read(map, companions, export.Request, ModelReadPurpose.Conversion, level);
        var lowered = export.Lower(document, mif.Map, levels, TestContext.Current.CancellationToken);
        SceneValidation.ValidateStructure(lowered, TestContext.Current.CancellationToken);
        return lowered;
    }

    /// <summary>One read of the map (or of one of its levels) through the shared scene read with a light request.</summary>
    private static (ModelDocument Document, IReadOnlyList<ArenaSceneLevelResult> Levels, ArenaMifSceneSource Mif) Read(
        byte[] map, IReadOnlyDictionary<string, byte[]> companions, ArenaSceneLightRequest request,
        ModelReadPurpose purpose, int? level = null)
    {
        var token = TestContext.Current.CancellationToken;
        var source = new InMemoryAssetSource("arena-export-light");
        foreach (var pair in companions)
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add(ArenaSceneTestData.MapName, map));
        using var stream = new MemoryStream(map, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = ArenaSceneReading.WithCancellationAwareResolver(new ModelReadContext(item, stream, cache,
                ModelNativeDetail.Metadata, null, null, purpose));
            var mif = ArenaMifSceneSource.Read(map, ArenaSceneTestData.MapName, token);
            var inputs = ArenaMifSceneModelReader.CreateInputs(mif, ArenaSceneTestData.MapName, item.Reference,
                ModelNativeDetail.Metadata, level) with { Light = request };
            var (document, levels) = ArenaSceneReading.Read(item, context, ArenaSceneTextureCodec.Instance, inputs,
                token);
            return (document, levels, mif);
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
