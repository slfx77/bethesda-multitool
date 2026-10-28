using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire.Bs6SceneLightingFixtures;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>
///     A lit level read drawn by Shared palette light programs (palette light adoption 7.4, <see cref="Bs6ScenePaletteLight" />)
///     on the synthetic fixture of <see cref="Bs6SceneLightingFixtures" /> (the lamp at (0, 0, 0) beside one LITD light,
///     BRIT 4, RADI 16, at (0, -1, 0): I' 2,048, slope 8; the lamp again at (100, 0, 0) out of its reach; two torch flats,
///     one inside the light's radius): one document per mesh instead of one per row set, one placement record per OBJD,
///     the programs' light equal to the baked rule's where they share a point (BMT's <see cref="BattlespirePointLighting" />,
///     the established implementation, is the reference), the five-light exchange, the under-water state, the flats' light
///     at their position, the color key, and a refused request that keeps the variants.
/// </summary>
public sealed class Bs6ScenePaletteLightTests
{
    /// <summary>The fixture line's haze: HAZE.555, far 1,336, start 824 (L1's).</summary>
    private static readonly BattlespireHazeInputs LineHaze = new(555, 1336, 824);

    /// <summary>The fixture's water level (line 3's WATR): an eye below y 303 (down) is under water.</summary>
    private const int WaterLevel = 303;

    private static readonly string[] ProgrammedMaterials =
        ["metl palette light", "torch palette light", "wall palette light"];

    private static readonly int[] NearWallRegistered = [0, -1, -1, -1, -1, 0, -1, -1, -1, -1, 0, -1, -1, -1, -1];

    private static readonly int[] WallLightBytes = [0, 63, 0];

    private static readonly int[] FirstLight = [0, -1, -1, -1, -1];

    private static readonly int[] NoLight = [-1, -1, -1, -1, -1];

    private static readonly int[] AllFive = [0, 1, 2, 3, 4];

    private static readonly int[] FirstRegistration = [0];

    private static readonly int[] NextPlaneLightBytes = [63, 0, 0];

    private static readonly (ulong, int)[] RecordKeys =
        [(0x0B00_0000_0000_0000UL, 0), (0x0B00_0000_0000_0001UL, 0)];

    private static BattlespireLevelLight Light()
    {
        return new BattlespireLevelLight(F.Ambient, "fixture LEVELS.TXT line");
    }

    private static Bs6ScenePaletteLightRequest Request(List<ScenePaletteLightEnvironment> published)
    {
        return new Bs6ScenePaletteLightRequest(published.Add, 1, LineHaze,
            BattlespireEnvironmentTestData.Parsed(BattlespireEnvironmentTestData.LineHazeBytes()),
            BattlespireEnvironmentTestData.Parsed(BattlespireEnvironmentTestData.UnderHazeBytes()), WaterLevel);
    }

