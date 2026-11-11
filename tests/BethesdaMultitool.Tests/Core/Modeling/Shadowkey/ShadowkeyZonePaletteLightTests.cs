using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     The Shadowkey palette light programs (palette light adoption 7.3, <see cref="ShadowkeyZonePaletteLight" />): the
///     clamp-once vectors with Shadowkey's own program and tables, the player light by Chebyshev cell distance, the fog
///     vectors, the RGB444 output, and the lit terrain on builder zones (its streams, its validation, the stand-in's
///     rows as a control). Every expected value is derived by hand in the comments from
///     docs/formats/shadowkey-6r51-zone-textures-20261026.md sections 5 and 6; each near miss is its own computation.
/// </summary>
public sealed class ShadowkeyZonePaletteLightTests
{
    private const string Digest = "0000000000000000000000000000000000000000000000000000000000000000";

    /// <summary>
    ///     The clamp runs once, after every term (CL-S6): a stored cell light 0x200 in the camera's own cell (+12 levels,
    ///     0xC00) at zero depth is 0x200 + 0xC00 = 0xE00, row 14 + k = 15 with k = 1. Near miss: the staged corner light,
    ///     already clamped to 0x400 before the terms, gives 0x1000, row 17.
    /// </summary>
    [Fact]
    public void TheClampRunsOnceAfterEveryTerm_NotOnTheStoredLight()
    {
        var (evaluator, program) = Vectors();
        var eye = CellEye(5, 7);

        Assert.Equal(0xE00, evaluator.Light(program.Row, Point(0x200, 5, 7, 1, eye, 0), 0));
        Assert.Equal(15, Row(evaluator, program, 0x200, 5, 7, 1, eye, 0));
        // Near miss: the pre-clamped base (ShadowkeyZoneShading.CornerLight's [0x400, 0x3F00]).
        var preClamped = Math.Clamp(0x200, ShadowkeyZoneShading.MinimumLight, ShadowkeyZoneShading.MaximumLight);
        Assert.Equal(0x400, preClamped);
        Assert.Equal(17, Row(evaluator, program, preClamped, 5, 7, 1, eye, 0));
    }

    /// <summary>
    ///     The depth term is minus floor(z) / 2 before the clamp: at z = 1024 the same vertex is 0x200 - 0x200 + 0xC00 =
    ///     0xC00, row 12 + 1 = 13 (near miss, pre-clamped: 0x400 - 0x200 + 0xC00 = 0xE00, row 15). Far from the camera at
    ///     z = 2048, 0x100 - 0x400 = -0x300 clamps to 0x400, row 4 + 1 = 5 (near miss, no lower bound: (-0x300 &gt;&gt; 8) +
    ///     1 = -2). A full stored light in the camera's cell, 0x3F00 + 0xC00, clamps to 0x3F00, row 63 + 1 = 64.
    /// </summary>
    [Fact]
    public void TheDepthTerm_FallsOneRowPerTwoTiles_AndTheClampBoundsBothEnds()
    {
        var (evaluator, program) = Vectors();
        var eye = CellEye(5, 7);

        Assert.Equal(13, Row(evaluator, program, 0x200, 5, 7, 1, eye, 1024));
        Assert.Equal(15, Row(evaluator, program, 0x400, 5, 7, 1, eye, 1024));
        Assert.Equal(0x400, evaluator.Light(program.Row, Point(0x100, 5, 7, 1, Far, 2048), 0));
        Assert.Equal(5, Row(evaluator, program, 0x100, 5, 7, 1, Far, 2048));
        Assert.NotEqual(5, ((0x100 - 2048 / 2) >> 8) + 1);
        Assert.Equal(0x3F00, evaluator.Light(program.Row, Point(0x3F00, 5, 7, 1, eye, 0), 0));
        Assert.Equal(64, Row(evaluator, program, 0x3F00, 5, 7, 1, eye, 0));
    }

