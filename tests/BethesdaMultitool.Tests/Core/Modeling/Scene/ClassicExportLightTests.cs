using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene;

/// <summary>
///     The export lowering of LIT-EXPORT stage 1 (<see cref="ClassicExportLight" />) over synthetic documents only: the
///     per-node split of a shared programmed mesh and its sharing rule, the baked rows against Shared's evaluator, the
///     untouched document without programs and the unlit export's row. Every image is a 2 x 2 palettized PNG holding
///     indices 0 and 1 under a gray palette (entry i = (i, i, i)), and every row table maps index t in row r to t + r, so a
///     variant's palette entry 0 reads its row directly.
/// </summary>
public sealed class ClassicExportLightTests
{
    /// <summary>The environment id every program names.</summary>
    private const string EnvironmentId = "test.environment";

    /// <summary>The rule every program carries.</summary>
    private static readonly SceneMaterialRule Rule = new("test.palette-light", SceneValueProvenance.Assumed);

    /// <summary>
    ///     Four nodes draw ONE programmed flat mesh with an Instance row whose ramp reads one light at the origin (radius
    ///     64, h 32): the nodes at the origin and at x 10 take row 0, the nodes at x 1,000 and x 2,000 (beyond the radius)
    ///     row 13. The lowering gives the near node the original mesh, the two far nodes one shared copy (identical rows),
    ///     points the near twin (listed last, so its copy is compared after the far ones) back at the ORIGINAL mesh with its
    ///     node instance kept, keeps the unprogrammed mesh two other nodes share as one mesh, and samples every variant
    ///     Nearest. ⛔ Near miss: without the split the bake leaves the shared mesh as its fallback (the near node's
    ///     primitive keeps the programmed material); a split without the sharing rule leaves five meshes; a rule that
    ///     compares a copy with its kept siblings only (never the original) leaves four.
    /// </summary>
    [Fact]
    public void SharedFlatMesh_IsSplitPerNode()
    {
        var (png, image) = Png();
        var ramp = ScenePaletteLightTerm.OctagonalRampRow("lights", ScenePaletteLightValue.FromLiteral(13),
            ScenePaletteLightValue.FromLiteral(13), ScenePaletteLightValue.FromLiteral(13));
        var program = new ScenePaletteLightProgram(Rule, EnvironmentId, image.PngSha256,
            new ScenePaletteLightRow(ScenePaletteLightEvaluation.Instance,
                [new ScenePaletteLightBaseTerm(ScenePaletteLightValue.Zero)], [ramp]),
            new ScenePaletteLightOutput(ScenePaletteLightOutputKind.PaletteEntries, "gray"), "shift");
        var environment = LightEnvironment([new ScenePaletteLightState("interior")], ShiftTable(16), image,
            [new ScenePaletteLightSet("lights", [new ScenePaletteLight(Vector3.Zero, 64)])]);
        var document = new ModelDocument("test", "flats", [new SceneDefinition("main", [0, 1, 2, 3, 4, 5])],
            [
                new SceneNode("near", Matrix4x4.Identity, meshIndex: 0),
                new SceneNode("far", Matrix4x4.CreateTranslation(1000, 0, 0), meshIndex: 0),
                new SceneNode("farther", Matrix4x4.CreateTranslation(2000, 0, 0), meshIndex: 0),
                new SceneNode("plain one", Matrix4x4.CreateTranslation(0, 0, 500), meshIndex: 1),
                new SceneNode("plain two", Matrix4x4.CreateTranslation(0, 0, 900), meshIndex: 1),
                new SceneNode("near twin", Matrix4x4.CreateTranslation(10, 0, 0), meshIndex: 0)
            ],
            [new SceneMesh("flat", [Quad(0)]), new SceneMesh("plain", [Quad(1)])],
            [
                ScenePaletteLightMaterials.Create("lit", new SceneTextureBinding(0, 0), program),
                new SceneMaterial("plain", Vector4.One, new SceneTextureBinding(0, 0))
            ],
            [new SceneImage("base", png)], [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)]);

        var lit = ClassicExportLight.Lower(document, _ => environment, "interior", "test interior",
            TestContext.Current.CancellationToken);