    /// <summary>Reads a level with in-memory companions through the lit reader with palette light inputs.</summary>
    private static ModelDocument Read(byte[] level, IReadOnlyDictionary<string, byte[]> companions,
        Bs6ScenePaletteLightRequest request)
    {
        var source = new InMemoryAssetSource("palette-lit-level");
        foreach (var pair in companions)
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add("LEVEL.BS6", level));
        using var stream = new MemoryStream(level, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata,
                purpose: ModelReadPurpose.Preview);
            var reader = new Bs6SceneModelReader(XnGineTextureCodec.Instance, Light(), request);
            var document = reader.Read(item, context, TestContext.Current.CancellationToken).Document;
            SceneValidation.ValidateStructure(document, TestContext.Current.CancellationToken);
            return document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static (ModelDocument Document, ScenePaletteLightEnvironment Environment) ReadProgrammed(
        Dictionary<string, byte[]>? companions = null)
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(F.LevelWithLight(), companions ?? F.Companions(), Request(published));
        return (document, Assert.Single(published));
    }

    /// <summary>
    ///     The programs replace the variants: no <c>@row</c> material is left, the three textures draw one programmed
    ///     material each, the solid plane keeps its read material, the document checks against its own environment, and the
    ///     lamp's two placements share one document, so the composed scene holds two meshes (the lamp's and the torch's)
    ///     where the variant read of the same level holds four (the near miss: the near and far lamps draw different rows,
    ///     and so do the two torches).
    /// </summary>
    [Fact]
    public void Programs_ReplaceTheVariants_OneDocumentPerMesh()
    {
        var (document, environment) = ReadProgrammed();
        var variants = F.Read(F.LevelWithLight(), F.Companions(), Light());

        Assert.DoesNotContain(document.Materials,
            static material => material.Name.Contains(Bs6SceneLighting.RowSuffix, StringComparison.Ordinal));
        Assert.Equal(ProgrammedMaterials,
            document.Materials.Where(static material => material.Source?.PaletteLight is not null)
                .Select(static material => material.Name).Distinct().Order(StringComparer.Ordinal));
        Assert.Contains(document.Materials, static material => material.Name == "color_3fff" && !material.Unlit);
        Assert.Empty(ScenePaletteLightValidation.CheckDocument(document,
            id => id == environment.Id ? environment : null));
        Assert.Equal(2, document.Meshes.Count);
        Assert.Equal(4, variants.Meshes.Count);
        Assert.StartsWith("bmt.battlespire.level-light/", environment.Id, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Each OBJD keys one record by its placement name (OBJD category 11, ordinal 0), and the composed scene names its
    ///     placement nodes so (no <c>object:k</c> is left; the near miss is the unlit read's name). The near lamp lists the
    ///     light at (0, -1, 0) in its frame and every triangle of its wall registers it (the byte-63 plane too: the record
    ///     registers every face, which draws as GAME.EXE's per-frame registration of the faces below 0x3F00 does, because the
    ///     program adds nothing at 0x3F00); the far lamp lists nothing and every ordinal is -1.
    /// </summary>
    [Fact]
    public void PlacementRecords_KeyEachObjdByItsPlacementName()
    {
        var (document, environment) = ReadProgrammed();

        Assert.Equal(RecordKeys,
            environment.Placements.Select(static placement => (placement.InstanceId, placement.Ordinal)));
        Assert.Equal(0x0B00_0000_0000_0001UL, Bs6ScenePaletteLight.PlacementInstance(1));
        Assert.Equal(BattlespireWorldLegend.Element(BattlespireWorldLegend.Placement, 1),
            Bs6ScenePaletteLight.PlacementInstance(1));
        Assert.Contains(document.Nodes, static node => node.Name == "0B00000000000000#0");
        Assert.Contains(document.Nodes, static node => node.Name == "0B00000000000001#0");
        Assert.DoesNotContain(document.Nodes, static node => node.Name.StartsWith("object:", StringComparison.Ordinal));

        var near = environment.FindPlacement(Bs6ScenePaletteLight.PlacementInstance(0), 0)!;
        var light = Assert.Single(near.Lights);
        Assert.Equal(new Vector3(0, -1, 0), light.Position);
        Assert.Equal((16d, 256d, 2048d, 8d), (light.Radius, light.RadiusSquared, light.Intensity, light.Slope));
        var wall = Assert.IsType<ScenePaletteLightPlacementStream>(
            near.FindStream(document.Meshes[0].Name, 0, Bs6ScenePaletteLight.RegisteredStream));
        Assert.Equal(NearWallRegistered, wall.Values);

        var far = environment.FindPlacement(Bs6ScenePaletteLight.PlacementInstance(1), 0)!;
        Assert.Empty(far.Lights);
        Assert.All(far.Streams.SelectMany(static stream => stream.Values), static value => Assert.Equal(-1, value));
    }

    /// <summary>
    ///     The programmed primitive carries the plane header byte per triangle (wall: 0, 63, 0) and the mesh-frame position
    ///     per vertex in GAME.EXE's frame (the corner (256, 0, 0) / 256 is (1, 0, 0); the near miss, the document position
    ///     unscaled, is (256, 0, 0)), over a face list that is exactly its triangle list; no vertex is added.
    /// </summary>
    [Fact]
    public void ProgrammedPrimitives_CarryTheirStreams_OnTheirOwnVertices()
    {
        var (document, _) = ReadProgrammed();
        var wall = document.Meshes[0].Primitives[0];

        Assert.Equal(WallLightBytes, Ints(Stream(wall, Bs6ScenePaletteLight.LightByteStream)));
        var faces = Assert.IsType<SceneFaceList>(wall.Faces);
        Assert.Equal(wall.Indices, faces.CornerIndices);
        Assert.All(faces.FaceSizes, static size => Assert.Equal(3, size));
        Assert.Equal(9, wall.Vertices.Count);
        var position = Stream(wall, Bs6ScenePaletteLight.PositionStream);
        Assert.Equal(new Vector3(1, 0, 0), Position(position, 1));
        Assert.Equal(new Vector3(1, 0, 0), Bs6ScenePaletteLight.MeshFramePosition(wall.Vertices[1].Position));
        Assert.Equal(new Vector3(256, 0, 0), wall.Vertices[1].Position);
    }

    /// <summary>
    ///     At every programmed plane's triangle centroids, read through the drawn streams, the programs give the baked rule's
    ///     light (the lighting row's <c>centroidCheck</c>: 8 plane placements, 0 differ), and the near lamp's wall plane 0
    ///     there is L 3,062, row 5 (I' 2,048 less 8 x d^2 1.222 at its centroid (1/3, 0, 1/3), plus A 1,024); its texel 2
    ///     shows HTBL row 5's word 1 (WALL's ramp), unhazed at depth 0. The far lamp's plane is A alone, row 2.
    /// </summary>
    [Fact]
    public void AtACentroid_TheProgramsDrawTheBakedRow()
    {
        var (document, environment) = ReadProgrammed();
        using (var row = JsonDocument.Parse(Assert.Single(document.NativeStates,
                   static state => state.Kind == Bs6SceneNativeState.LightingKind).PayloadJson))
        {
            var check = row.RootElement.GetProperty("paletteLight").GetProperty("centroidCheck");
            Assert.Equal((8, 0), (check.GetProperty("planes").GetInt32(), check.GetProperty("differ").GetInt32()));
        }

        var program = Program(document, "wall palette light");
        var evaluator = new ScenePaletteLightEvaluator(environment);
        var centroid = new Vector3(1 / 3f, 0, 1 / 3f);
        var near = environment.FindPlacement(Bs6ScenePaletteLight.PlacementInstance(0), 0);
        var far = environment.FindPlacement(Bs6ScenePaletteLight.PlacementInstance(1), 0);
        var lit = evaluator.Light(program.Row, Point(centroid, 0, FirstLight, near), 0);
        var ambient = evaluator.Light(program.Row, Point(centroid, 0, NoLight, far), 0);

        Assert.Equal(3062, lit);
        Assert.Equal(1024, ambient);
        var shade = evaluator.Shade(program, 2, Point(centroid, 0, FirstLight, near), 0);
        var plte = F.ExpectedPlte(F.WallColour, 5);
        Assert.Equal(new ScenePaletteEntry(plte[6], plte[7], plte[8], 255), shade);
    }

    /// <summary>
    ///     The plane check reads the drawn document (<see cref="Bs6SceneLighting.CheckPlane" />): on the near lamp's wall
    ///     (three one-triangle planes, header bytes 0, 63, 0, each registering the light) every triangle agrees, and each
    ///     near miss fails on plane 0: the Face stream taken from the next plane (63, 0, 0: the program draws 0x3F00 where
    ///     the rule gives 3,062), the record's ordinals read at the wrong triangle (no light: 1,024), and the Vertex stream
    ///     left unscaled (the document position, (256, 0, 0) for (1, 0, 0)), whose centroid lies outside the plane's face
    ///     sphere although both sides would read the same point.
    /// </summary>
    [Fact]
    public void ThePlaneCheck_ReadsTheDrawnStreams_AndFailsTheirNearMisses()
    {
        var (document, environment) = ReadProgrammed();
        var wall = document.Meshes[0].Primitives[0];
        var row = Program(document, "wall palette light").Row;
        var evaluator = new ScenePaletteLightEvaluator(environment);
        var near = environment.FindPlacement(Bs6ScenePaletteLight.PlacementInstance(0), 0)!;
        var registered = Assert.IsType<ScenePaletteLightPlacementStream>(
            near.FindStream(document.Meshes[0].Name, 0, Bs6ScenePaletteLight.RegisteredStream));
        BattlespireListedLight[] listed = [new(Litd(0, (0, -1, 0), 4, 16), new Vector3(0, -1, 0))];
        var spans = WallSpans(wall);

        Assert.Equal(3, spans.Length);
        foreach (var span in spans)
        {
            Assert.Equal((1, 0), Bs6SceneLighting.CheckPlane(evaluator, row, wall, near, registered, span, listed,
                FirstRegistration, F.Ambient));
        }

        var nextPlane = WithAttributes(wall, Bs6ScenePaletteLight.FaceStream(Bs6ScenePaletteLight.LightByteStream,
            Bs6ScenePaletteLight.LightByteSemantic, NextPlaneLightBytes), Stream(wall, Bs6ScenePaletteLight.PositionStream));
        var unscaled = WithAttributes(wall, Stream(wall, Bs6ScenePaletteLight.LightByteStream), UnscaledPositions(wall));
        var values = registered.Values.ToArray();
        Array.Fill(values, -1, 0, Bs6ScenePaletteLight.RegisteredComponents);
        var wrongTriangle = new ScenePaletteLightPlacementStream(registered.MeshName, registered.PrimitiveIndex,
            registered.Name, registered.Components, values);

        Assert.Equal((1, 1), Bs6SceneLighting.CheckPlane(evaluator, row, nextPlane, near, registered, spans[0], listed,
            FirstRegistration, F.Ambient));
        Assert.Equal((1, 1), Bs6SceneLighting.CheckPlane(evaluator, row, wall, near, wrongTriangle, spans[0], listed,
            FirstRegistration, F.Ambient));
        Assert.Equal((1, 1), Bs6SceneLighting.CheckPlane(evaluator, row, unscaled, near, registered, spans[0], listed,
            FirstRegistration, F.Ambient));
    }

    /// <summary>
    ///     With five registered lights GAME.EXE exchanges the second and third d^2 (sub_afe67): the face program's light
    ///     equals <see cref="BattlespirePointLighting.Sample" /> at every point of a grid, and the near miss, the same term
    ///     without the exchange, differs at the first point (light 1's I' 1,024 and slope 0.25 take d^2 605 instead of 120).
    /// </summary>
    [Fact]
    public void FiveRegisteredLights_ExchangeTheSecondAndThirdDistance()
    {
        BattlespirePointLight[] lights =
        [
            Litd(0, (0, -10, 0), 1, 100), Litd(1, (5, -10, 0), 2, 64), Litd(2, (-20, -10, 10), 3, 200),
            Litd(3, (0, -30, -5), 2, 120), Litd(4, (10, -5, 5), 1, 50)
        ];
        var listed = lights.Select(static light => new BattlespireListedLight(light, light.Position)).ToArray();
        var record = new ScenePaletteLightPlacement(Bs6ScenePaletteLight.PlacementInstance(0), 0,
            lights.Select(static light => Bs6ScenePaletteLight.ToLight(light, light.Position)));
        var environment = Environment([record]);
        var evaluator = new ScenePaletteLightEvaluator(environment);
        var program = Bs6ScenePaletteLight.FaceProgram(environment.Id, new string('a', 64), "htbl/x", false);
        var plain = new ScenePaletteLightRow(ScenePaletteLightEvaluation.Pixel, program.Row.Base,
            [
                ScenePaletteLightTerm.QuadraticFalloff(Bs6ScenePaletteLight.LightSet, ScenePaletteLightFrame.Placement,
                    SceneCompareFunction.LessEqual, ScenePaletteLightAccumulation.SumThenTruncate,
                    Bs6ScenePaletteLight.RegisteredInput(), Bs6ScenePaletteLight.PositionInput())
            ], Bs6ScenePaletteLight.RowShift, baseMaximum: BsiLightRamp.MaximumLight, minimum: 0,
            maximum: BsiLightRamp.MaximumLight);
        var all = AllFive;

        var first = Point(new Vector3(1, 0, 2), 0, all, record);
        Assert.NotEqual(evaluator.Light(plain, first, 0), evaluator.Light(program.Row, first, 0));
        for (var x = -4; x <= 4; x += 2)
        {
            for (var z = -4; z <= 4; z += 2)
            {
                var at = new Vector3(x + 0.25f, 0.5f, z - 0.125f);
                Assert.Equal(BattlespirePointLighting.Sample(listed, all, at, F.Ambient),
                    evaluator.Light(program.Row, Point(at, 0, all, record), 0));
            }
        }
    }

    /// <summary>
    ///     The under-water state follows the uncorrected eye: at engine y 303.5 (below the water level, y down) the state
    ///     is <see cref="Bs6ScenePaletteLight.UnderWaterState" />, at 303 exactly (the near miss) the default; under water
    ///     the far lamp's byte-0 plane takes A 6,144, row 12 (default row 2), and HAZE.666's level at depth 500 is 16
    ///     (far 1,024, start 8), the level the sky and water lane's rule gives, where the line's start 824 hazes nothing.
    /// </summary>
    [Fact]
    public void UnderWater_SwitchesTheAmbientAndTheHaze()
    {
        var (document, environment) = ReadProgrammed();
        var program = Program(document, "wall palette light");
        var evaluator = new ScenePaletteLightEvaluator(environment);
        var under = environment.StateIndex(Bs6ScenePaletteLight.UnderWaterState);
        var far = environment.FindPlacement(Bs6ScenePaletteLight.PlacementInstance(1), 0);
        var point = Point(new Vector3(1 / 3f, 0, 1 / 3f), 500, NoLight, far);

        Assert.Equal(under, environment.SelectState(new Vector3(0, -303.5f * 256, 0)));
        Assert.Equal(0, environment.SelectState(new Vector3(0, -303f * 256, 0)));
        Assert.Equal(12, evaluator.RowOf(program.Row, evaluator.Light(program.Row, point, under), point, under));
        Assert.Equal(2, evaluator.RowOf(program.Row, evaluator.Light(program.Row, point, 0), point, 0));
        Assert.Equal(16L, evaluator.PostLevel(program, 500, under));
        Assert.Equal(BattlespireHaze.Level(500, BattlespireHaze.UnderWater), (int?)evaluator.PostLevel(program, 500, under));
        Assert.Null(evaluator.PostLevel(program, 500, 0));
        Assert.Equal(20L, evaluator.PostLevel(program, 1000, 0));
        Assert.Equal(BattlespireEnvironmentSettings.UnderWaterAmbient, Bs6ScenePaletteLight.UnderWaterAmbient);
    }

    /// <summary>
    ///     A flat takes A plus every light with d^2 &lt; r^2 at its position, evaluated at its node's world origin through
    ///     the environment's engine frame: the torch at (5, -5, 5) gets 1,024 + trunc(2,048 - 8 x 66) = 2,544 (row 4), as
    ///     <see cref="BattlespirePointLighting.FlatLight" /> gives it; its document origin taken as engine units (the near
    ///     miss: no Q / 256) reaches no light, 1,024. Every flat keys texel 0 (Mask), and texel 0 draws nothing.
    /// </summary>
    [Fact]
    public void Flats_TakeTheirLightAtTheirPosition_AndKeyTexelZero()
    {
        var (document, environment) = ReadProgrammed();
        var program = Program(document, "torch palette light");
        var material = Assert.Single(document.Materials, static material => material.Name == "torch palette light");
        var evaluator = new ScenePaletteLightEvaluator(environment);
        var world = Bs6SceneUnits.FlatMatrix(new Bs6Vector(5, -5, 5));
        var point = ScenePaletteLightPoint.ForInstance(environment, world, Vector3.Zero, Vector3.Zero, -Vector3.UnitZ);
        var raw = new ScenePaletteLightPoint(world.Translation, 0, Vector3.Zero);
        var lights = new[] { Assert.IsType<BattlespirePointLight>(Litd(0, (0, -1, 0), 4, 16)) };

        Assert.Equal(new Vector3(5, -5, 5), point.Position);
        Assert.Equal(2544, evaluator.Light(program.Row, point, 0));
        Assert.Equal(BattlespirePointLighting.FlatLight(lights, new Vector3(5, -5, 5), F.Ambient),
            evaluator.Light(program.Row, point, 0));
        Assert.Equal(1024, evaluator.Light(program.Row, raw, 0));
        Assert.Equal(0, program.TransparentIndex);
        Assert.Equal(SceneAlphaMode.Mask, material.AlphaMode);
        Assert.Null(evaluator.Shade(program, 0, point, 0));
    }

    /// <summary>
    ///     A texture whose BHDR +8 bit 0 is set keys texel 0 on the mesh path: the color-keyed WALL's program discards
    ///     texel 0 and its material is Mask, its base PNG's tRNS keys exactly index 0; METL, which carries no key, stays
    ///     Opaque (the near miss: keying every mesh texture, as every flat is keyed).
    /// </summary>
    [Fact]
    public void ColorKeyedTextures_KeyTexelZero_OnTheMeshPath()
    {
        var companions = F.Companions();
        companions["WALL.BSI"] = KeyedBsi();
        var (document, _) = ReadProgrammed(companions);

        var wall = Assert.Single(document.Materials, static material => material.Name == "wall palette light");
        var metl = Assert.Single(document.Materials, static material => material.Name == "metl palette light");
        Assert.Equal(0, wall.Source?.PaletteLight?.TransparentIndex);
        Assert.Equal(SceneAlphaMode.Mask, wall.AlphaMode);
        Assert.Null(metl.Source?.PaletteLight?.TransparentIndex);
        Assert.Equal(SceneAlphaMode.Opaque, metl.AlphaMode);
        var image = ScenePaletteIndexImage.Decode(document.Images[wall.Texture!.Value.ImageIndex].LegacyContent);
        Assert.Equal(0, image.Palette[0].A);
        Assert.All(image.Palette.Skip(1), static entry => Assert.Equal(255, entry.A));
    }

    /// <summary>
    ///     A refused request (the line's haze table does not read) keeps the baked variants, publishes nothing and names the
    ///     reason; the same request with its table draws programs (the near miss).
    /// </summary>
    [Fact]
    public void ARefusedRequest_KeepsTheVariants_AndSaysWhy()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var refused = Request(published) with { LineHaze = null, Refusal = "the line's haze table does not read: none" };
        var document = Read(F.LevelWithLight(), F.Companions(), refused);

        Assert.Empty(published);
        Assert.Contains(document.Materials,
            static material => material.Name.Contains(Bs6SceneLighting.RowSuffix, StringComparison.Ordinal));
        Assert.DoesNotContain(document.Materials, static material => material.Source?.PaletteLight is not null);
        Assert.Contains(document.Diagnostics, static diagnostic =>
            diagnostic.Code == Bs6SceneDiagnostics.PaletteLight &&
            diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture))
                .Contains("the line's haze table does not read: none", StringComparison.Ordinal));
        Assert.Contains(document.Nodes, static node => node.Name == "object:0");
        Assert.NotEmpty(ReadProgrammed().Document.Materials.Where(static material =>
            material.Source?.PaletteLight is not null));
    }

    /// <summary>The program of a named material.</summary>
    private static ScenePaletteLightProgram Program(ModelDocument document, string name)
    {
        return Assert.IsType<ScenePaletteLightProgram>(
            document.Materials.First(material => material.Name == name).Source?.PaletteLight);
    }

    /// <summary>A face or flat point with the face program's inputs.</summary>
    private static ScenePaletteLightPoint Point(Vector3 meshFrame, float viewDepth, int[] registered,
        ScenePaletteLightPlacement? placement, int lightByte = 0)
    {
        return new ScenePaletteLightPoint(meshFrame, viewDepth, Vector3.Zero, (input, component) => input.Name switch
        {
            Bs6ScenePaletteLight.LightByteStream => lightByte,
            Bs6ScenePaletteLight.PositionStream => component switch
            {
                0 => meshFrame.X,
                1 => meshFrame.Y,
                _ => meshFrame.Z
            },
            _ => registered[component]
        }, placement);
    }

    /// <summary>A minimal environment holding given placement records (fixture haze tables, no ramp).</summary>
    private static ScenePaletteLightEnvironment Environment(IEnumerable<ScenePaletteLightPlacement> placements)
    {
        return Bs6ScenePaletteLight.Environment("bmt.battlespire.level-light/test", Request([]), F.Ambient, [], [],
            placements, []);
    }

    private static BattlespirePointLight Litd(int record, (int X, int Y, int Z) position, int brightness, int radius)
    {
        return BattlespirePointLight.FromLitd(record,
                   new Bs6Light(record, new Bs6Vector(position.X, position.Y, position.Z), brightness, radius)) ??
               throw new InvalidOperationException("The fixture light is a point light.");
    }

    private static SceneAttributeStream Stream(ScenePrimitive primitive, string name)
    {
        return Assert.Single(primitive.Attributes, stream => stream.Name == name);
    }

    /// <summary>
    ///     The wall's planes as the record lays them out, rebuilt from its triangles: triangle t is plane t over its own
    ///     three vertices, header byte <see cref="WallLightBytes" />[t], its sphere the corners' mean and largest distance
    ///     in the mesh frame (from the vertices, not the position stream).
    /// </summary>
    private static Bs6ScenePlaneSpan[] WallSpans(ScenePrimitive wall)
    {
        var spans = new Bs6ScenePlaneSpan[wall.Indices.Count / 3];
        for (var t = 0; t < spans.Length; t++)
        {
            int[] corners = [wall.Indices[t * 3], wall.Indices[t * 3 + 1], wall.Indices[t * 3 + 2]];
            var first = corners.Min();
            Assert.Equal(2, corners.Max() - first);
            var points = corners.Order().Select(index => Bs6ScenePaletteLight.MeshFramePosition(wall.Vertices[index].Position))
                .ToArray();
            var center = (points[0] + points[1] + points[2]) / 3f;
            var radius = points.Max(point => (point - center).Length());
            spans[t] = new Bs6ScenePlaneSpan(t, (byte)WallLightBytes[t], first, 3,
                new BattlespireFaceSphere(center, radius, Vector3.UnitY));
        }

        return spans;
    }

    /// <summary>The primitive with other streams, its geometry kept.</summary>
    private static ScenePrimitive WithAttributes(ScenePrimitive primitive, SceneAttributeStream lightBytes,
        SceneAttributeStream positions)
    {
        return new ScenePrimitive(primitive.Name, primitive.Vertices, primitive.Indices, primitive.MaterialIndex)
        {
            Faces = primitive.Faces,
            PointIndices = primitive.PointIndices,
            Attributes = [lightBytes, positions]
        };
    }

    /// <summary>The near miss of the position stream: the document position, not divided by 256 into the mesh frame.</summary>
    private static SceneAttributeStream UnscaledPositions(ScenePrimitive primitive)
    {
        var bytes = new byte[primitive.Vertices.Count * 12];
        for (var k = 0; k < primitive.Vertices.Count; k++)
        {
            var position = primitive.Vertices[k].Position;
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(k * 12), position.X);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(k * 12 + 4), -position.Y);
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(k * 12 + 8), -position.Z);
        }

        return new SceneAttributeStream(Bs6ScenePaletteLight.PositionStream, Bs6ScenePaletteLight.PositionSemantic,
            SceneAttributeDomain.Vertex, SceneAttributeComponentType.Float32, 3, primitive.Vertices.Count, bytes);
    }

    private static int[] Ints(SceneAttributeStream stream)
    {
        var values = new int[stream.Count];
        for (var k = 0; k < values.Length; k++)
        {
            values[k] = BinaryPrimitives.ReadInt32LittleEndian(stream.GetTupleBytes(k));
        }

        return values;
    }

    private static Vector3 Position(SceneAttributeStream stream, int vertex)
    {
        var bytes = stream.GetTupleBytes(vertex);
        return new Vector3(BinaryPrimitives.ReadSingleLittleEndian(bytes),
            BinaryPrimitives.ReadSingleLittleEndian(bytes[4..]), BinaryPrimitives.ReadSingleLittleEndian(bytes[8..]));
    }

    /// <summary>WALL.BSI with its color key set (BHDR +8 = 1) and the coded ramp of the environment fixtures.</summary>
    private static byte[] KeyedBsi()
    {
        return XnGineTestTextureBuilder.Bsi(false, new XnGineTestTextureBuilder.BsiImage(2, 2, [[0, 2, 4, 6]],
            new byte[768], BattlespireEnvironmentTestData.HighColor(), BattlespireEnvironmentTestData.LightRamp(),
            Flags: 1));
    }
}