    /// <summary>
    ///     The player light: +12, +8, +4 levels at Chebyshev distance 0, 1, 2 between the camera's cell and the passed
    ///     cell (5, 7), nothing from 3. A stored 0x1000 at zero depth is 0x1C00, 0x1800, 0x1400, 0x1000 for cameras in
    ///     cells (5, 7), (6, 8), (3, 9) and (8, 4). Near miss: a Euclidean reading puts (3, 9) at 2.83 and (8, 4) at 4.24,
    ///     and the camera at (6, 8)'s far corner (1791, 2303) is still in cell (6, 8): floor(E / 256), not rounded.
    /// </summary>
    [Fact]
    public void ThePlayerLight_FollowsTheChebyshevCellDistance()
    {
        var (evaluator, program) = Vectors();

        Assert.Equal(0x1C00, evaluator.Light(program.Row, Point(0x1000, 5, 7, 0, CellEye(5, 7), 0), 0));
        Assert.Equal(0x1800, evaluator.Light(program.Row, Point(0x1000, 5, 7, 0, CellEye(6, 8), 0), 0));
        Assert.Equal(0x1800,
            evaluator.Light(program.Row, Point(0x1000, 5, 7, 0, new Vector3(1791.9f, 2303.9f, 0), 0), 0));
        Assert.Equal(0x1400, evaluator.Light(program.Row, Point(0x1000, 5, 7, 0, CellEye(3, 9), 0), 0));
        Assert.Equal(0x1000, evaluator.Light(program.Row, Point(0x1000, 5, 7, 0, CellEye(8, 4), 0), 0));
        // The engine frame is the document's (x, row, height): the camera's height does not move its cell.
        Assert.Equal(0x1C00,
            evaluator.Light(program.Row, Point(0x1000, 5, 7, 0, CellEye(5, 7) + new Vector3(0, 0, 4096), 0), 0));
    }

    /// <summary>
    ///     The fog level is min(15, (floor(z) x 5,461) &gt;&gt; 20), W+0x5C8 = 0x10000 / 12 as an integer (Inferred): 0 at
    ///     z 0, 1 at 256 (1,398,016 &gt;&gt; 20), 14 at 2,880 (11.25 tiles, 15,727,680 &lt; 15 x 2^20), 15 at 2,881 and
    ///     capped at 15 at 100,000 (still inside the 32-bit product, which wraps from 393,233). Near miss: the exact real 65,536 / 12 reaches 15 at 2,880 already.
    /// </summary>
    [Fact]
    public void TheFogLevel_IsTheIntegerScaleShiftedTwenty_CappedAtFifteen()
    {
        var (evaluator, program) = Vectors();

        Assert.Equal(0, evaluator.PostLevel(program, 0, 0));
        Assert.Equal(1, evaluator.PostLevel(program, 256, 0));
        Assert.Equal(14, evaluator.PostLevel(program, 2_880, 0));
        Assert.Equal(15, evaluator.PostLevel(program, 2_881, 0));
        Assert.Equal(15, evaluator.PostLevel(program, 100_000, 0));
        Assert.Equal(15, Math.Min(15, 2_880L * 65_536 / 12 >> 20));
    }

    /// <summary>
    ///     The whole pixel: texel 6 of a vertex lit 0xE00 with k = 1 shows the .zlu entry of row 15, (15 &lt;&lt; 7) | 6 =
    ///     0x786 on the recognizable table, at fog level 0 the same code, decoded (7, 8, 6) x 17 = (119, 136, 102). At
    ///     z = 2,881 the light is 0xE00 - 1,440 = 0x860, row 9, entry 0x486, and fog level 15 blends each channel with the
    ///     fog color (10, 10, 11): (4 + 150) &gt;&gt; 4 = 9, (8 + 150) &gt;&gt; 4 = 9, (6 + 165) &gt;&gt; 4 = 10, so (153,
    ///     153, 170). Near miss: the code before the fog, (68, 136, 102). The output widens 4 bits x 17: 0x0F80 is (255,
    ///     136, 0).
    /// </summary>
    [Fact]
    public void APixel_ShowsTheRowsCodeThroughTheFog_Times17()
    {
        var (evaluator, program) = Vectors();
        var eye = CellEye(5, 7);

        Assert.Equal(new ScenePaletteEntry(119, 136, 102, 255),
            evaluator.Shade(program, 6, Point(0x200, 5, 7, 1, eye, 0), 0));
        Assert.Equal(new ScenePaletteEntry(153, 153, 170, 255),
            evaluator.Shade(program, 6, Point(0x200, 5, 7, 1, eye, 2_881), 0));
        Assert.Equal(new ScenePaletteEntry(68, 136, 102, 255), evaluator.Decode(program, 0x486, 0));
        Assert.Equal(new ScenePaletteEntry(255, 136, 0, 255), evaluator.Decode(program, 0x0F80, 0));
    }

