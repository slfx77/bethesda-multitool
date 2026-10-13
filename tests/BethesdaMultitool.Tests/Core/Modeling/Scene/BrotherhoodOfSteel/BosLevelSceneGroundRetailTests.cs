using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the S7 collision layer as the scene reader builds it. Every figure was
///     measured beforehand by the S7 package's scripts (scratch/scripts/pins.py and census_terrace_lib.py mirror the
///     builder's rules in Python over the retail data, never read back from the code under test). Reads are inspection
///     reads (no pixel decoded), which build the same nodes and meshes.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelSceneGroundRetailTests
{
    private const string Ps2Bar = "DATA/C1/BAR/BAR.DDF";

    private const string XboxBar = "resx/c1/BAR/BAR.ddf";

    /// <summary>
    ///     ⚑ The PS2 BAR: 361 ground records, 358 drawn under the <c>scene.collision</c> root (3 name an empty patch), 105
    ///     patch meshes of 5,535 terraced rectangles (4,700 walkable, 835 obstruction), 22,140 vertices, 11,070 triangles,
    ///     2 materials; 17 mirrored records, 12 whose patch reaches past their rectangle (332 sample cells outside); the
    ///     query under its 255 placements. Every drawn vertex lands where the record's exact inverse frame puts it.
    ///     ⛔ Control: the same vertices placed without the records' frames (origin and base only) miss on the 17 mirrored
    ///     records.
    /// </summary>
    [Fact]
    public async Task Ps2Bar_DrawsItsGroundAsTheCollisionLayer()
    {
        var build = RequirePs2Build();
        var document = (await ReadAsync(build, Ps2Bar)).Document;

        AssertBar(document, ParseWorld(build, Ps2Bar, BosPlatform.Ps2));
    }

    /// <summary>
    ///     ⚑ The Xbox BAR draws the same collision layer: its ground tables are the PS2's (spec 18), so every figure of the
    ///     PS2 BAR holds.
    /// </summary>
    [Fact]
    public async Task XboxBar_DrawsTheSameCollisionLayer()
    {
        var root = RequireXboxTree();
        var document = (await ReadAsync(root, XboxBar)).Document;

        AssertBar(document, ParseWorld(root, XboxBar, BosPlatform.Xbox));
    }

    /// <summary>
    ///     ⚑ Every PS2 level: 69,938 ground records, 69,803 drawn (135 name an empty patch), 4,289 patch meshes of 538,598
    ///     rectangles (337,197 walkable, 187,685 obstruction, 13,716 floor-search skip), 2,154,392 vertices, 1,077,196
    ///     triangles, 127 materials over the 54 levels; 7,789 mirrored records; 4,462 reaching past their rectangle (163,144
    ///     sample cells outside); the most vertices in one level 160,232 (CRTR_2), the most drawn records 2,850 (LAB_2B);
    ///     every level within the composer's rows.
    /// </summary>
    [Fact]
    public async Task EveryPs2Level_DrawsTheMeasuredCollisionLayer()
    {
        var build = RequirePs2Build();
        var census = new GroundCensus();
        foreach (var level in new BosLevelLocator(build).Levels)
        {
            census.Add(level.Code, (await ReadAsync(build, level.DataFilePath)).Document);
        }

        Assert.Equal(54, census.Levels);
        Assert.Equal((69938L, 69803L, 135L), (census.Records, census.Drawn, census.EmptyPatch));
        Assert.Equal((4289L, 538598L), (census.Patches, census.Rectangles));
        Assert.Equal([337197L, 187685L, 13716L], census.RectanglesByClass);
        Assert.Equal((2154392L, 1077196L, 127L), (census.Vertices, census.Triangles, census.Materials));
        Assert.Equal((7789L, 4462L, 163144L), (census.Mirrored, census.PastRectangle, census.SamplesOutside));
        Assert.Equal(("CRTR_2", 160232L), census.MostVertices);
        Assert.Equal(("LAB_2B", 2850L), census.MostDrawn);
        Assert.True(census.LargestRows <= ModelSceneComposer.MaximumRows,
            census.LargestRows.ToString(CultureInfo.InvariantCulture));
    }

    private static void AssertBar(ModelDocument document, BosWorldFile world)
    {
        var ground = Row(document, BosLevelSceneGroundNativeState.GroundKind);
        var totals = ground["totals"]!;
        Assert.Equal(361, totals["records"]!.GetValue<int>());
        Assert.Equal(358, totals["outcomes"]!["Drawn"]!.GetValue<int>());
        Assert.Equal(3, totals["outcomes"]!["EmptyPatch"]!.GetValue<int>());
        Assert.Equal(105, totals["patchesBuilt"]!.GetValue<int>());
        Assert.Equal((5535L, 22140L, 11070L), (totals["rectangles"]!.GetValue<long>(),
            totals["vertices"]!.GetValue<long>(), totals["triangles"]!.GetValue<long>()));
        Assert.Equal((17, 12, 332L), (totals["mirrored"]!.GetValue<int>(), totals["pastRectangle"]!.GetValue<int>(),
            totals["samplesOutsideRectangle"]!.GetValue<long>()));
        Assert.Equal(2, ground["materials"]!.AsArray().Count);
        Assert.Equal([4700L, 835L, 0L], ByClass(ground));

        var collision = Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Collision));
        var root = Assert.Single(collision.Members);
        Assert.Equal(358, document.Nodes[root].Children.Count);
        Assert.StartsWith(
            "358 of 361 ground records drawn as the default-off scene.collision layer over 105 patch mesh(es): 5535 " +
            "terraced rectangles (4700 walkable, 835 obstruction, 0 floor-search skip), 22140 vertices, 11070 " +
            "triangles; 17 mirrored record(s)", Message(document, BosLevelSceneDiagnostics.Collision),
            StringComparison.Ordinal);
        Assert.StartsWith(
            "the point query under the 255 placements: the stored z within 0.5 of its answer at 170, within 8 at 3, " +
            "farther at 79, no ground at 3; 41 stand where two or more heights match and the query takes the highest " +
            "(the stored z sits at the highest on 12, at a lower match only on 6); rounding toward zero and IEEE " +
            "rounding to nearest answer differently at 0", Message(document, BosLevelSceneGroundDiagnostics.Query),
            StringComparison.Ordinal);

        // ⚑ Every drawn vertex lands where the record's exact inverse frame puts it; ⛔ without the frame (origin and
        // base only) the mirrored records' vertices miss.
        var parents = Parents(document);
        var placedWithoutFrame = 0;
        foreach (var node in document.Nodes[root].Children)
        {
            var index = int.Parse(document.Nodes[node].Name.AsSpan("ground:".Length), NumberStyles.None,
                CultureInfo.InvariantCulture);
            var record = world.Ground.Records[index];
            var matrix = WorldMatrix(document, parents, node);
            var missed = false;
            foreach (var vertex in document.Meshes[document.Nodes[node].MeshIndex!.Value].Primitives
                         .SelectMany(static primitive => primitive.Vertices))
            {
                var placed = Vector3.Transform(vertex.Position, matrix);
                var (x, y) = BosLevelSceneGround.ToWorld(record, vertex.Position.X, vertex.Position.Y);
                Assert.True(Math.Abs(placed.X - x) < 1e-2 && Math.Abs(placed.Y - y) < 1e-2 &&
                            Math.Abs(placed.Z - (vertex.Position.Z + record.BaseHeight)) < 1e-3,
                    record.Index.ToString(CultureInfo.InvariantCulture));
                missed |= Math.Abs(record.OriginX + vertex.Position.X - x) > 1e-2 ||
                          Math.Abs(record.OriginY + vertex.Position.Y - y) > 1e-2;
            }

            placedWithoutFrame += missed ? 1 : 0;
        }

        Assert.True(placedWithoutFrame >= 17, placedWithoutFrame.ToString(CultureInfo.InvariantCulture));
    }

    private static long[] ByClass(JsonObject ground)
    {
        long[] byClass = [0, 0, 0];
        foreach (var patch in ground["patches"]!.AsArray())
        {
            if (patch![16] is null)
            {
                continue;
            }

            var rectangles = patch[13]!.AsArray();
            for (var k = 0; k < byClass.Length; k++)
            {
                byClass[k] += rectangles[k]!.GetValue<int>();
            }
        }

        return byClass;
    }

    private static BosWorldFile ParseWorld(string root, string path, BosPlatform platform)
    {
        var locator = new BosLevelLocator(root);
        var directory = Assert.Single(locator.Levels,
            level => string.Equals(level.DataFilePath, path, StringComparison.OrdinalIgnoreCase));
        Assert.True(locator.TryLoad(directory, out var level, out var reason), reason);
        Assert.Equal(platform, level.Platform);
        return level.World;
    }

    private static async Task<ModelReadResult> ReadAsync(string root, string path)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = new FolderAssetSource(root);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);
        var item = Item(source, root, path);
        await using var stream = await item.OpenReadAsync(token);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata,
                companionResolver: levels.ResolveAsync, purpose: ModelReadPurpose.Inspection);
            var result = new BosLevelSceneModelReader().Read(item, context, token);
            SceneValidation.ValidateStructure(result.Document, token);
            return result;
        }
        finally
        {
            await cache.DisposeAsync();
        }
    }

    private static ModelSourceItem Item(FolderAssetSource source, string root, string path)
    {
        var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        return new ModelSourceItem(source,
            new AssetEntry(new AssetReference(source.Id, path), new FileInfo(full).Length, Provenance: full));
    }

    private static JsonObject Row(ModelDocument document, string kind)
    {
        var state = Assert.Single(document.NativeStates, row => row.Kind == kind);
        return JsonNode.Parse(state.PayloadJson)!.AsObject();
    }

    private static string Message(ModelDocument document, string code)
    {
        var diagnostic = Assert.Single(document.Diagnostics, row => row.Code == code);
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static Dictionary<int, int> Parents(ModelDocument document)
    {
        var parents = new Dictionary<int, int>();
        for (var i = 0; i < document.Nodes.Count; i++)
        {
            foreach (var child in document.Nodes[i].Children)
            {
                parents[child] = i;
            }
        }

        return parents;
    }

    private static Matrix4x4 WorldMatrix(ModelDocument document, Dictionary<int, int> parents, int index)
    {
        var matrix = document.Nodes[index].LocalTransform;
        for (var at = index; parents.TryGetValue(at, out var parent); at = parent)
        {
            matrix *= document.Nodes[parent].LocalTransform;
        }

        return matrix;
    }

    private static string RequirePs2Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(build, "DATA")),
            RealAssetPaths.SkipMessage("the PS2 build's DATA tree"));
        return build;
    }

    private static string RequireXboxTree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(extracted, "resx")),
            RealAssetPaths.SkipMessage("the Xbox disc's resx tree"));
        return extracted;
    }

    /// <summary>The ground rows summed over every level.</summary>
    private sealed class GroundCensus
    {
        public int Levels { get; private set; }
        public long Records { get; private set; }
        public long Drawn { get; private set; }
        public long EmptyPatch { get; private set; }
        public long Patches { get; private set; }
        public long Rectangles { get; private set; }
        public long[] RectanglesByClass { get; } = [0, 0, 0];
        public long Vertices { get; private set; }
        public long Triangles { get; private set; }
        public long Materials { get; private set; }
        public long Mirrored { get; private set; }
        public long PastRectangle { get; private set; }
        public long SamplesOutside { get; private set; }
        public (string Code, long Vertices) MostVertices { get; private set; } = (string.Empty, -1);
        public (string Code, long Drawn) MostDrawn { get; private set; } = (string.Empty, -1);
        public long LargestRows { get; private set; }

        public void Add(string code, ModelDocument document)
        {
            Levels++;
            var ground = Row(document, BosLevelSceneGroundNativeState.GroundKind);
            var totals = ground["totals"]!;
            var outcomes = totals["outcomes"]!.AsObject();
            var drawn = outcomes.TryGetPropertyValue(nameof(BosLevelSceneGroundRecordKind.Drawn), out var count)
                ? count!.GetValue<int>()
                : 0;
            Records += totals["records"]!.GetValue<int>();
            Drawn += drawn;
            EmptyPatch += outcomes.TryGetPropertyValue(nameof(BosLevelSceneGroundRecordKind.EmptyPatch), out var empty)
                ? empty!.GetValue<int>()
                : 0;
            Patches += totals["patchesBuilt"]!.GetValue<int>();
            Rectangles += totals["rectangles"]!.GetValue<long>();
            var byClass = BosLevelSceneGroundRetailTests.ByClass(ground);
            for (var k = 0; k < RectanglesByClass.Length; k++)
            {
                RectanglesByClass[k] += byClass[k];
            }

            var vertices = totals["vertices"]!.GetValue<long>();
            Vertices += vertices;
            Triangles += totals["triangles"]!.GetValue<long>();
            Materials += ground["materials"]!.AsArray().Count;
            Mirrored += totals["mirrored"]!.GetValue<int>();
            PastRectangle += totals["pastRectangle"]!.GetValue<int>();
            SamplesOutside += totals["samplesOutsideRectangle"]!.GetValue<long>();
            if (vertices > MostVertices.Vertices)
            {
                MostVertices = (code, vertices);
            }

            if (drawn > MostDrawn.Drawn)
            {
                MostDrawn = (code, drawn);
            }

            LargestRows = Math.Max(LargestRows, (long)document.Nodes.Count + document.Meshes.Count +
                document.Materials.Count + document.Images.Count + document.Palettes.Count +
                document.Samplers.Count + document.Meshes.Sum(static mesh => (long)mesh.Primitives.Count));
        }
    }
}
