using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     The Arena world view's palette light programs (adoption 7.2) over a synthetic interior: an 8 x 3 map holding a
///     solid wall (0x0202, WALL.IMG) at column 2 row 1 and a PLAIN.IMG flat with S:2 at column 7 row 2, read with a light
///     request.
/// </summary>
/// <remarks>
///     <para>
///         The expected values are restated from docs/formats/arena-light-and-walk-20261010.md section 1, not from the
///         production code: native frame x west, z south, 128 a voxel, voxel (c, r) spanning x 128 c to 128 (c + 1) and z
///         128 r to 128 (r + 1); face codes north 0 (plane z 128 r), west 1 (x 128 (c + 1)), south 2 (z 128 (r + 1)),
///         east 3 (x 128 c); the wall function d = max + min / 4, h = r / 2, 1 + (d - h) / max(1, h / 13), + BB02 on the
///         inner side; the floor function 13 (d - h) / h; an S: light radius S &lt;&lt; 8 shrunk to r - r / 4 - r / 8; a
///         city lamp's 0x380 shrunk to 560; level lights listed only within an octagonal 2,048 of the eye, strict.
///     </para>
///     <para>
///         The synthetic NORMAL.LGT maps index i in row r to i for row 0 and i below 16, else 16 + (i - 16 + 7 r) mod 240;
///         the synthetic FOG.LGT shifts by 3 r instead; PAL.COL entry i is (i, 255 - i, i / 2)
///         (<see cref="ArenaSceneTestData.PalCol" />).
///     </para>
///     <para>
///         Near misses (review C4) are separate computations a plausible wrong implementation would pass, or checks that the
///         fixture can show the wrong reading at all; where neither exists (the Euclidean distance, which no Shared term
///         offers) the doc comment states the value the wrong reading gives.
///     </para>
/// </remarks>
public sealed class ArenaScenePaletteLightTests
{
    private const int WallColumn = 2;
    private const int WallRow = 1;

    /// <summary>The fog interior's .INF: the fixture's, its *CEILING carrying the fog flag, and the S:2 flat.</summary>
    private const string FogInf =
        "@FLOORS\r\n*CEILING 100 384 1\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*LEVELUP\r\nUP.IMG\r\n\r\n@FLATS\r\n" +
        "PLAIN.IMG S:2\r\n";

    /// <summary>A chasm .INF: the fixture's slots and a *WETCHASM texture.</summary>
    private const string ChasmInf =
        "@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*LEVELUP\r\nUP.IMG\r\n*WETCHASM\r\nWET.IMG\r\n";

    /// <summary>The wall's four faces as (code, plane): north z 128, west x 384, south z 256, east x 256.</summary>
    private static readonly (int Side, int Plane)[] WallFaces = [(0, 128), (1, 384), (2, 256), (3, 256)];

    /// <summary>
    ///     A lit read draws the wall by the wall function and the floor by the floor function, each through its own
    ///     programmed material, publishes one environment and validates. ⛔ Near miss: the same map read without a request
    ///     keeps WALL.IMG's viewer-lit material and names no program.
    /// </summary>
    [Fact]
    public void LitRead_ProgramsWallsAndFloors_AndPublishesOneEnvironment()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(InteriorMap(), Companions(), new ArenaSceneLightRequest(published.Add, null, null));

        var environment = Assert.Single(published);
        Assert.Empty(ScenePaletteLightValidation.CheckDocument(document,
            id => id == environment.Id ? environment : null));
        var wall = Program(document, "WALL.IMG wall light");
        Assert.Equal(ScenePaletteLightEvaluation.Vertex, wall.Row.Evaluation);
        Assert.Equal(ScenePaletteLightTermKind.OctagonalStepRow, Assert.Single(wall.Row.Terms).Kind);
        Assert.Equal(ArenaScenePaletteLight.LightTableId, wall.RowTable);
        var floor = Program(document, "FLOOR.IMG floor light");
        Assert.Equal(ScenePaletteLightEvaluation.Pixel, floor.Row.Evaluation);
        Assert.Equal(ScenePaletteLightTermKind.OctagonalRampRow, Assert.Single(floor.Row.Terms).Kind);
        var flat = Program(document, "PLAIN.IMG light");
        Assert.Equal(ScenePaletteLightEvaluation.Instance, flat.Row.Evaluation);
        Assert.Equal(ArenaScenePaletteLight.FlatTableId, flat.RowTable);
        Assert.Equal(0, flat.TransparentIndex);
        Assert.True(Row(document)["drawn"]!.GetValue<bool>());