    /// <summary>
    ///     The world view's lit terrain on a builder zone (stored lights 0x200, below the clamp): one primitive per
    ///     texture, its face list its triangles, the stored light (0x200, not the staged 0x400) and the passed cell per
    ///     vertex, k per triangle, one programmed material per texture, no light-row variant, and the document passes
    ///     Shared's rules. Near miss: the same zone read without a request draws its variants and no program.
    /// </summary>
    [Fact]
    public void ALitTerrain_CarriesTheStoredLightPerVertex_AndValidates()
    {
        var files = new ShadowkeyTestBuilder.Zone { Lights = Enumerable.Repeat((ushort)0x200, 16).ToArray() }.Build();

        var lit = ReadGeometry(files, new ShadowkeyZoneLightRequest(ShadowkeyZoneLightProgram.VertexLight));
        var plain = ReadGeometry(files, null);

        var environment = Assert.IsType<ScenePaletteLightEnvironment>(lit.Environment);
        Assert.Empty(ScenePaletteLightValidation.CheckDocument(lit.Document, Resolver(environment)));
        var primitives = Terrain(lit.Document).ToList();
        Assert.NotEmpty(primitives);
        Assert.All(primitives, primitive =>
        {
            Assert.StartsWith("lit/ztx", primitive.Name, StringComparison.Ordinal);
            var triangles = primitive.Indices.Count / 3;
            Assert.Equal(triangles, Assert.IsType<SceneFaceList>(primitive.Faces).FaceCount);
            Assert.All(Ints(primitive, ShadowkeyZonePaletteLight.LightStream), static light => Assert.Equal(0x200, light));
            Assert.Equal(2 * primitive.Vertices.Count, Ints(primitive, ShadowkeyZonePaletteLight.CellStream).Count);
            Assert.Equal(triangles, Ints(primitive, ShadowkeyZonePaletteLight.OffsetStream).Count);
            var program = lit.Document.Materials[primitive.MaterialIndex!.Value].Source?.PaletteLight;
            Assert.Equal(ScenePaletteLightEvaluation.Vertex, Assert.IsType<ScenePaletteLightProgram>(program).Row.Evaluation);
        });
        Assert.Equal(primitives.Select(static p => p.Name).Distinct().Count(),
            lit.Document.Materials.Count(static m => m.Source?.PaletteLight is not null));
        Assert.DoesNotContain(lit.Document.Images, static i => i.Source?.Container == ShadowkeyModelImages.LightRowContainer);
        Assert.Equal(Triangles(plain.Document), Triangles(lit.Document));

        // Near miss: the unrequested read keeps the light-row variants and names no environment.
        Assert.Null(plain.Environment);
        Assert.Contains(plain.Document.Images, static i => i.Source?.Container == ShadowkeyModelImages.LightRowContainer);
        Assert.DoesNotContain(plain.Document.Materials, static m => m.Source?.PaletteLight is not null);
        Assert.Equal(ShadowkeyZoneLightProgram.VertexLight, ShadowkeyPaletteLightEnvironment.Program);
    }

