using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the palette light adoption (7.4) on the retail Steam install: L1 and L6 read
///     as the world view reads them with its registry attached.
/// </summary>
/// <remarks>
///     <para>
///         <b>Plane check</b> (<see cref="Bs6SceneLighting.CheckPlane" />, read through the drawn document): at every
///         triangle's centroid of every programmed plane placement, the program reading the triangle's Face stream, its
///         record's ordinals and its interpolated Vertex stream gives the baked rule's L at that point (BMT's
///         <see cref="BattlespirePointLighting.Sample" /> takes the same mesh-frame operands in the same order, so 0
///         differences are required): L1's 14,641 lit plane placements (of 14,760; 119 are on solid color keys), its census
///         unchanged from <c>BattlespireLightingRetailTests</c> (the independent Python walk: faces by registered lights
///         7,092 / 6,581 / 861 / 176 / 25 / 17, 8 at 0x3F00). The triangle count is printed.
///     </para>
///     <para>
///         <b>Rounding measurement</b> (DESIGN 7.4, CL-S3; a measurement, its counts printed for the package's review
///         record): the programs' float32 rounded to nearest (Shared's evaluator, which the shader mirrors) against an
///         oracle of GAME.EXE's 24-bit arithmetic toward zero in the same operation order (sub_afa80 for faces, sub_8bc56
///         for flats; each product and sum carried in double, then cut toward zero to float32), at the row level, over every
///         programmed triangle's corners, centroid and three interior points and every drawn flat. A sample whose triangle
///         registers no light makes no float step and must agree; the rest are counted, never asserted, until the counts
///         decide whether variant-8 and flat rows may be called exact. The oracle scores the registration BMT already chose
///         (sub_af582 and sub_8d071's own float tests are not re-run toward zero), and its operands are BMT's
///         round-to-nearest values: the placement records' light positions (TryList's R^T (P - O) subtraction and dot
///         products) and the face corners the positions derive from are not re-run toward zero, though GAME.EXE computes
///         them at the control word 0x0C7F too, so the counts measure the light sum's rounding alone, not the whole
///         residual. The haze level is measured the same way (B4-2): Shared's float32 trunc(k (start - z)) rounded to
///         nearest (<see cref="ScenePaletteLightEvaluator.PostLevel" />) against GAME.EXE's order, trunc(-(k / w - c0)) +
///         0xF80 with k = 3840 / (far - start), c0 = k start and w = 1 / z, each step cut toward zero to float32 (w as the
///         reciprocal depth is Inferred from the formula's form, lighting doc section 10), over a depth grid of eighth
///         units from start - 2 to far + 2, for each state of the level read and for the other retail lines' far and start
///         (1,024 / 512, 2,000 / 8, 3,500 / 8; lighting doc section 10's per-level list) and HAZE.666's (1,024 / 8).
///     </para>
///     <para>
///         <b>Memory and draw census</b> (DESIGN 3.7): the programmed read holds no derived variant image, one index image
///         per distinct texture and key, against the 1,469 variants L1's baked read makes; the counts are printed.
///     </para>
///     <para>
///         <b>Color key census</b> (B4-5): the mesh path keys texel 0 by BHDR +8 bit 0 of an entry's image 0 (Assumed);
///         the BSI.BSA entries whose images disagree on that bit are counted and printed (0 makes the choice moot).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BattlespirePaletteLightRetailTests
{
    /// <summary>
    ///     The retail lines' haze far and start beside L1's and L6's (lighting doc section 10's per-level list: L2's, L5's,
    ///     l8's) and their table numbers, for the fog measurement.
    /// </summary>
    private static readonly (int Table, int Far, int Start)[] OtherHazeLines =
        [(555, 1024, 512), (444, 2000, 8), (444, 3500, 8), (666, 1024, 8)];

    /// <summary>L1's faces below 0x3F00 by registered lights (0..5), from the independent Python walk.</summary>
    private static readonly int[] L1FacesByRegisteredLights = [7092, 6581, 861, 176, 25, 17];

    /// <summary>
    ///     L1's programmed planes check through the drawn document: 14,641 plane placements, none differs; the census is
    ///     the independent walk's; the named placement nodes whose subtree draws a programmed face material are exactly the
    ///     records (a named OBJD whose mesh draws no program, such as a solid-only mesh, has none); the read checks and is
    ///     published once.
    /// </summary>
    [Fact]
    public async Task L1_TheProgramsDrawTheBakedRowAtEveryCentroid()
    {
        var (model, environment) = await LoadAsync("L1");

        using var row = JsonDocument.Parse(Assert.Single(model.NativeStates,
            static state => state.Kind == Bs6SceneNativeState.LightingKind).PayloadJson);
        var root = row.RootElement;
        var check = root.GetProperty("paletteLight").GetProperty("centroidCheck");
        Assert.Equal((14_641, 0), (check.GetProperty("planes").GetInt32(), check.GetProperty("differ").GetInt32()));
        Assert.True(check.GetProperty("triangles").GetInt32() >= 14_641 - check.GetProperty("planesWithoutTriangles")
            .GetInt32(), "every plane that draws a triangle is checked on at least one");
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"L1 plane check: {check.GetProperty("triangles").GetInt32():N0} triangles, " +
            $"{check.GetProperty("planesWithoutTriangles").GetInt32():N0} plane placements draw no triangle"));
        Assert.Equal(14_641, root.GetProperty("litPlanes").GetInt32());
        var lights = root.GetProperty("pointLights");
        Assert.Equal(L1FacesByRegisteredLights, Enumerable.Range(0, 6).Select(count =>
            lights.GetProperty("facesByRegisteredLights").GetProperty(count.ToString(CultureInfo.InvariantCulture))
                .GetInt32()));
        Assert.Equal(8, lights.GetProperty("facesAtFullLight").GetInt32());
        Assert.Empty(root.GetProperty("paletteLight").GetProperty("fallbacks").EnumerateArray());
        Assert.Empty(ScenePaletteLightValidation.CheckDocument(model, id => id == environment.Id ? environment : null));
        Assert.Equal(environment.Placements.Select(static placement => placement.InstanceId).Order(),
            ProgrammedPlacementIds(model).Order());
    }

    /// <summary>The rounding measurement over L1 and L6 (see the type remarks).</summary>
    [Fact]
    public async Task RoundingMeasurement_RoundToNearestAgainstTowardZero()
    {
        foreach (var level in new[] { "L1", "L6" })
        {
            var (model, environment) = await LoadAsync(level);
            var measured = Measure(model, environment);

            Assert.True(measured.FaceSamples > 0, level + " has programmed face samples");
            Assert.Equal(0, measured.UnlitDiffer);
            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{level}: face samples {measured.FaceSamples:N0}, of which {measured.LitSamples:N0} on triangles that " +
                $"register a light; rows differ round-to-nearest vs toward-zero on {measured.LitDiffer:N0} " +
                $"(L differs on {measured.LitLightDiffer:N0}); flats {measured.Flats:N0}, rows differ on " +
                $"{measured.FlatDiffer:N0} (L on {measured.FlatLightDiffer:N0}); the oracle's light positions are BMT's " +
                $"round-to-nearest values (TryList is not re-run toward zero)"));

            var program = Assert.IsType<ScenePaletteLightProgram>(model.Materials.First(static material =>
                material.Source?.PaletteLight is { Row.Evaluation: ScenePaletteLightEvaluation.Pixel }).Source?.PaletteLight);
            var evaluator = new ScenePaletteLightEvaluator(environment);
            for (var state = 0; state < environment.States.Count; state++)
            {
                Assert.True(environment.TryGetScalar(Bs6ScenePaletteLight.HazeFarScalar, state, out var far));
                Assert.True(environment.TryGetScalar(Bs6ScenePaletteLight.HazeStartScalar, state, out var start));
                WriteFog(level + " " + environment.States[state].Id, MeasureFog(evaluator, program, state, far, start));
            }
        }

        foreach (var (table, far, start) in OtherHazeLines)
        {
            var request = new Bs6ScenePaletteLightRequest(static _ => { }, 0, new BattlespireHazeInputs(table, far, start),
                BattlespireEnvironmentTestData.Parsed(BattlespireEnvironmentTestData.LineHazeBytes()), null, 10_000);
            var environment = Bs6ScenePaletteLight.Environment("bmt.battlespire.level-light/fog-measurement", request, 0,
                [], [], [], []);
            var program = Bs6ScenePaletteLight.FaceProgram(environment.Id, new string('0', 64), "htbl/unused", false);
            WriteFog(request.Haze.Describe(),
                MeasureFog(new ScenePaletteLightEvaluator(environment), program, 0, far, start));
        }
    }

    /// <summary>
    ///     The color key census (see the type remarks): every BSI.BSA entry's images by BHDR +8 bit 0; the entries of
    ///     several images whose images disagree on it are counted and printed, never asserted.
    /// </summary>
    [Fact]
    public void ColorKeyCensus_CountsEntriesWhoseImagesDisagree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        var path = Path.Combine(gameData, "BSI.BSA");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("BSI.BSA"));
        using var archive = ArchiveReader.Open(path);

        var entries = 0;
        var multiImage = 0;
        var keyed = 0;
        var unreadable = 0;
        var disagreeing = new List<string>();
        foreach (var entryPath in archive.EnumerateFilePaths())
        {
            var name = entryPath[(entryPath.LastIndexOfAny(['\\', '/']) + 1)..];
            if (!BsiFile.IsBsiFileName(name) || archive.ReadFile(entryPath) is not { } bytes)
            {
                continue;
            }

            entries++;
            BsiFileHeaders headers;
            try
            {
                headers = BsiFile.ReadHeaders(bytes, name);
            }
            catch (InvalidDataException)
            {
                unreadable++;
                continue;
            }

            var bits = headers.Images.Select(image =>
                BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(image.HeaderOffset + 8)) & 1).ToArray();
            keyed += bits.Length > 0 && bits[0] != 0 ? 1 : 0;
            if (bits.Length > 1)
            {
                multiImage++;
                if (bits.Distinct().Count() > 1)
                {
                    disagreeing.Add(name);
                }
            }
        }

        Assert.True(entries > 0, "BSI.BSA holds BSI entries");
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"BSI.BSA: {entries:N0} BSI entries ({unreadable:N0} unreadable), {keyed:N0} keyed by image 0, " +
            $"{multiImage:N0} of several images, {disagreeing.Count:N0} whose images disagree on BHDR +8 bit 0" +
            $"{(disagreeing.Count == 0 ? string.Empty : ": " + string.Join(", ", disagreeing.Take(32)))}"));
    }

    /// <summary>The memory and draw census over L1 and L6 (see the type remarks).</summary>
    [Fact]
    public async Task MemoryCensus_OneIndexImagePerTexture_NoVariants()
    {
        foreach (var level in new[] { "L1", "L6" })
        {
            var (model, environment) = await LoadAsync(level);
            Assert.DoesNotContain(model.Images, static image => image.Source?.Derivation?.Recipe == Bs6SceneLighting.RecipeId);
            var indexBytes = environment.Images.Values.Sum(static image => (long)image.Width * image.Height);
            var tableBytes = environment.Tables.Sum(static table => (long)table.Content.ByteLength);
            var recordValues = environment.Placements.Sum(static placement =>
                placement.Streams.Sum(static stream => (long)stream.Values.Count));
            var programmed = model.Materials.Count(static material => material.Source?.PaletteLight is not null);
            if (level == "L1")
            {
                Assert.True(environment.Images.Count < 1469, "fewer index images than L1's 1,469 variants");
            }

            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{level}: {programmed:N0} programmed materials, {model.Meshes.Count:N0} meshes, " +
                $"{environment.Images.Count:N0} index images ({indexBytes:N0} bytes), {environment.Tables.Count:N0} " +
                $"tables ({tableBytes:N0} bytes), {environment.Placements.Count:N0} placement records " +
                $"({recordValues * 4:N0} bytes of registered ordinals)"));
        }
    }

    /// <summary>
    ///     The placement ids whose node, the nearest named OBJD ancestor of a node drawing a programmed face (Pixel)
    ///     material, the route maps to a record.
    /// </summary>
    private static HashSet<ulong> ProgrammedPlacementIds(ModelDocument model)
    {
        var parents = Enumerable.Repeat(-1, model.Nodes.Count).ToArray();
        for (var node = 0; node < model.Nodes.Count; node++)
        {
            foreach (var child in model.Nodes[node].Children)
            {
                parents[child] = node;
            }
        }

        var ids = new HashSet<ulong>();
        for (var node = 0; node < model.Nodes.Count; node++)
        {
            if (model.Nodes[node].MeshIndex is not { } meshIndex ||
                !model.Meshes[meshIndex].Primitives.Any(primitive => primitive.MaterialIndex is { } material &&
                    model.Materials[material].Source?.PaletteLight is
                        { Row.Evaluation: ScenePaletteLightEvaluation.Pixel }))
            {
                continue;
            }

            for (var current = node; current >= 0; current = parents[current])
            {
                if (WorldScenePlacementName.TryParse(model.Nodes[current].Name, out var id, out _))
                {
                    if (id >> 56 == Bs6ScenePaletteLight.PlacementCategory)
                    {
                        ids.Add(id);
                    }

                    break;
                }
            }
        }

        return ids;
    }

    /// <summary>The fog levels of one state over the depth grid (see the type remarks): samples, differences, largest.</summary>
    private static (int Samples, int Differ, long Largest) MeasureFog(ScenePaletteLightEvaluator evaluator,
        ScenePaletteLightProgram program, int state, long far, long start)
    {
        var samples = 0;
        var differ = 0;
        var largest = 0L;
        for (var step = 0; start - 2 + step / 8.0 <= far + 2; step++)
        {
            var z = (float)(start - 2 + step / 8.0);
            var nearest = evaluator.PostLevel(program, z, state);
            var towardZero = TowardZeroFog(z, start, far);
            samples++;
            if (nearest != towardZero)
            {
                differ++;
                largest = Math.Max(largest, Math.Abs((nearest ?? 0) - (towardZero ?? 0)));
            }
        }

        return (samples, differ, largest);
    }

    /// <summary>
    ///     GAME.EXE's fog level in its own order (lighting doc section 10): fog = trunc(-(k / w - c0)) + 0xF80, k = 3840 /
    ///     (far - start), c0 = k start, w = 1 / z, every step cut toward zero to float32; null where no haze applies.
    /// </summary>
    private static long? TowardZeroFog(float z, long start, long far)
    {
        if (start == BattlespireHaze.NoStart || start >= far || z <= start)
        {
            return null;
        }

        if (z >= far)
        {
            return BattlespireHaze.FarLevel;
        }

        var k = TowardZero(BattlespireHaze.FogSpan / (far - start));
        var c0 = TowardZero((double)k * start);
        var w = TowardZero(1d / z);
        var depth = TowardZero((double)k / w);
        var difference = TowardZero((double)depth - c0);
        var fog = -(long)Math.Truncate((double)difference) + BattlespireHaze.FogBias;
        return (fog & BattlespireHaze.LevelMask) >> BattlespireHaze.LevelShift;
    }

    private static void WriteFog(string label, (int Samples, int Differ, long Largest) measured)
    {
        Assert.True(measured.Samples > 0, label + " has fog samples");
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{label} haze: {measured.Samples:N0} depths, the level differs round-to-nearest vs toward-zero on " +
            $"{measured.Differ:N0} (largest difference {measured.Largest})"));
    }

    /// <summary>A level's model as the world view reads it with its registry attached, and the environment it published.</summary>
    private static async Task<(ModelDocument Model, ScenePaletteLightEnvironment Environment)> LoadAsync(string stem)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var gameData = RealAssetPaths.Classics.Battlespire();
        Assert.SkipWhen(gameData is null, RealAssetPaths.SkipMessage("An Elder Scrolls Legend: Battlespire"));
        Assert.SkipWhen(!File.Exists(Path.Combine(gameData, "BS6.BSA")), RealAssetPaths.SkipMessage("BS6.BSA"));
        var token = TestContext.Current.CancellationToken;
        var published = new List<ScenePaletteLightEnvironment>();
        await using var source = BattlespireWorldSource.Open(gameData);
        source.AttachPaletteLights(published.Add);
        await source.LoadCatalogAsync(token);
        var model = Assert.IsType<ModelDocument>(
            await source.Content.LoadModelAsync("battlespire/level/" + stem, token));
        return (model, Assert.Single(published));
    }

    /// <summary>Walks every programmed primitive of every placement and every drawn flat (see the type remarks).</summary>
    private static Measured Measure(ModelDocument model, ScenePaletteLightEnvironment environment)
    {
        var measured = new Measured();
        var evaluator = new ScenePaletteLightEvaluator(environment);
        var ambient = environment.Scalars[Bs6ScenePaletteLight.AmbientScalar];
        var parents = Enumerable.Repeat(-1, model.Nodes.Count).ToArray();
        for (var node = 0; node < model.Nodes.Count; node++)
        {
            foreach (var child in model.Nodes[node].Children)
            {
                parents[child] = node;
            }
        }

        for (var node = 0; node < model.Nodes.Count; node++)
        {
            if (model.Nodes[node].MeshIndex is not { } meshIndex)
            {
                continue;
            }

            var mesh = model.Meshes[meshIndex];
            var placement = PlacementOf(model, parents, node, environment);
            for (var p = 0; p < mesh.Primitives.Count; p++)
            {
                var primitive = mesh.Primitives[p];
                if (primitive.MaterialIndex is not { } materialIndex ||
                    model.Materials[materialIndex].Source?.PaletteLight is not { } program)
                {
                    continue;
                }

                if (program.Row.Evaluation == ScenePaletteLightEvaluation.Instance)
                {
                    MeasureFlat(measured, evaluator, environment, program, World(model, parents, node), ambient);
                    continue;
                }

                MeasureFaces(measured, evaluator, program, primitive, mesh.Name, p,
                    Assert.IsType<ScenePaletteLightPlacement>(placement), (int)ambient);
            }
        }

        return measured;
    }

    private static void MeasureFaces(Measured measured, ScenePaletteLightEvaluator evaluator,
        ScenePaletteLightProgram program, ScenePrimitive primitive, string meshName, int primitiveIndex,
        ScenePaletteLightPlacement placement, int ambient)
    {
        var bytes = primitive.Attributes.Single(static stream =>
            stream.Name == Bs6ScenePaletteLight.LightByteStream);
        var positions = primitive.Attributes.Single(static stream =>
            stream.Name == Bs6ScenePaletteLight.PositionStream);
        var registered = Assert.IsType<ScenePaletteLightPlacementStream>(
            placement.FindStream(meshName, primitiveIndex, Bs6ScenePaletteLight.RegisteredStream));
        var indices = primitive.Indices;
        for (var t = 0; t < indices.Count / 3; t++)
        {
            var lightByte = BinaryPrimitives.ReadInt32LittleEndian(bytes.GetTupleBytes(t));
            var ordinals = registered.Values.Skip(t * 5).Take(5).ToArray();
            var a = Position(positions, indices[t * 3]);
            var b = Position(positions, indices[t * 3 + 1]);
            var c = Position(positions, indices[t * 3 + 2]);
            Vector3[] samples =
            [
                a, b, c, (a + b + c) / 3, a * 0.5f + b * 0.25f + c * 0.25f, a * 0.25f + b * 0.5f + c * 0.25f,
                a * 0.25f + b * 0.25f + c * 0.5f
            ];
            var lit = ordinals[0] >= 0;
            foreach (var at in samples)
            {
                var nearest = evaluator.Light(program.Row, Point(at, lightByte, ordinals, placement), 0);
                var towardZero = TowardZeroFace(placement, ordinals, at, lightByte, ambient);
                measured.FaceSamples++;
                if (!lit)
                {
                    measured.UnlitDiffer += nearest == towardZero ? 0 : 1;
                    continue;
                }

                measured.LitSamples++;
                measured.LitLightDiffer += nearest == towardZero ? 0 : 1;
                measured.LitDiffer += nearest >> 9 == towardZero >> 9 ? 0 : 1;
            }
        }
    }

    private static void MeasureFlat(Measured measured, ScenePaletteLightEvaluator evaluator,
        ScenePaletteLightEnvironment environment, ScenePaletteLightProgram program, Matrix4x4 world, long ambient)
    {
        var point = ScenePaletteLightPoint.ForInstance(environment, world, Vector3.Zero, Vector3.Zero, -Vector3.UnitZ);
        var nearest = evaluator.Light(program.Row, point, 0);
        Assert.True(environment.TryGetLightSet(Bs6ScenePaletteLight.LightSet, 0, out var set));
        var towardZero = (int)ambient;
        foreach (var light in set!.Lights)
        {
            var d2 = LengthSquared(Sub((float)light.Position.X, point.Position.X),
                Sub((float)light.Position.Y, point.Position.Y), Sub((float)light.Position.Z, point.Position.Z));
            if (d2 < (float)light.RadiusSquared)
            {
                towardZero += (int)Sub((float)light.Intensity, Mul((float)light.Slope, d2));
                if (towardZero >= BsiLightRamp.MaximumLight)
                {
                    towardZero = BsiLightRamp.MaximumLight;
                    break;
                }
            }
        }

        measured.Flats++;
        measured.FlatLightDiffer += nearest == towardZero ? 0 : 1;
        measured.FlatDiffer += nearest >> 9 == towardZero >> 9 ? 0 : 1;
    }

    /// <summary>sub_afa80 toward zero: the registered lights' d^2 (the second and third exchanged when five), the sum.</summary>
    private static int TowardZeroFace(ScenePaletteLightPlacement placement, int[] ordinals, Vector3 at, int lightByte,
        int ambient)
    {
        var faceLight = Math.Min((lightByte << 8) + ambient, BsiLightRamp.MaximumLight);
        if (faceLight >= BsiLightRamp.MaximumLight)
        {
            return BsiLightRamp.MaximumLight;
        }

        var lights = ordinals.TakeWhile(static ordinal => ordinal >= 0).Select(ordinal => placement.Lights[ordinal])
            .ToArray();
        var distances = lights.Select(light => LengthSquared(Sub(light.Position.X, at.X), Sub(light.Position.Y, at.Y),
            Sub(light.Position.Z, at.Z))).ToArray();
        if (distances.Length == 5)
        {
            (distances[1], distances[2]) = (distances[2], distances[1]);
        }

        var sum = 0f;
        for (var i = 0; i < lights.Length; i++)
        {
            if (distances[i] <= (float)lights[i].RadiusSquared)
            {
                sum = Add(Sub((float)lights[i].Intensity, Mul((float)lights[i].Slope, distances[i])), sum);
            }
        }

        return Math.Clamp((int)sum + faceLight, 0, BsiLightRamp.MaximumLight);
    }

    private static float LengthSquared(float x, float y, float z)
    {
        return Add(Add(Mul(x, x), Mul(y, y)), Mul(z, z));
    }

    private static float Mul(float a, float b)
    {
        return TowardZero((double)a * b);
    }

    private static float Add(float a, float b)
    {
        return TowardZero((double)a + b);
    }

    private static float Sub(float a, float b)
    {
        return TowardZero((double)a - b);
    }

    /// <summary>The float32 next to <paramref name="exact" /> toward zero (24-bit precision, rounding toward zero).</summary>
    private static float TowardZero(double exact)
    {
        var nearest = (float)exact;
        if (double.IsFinite(exact) && Math.Abs((double)nearest) > Math.Abs(exact))
        {
            nearest = exact > 0 ? MathF.BitDecrement(nearest) : MathF.BitIncrement(nearest);
        }

        return nearest;
    }

    private static ScenePaletteLightPlacement? PlacementOf(ModelDocument model, int[] parents, int node,
        ScenePaletteLightEnvironment environment)
    {
        for (var current = node; current >= 0; current = parents[current])
        {
            if (WorldScenePlacementName.TryParse(model.Nodes[current].Name, out var id, out var ordinal))
            {
                return environment.FindPlacement(id, ordinal);
            }
        }

        return null;
    }

    private static Matrix4x4 World(ModelDocument model, int[] parents, int node)
    {
        var world = Matrix4x4.Identity;
        for (var current = node; current >= 0; current = parents[current])
        {
            world *= model.Nodes[current].LocalTransform;
        }

        return world;
    }

    private static ScenePaletteLightPoint Point(Vector3 at, int lightByte, int[] ordinals,
        ScenePaletteLightPlacement placement)
    {
        return new ScenePaletteLightPoint(at, 0, Vector3.Zero, (input, component) => input.Name switch
        {
            Bs6ScenePaletteLight.LightByteStream => lightByte,
            Bs6ScenePaletteLight.PositionStream => component switch
            {
                0 => at.X,
                1 => at.Y,
                _ => at.Z
            },
            _ => ordinals[component]
        }, placement);
    }

    private static Vector3 Position(SceneAttributeStream stream, int vertex)
    {
        var bytes = stream.GetTupleBytes(vertex);
        return new Vector3(BinaryPrimitives.ReadSingleLittleEndian(bytes),
            BinaryPrimitives.ReadSingleLittleEndian(bytes[4..]), BinaryPrimitives.ReadSingleLittleEndian(bytes[8..]));
    }

    /// <summary>The measurement's counts.</summary>
    private sealed class Measured
    {
        public int FaceSamples { get; set; }

        public int LitSamples { get; set; }

        public int LitDiffer { get; set; }

        public int LitLightDiffer { get; set; }

        public int UnlitDiffer { get; set; }

        public int Flats { get; set; }

        public int FlatDiffer { get; set; }

        public int FlatLightDiffer { get; set; }
    }
}