        Assert.Equal(3, lit.Meshes.Count);
        Assert.Same(document.Meshes[1], lit.Meshes[1]);
        Assert.Same(document.Nodes[0], lit.Nodes[0]);
        Assert.Same(document.Nodes[3], lit.Nodes[3]);
        Assert.Same(document.Nodes[4], lit.Nodes[4]);
        Assert.Equal(2, lit.Nodes[1].MeshIndex);
        Assert.Equal(2, lit.Nodes[2].MeshIndex);
        Assert.Equal(document.Nodes[1].LocalTransform, lit.Nodes[1].LocalTransform);
        Assert.Equal("farther", lit.Nodes[2].Name);
        // The near twin resolves to the original's rows, so it shares the ORIGINAL mesh and keeps its node instance.
        Assert.Same(document.Nodes[5], lit.Nodes[5]);
        Assert.Equal(0, lit.Nodes[5].MeshIndex);
        Assert.Equal(0, VariantRow(lit, Assert.Single(lit.Meshes[0].Primitives)));
        Assert.Equal(13, VariantRow(lit, Assert.Single(lit.Meshes[2].Primitives)));
        Assert.Equal(4, lit.Materials.Count);
        Assert.Same(document.Materials[0], lit.Materials[0]);
        Assert.Same(document.Materials[1], lit.Materials[1]);
        Assert.Equal(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat), lit.Samplers[0]);
        Assert.Equal(2, lit.Samplers.Count);
        var row = lit.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, row.Severity);
        Assert.Contains("8 exact", Text(row), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A quad whose Perspective Vertex row reads 512 x plus a state scalar (0 in the first state, dark; 256 in lit), at
    ///     shift 8, lowered in lit: every baked triangle's variant colors equal Shared's evaluator's colors at the row of
    ///     its corners' mean light in lit (for a triangle whose corners agree, their row; for a split piece, its centroid's),
    ///     every variant samples Nearest, the row comes first, Exact, and drops nothing: the environment's eye-attached
    ///     lantern is in a set no term of the program reads (the bake's own row still lists the environment's set).
    ///     ⛔ Near miss: a bake in the first state (dark) draws every piece one row lower, so its entry 0 differs by one; a
    ///     lowering that skips the bake keeps the programmed material; a row naming every set of the environment says
    ///     "Dropped: eye-attached lights".
    /// </summary>
    [Fact]
    public void RowsMatchTheEvaluator()
    {
        var (png, image) = Png();
        var input = new ScenePaletteLightInput("light", ScenePaletteLightInputDomain.Vertex,
            SceneAttributeComponentType.Int32);
        var program = new ScenePaletteLightProgram(Rule, EnvironmentId, image.PngSha256,
            new ScenePaletteLightRow(ScenePaletteLightEvaluation.Vertex,
                [
                    new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromInput(input)),
                    new ScenePaletteLightBaseTerm(ScenePaletteLightValue.FromScalar("bias"))
                ], shift: 8, interpolation: ScenePaletteLightInterpolation.Perspective, minimum: 0, maximum: 0x3FF),
            new ScenePaletteLightOutput(ScenePaletteLightOutputKind.PaletteEntries, "gray"), "shift");
        var environment = LightEnvironment(
            [
                new ScenePaletteLightState("dark", new Dictionary<string, long> { ["bias"] = 0 }),
                new ScenePaletteLightState("lit", new Dictionary<string, long> { ["bias"] = 256 })
            ], ShiftTable(4), image,
            [
                new ScenePaletteLightSet("lantern",
                    [new ScenePaletteLight(Vector3.Zero, 320, attachment: ScenePaletteLightAttachment.Eye)])
            ]);
        var document = new ModelDocument("test", "wall", [new SceneDefinition("main", [0])],
            [new SceneNode("wall", Matrix4x4.Identity, meshIndex: 0)],
            [new SceneMesh("wall", [Quad(0, Ints("light", 0, 512, 512, 0))])],
            [ScenePaletteLightMaterials.Create("lit", new SceneTextureBinding(0, 0), program)],
            [new SceneImage("base", png)], [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)]);

        var lit = ClassicExportLight.Lower(document, _ => environment, "lit", "test lit state",
            TestContext.Current.CancellationToken);

        var evaluator = new ScenePaletteLightEvaluator(environment);
        var state = environment.StateIndex("lit");
        var triangles = 0;
        foreach (var primitive in lit.Meshes[0].Primitives)
        {
            var material = lit.Materials[Assert.IsType<int>(primitive.MaterialIndex)];
            Assert.Null(material.Source);
            var binding = Assert.IsType<SceneTextureBinding>(material.Texture);
            Assert.Equal(SceneTextureFilter.Nearest, lit.Samplers[binding.SamplerIndex].MinFilter);
            Assert.Equal(SceneTextureFilter.Nearest, lit.Samplers[binding.SamplerIndex].MagFilter);
            var palette = ScenePaletteIndexImage.Decode(lit.Images[binding.ImageIndex].LegacyContent).Palette;
            for (var corner = 0; corner < primitive.Indices.Count; corner += 3)
            {
                double sum = 0;
                for (var k = 0; k < 3; k++)
                {
                    var x = primitive.Vertices[primitive.Indices[corner + k]].Position.X;
                    sum += evaluator.Light(program.Row, Point(512.0 * x), state);
                }

                var expected = evaluator.RowOfInterpolated(program.Row, sum / 3, Point(0), state);
                for (var texel = 0; texel < 2; texel++)
                {
                    var color = evaluator.Decode(program, evaluator.Code(program, texel, expected, state), state);
                    Assert.Equal(color, palette[texel]);
                }

                triangles++;
            }
        }

        Assert.True(triangles > 2, "The varying row splits the two source triangles into pieces.");
        var row = lit.Diagnostics[0];
        Assert.Equal(ClassicExportLight.BakedCode, row.Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, row.Severity);
        // The program reads no light set (base terms only), so its row drops nothing, while the bake's own row reports
        // the environment's eye-attached light set.
        Assert.Contains("Dropped: nothing.", Text(row), StringComparison.Ordinal);
        Assert.Contains("eye-attached lights",
            Text(Assert.Single(lit.Diagnostics, static candidate =>
                candidate.Code == "scene.palette-light.bake.static-dropped")), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A document whose primitives name no program comes back as the SAME instance, through the registry overload with
    ///     an empty registry. ⛔ Near miss: a lowering that always bakes returns a new document (the bake always builds one).
    /// </summary>
    [Fact]
    public void DocumentWithoutPrograms_IsTheSameInstance()
    {
        var (png, _) = Png();
        var document = new ModelDocument("test", "plain", [new SceneDefinition("main", [0])],
            [new SceneNode("plain", Matrix4x4.Identity, meshIndex: 0)], [new SceneMesh("plain", [Quad(0)])],
            [new SceneMaterial("plain", Vector4.One, new SceneTextureBinding(0, 0))], [new SceneImage("base", png)],
            [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)]);

        var lowered = ClassicExportLight.Lower(document, new ClassicPaletteLightRegistry(), "interior", "test interior",
            TestContext.Current.CancellationToken);

        Assert.Same(document, lowered);
    }

    /// <summary>
    ///     The unlit export: <c>none</c> parses from the app option, and its row (code
    ///     <c>material.palette-light-not-applied</c>, reason "unlit export requested", Information) goes FIRST, before the
    ///     reader's own diagnostic, with every other member kept. A read without the option is no export (null), and an
    ///     unknown value is refused. ⛔ Near miss: appending the row puts the reader's diagnostic first.
    /// </summary>
    [Fact]
    public void UnlitExport_WritesTheNotAppliedRowFirst()
    {
        Assert.Equal(ClassicExportLightMode.None,
            ClassicExportLight.ModeOf(new Dictionary<string, string> { [ClassicExportLight.AppOption] = "none" }));
        Assert.Equal(ClassicExportLightMode.Game,
            ClassicExportLight.ModeOf(new Dictionary<string, string> { [ClassicExportLight.AppOption] = "game" }));
        Assert.Null(ClassicExportLight.ModeOf(new Dictionary<string, string>()));
        Assert.Throws<ArgumentException>(() =>
            ClassicExportLight.ModeOf(new Dictionary<string, string> { [ClassicExportLight.AppOption] = "bright" }));
        var (png, _) = Png();
        var reader = new SceneDiagnostic("test.reader", DocumentText.Raw("The reader's own note."));
        var document = new ModelDocument("test", "plain", [new SceneDefinition("main", [0])],
            [new SceneNode("plain", Matrix4x4.Identity, meshIndex: 0)], [new SceneMesh("plain", [Quad(0)])],
            [new SceneMaterial("plain", Vector4.One, new SceneTextureBinding(0, 0))], [new SceneImage("base", png)],
            [new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat)], diagnostics: [reader]);

        var unlit = ClassicExportLight.WithRow(document,
            ClassicExportLight.NotAppliedRow(ClassicExportLight.UnlitExportReason));

        Assert.Equal(2, unlit.Diagnostics.Count);
        Assert.Equal(ClassicExportLight.NotAppliedCode, unlit.Diagnostics[0].Code);
        Assert.Equal(SceneDiagnosticSeverity.Information, unlit.Diagnostics[0].Severity);
        Assert.Contains("unlit export requested", Text(unlit.Diagnostics[0]), StringComparison.Ordinal);
        Assert.Same(reader, unlit.Diagnostics[1]);
        Assert.Same(document.Nodes[0], unlit.Nodes[0]);
        Assert.Same(document.Meshes[0], unlit.Meshes[0]);
        Assert.Same(document.Materials[0], unlit.Materials[0]);
        Assert.Same(document.Images[0], unlit.Images[0]);
        Assert.Equal(document.Samplers, unlit.Samplers);
    }

    /// <summary>The row a baked primitive's variant draws: its palette entry 0 (index 0 in row r is entry r).</summary>
    private static int VariantRow(ModelDocument document, ScenePrimitive primitive)
    {
        var material = document.Materials[Assert.IsType<int>(primitive.MaterialIndex)];
        Assert.Null(material.Source);
        var binding = Assert.IsType<SceneTextureBinding>(material.Texture);
        Assert.Equal(SceneTextureFilter.Nearest, document.Samplers[binding.SamplerIndex].MagFilter);
        return ScenePaletteIndexImage.Decode(document.Images[binding.ImageIndex].LegacyContent).Palette[0].R;
    }

    /// <summary>A diagnostic's raw text.</summary>
    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    /// <summary>A point whose "light" input reads a value.</summary>
    private static ScenePaletteLightPoint Point(double light)
    {
        return new ScenePaletteLightPoint(Vector3.Zero, 0, Vector3.Zero,
            (candidate, _) => candidate.Name == "light" ? light : 0);
    }

    /// <summary>The 2 x 2 base PNG (indices 0, 1 / 1, 0 under the gray palette) and its decode.</summary>
    private static (byte[] Png, ScenePaletteIndexImage Image) Png()
    {
        var palette = Enumerable.Range(0, 256)
            .Select(static index => new ScenePaletteEntry((byte)index, (byte)index, (byte)index, 255)).ToArray();
        var png = ScenePaletteIndexImage.EncodePng(2, 2, [0, 1, 1, 0], palette);
        return (png, ScenePaletteIndexImage.Decode(png));
    }

    /// <summary>The IndexRemap table "shift": row r maps index t to (t + r) mod 256.</summary>
    private static ScenePaletteLightTable ShiftTable(int rows)
    {
        var bytes = new byte[rows * 256];
        for (var row = 0; row < rows; row++)
        {
            for (var index = 0; index < 256; index++)
            {
                bytes[row * 256 + index] = (byte)((index + row) & 0xFF);
            }
        }

        return new ScenePaletteLightTable("shift", ScenePaletteLightTableLayout.IndexRemap,
            new ScenePaletteTable("shift", "test", "test", bytes));
    }

    /// <summary>An environment with the gray palette "gray", one row table, the base image and light sets.</summary>
    private static ScenePaletteLightEnvironment LightEnvironment(IEnumerable<ScenePaletteLightState> states,
        ScenePaletteLightTable table, ScenePaletteIndexImage image, IEnumerable<ScenePaletteLightSet> sets)
    {
        var gray = new ScenePalette("gray", ScenePaletteEncoding.Rgb8, "test", null,
            Enumerable.Range(0, 256).Select(static index =>
                new ScenePaletteEntry((byte)index, (byte)index, (byte)index, 255)),
            new ScenePaletteRule("test.rgb8", SceneValueProvenance.Authored));
        return new ScenePaletteLightEnvironment(EnvironmentId, Matrix4x4.Identity, states, [table],
            [new ScenePaletteLightPalette("gray", gray)], sets, images: [image]);
    }

    /// <summary>A unit quad of two counterclockwise triangles at z = 0 drawing one material, with optional streams.</summary>
    private static ScenePrimitive Quad(int material, params SceneAttributeStream[] attributes)
    {
        SceneVertex[] vertices =
        [
            new(new Vector3(0, 0, 0), Vector3.UnitZ, Vector4.One, new Vector2(0, 1)),
            new(new Vector3(1, 0, 0), Vector3.UnitZ, Vector4.One, new Vector2(1, 1)),
            new(new Vector3(1, 1, 0), Vector3.UnitZ, Vector4.One, new Vector2(1, 0)),
            new(new Vector3(0, 1, 0), Vector3.UnitZ, Vector4.One, new Vector2(0, 0))
        ];
        return new ScenePrimitive("quad", vertices, [0, 1, 2, 0, 2, 3], material) { Attributes = attributes };
    }

    /// <summary>A one-component Int32 Vertex stream.</summary>
    private static SceneAttributeStream Ints(string name, params int[] values)
    {
        var bytes = new byte[values.Length * 4];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(index * 4), values[index]);
        }

        return new SceneAttributeStream(name, "test." + name, SceneAttributeDomain.Vertex,
            SceneAttributeComponentType.Int32, 1, values.Length, bytes);
    }
}