    /// <summary>
    ///     The terrain row of a lit read states the program it draws (rule, revision, program, environment id and digest,
    ///     streams, fog, what is not drawn), and its light, fog and quad facts follow that program: the vertex light's rule,
    ///     the fog drawn per pixel, the face list, no variant list. The light rule and the first item not drawn name
    ///     the span rule as Emulated (inclusive at 0x800); the October wording ("read, not emulated", no 0x800, an
    ///     item without "Emulated") fails those pins. The 4-row difference is a tested sample with no bound
    ///     established: a rule that says "up to 4" fails. The diagnostics state what is drawn under their own code
    ///     (<see cref="ShadowkeyZonePaletteLight.DrawnDiagnostic" />). Near miss: the unrequested read of the same zone has
    ///     no <c>paletteLight</c> member, the stand-in's light rule, the fog not drawn, its variant list and no such
    ///     diagnostic. (The fallback, a lit document Shared's checks refuse, read again with the variants and stated
    ///     <c>drawn</c> false, is not reached by any builder zone this suite can make and stays untested here.)
    /// </summary>
    [Fact]
    public void TheTerrainRow_StatesTheProgramDrawn_AndAnUnrequestedReadKeepsTheVariantsRow()
    {
        var files = new ShadowkeyTestBuilder.Zone { Lights = Enumerable.Repeat((ushort)0x200, 16).ToArray() }.Build();

        var lit = ReadGeometry(files, new ShadowkeyZoneLightRequest(ShadowkeyZoneLightProgram.VertexLight));
        var plain = ReadGeometry(files, null);

        var environment = Assert.IsType<ScenePaletteLightEnvironment>(lit.Environment);
        var row = TerrainRow(lit.Document);
        var paletteLight = row["paletteLight"]!;
        Assert.True(paletteLight["drawn"]!.GetValue<bool>());
        Assert.Equal(ShadowkeyZonePaletteLight.RuleId, paletteLight["rule"]!.GetValue<string>());
        Assert.Equal(ScenePaletteLightProgram.Revision, paletteLight["programRevision"]!.GetValue<string>());
        Assert.Equal("vertex-light", paletteLight["program"]!.GetValue<string>());
        Assert.Equal(environment.Id, paletteLight["environment"]!.GetValue<string>());
        Assert.Equal(environment.Digest, paletteLight["environmentDigest"]!.GetValue<string>());
        Assert.Equal(new[]
            {
                ShadowkeyZonePaletteLight.LightStream, ShadowkeyZonePaletteLight.CellStream,
                ShadowkeyZonePaletteLight.OffsetStream
            },
            paletteLight["streams"]!.AsArray().Select(static s => s!.GetValue<string>()));
        Assert.StartsWith("per pixel", paletteLight["fog"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(ShadowkeyZonePaletteLight.NotDrawn(ShadowkeyZoneLightProgram.VertexLight),
            paletteLight["notDrawn"]!.AsArray().Select(static s => s!.GetValue<string>()));
        Assert.Equal(ShadowkeyZonePaletteLight.VertexLightRule, row["lightRule"]!.GetValue<string>());
        var lightRule = row["lightRule"]!.GetValue<string>();
        Assert.Contains("Emulated", lightRule, StringComparison.Ordinal);
        Assert.Contains("0x800", lightRule, StringComparison.Ordinal);
        Assert.DoesNotContain("not emulated", lightRule, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("as many as 4 rows", lightRule, StringComparison.Ordinal);
        Assert.Contains("no bound is established", lightRule, StringComparison.Ordinal);
        Assert.DoesNotContain("up to 4", lightRule, StringComparison.Ordinal);
        var firstNotDrawn = paletteLight["notDrawn"]!.AsArray()[0]!.GetValue<string>();
        Assert.Contains("Emulated", firstNotDrawn, StringComparison.Ordinal);
        Assert.Contains("one row per shallow span", firstNotDrawn, StringComparison.Ordinal);
        Assert.StartsWith("drawn per pixel", row["fogCurve"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Contains("face list", row["sourceQuad"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.DoesNotContain("no face list", row["sourceQuad"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.False(row.AsObject().ContainsKey("variants"));
        var codes = lit.Document.Diagnostics.Select(static d => d.Code).ToList();
        Assert.Contains(ShadowkeyZonePaletteLight.DrawnDiagnostic, codes);
        Assert.Contains(ShadowkeyModelDiagnostics.ViewTermsNotDrawn, codes);
        Assert.DoesNotContain(ShadowkeyModelDiagnostics.LightPerTriangle, codes);

        // Near miss: the unrequested read keeps the October 26 row and diagnostics.
        var plainRow = TerrainRow(plain.Document);
        Assert.False(plainRow.AsObject().ContainsKey("paletteLight"));
        Assert.Equal(ShadowkeyZoneShading.LightRule, plainRow["lightRule"]!.GetValue<string>());
        Assert.StartsWith("not drawn", plainRow["fogCurve"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.NotEmpty(plainRow["variants"]!.AsArray());
        var plainCodes = plain.Document.Diagnostics.Select(static d => d.Code).ToList();
        Assert.DoesNotContain(ShadowkeyZonePaletteLight.DrawnDiagnostic, plainCodes);
        Assert.Contains(ShadowkeyModelDiagnostics.LightPerTriangle, plainCodes);
    }

    /// <summary>
    ///     The cell and offset streams per triangle, on a builder zone whose four interior cells carry k = 1 (1, 1), 2
    ///     (2, 1), 3 (1, 2) and 0 (2, 2) (cell flags 0x10, 0x20, 0x30, 0) and every stored light 0x1000: each triangle (a
    ///     floor, an underside or a top of a flat zone, so it lies inside its own cell) carries its cell as the passed cell
    ///     at all three vertices, (column, row), and that cell's k. At zero depth with the camera out of range its row is
    ///     (0x1000 &gt;&gt; 8) + k = 16 + k; with the camera in cell (1, 1) it is 12 levels higher in that cell (0x1C00) and
    ///     8 higher in the three others (0x1800, Chebyshev distance 1), no clamp in reach. Near misses: the corner instead
    ///     of the passed cell differs between a triangle's vertices; column and row swapped exchange (2, 1) and (1, 2),
    ///     whose k differ; k dropped gives row 16 everywhere.
    /// </summary>
    [Fact]
    public void TheCellAndOffsetStreams_NameThePassedCellAndItsK_AndThePlayerLightFollowsIt()
    {
        var cells = Enumerable.Repeat(((byte)0, (ushort)0), 16).ToArray();
        cells[1 * 4 + 1] = (0x10, 0);
        cells[1 * 4 + 2] = (0x20, 0);
        cells[2 * 4 + 1] = (0x30, 0);
        var expectedK = new Dictionary<(int, int), int> { [(1, 1)] = 1, [(2, 1)] = 2, [(1, 2)] = 3, [(2, 2)] = 0 };
        var files = new ShadowkeyTestBuilder.Zone
        {
            Cells = cells, Lights = Enumerable.Repeat((ushort)0x1000, 16).ToArray()
        }.Build();

        var lit = ReadGeometry(files, new ShadowkeyZoneLightRequest(ShadowkeyZoneLightProgram.VertexLight));
        var far = CentroidRows(lit, Far);
        var near = CentroidRows(lit, CellEye(1, 1));

        var seen = new HashSet<(int, int)>();
        var t = 0;
        foreach (var primitive in Terrain(lit.Document))
        {
            var passed = Ints(primitive, ShadowkeyZonePaletteLight.CellStream);
            var offsets = Ints(primitive, ShadowkeyZonePaletteLight.OffsetStream);
            for (var triangle = 0; triangle < offsets.Count; triangle++, t++)
            {
                var centroid = (primitive.Vertices[3 * triangle].Position + primitive.Vertices[3 * triangle + 1].Position +
                                primitive.Vertices[3 * triangle + 2].Position) / 3;
                var cell = ((int)MathF.Floor(centroid.X / 256), (int)MathF.Floor(centroid.Y / 256));
                for (var corner = 0; corner < 3; corner++)
                {
                    var v = 3 * triangle + corner;
                    Assert.Equal(cell, (passed[2 * v], passed[2 * v + 1]));
                }

                Assert.Equal(expectedK[cell], offsets[triangle]);
                Assert.Equal(16L + expectedK[cell], far[t].Row);
                Assert.Equal(far[t].Row + (cell == (1, 1) ? 12 : 8), near[t].Row);
                seen.Add(cell);
            }
        }

        Assert.Equal(far.Count, t);
        Assert.Equal(expectedK.Keys.Order(), seen.Order());
    }

    /// <summary>
    ///     Control: evaluated at each triangle's centroid at zero view distance with the camera's cell out of range, the
    ///     vertex light gives the stand-in's row, floor((L0 + L1 + L2) / 3) &gt;&gt; 8 + k = (L0 + L1 + L2) / 768 + k on the
    ///     clamped corner lights, triangle for triangle against the Constant program's row stream and, per texture and row,
    ///     against the variants' primitives. Stored lights run 0x100 to 0x3F00, and corner (1, 1) (index 5, drawn by all
    ///     four interior cells) is set to 0x100, so a drawn vertex lies below the clamp (its vertex light clamps to 0x400
    ///     after the terms, the stand-in's corner light before them) and corner (1, 2) (index 9) sits at the maximum 0x3F00.
    ///     The upper clamp itself is exercised by the vector test, since the far camera adds nothing. Near miss: the camera
    ///     in cell (1, 1) adds its player light and moves rows.
    /// </summary>
    [Fact]
    public void AtZeroDistance_TheVertexLightReproducesTheStandInsRows()
    {
        var lights = Enumerable.Range(0, 16).Select(static i => (ushort)(0x100 + 0x3E00 * (i * 7 % 16) / 15)).ToArray();
        lights[1 * 4 + 1] = 0x100;
        var files = new ShadowkeyTestBuilder.Zone { Lights = lights }.Build();
        var vertex = ReadGeometry(files, new ShadowkeyZoneLightRequest(ShadowkeyZoneLightProgram.VertexLight));
        var standIn = ReadGeometry(files, new ShadowkeyZoneLightRequest(ShadowkeyZoneLightProgram.TriangleRow));
        var variants = ReadGeometry(files, null);

        Assert.Empty(ScenePaletteLightValidation.CheckDocument(standIn.Document, Resolver(standIn.Environment!)));
        var far = CentroidRows(vertex, Far);
        var rows = Terrain(standIn.Document).SelectMany(p => Ints(p, ShadowkeyZonePaletteLight.TriangleRowStream)).ToList();
        Assert.Equal(rows.Select(static r => (long)r), far.Select(static r => r.Row));
        var expected = Terrain(variants.Document).GroupBy(static p => Texture(p.Name) + "/" + p.Name[^3..])
            .ToDictionary(static g => g.Key, static g => g.Sum(p => p.Indices.Count / 3));
        var measured = far.GroupBy(static r => r.Texture + "/r" + r.Row.ToString("00", System.Globalization.CultureInfo.InvariantCulture))
            .ToDictionary(static g => g.Key, static g => g.Count());
        Assert.Equal(expected.OrderBy(static p => p.Key), measured.OrderBy(static p => p.Key));
        var drawn = Terrain(vertex.Document).SelectMany(p => Ints(p, ShadowkeyZonePaletteLight.LightStream)).ToList();
        Assert.Contains(drawn, static light => light < ShadowkeyZoneShading.MinimumLight);
        Assert.Contains(drawn, static light => light == ShadowkeyZoneShading.MaximumLight);

        var near = CentroidRows(vertex, CellEye(1, 1));
        Assert.Contains(Enumerable.Range(0, near.Count), i => near[i].Row != far[i].Row);
    }

    /// <summary>The zone's own program with the recognizable .zlu (entry (row &amp; 31) &lt;&lt; 7 | i) and the fog color (10, 10, 11).</summary>
    private static (ScenePaletteLightEvaluator Evaluator, ScenePaletteLightProgram Program) Vectors()
    {
        var zlu = new byte[ShadowkeyLightTable.PayloadLength];
        for (var entry = 0; entry < ShadowkeyLightTable.EntryCount; entry++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(zlu.AsSpan(entry * 2),
                (ushort)((((entry / 256) & 31) << 7) | (entry % 256 & 127)));
        }

        var fog = ShadowkeyFogTable.Synthesize(10, 10, 11, "test.zfg").Entries.ToArray();
        var zfg = new byte[ShadowkeyFogTable.PayloadLength];
        for (var entry = 0; entry < fog.Length; entry++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(zfg.AsSpan(entry * 2), fog[entry]);
        }

        var environment = ShadowkeyZonePaletteLight.Environment("test", "test", zlu, zfg, []);
        return (new ScenePaletteLightEvaluator(environment), ShadowkeyZonePaletteLight.VertexProgram("test", Digest));
    }

    /// <summary>A camera far outside every grid: its cell is out of the player light's reach.</summary>
    private static Vector3 Far => new(1_000_000, 1_000_000, 0);

    /// <summary>A camera inside cell (column, row), off its corner.</summary>
    private static Vector3 CellEye(int column, int row)
    {
        return new Vector3(column * 256 + 10, row * 256 + 10, 0);
    }

    /// <summary>A vertex point with its stored light, passed cell and k.</summary>
    private static ScenePaletteLightPoint Point(int stored, int column, int row, int k, Vector3 eye, float depth)
    {
        return new ScenePaletteLightPoint(Vector3.Zero, depth, eye, (input, component) => input.Name switch
        {
            ShadowkeyZonePaletteLight.LightStream => stored,
            ShadowkeyZonePaletteLight.CellStream => component == 0 ? column : row,
            ShadowkeyZonePaletteLight.OffsetStream => k,
            _ => throw new InvalidOperationException("No input " + input.Name)
        });
    }

    /// <summary>The row of a vertex point: (L &gt;&gt; 8) + k.</summary>
    private static long Row(ScenePaletteLightEvaluator evaluator, ScenePaletteLightProgram program, int stored,
        int column, int row, int k, Vector3 eye, float depth)
    {
        var point = Point(stored, column, row, k, eye, depth);
        return evaluator.RowOf(program.Row, evaluator.Light(program.Row, point, 0), point, 0);
    }

    /// <summary>Every lit triangle's row at its centroid at zero depth from <paramref name="eye" />, in document order.</summary>
    private static List<(string Texture, long Row)> CentroidRows(ShadowkeyZoneGeometry geometry, Vector3 eye)
    {
        var evaluator = new ScenePaletteLightEvaluator(geometry.Environment!);
        var rows = new List<(string, long)>();
        foreach (var primitive in Terrain(geometry.Document))
        {
            var program = geometry.Document.Materials[primitive.MaterialIndex!.Value].Source!.PaletteLight!;
            var stored = Ints(primitive, ShadowkeyZonePaletteLight.LightStream);
            var cells = Ints(primitive, ShadowkeyZonePaletteLight.CellStream);
            var offsets = Ints(primitive, ShadowkeyZonePaletteLight.OffsetStream);
            for (var t = 0; t < offsets.Count; t++)
            {
                long sum = 0;
                for (var c = 0; c < 3; c++)
                {
                    var v = 3 * t + c;
                    sum += evaluator.Light(program.Row, Point(stored[v], cells[2 * v], cells[2 * v + 1], offsets[t], eye, 0), 0);
                }

                var centroid = Point(0, 0, 0, offsets[t], eye, 0);
                rows.Add((Texture(primitive.Name), evaluator.RowOfInterpolated(program.Row, sum / 3.0, centroid, 0)));
            }
        }

        return rows;
    }

    /// <summary>The texture part of a primitive name (<c>ztxNN</c>), lit or variant.</summary>
    private static string Texture(string name)
    {
        var start = name.IndexOf("ztx", StringComparison.Ordinal);
        return name.Substring(start, 5);
    }

    /// <summary>The terrain meshes' primitives, in document order.</summary>
    private static IEnumerable<ScenePrimitive> Terrain(ModelDocument document)
    {
        return document.Meshes.Where(static m => m.Name.Contains(" terrain", StringComparison.Ordinal))
            .SelectMany(static m => m.Primitives);
    }

    /// <summary>The document's terrain native row.</summary>
    private static JsonNode TerrainRow(ModelDocument document)
    {
        return JsonNode.Parse(document.NativeStates
            .Single(static s => s.Kind == ShadowkeyModelNativeState.ZoneTerrainKind).PayloadJson)!;
    }

    /// <summary>The terrain's triangle count.</summary>
    private static int Triangles(ModelDocument document)
    {
        return Terrain(document).Sum(static p => p.Indices.Count / 3);
    }

    /// <summary>The values of a primitive's Int32 stream, in order.</summary>
    private static List<int> Ints(ScenePrimitive primitive, string name)
    {
        var stream = primitive.Attributes.Single(s => s.Name == name);
        var values = new List<int>(stream.Count * stream.Components);
        for (var tuple = 0; tuple < stream.Count; tuple++)
        {
            var bytes = stream.GetTupleBytes(tuple);
            for (var component = 0; component < stream.Components; component++)
            {
                values.Add(BinaryPrimitives.ReadInt32LittleEndian(bytes[(component * 4)..]));
            }
        }

        return values;
    }

    /// <summary>The resolver of one environment.</summary>
    private static Func<string, ScenePaletteLightEnvironment?> Resolver(ScenePaletteLightEnvironment environment)
    {
        return id => string.Equals(id, environment.Id, StringComparison.Ordinal) ? environment : null;
    }

    /// <summary>Reads a builder zone's world-view geometry, as the world source does, with a light request or none.</summary>
    private static ShadowkeyZoneGeometry ReadGeometry(IReadOnlyDictionary<string, byte[]> files,
        ShadowkeyZoneLightRequest? light, string stem = "testzone")
    {
        var source = new InMemoryAssetSource(ShadowkeyModelTestSupport.SourceId);
        Slfx77.Multitool.Core.Assets.AssetEntry? zmp = null;
        foreach (var (name, bytes) in files)
        {
            var entry = source.Add("zones/" + name, bytes);
            if (string.Equals(name, stem + ".zmp", StringComparison.Ordinal))
            {
                zmp = entry;
            }
        }

        var item = new ModelSourceItem(source, zmp ?? throw new InvalidOperationException("The set has no .zmp."));
        using var input = new MemoryStream(files[stem + ".zmp"], false);
        var context = new ModelReadContext(item, input, new ShadowkeyModelTestSupport.NoCacheScope(),
            ModelNativeDetail.Metadata, null);
        return ShadowkeyZoneModelReader.ReadGeometry(item, context, light, CancellationToken.None);
    }
}
