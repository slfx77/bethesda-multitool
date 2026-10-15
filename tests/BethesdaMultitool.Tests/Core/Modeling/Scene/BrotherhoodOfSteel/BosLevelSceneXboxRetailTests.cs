using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the S5 Xbox branch of the scene reader on the Xbox disc's 54 level
///     directories (53 worlds; LAB_2b ships none). Every figure was measured beforehand by the S5 package's census
///     scripts (census_xbox_scene.py mirrors the reader's rules in Python over the retail data, never reading back from
///     the code under test). Reads are inspection reads (no pixel decoded), which build the same nodes, meshes and
///     bindings.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelSceneXboxRetailTests
{
    private const string Bar = "resx/c1/BAR/BAR.ddf";

    private const string Lab2b = "resx/c3/LAB_2b/LAB_2b.ddf";

    private static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(1);

    private static readonly Regex OrientationPattern = new(
        @"^(\d+) kept triangles over (\d+) drawn elements: (\d+) agree with their vertex normals, (\d+) flipped, " +
        @"(\d+) zero-area, (\d+) with a zero normal sum and (\d+) perpendicular", RegexOptions.CultureInvariant,
        PatternTimeout);

    private static readonly Regex NormalsPattern = new(
        @"^(\d+) zero and (\d+) short stored normals: (\d+) recomputed from their incident triangles, (\d+) set to \+Z",
        RegexOptions.CultureInvariant, PatternTimeout);

    /// <summary>
    ///     ⚑ The Xbox BAR: 524 elements (the PS2 BAR has 425), all drawn, none water; 90,404 kept triangles (the PS2
    ///     figure) over 99,622 vertices; 178 distinct mesh records; 46 mirrored elements and element 23, whose stored cosine
    ///     and sine (20298, -28988) have length 1.07999; the orientation and normal counts; 246 markers of 255 placements;
    ///     524 images (one per textured element, no water), all drawn through the loader's saturation boost (the saturation
    ///     note). ⛔ Control: keeping every strip
    ///     triangle of every element, stitches included, gives 164,671.
    /// </summary>
    [Fact]
    public async Task XboxBar_ComposesItsElementsTrianglesAndMarkers()
    {
        var root = RequireXboxTree();
        var document = (await ReadAsync(root, Bar)).Document;

        var elements = ElementNodes(document);
        Assert.Equal(524, elements.Count);
        Assert.DoesNotContain(document.Nodes, static node => node.Name.StartsWith("water:", StringComparison.Ordinal));
        Assert.Equal((90404L, 99622L), Totals(document, elements));
        Assert.Equal(178, Rows(document, BosLevelSceneNativeState.GeometryKind)
            .Sum(static row => row["meshRecords"]!.AsArray().Count));
        Assert.Equal(246, MarkerCount(document));
        Assert.StartsWith("46 mirrored element(s)", Message(document, BosLevelSceneDiagnostics.Mirrored),
            StringComparison.Ordinal);
        Assert.Contains("element 23: stored cosine/sine (20298, -28988), length 1.07999",
            Message(document, BosLevelSceneDiagnostics.NonUnitRotation), StringComparison.Ordinal);
        Assert.Equal([90404L, 524, 42128, 43834, 1366, 32, 3044], Numbers(OrientationPattern,
            Message(document, BosLevelSceneDiagnostics.Orientation)));
        Assert.Equal([258L, 0, 258, 0], Numbers(NormalsPattern, Message(document, BosLevelSceneDiagnostics.Normals)));
        Assert.StartsWith(
            "246 of 255 placements are marker nodes (130 special names, 116 record placements); 3 light-name entries, " +
            "6 names that key no record and 0 unnamed entries stay native rows",
            Message(document, BosLevelSceneDiagnostics.Markers), StringComparison.Ordinal);
        Assert.StartsWith("524 of 524 image(s) draw their palettes through the Xbox loader's saturation boost",
            Message(document, BosLevelSceneDiagnostics.Saturation), StringComparison.Ordinal);

        // ⛔ Control: the records' drawn strip triangles summed over the element references, before the stitch rule.
        var drawn = Rows(document, BosLevelSceneNativeState.GeometryKind)
            .SelectMany(static row => row["meshRecords"]!.AsArray())
            .ToDictionary(static entry => entry![0]!.GetValue<long>(), static entry => entry![5]!.GetValue<long>());
        var references = Rows(document, BosLevelSceneNativeState.ElementsKind)
            .SelectMany(static row => row["elements"]!.AsArray())
            .Sum(element => drawn[element![4]!.GetValue<long>()]);
        Assert.Equal(164671L, references);
    }

    /// <summary>
    ///     ⚑ Every Xbox level but LAB_2b composes within the composer's limits: 53 levels, 78,167 elements (1,061 water
    ///     quads, 764 drawn untextured, 9,640 mirrored), 15,006,033 kept triangles over 15,445,407 element vertices, the
    ///     orientation and normal counts of the census, and 32,987 markers; the largest level, MILL_3, has 3,176 elements.
    ///     The placement lists (byte-identical to the PS2's on these 53, spec 14.5): 33,464 entries, 106,847 properties
    ///     (659 a bare <c>}</c>, 11 without <c>=</c>), 20,278 special names, 159 light names, 12,709 resolved records by
    ///     class and 318 unresolved names. LAB_2b is refused (see <see cref="XboxLab2b_IsRefusedBecauseTheDiscShipsNoWorld" />).
    /// </summary>
    [Fact]
    public async Task EveryXboxLevel_ComposesAndMatchesTheCensus()
    {
        var root = RequireXboxTree();
        var census = new LevelCensus();
        var refused = new List<string>();
        foreach (var level in new BosLevelLocator(root).Levels)
        {
            try
            {
                census.Add(level.Code, (await ReadAsync(root, level.DataFilePath)).Document);
            }
            catch (NotSupportedException error)
            {
                refused.Add(level.Code + ": " + error.Message);
            }
        }

        Assert.StartsWith("LAB_2b: ", Assert.Single(refused), StringComparison.Ordinal);
        Assert.Equal(53, census.Levels);
        Assert.Equal((78167, 1061, 764, 9640), (census.Elements, census.Water, census.Untextured, census.Mirrored));
        Assert.Equal((15006033L, 15445407L), (census.Triangles, census.Vertices));
        Assert.Equal([15006033L, 7008063, 7683164, 54205, 8278, 252323], census.Orientation);
        Assert.Equal([35268L, 189, 33377, 2080], census.Normals);
        Assert.Equal(32987, census.Markers);
        Assert.Equal(("MILL_3", 3176), census.Largest);
        Assert.True(census.LargestRows <= ModelSceneComposer.MaximumRows,
            census.LargestRows.ToString(CultureInfo.InvariantCulture));
        Assert.Equal((33464, 106847, 659, 11), (census.Placements, census.Properties, census.BareBraces,
            census.WithoutEquals));
        Assert.Equal("Light 159, Record 12709, Special 20278, Unresolved 318", census.Kinds());
        Assert.Equal("0: 2501, 1: 7133, 2: 149, 3: 612, 5: 6, 6: 2096, 10: 6, 11: 7, 12: 2, 13: 197", census.Classes());
    }

    /// <summary>
    ///     ⚑ The Xbox LAB_2b (spec 1.2: its disc ships no world, no placement list and no script) is refused with the S1
    ///     loader's reason naming its slot-0 tag, and <c>scene info</c> reports it Unsupported. ⛔ Control: its sibling
    ///     LAB_2a reads.
    /// </summary>
    [Fact]
    public async Task XboxLab2b_IsRefusedBecauseTheDiscShipsNoWorld()
    {
        var root = RequireXboxTree();

        var error = await Assert.ThrowsAsync<NotSupportedException>(() => ReadAsync(root, Lab2b));
        Assert.Equal("c3/LAB_2b: the Xbox disc ships no world for LAB_2b (slot 0 tag 0x2236EEA3 is in no resident clump).",
            error.Message);
        var info = await BethesdaSceneWorkflow.InfoAsync(Path.Combine(root, Lab2b.Replace('/', Path.DirectorySeparatorChar)),
            null, null, null, AmpleMemory(), TestContext.Current.CancellationToken);
        Assert.Equal(ModelInfoStatus.Unsupported, info.Status);

        Assert.NotNull((await ReadAsync(root, "resx/c3/LAB_2a/LAB_2a.ddf")).Document);
    }

    /// <summary>
    ///     ⚑ <c>scene info &lt;disc&gt; --entry resx/c1/BAR/BAR.ddf</c> on the Xbox disc image (the staged .iso, else the
    ///     corpus .chd, both XDVDFS, read natively) reads BAR with its clumps out of the image: 132,275 faces over 145,469
    ///     vertices, the extracted tree's figures (the tree is the disc's, md5 for md5, xbox_md5.json): the world's 90,404
    ///     over 99,622, since slice S9 its 23 placed object documents' 2,680 over 3,508 (S9 census_objects.py), since
    ///     slice S9c its 13 posed actor documents' 27,637 over 19,638 (two meshes rest in two animations each; S9c
    ///     scratch/scripts/census_posed.py; S9b's 11 bind-pose documents held 23,762 over 16,993), the two held weapons'
    ///     documents, 0xAC77E23F (303 over 309, from global.clp) and 0x13211C5A (181 over 252, from BAR.clp), new in BAR
    ///     (bos-xbox-hardpoints-re-20261013 bar_weapon_docs_xbox; the increments CERTAIN in its verification, the base S9c's
    ///     own prediction), and since slice S7 its collision layer's 105 patch meshes, 11,070 triangles over 22,140
    ///     vertices (the PS2 BAR's ground; S7 scripts/pins.py).
    /// </summary>
    [Fact]
    public async Task XboxDiscImage_ReadsBarThroughEntry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxIso();
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox disc image"));

        var result = await BethesdaSceneWorkflow.InfoAsync(disc, Bar, null, null, AmpleMemory(),
            TestContext.Current.CancellationToken);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(BosLevelSceneFormat.FormatId, result.Document!.Format);
        Assert.Equal((132275L, 145469L), (result.Document.Faces, result.Document.Vertices));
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

    private static List<SceneNode> ElementNodes(ModelDocument document)
    {
        return [.. document.Nodes.Where(static node => node.Name.StartsWith("element:", StringComparison.Ordinal))];
    }

    private static (long Triangles, long Vertices) Totals(ModelDocument document, List<SceneNode> elements)
    {
        long triangles = 0;
        long vertices = 0;
        foreach (var node in elements)
        {
            foreach (var primitive in document.Meshes[node.MeshIndex!.Value].Primitives)
            {
                triangles += primitive.Indices.Count / 3;
                vertices += primitive.Vertices.Count;
            }
        }

        return (triangles, vertices);
    }

    private static int MarkerCount(ModelDocument document)
    {
        var markers = Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Markers));
        return document.Nodes[Assert.Single(markers.Members)].Children.Count;
    }

    private static IEnumerable<JsonObject> Rows(ModelDocument document, string kind)
    {
        return document.NativeStates.Where(row => row.Kind == kind)
            .Select(static row => JsonNode.Parse(row.PayloadJson)!.AsObject());
    }

    private static string Message(ModelDocument document, string code)
    {
        var diagnostic = Assert.Single(document.Diagnostics, row => row.Code == code);
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    private static long[] Numbers(Regex pattern, string message)
    {
        var match = pattern.Match(message);
        Assert.True(match.Success, message);
        return [.. match.Groups.Values.Skip(1).Select(static group => long.Parse(group.Value, CultureInfo.InvariantCulture))];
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

    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    /// <summary>The sums over every level.</summary>
    private sealed class LevelCensus
    {
        private readonly SortedDictionary<long, int> _classes = new();
        private readonly SortedDictionary<string, int> _kinds = new(StringComparer.Ordinal);

        public int Levels { get; private set; }

        public int Elements { get; private set; }

        public int Water { get; private set; }

        public int Untextured { get; private set; }

        public int Mirrored { get; private set; }

        public long Triangles { get; private set; }

        public long Vertices { get; private set; }

        public long[] Orientation { get; } = new long[6];

        public long[] Normals { get; } = new long[4];

        public int Markers { get; private set; }

        public (string Code, int Elements) Largest { get; private set; } = (string.Empty, 0);

        public long LargestRows { get; private set; }

        public int Placements { get; private set; }

        public int Properties { get; private set; }

        public int BareBraces { get; private set; }

        public int WithoutEquals { get; private set; }

        public void Add(string code, ModelDocument document)
        {
            Levels++;
            var elements = ElementNodes(document);
            var water = document.Nodes.Count(static node => node.Name.StartsWith("water:", StringComparison.Ordinal));
            var rows = Rows(document, BosLevelSceneNativeState.ElementsKind)
                .SelectMany(static row => row["elements"]!.AsArray()).ToList();
            Elements += rows.Count;
            Water += water;
            Untextured += rows.Count(static row => row![2]!.GetValue<string>() == "Untextured");
            Mirrored += rows.Count(static row => row![2]!.GetValue<string>() is "Textured" or "Untextured" &&
                                                 row[10]!.GetValue<double>() < 0);
            var (triangles, vertices) = Totals(document, elements);
            Triangles += triangles;
            Vertices += vertices;
            var orientation = Numbers(OrientationPattern, Message(document, BosLevelSceneDiagnostics.Orientation));
            long[] counts = [orientation[0], orientation[2], orientation[3], orientation[4], orientation[5], orientation[6]];
            for (var i = 0; i < counts.Length; i++)
            {
                Orientation[i] += counts[i];
            }

            if (document.Diagnostics.SingleOrDefault(static row => row.Code == BosLevelSceneDiagnostics.Normals) is
                { } normals)
            {
                var values = Numbers(NormalsPattern,
                    normals.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture)));
                for (var i = 0; i < values.Length; i++)
                {
                    Normals[i] += values[i];
                }
            }

            Markers += MarkerCount(document);
            if (rows.Count > Largest.Elements)
            {
                Largest = (code, rows.Count);
            }

            LargestRows = Math.Max(LargestRows, (long)document.Nodes.Count + document.Meshes.Count +
                document.Materials.Count + document.Images.Count + document.Palettes.Count +
                document.Meshes.Sum(static mesh => mesh.Primitives.Count));
            foreach (var entry in Rows(document, BosLevelSceneNativeState.PlacementsKind)
                         .SelectMany(static row => row["entries"]!.AsArray()))
            {
                Placements++;
                var kind = entry!["kind"]!.GetValue<string>();
                _kinds[kind] = _kinds.GetValueOrDefault(kind) + 1;
                if (entry["record"] is { } record)
                {
                    var type = record["class"]!.GetValue<long>();
                    _classes[type] = _classes.GetValueOrDefault(type) + 1;
                }

                foreach (var property in entry["properties"]!.AsArray().Select(static p => p!.GetValue<string>()))
                {
                    Properties++;
                    BareBraces += property == "}" ? 1 : 0;
                    WithoutEquals += property != "}" && !property.Contains('=', StringComparison.Ordinal) ? 1 : 0;
                }
            }
        }

        public string Kinds()
        {
            return string.Join(", ", _kinds.Select(static pair => string.Create(CultureInfo.InvariantCulture,
                $"{pair.Key} {pair.Value}")));
        }

        public string Classes()
        {
            return string.Join(", ", _classes.Select(static pair => string.Create(CultureInfo.InvariantCulture,
                $"{pair.Key}: {pair.Value}")));
        }
    }
}