        var unlit = ArenaSceneTestData.Read(InteriorMap(), companions: Companions(),
            purpose: ModelReadPurpose.Conversion).Document;
        Assert.Contains(unlit.Materials, static material => material.Name == "WALL.IMG");
        Assert.DoesNotContain(unlit.Materials, static material => material.Source?.PaletteLight is not null);
    }

    /// <summary>
    ///     Every wall vertex carries its face's code and plane, and each face's vertices lie on that plane; the split adds no
    ///     vertex. The transposed plane set (north 256, west 256, south 384, east 128) fails the on-plane check. ⛔ Near miss:
    ///     the unlit model's triangle count times three (unwelded triangles), which the 8 x 3 fixture tells apart.
    /// </summary>
    [Fact]
    public void WallStream_NamesEachFacesSideAndPlane_AndAddsNoVertex()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(InteriorMap(), Companions(), new ArenaSceneLightRequest(published.Add, null, null));
        var environment = Assert.Single(published);
        var wallMaterial = MaterialIndex(document, "WALL.IMG wall light");
        var faces = new HashSet<(int, int)>();
        foreach (var primitive in document.Meshes.SelectMany(static mesh => mesh.Primitives)
                     .Where(primitive => primitive.MaterialIndex == wallMaterial))
        {
            foreach (var (side, plane, onPlane) in StreamPairs(environment, primitive))
            {
                faces.Add((side, plane));
                Assert.Equal(plane, onPlane, 3);
            }
        }

        Assert.True(faces.SetEquals(WallFaces), string.Join(", ", faces));

        var unlit = ArenaSceneTestData.Read(InteriorMap(), companions: Companions(),
            purpose: ModelReadPurpose.Conversion).Document;
        Assert.Equal(VertexCount(unlit), VertexCount(document));
        Assert.NotEqual(TriangleCount(unlit) * 3, VertexCount(document));
    }

    /// <summary>
    ///     The wall function at the north face's west vertex (engine x 256, z 128): the player's light from (106, -22),
    ///     octagonal distance 150 + 37 = 187, is row 1 + 27 / 12 = 3 (a Euclidean 212 would give 5); from inside the voxel at
    ///     (320, 192), distance 80 &lt; 160, row 0 plus BB02 8 = 8. ⛔ Near miss: the same point and eye read without the
    ///     inner side (side code -1), row 0. The color is PAL.COL[LGT[3][100]] = entry 121.
    /// </summary>
    [Fact]
    public void WallFunction_IsOctagonal_AndAddsTheInnerPenalty()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(InteriorMap(), Companions(), new ArenaSceneLightRequest(published.Add, null, null));
        var evaluator = new ScenePaletteLightEvaluator(Assert.Single(published));
        var wall = Program(document, "WALL.IMG wall light");
        var vertex = new Vector3(256, 0, 128);

        Assert.Equal(3, Row(evaluator, wall, vertex, new Vector3(106, 0, -22), 0, 128));
        Assert.Equal(8, Row(evaluator, wall, vertex, new Vector3(320, 0, 192), 0, 128));
        Assert.Equal(0, Row(evaluator, wall, vertex, new Vector3(320, 0, 192), -1, 0));
        var color = evaluator.Shade(wall, 100, Point(vertex, new Vector3(106, 0, -22), 0, 128), 0);
        Assert.Equal(Pal(Lgt(3, 100)), color);
    }

    /// <summary>
    ///     The floor function: a point 240 from the eye is row 13 x 80 / 160 = 6; within 160, row 0; beyond the player's
    ///     320, the initial 13. ⛔ Near miss: the wall program at the same point and eye (no inner side), 1 + 80 / 12 = 7.
    /// </summary>
    [Fact]
    public void FloorFunction_RampsFromHalfTheRadius()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(InteriorMap(), Companions(), new ArenaSceneLightRequest(published.Add, null, null));
        var evaluator = new ScenePaletteLightEvaluator(Assert.Single(published));
        var floor = Program(document, "FLOOR.IMG floor light");
        var wall = Program(document, "WALL.IMG wall light");

        Assert.Equal(6, Row(evaluator, floor, new Vector3(0, 0, 0), new Vector3(240, 0, 0), -1, 0));
        Assert.Equal(7, Row(evaluator, wall, new Vector3(0, 0, 0), new Vector3(240, 0, 0), -1, 0));
        Assert.Equal(0, Row(evaluator, floor, new Vector3(0, 0, 0), new Vector3(100, 0, 0), -1, 0));
        Assert.Equal(13, Row(evaluator, floor, new Vector3(0, 0, 0), new Vector3(400, 0, 0), -1, 0));
    }

    /// <summary>
    ///     The environment: the 16-row table holds the LGT in rows 0 to 12 and C3C6 0x70 in 13 to 15 (row 12 itself is not
    ///     0x70, so a table repeating it fails); the flats' row 13 is 16 zeros then 0x70 at level load; the flat's S:2 light
    ///     is registered at its voxel center (960, 320) with radius 512 shrunk to 320. ⛔ Near miss: the native row's own
    ///     declared radius, 512, which the listed light must not keep.
    /// </summary>
    [Fact]
    public void Environment_HoldsTheTablesAndTheShrunkFlatLight()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(InteriorMap(), Companions(), new ArenaSceneLightRequest(published.Add, null, null));
        var environment = Assert.Single(published);
        var table = Assert.IsType<ScenePaletteLightTable>(environment.FindTable(ArenaScenePaletteLight.LightTableId, 0));
        Assert.Equal(16, table.Rows);
        Assert.Equal(Lgt(12, 200), table.IndexAt(12, 200));
        Assert.NotEqual(0x70, table.IndexAt(12, 200));
        Assert.Equal(0x70, table.IndexAt(13, 200));
        Assert.Equal(0x70, table.IndexAt(15, 3));
        var flats = Assert.IsType<ScenePaletteLightTable>(environment.FindTable(ArenaScenePaletteLight.FlatTableId, 0));
        Assert.Equal(0, flats.IndexAt(13, 5));
        Assert.Equal(0x70, flats.IndexAt(13, 20));
        Assert.Equal(0, flats.IndexAt(14, 15));

        Assert.True(environment.TryGetLightSet(ArenaScenePaletteLight.WallSetId, 0, out var walls));
        Assert.NotNull(walls);
        Assert.Equal(2, walls.Lights.Count);
        Assert.Equal(ScenePaletteLightAttachment.Eye, walls.Lights[0].Attachment);
        Assert.Equal(320.0, walls.Lights[0].Radius);
        Assert.Equal(new Vector3(960, 0, 320), walls.Lights[1].Position);
        Assert.Equal(320.0, walls.Lights[1].Radius);
        Assert.Equal((long?)2048, walls.EyeRange);
        var declared = Assert.Single(Row(document)["lights"]!.AsArray())!;
        Assert.Equal(512, declared["radius"]!.GetValue<int>());
        Assert.NotEqual(declared["radius"]!.GetValue<int>(), walls.Lights[1].Radius);
    }

    /// <summary>
    ///     A flat is lit once, at its node's origin: the PLAIN.IMG node sits at engine (960, y, 320), its voxel's center,
    ///     and its row there is 0 while its own S:2 light is within 2,048 of the eye (eye 1,980 south of it) and C8E9 13 once
    ///     the light leaves the list (eye 2,100 south). ⛔ Near miss: a list kept without the eye range, row 0 at both.
    /// </summary>
    [Fact]
    public void Flat_IsLitAtItsNodeOrigin_ThroughTheEyeRange()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(InteriorMap(), Companions(), new ArenaSceneLightRequest(published.Add, null, null));
        var environment = Assert.Single(published);
        var evaluator = new ScenePaletteLightEvaluator(environment);
        var program = Program(document, "PLAIN.IMG light");
        var material = MaterialIndex(document, "PLAIN.IMG light");
        var node = Assert.Single(document.Nodes, candidate => candidate.MeshIndex is { } mesh &&
            document.Meshes[mesh].Primitives.Any(primitive => primitive.MaterialIndex == material));
        var origin = environment.ToEngine(node.LocalTransform.Translation);
        Assert.Equal(960.0, origin.X, 3);
        Assert.Equal(320.0, origin.Z, 3);

        // Document X = 128 W - engine x (W = 8): the eye stands at engine x 960, z 320 + 1,980 or + 2,100.
        var near = ScenePaletteLightPoint.ForInstance(environment, node.LocalTransform, Vector3.Zero,
            new Vector3(64, 0, 2300), Vector3.UnitZ);
        var far = ScenePaletteLightPoint.ForInstance(environment, node.LocalTransform, Vector3.Zero,
            new Vector3(64, 0, 2420), Vector3.UnitZ);
        Assert.Equal(0, evaluator.RowOf(program.Row, evaluator.Light(program.Row, near, 0), near, 0));
        Assert.Equal(13, evaluator.RowOf(program.Row, evaluator.Light(program.Row, far, 0), far, 0));
    }

    /// <summary>
    ///     A city exterior's lamps (MAP1 0x801D and a stored 0x801E; a MAP2 chunk makes the map an exterior) each register
    ///     0x380, listed at 560 at night and not by day. ⛔ Near miss: only the stored 0x801D lit at night (review A2-B1:
    ///     ACD.EXE swaps every 0x801E back to 0x801D and lights it), one lamp instead of two.
    /// </summary>
    [Fact]
    public void CityLamps_BothWordsLightAtNight_NoneByDay()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var night = new ArenaSceneLightMoment("night", true, false, 14, 13, 2, 320, 320, true, true, 10, true,
            new Dictionary<int, ScenePaletteEntry>(), "a night");
        var lit = Read(LampMap(), Companions(), new ArenaSceneLightRequest(published.Add, night, null));
        var environment = Assert.Single(published);
        Assert.True(environment.TryGetLightSet(ArenaScenePaletteLight.WallSetId, 0, out var walls));
        Assert.NotNull(walls);
        var lamps = walls.Lights.Skip(1).ToArray();
        Assert.Equal(2, lamps.Length);
        Assert.All(lamps, static lamp => Assert.Equal(560.0, lamp.Radius));
        Assert.Equal([new Vector3(576, 0, 64), new Vector3(832, 0, 64)],
            lamps.Select(static lamp => lamp.Position).OrderBy(static position => position.X).ToArray());
        var declared = Row(lit)["lights"]!.AsArray();
        Assert.Equal(2, declared.Count);
        Assert.All(declared, static light => Assert.True(light!["lamp"]!.GetValue<bool>()));

        published.Clear();
        Read(LampMap(), Companions(), new ArenaSceneLightRequest(published.Add, ClearDay(), null));
        Assert.True(Assert.Single(published).TryGetLightSet(ArenaScenePaletteLight.WallSetId, 0, out var day));
        Assert.NotNull(day);
        Assert.Single(day.Lights);
    }

    /// <summary>
    ///     Only a MAP1 0x80xx flat registers its S: light: the same S:2 flat declared by a FLOR low byte at (4, 0) registers
    ///     none, by MAP1 0x8001 at (6, 0) one at its voxel center (832, 64). ⛔ Near miss: every declared flat registering,
    ///     a third light at (576, 64).
    /// </summary>
    [Fact]
    public void FloorFlats_RegisterNoLight()
    {
        var map = new ArenaSceneTestData.Map(8, 3);
        map.AddLevel().SetFloorVoxel(4, 0, 0x0001).SetMap1Voxel(6, 0, 0x8001);
        var companions = Companions();
        companions[ArenaSceneTestData.InfName] =
            ArenaSceneTestData.Inf(ArenaSceneTestData.InfWithFlats("PLAIN.IMG", "PLAIN.IMG S:2"));
        var published = new List<ScenePaletteLightEnvironment>();
        Read(map.Build(), companions, new ArenaSceneLightRequest(published.Add, null, null));

        Assert.True(Assert.Single(published).TryGetLightSet(ArenaScenePaletteLight.WallSetId, 0, out var walls));
        Assert.NotNull(walls);
        Assert.Equal(2, walls.Lights.Count);
        Assert.Equal(new Vector3(832, 0, 64), walls.Lights[1].Position);
    }

    /// <summary>
    ///     An exterior with no moment keeps the viewer's light, publishes nothing and says why (a MAP2 chunk makes the
    ///     level an exterior); with a clear-day moment every program is raw and 0x71 shows the moment's black. ⛔ Near miss:
    ///     the environment's own PAL.COL entry 0x71, (113, 142, 56), which a program ignoring the overrides would show.
    /// </summary>
    [Fact]
    public void Exterior_TakesTheRequestsMoment()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var dark = Read(ExteriorMap(), Companions(), new ArenaSceneLightRequest(published.Add, null, "no clock here"));
        Assert.Empty(published);
        Assert.DoesNotContain(dark.Materials, static material => material.Source?.PaletteLight is not null);
        Assert.Contains("no clock here", Note(dark), StringComparison.Ordinal);
        Assert.False(Row(dark)["drawn"]!.GetValue<bool>());
        Assert.Equal("no clock here", Row(dark)["reason"]!.GetValue<string>());

        var black = new ScenePaletteEntry(0, 0, 0, 255);
        var lit = Read(ExteriorMap(), Companions(), new ArenaSceneLightRequest(published.Add, ClearDay(), null));
        var environment = Assert.Single(published);
        var wall = Program(lit, "WALL.IMG wall light");
        Assert.Equal(ScenePaletteLightEvaluation.Constant, wall.Row.Evaluation);
        Assert.Equal(0, wall.Row.RawFrom);
        var evaluator = new ScenePaletteLightEvaluator(environment);
        var point = Point(new Vector3(256, 0, 128), new Vector3(0, 0, 0), 0, 128);
        Assert.Equal(black, evaluator.Shade(wall, 0x71, point, 0));
        Assert.Equal(Pal(0x71), Assert.Single(environment.Palettes).Base.Entries[0x71] with { A = 255 });
        Assert.Equal(Pal(100), evaluator.Shade(wall, 100, point, 0));
    }

    /// <summary>
    ///     The water and lava take one row outdoors at night, dawn and dusk and are raw otherwise; caps and F bit 3 flats are
    ///     always raw; a fog interior's walls read the 640 set and its pit walls and floors the 320 set.
    /// </summary>
    [Fact]
    public void Programs_FollowTheirGroupAndTheMoment()
    {
        var digest = new string('a', 64);
        var night = ArenaSceneLightMoment.Interior(false) with { WaterRow = 10 };
        var water = ArenaScenePaletteLight.Program(ArenaSceneLightGroup.Surface, night, "e", digest, null);
        Assert.Equal(ScenePaletteLightEvaluation.Constant, water.Row.Evaluation);
        Assert.Equal((long?)10, Assert.Single(water.Row.Base).Value.Literal);
        Assert.Equal(ArenaScenePaletteLight.LightTableId, water.RowTable);
        var interiorWater = ArenaScenePaletteLight.Program(ArenaSceneLightGroup.Surface,
            ArenaSceneLightMoment.Interior(false), "e", digest, null);
        Assert.Equal(0, interiorWater.Row.RawFrom);
        Assert.Null(interiorWater.RowTable);
        Assert.Equal(0, ArenaScenePaletteLight.Program(ArenaSceneLightGroup.Cap, night, "e", digest, null).Row.RawFrom);
        Assert.Equal(0,
            ArenaScenePaletteLight.Program(ArenaSceneLightGroup.UnshadedFlat, night, "e", digest, 0).Row.RawFrom);

        var fog = ArenaSceneLightMoment.Interior(true);
        Assert.True(fog.Fog);
        Assert.Equal(640, fog.WallPlayerRadius);
        Assert.Equal(320, fog.FloorPlayerRadius);
        Assert.False(fog.LevelLights);
        Assert.Equal(ArenaScenePaletteLight.WallSetId,
            Assert.Single(ArenaScenePaletteLight.Program(ArenaSceneLightGroup.Wall, fog, "e", digest, null).Row.Terms)
                .LightSet);
        Assert.Equal(ArenaScenePaletteLight.FloorSetId,
            Assert.Single(ArenaScenePaletteLight.Program(ArenaSceneLightGroup.PitWall, fog, "e", digest, null).Row.Terms)
                .LightSet);
        var (walls, floors) = ArenaScenePaletteLight.LightSets(fog, [new ArenaSceneLightSource(1, 1, 512, false)]);
        Assert.Equal(640.0, Assert.Single(walls.Lights).Radius);
        Assert.Equal(320.0, Assert.Single(floors.Lights).Radius);
    }

    /// <summary>
    ///     A fog interior read from its .INF (*CEILING's third number): state fog-interior, FOG.LGT in rows 0 to 12, the fog
    ///     color 0x64 in rows 13 to 15, the flats' table rebuilt (rows 13 and 14 all 0x64), the walls' player light 640 and
    ///     the floors' 320, and no level light although the S:2 flat is declared. ⛔ Near miss: NORMAL.LGT, also present,
    ///     whose row 1 differs at index 100.
    /// </summary>
    [Fact]
    public void FogInterior_ReadsFogLgt_AndTheRebuiltFlatTable()
    {
        var companions = Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(FogInf);
        companions["FOG.LGT"] = LgtFile(3);
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(InteriorMap(), companions, new ArenaSceneLightRequest(published.Add, null, null));
        var environment = Assert.Single(published);

        Assert.Equal("fog-interior", Assert.Single(environment.States).Id);
        var table = Assert.IsType<ScenePaletteLightTable>(environment.FindTable(ArenaScenePaletteLight.LightTableId, 0));
        Assert.Equal(Lgt(1, 100, 3), table.IndexAt(1, 100));
        Assert.NotEqual(Lgt(1, 100), Lgt(1, 100, 3));
        Assert.Equal(0x64, table.IndexAt(13, 200));
        var flats = Assert.IsType<ScenePaletteLightTable>(environment.FindTable(ArenaScenePaletteLight.FlatTableId, 0));
        Assert.Equal(0x64, flats.IndexAt(13, 5));
        Assert.Equal(0x64, flats.IndexAt(14, 15));
        Assert.True(environment.TryGetLightSet(ArenaScenePaletteLight.WallSetId, 0, out var walls));
        Assert.True(environment.TryGetLightSet(ArenaScenePaletteLight.FloorSetId, 0, out var floors));
        Assert.Equal(640.0, Assert.Single(walls!.Lights).Radius);
        Assert.Equal(320.0, Assert.Single(floors!.Lights).Radius);
        Assert.Equal("fog-interior", Row(document)["state"]!.GetValue<string>());
    }

    /// <summary>
    ///     Pit walls go through the reader with the pit-wall program: a wet chasm at (1, 1) of a 3 x 3 interior draws its
    ///     walls with a <c>pit-wall</c> material over the floor pass's set, each vertex naming the NEIGHBOR's face code and
    ///     plane ((2, 128), (0, 256), (1, 128), (3, 256)) and lying on it; its water is the raw surface program indoors. ⛔
    ///     Near miss: the pit voxel's own codes over the same planes, (0, 128), (1, 256), (2, 256), (3, 128).
    /// </summary>
    [Fact]
    public void PitWalls_TakeTheNeighborsCode_OverTheFloorPass()
    {
        var companions = Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(ChasmInf);
        companions["WET.IMG"] = ArenaChasmSurfacesTests.Band(19);
        companions["WATERANI.RCI"] = Rci();
        var map = new ArenaSceneTestData.Map(3, 3);
        map.AddLevel().SetFloorVoxel(1, 1, 0x0D00);
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(map.Build(), companions, new ArenaSceneLightRequest(published.Add, null, null));
        var environment = Assert.Single(published);

        var pit = Assert.Single(document.Materials, static material =>
            material.Name.StartsWith("WET.IMG", StringComparison.Ordinal) &&
            material.Name.EndsWith(" pit-wall light", StringComparison.Ordinal));
        var program = pit.Source!.PaletteLight!;
        Assert.Equal(ArenaScenePaletteLight.FloorSetId, Assert.Single(program.Row.Terms).LightSet);
        var index = document.Materials.ToList().IndexOf(pit);
        var pairs = new HashSet<(int, int)>();
        foreach (var primitive in document.Meshes.SelectMany(static mesh => mesh.Primitives)
                     .Where(primitive => primitive.MaterialIndex == index))
        {
            Assert.EndsWith("/pit-wall", primitive.Name, StringComparison.Ordinal);
            foreach (var (side, plane, onPlane) in StreamPairs(environment, primitive))
            {
                pairs.Add((side, plane));
                Assert.Equal(plane, onPlane, 3);
            }
        }

        Assert.True(pairs.SetEquals([(2, 128), (0, 256), (1, 128), (3, 256)]), string.Join(", ", pairs));
        Assert.False(pairs.SetEquals([(0, 128), (1, 256), (2, 256), (3, 128)]));
        Assert.Equal(0, Program(document, ArenaSceneTextures.WaterMaterialName).Row.RawFrom);
    }

    /// <summary>
    ///     The refusals and fallbacks each read unlit, publish nothing and say why, in the diagnostic and in a native row
    ///     whose <c>drawn</c> is false: a two-level read, an inspection read, no NORMAL.LGT and no PAL.COL. ⛔ Near miss: the
    ///     lit read of the same map (one level, Preview, every file), which publishes one environment.
    /// </summary>
    [Fact]
    public void RefusalsAndFallbacks_ReadUnlit_AndSayWhy()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var request = new ArenaSceneLightRequest(published.Add, null, null);

        var two = new ArenaSceneTestData.Map(8, 3);
        two.AddLevel().SetMap1Voxel(WallColumn, WallRow, 0x0202);
        two.AddLevel().SetMap1Voxel(WallColumn, WallRow, 0x0202);
        AssertUnlit(Read(two.Build(), Companions(), request, null), "this read holds 2");

        AssertUnlit(Read(InteriorMap(), Companions(), request, purpose: ModelReadPurpose.Inspection),
            "an inspection read decodes no pixel");

        var noLgt = Companions();
        noLgt.Remove("NORMAL.LGT");
        AssertUnlit(Read(InteriorMap(), noLgt, request), "NORMAL.LGT is unavailable");

        var noPalette = Companions();
        noPalette.Remove("PAL.COL");
        AssertUnlit(Read(InteriorMap(), noPalette, request), "PAL.COL");
        Assert.Empty(published);

        Read(InteriorMap(), Companions(), request);
        Assert.Single(published);

        void AssertUnlit(ModelDocument document, string reason)
        {
            Assert.DoesNotContain(document.Materials, static material => material.Source?.PaletteLight is not null);
            Assert.Contains(reason, Note(document), StringComparison.Ordinal);
            var row = Row(document);
            Assert.False(row["drawn"]!.GetValue<bool>());
            Assert.Contains(reason, row["reason"]!.GetValue<string>(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     A read without a request is the read the scene readers made before palette light: the same materials, images,
    ///     primitives, native row kinds and diagnostic codes as the registered MIF reader's Preview read, and no palette
    ///     light row or diagnostic. ⛔ Near miss: the lit read of the same map, whose materials differ.
    /// </summary>
    [Fact]
    public void ReadWithoutARequest_IsTheUnlitRead()
    {
        var plain = Read(InteriorMap(), Companions(), null, null);
        var registered = ArenaSceneTestData.Read(InteriorMap(), companions: Companions(),
            purpose: ModelReadPurpose.Preview).Document;

        Assert.Equal(Shape(registered), Shape(plain));
        Assert.DoesNotContain(plain.NativeStates, static row => row.Kind == ArenaScenePaletteLight.RowKind);
        Assert.DoesNotContain(plain.Diagnostics,
            static diagnostic => diagnostic.Code == ArenaScenePaletteLight.DiagnosticCode);
        var lit = Read(InteriorMap(), Companions(), new ArenaSceneLightRequest(static _ => { }, null, null), null);
        Assert.NotEqual(Shape(registered), Shape(lit));
    }

    private static int Row(ScenePaletteLightEvaluator evaluator, ScenePaletteLightProgram program, Vector3 point,
        Vector3 eye, int side, int plane)
    {
        var at = Point(point, eye, side, plane);
        return (int)evaluator.RowOf(program.Row, evaluator.Light(program.Row, at, 0), at, 0);
    }

    private static ScenePaletteLightPoint Point(Vector3 point, Vector3 eye, int side, int plane)
    {
        return new ScenePaletteLightPoint(point, 0f, eye, (_, component) => component == 0 ? side : plane);
    }

    private static int Lgt(int row, int index, int shift = 7)
    {
        return row == 0 || index < 16 ? index : 16 + (index - 16 + shift * row) % 240;
    }

    private static ScenePaletteEntry Pal(int index)
    {
        return new ScenePaletteEntry((byte)index, (byte)(255 - index), (byte)(index / 2), 255);
    }

    /// <summary>A 13-row LGT whose row r shifts the indices from 16 up by <paramref name="shift" /> r.</summary>
    private static byte[] LgtFile(int shift)
    {
        var bytes = new byte[13 * 256];
        for (var row = 0; row < 13; row++)
        {
            for (var index = 0; index < 256; index++)
            {
                bytes[row * 256 + index] = (byte)Lgt(row, index, shift);
            }
        }

        return bytes;
    }

    /// <summary>Five 320 x 100 frames; texel i of the file is 1 + i mod 251.</summary>
    private static byte[] Rci()
    {
        var bytes = new byte[5 * 320 * 100];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(1 + i % 251);
        }

        return bytes;
    }

    private static ArenaSceneLightMoment ClearDay()
    {
        return new ArenaSceneLightMoment("clear-day", false, false, 0, 0, 2, 320, 320, false, false, null, false,
            new Dictionary<int, ScenePaletteEntry> { [0x71] = new(0, 0, 0, 255) }, "a clear day");
    }

    private static Dictionary<string, byte[]> Companions()
    {
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(ArenaSceneTestData.InfWithFlats("PLAIN.IMG S:2"));
        companions["PLAIN.IMG"] = ArenaSceneTestData.FlatImg(4, 6, 10);
        companions["NORMAL.LGT"] = LgtFile(7);
        return companions;
    }

    private static byte[] InteriorMap()
    {
        var map = new ArenaSceneTestData.Map(8, 3);
        map.AddLevel().SetMap1Voxel(WallColumn, WallRow, 0x0202).SetMap1Voxel(7, 2, 0x8000);
        return map.Build();
    }

    private static byte[] ExteriorMap()
    {
        var map = new ArenaSceneTestData.Map(8, 3);
        var level = map.AddLevel().SetMap1Voxel(WallColumn, WallRow, 0x0202);
        level.Map2 = new ushort[8 * 3];
        return map.Build();
    }

    /// <summary>The exterior map with a night lamp 0x801D at (4, 0) and a stored day lamp 0x801E at (6, 0).</summary>
    private static byte[] LampMap()
    {
        var map = new ArenaSceneTestData.Map(8, 3);
        var level = map.AddLevel().SetMap1Voxel(WallColumn, WallRow, 0x0202).SetMap1Voxel(4, 0, 0x801D)
            .SetMap1Voxel(6, 0, 0x801E);
        level.Map2 = new ushort[8 * 3];
        return map.Build();
    }

    private static ScenePaletteLightProgram Program(ModelDocument document, string material)
    {
        return Assert.Single(document.Materials, candidate => candidate.Name == material).Source!.PaletteLight!;
    }

    private static int MaterialIndex(ModelDocument document, string material)
    {
        for (var index = 0; index < document.Materials.Count; index++)
        {
            if (document.Materials[index].Name == material)
            {
                return index;
            }
        }

        throw new InvalidOperationException("No material " + material);
    }

    /// <summary>The document's palette light native row.</summary>
    private static JsonNode Row(ModelDocument document)
    {
        var row = Assert.Single(document.NativeStates, static state => state.Kind == ArenaScenePaletteLight.RowKind);
        return JsonNode.Parse(row.PayloadJson)!;
    }

    /// <summary>The document's palette light diagnostic, resolved.</summary>
    private static string Note(ModelDocument document)
    {
        var note = Assert.Single(document.Diagnostics,
            static diagnostic => diagnostic.Code == ArenaScenePaletteLight.DiagnosticCode);
        return note.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    /// <summary>Per vertex of a wall-like primitive: its stream's side code and plane, and its engine coordinate on that axis.</summary>
    private static List<(int Side, int Plane, float OnPlane)> StreamPairs(ScenePaletteLightEnvironment environment,
        ScenePrimitive primitive)
    {
        var stream = Assert.Single(primitive.Attributes,
            static attribute => attribute.Name == ArenaScenePaletteLight.InnerSideStream);
        Assert.Equal(SceneAttributeDomain.Vertex, stream.Domain);
        Assert.Equal(primitive.Vertices.Count, stream.Count);
        var bytes = stream.CopyContent();
        var pairs = new List<(int Side, int Plane, float OnPlane)>(primitive.Vertices.Count);
        for (var vertex = 0; vertex < primitive.Vertices.Count; vertex++)
        {
            var side = BitConverter.ToInt32(bytes, vertex * 8);
            var plane = BitConverter.ToInt32(bytes, vertex * 8 + 4);
            var engine = environment.ToEngine(primitive.Vertices[vertex].Position);
            pairs.Add((side, plane, side is 0 or 2 ? engine.Z : engine.X));
        }

        return pairs;
    }

    /// <summary>What a read built, without its source identity: materials, images, primitives, row kinds, diagnostic codes.</summary>
    private static string Shape(ModelDocument document)
    {
        var lines = new List<string>();
        lines.AddRange(document.Materials.Select(static material => "material " + material.Name));
        lines.Add("images " + document.Images.Count.ToString(CultureInfo.InvariantCulture));
        lines.AddRange(document.Meshes.SelectMany(static mesh => mesh.Primitives).Select(static primitive =>
            string.Create(CultureInfo.InvariantCulture,
                $"primitive {primitive.Name} {primitive.Vertices.Count} {primitive.Indices.Count} {primitive.MaterialIndex}")));
        lines.AddRange(document.NativeStates.Select(static row => "row " + row.Kind));
        lines.AddRange(document.Diagnostics.Select(static diagnostic => "diagnostic " + diagnostic.Code));
        return string.Join("\n", lines);
    }

    private static int VertexCount(ModelDocument document)
    {
        return document.Meshes.SelectMany(static mesh => mesh.Primitives).Sum(static primitive => primitive.Vertices.Count);
    }

    private static int TriangleCount(ModelDocument document)
    {
        return document.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Sum(static primitive => primitive.Indices.Count / 3);
    }

    /// <summary>One read of the map through the shared scene read, as the world view runs it (Preview purpose by default).</summary>
    private static ModelDocument Read(byte[] map, IReadOnlyDictionary<string, byte[]> companions,
        ArenaSceneLightRequest? request, int? levelIndex = 0, ModelReadPurpose purpose = ModelReadPurpose.Preview)
    {
        var token = TestContext.Current.CancellationToken;
        var source = new InMemoryAssetSource("arena-palette-light");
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
                ModelNativeDetail.Metadata, levelIndex) with { Light = request };
            var document = ArenaSceneReading.Read(item, context, ArenaSceneTextureCodec.Instance, inputs, token)
                .Document;
            SceneValidation.ValidateStructure(document, token);
            return document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
