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
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the S4 scene reader on the PS2 disc's 54 levels. Every figure was measured
///     beforehand by the S4 package's census scripts (census_level_scene.py, census_placements.py, census_refused.py,
///     census_ddf_probe.py), which mirror the reader's rules in Python over the retail data, never read back from the code
///     under test. Reads are inspection reads (no pixel decoded), which build the same nodes, meshes and bindings.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelSceneRetailTests
{
    private const string Bar = "DATA/C1/BAR/BAR.DDF";

    private static readonly TimeSpan PatternTimeout = TimeSpan.FromSeconds(1);

    private static readonly Regex OrientationPattern = new(
        @"^(\d+) kept triangles over (\d+) drawn elements: (\d+) agree with their vertex normals, (\d+) flipped, " +
        @"(\d+) zero-area, (\d+) with a zero normal sum and (\d+) perpendicular", RegexOptions.CultureInvariant,
        PatternTimeout);

    private static readonly Regex NormalsPattern = new(
        @"^(\d+) zero and (\d+) short stored normals: (\d+) recomputed from their incident triangles, (\d+) set to \+Z",
        RegexOptions.CultureInvariant, PatternTimeout);

    /// <summary>
    ///     ⚑ BAR: 425 elements, all drawn, none water; 90,404 kept triangles (the plan's figure, which the dirty-room and
    ///     verifier renders agree on) over 107,131 vertices; 152 distinct packets; 29 mirrored elements and BAR's element 22,
    ///     whose stored cosine and sine (20298, -28988) have length 1.07999; the orientation and normal counts; 246 markers of
    ///     255 placements (130 special names, 116 records; 3 light names and 6 unresolved names stay native).
    ///     ⛔ Control: keeping every drawn strip triangle, index repeats included, gives 105,490.
    /// </summary>
    [Fact]
    public async Task Bar_ComposesItsElementsTrianglesAndMarkers()
    {
        var build = RequirePs2Build();
        var document = (await ReadAsync(build, Bar)).Document;

        var elements = ElementNodes(document);
        Assert.Equal(425, elements.Count);
        Assert.DoesNotContain(document.Nodes, static node => node.Name.StartsWith("water:", StringComparison.Ordinal));
        Assert.Equal((90404L, 107131L), Totals(document, elements));
        Assert.Equal(152, Rows(document, BosLevelSceneNativeState.GeometryKind)
            .Sum(static row => row["packets"]!.AsArray().Count));
        Assert.Equal(246, MarkerCount(document));
        Assert.StartsWith("29 mirrored element(s)", Message(document, BosLevelSceneDiagnostics.Mirrored),
            StringComparison.Ordinal);
        Assert.Contains("element 22: stored cosine/sine (20298, -28988), length 1.07999",
            Message(document, BosLevelSceneDiagnostics.NonUnitRotation), StringComparison.Ordinal);
        Assert.Equal([90404L, 425, 41370, 44580, 1366, 32, 3056], Numbers(OrientationPattern,
            Message(document, BosLevelSceneDiagnostics.Orientation)));
        Assert.Equal([225L, 0, 225, 0], Numbers(NormalsPattern, Message(document, BosLevelSceneDiagnostics.Normals)));
        Assert.StartsWith(
            "246 of 255 placements are marker nodes (130 special names, 116 record placements); 3 light-name entries, " +
            "6 names that key no record and 0 unnamed entries stay native rows",
            Message(document, BosLevelSceneDiagnostics.Markers), StringComparison.Ordinal);

        // ⛔ Control: the packets' drawn triangles summed over the element references, before the index-repeat rule.
        var drawn = Rows(document, BosLevelSceneNativeState.GeometryKind)
            .SelectMany(static row => row["packets"]!.AsArray())
            .ToDictionary(static packet => packet![0]!.GetValue<int>(), static packet => packet![6]!.GetValue<long>());
        var references = Rows(document, BosLevelSceneNativeState.ElementsKind)
            .SelectMany(static row => row["elements"]!.AsArray())
            .Sum(element => drawn[element![4]!.GetValue<int>()]);
        Assert.Equal(105490L, references);
    }

    /// <summary>
    ///     ⚑ Every one of the 54 PS2 levels composes within the composer's limits: 81,291 elements (1,078 water quads, 764
    ///     drawn untextured, 10,490 mirrored), 15,760,630 kept triangles over 17,950,734 element vertices, the orientation
    ///     and normal counts of the census, and 33,155 markers; the largest level, LAB_2B, has 3,274 elements. The
    ///     placement lists: 33,645 entries, 106,857 properties (659 a bare <c>}</c>, 11 without <c>=</c>), 20,281 special
    ///     names, 162 light names, 12,874 resolved records by class and 328 unresolved names.
    /// </summary>
    [Fact]
    public async Task EveryPs2Level_ComposesAndMatchesTheCensus()
    {
        var build = RequirePs2Build();
        var census = new LevelCensus();
        foreach (var level in new BosLevelLocator(build).Levels)
        {
            census.Add(level.Code, (await ReadAsync(build, level.DataFilePath)).Document);
        }

        Assert.Equal(54, census.Levels);
        Assert.Equal((81291, 1078, 764, 10490), (census.Elements, census.Water, census.Untextured, census.Mirrored));
        Assert.Equal((15760630L, 17950734L), (census.Triangles, census.Vertices));
        Assert.Equal([15760630L, 7306453, 8129481, 55677, 8532, 260487], census.Orientation);
        Assert.Equal([36167L, 158, 34412, 1913], census.Normals);
        Assert.Equal(33155, census.Markers);
        Assert.Equal(("LAB_2B", 3274), census.Largest);
        Assert.True(census.LargestRows <= ModelSceneComposer.MaximumRows, census.LargestRows.ToString(CultureInfo.InvariantCulture));
        Assert.Equal((33645, 106857, 659, 11), (census.Placements, census.Properties, census.BareBraces,
            census.WithoutEquals));
        Assert.Equal("Light 162, Record 12874, Special 20281, Unresolved 328", census.Kinds());
        Assert.Equal("0: 2568, 1: 7231, 2: 149, 3: 612, 5: 6, 6: 2096, 10: 6, 11: 7, 12: 2, 13: 197", census.Classes());
    }

    /// <summary>
    ///     ⚑ ALL.DDF is a master table: the probe refuses it Confirmed from the 7 level records its 64 KiB prefix shows,
    ///     the read refuses it with the plan's message naming all 85, and <c>scene info</c> reports it Unsupported.
    ///     ⛔ Control: BAR.DDF's probe is Supported Tentative (its one level record lies beyond the prefix).
    /// </summary>
    [Fact]
    public async Task AllDdf_IsRefusedAsAMasterTable()
    {
        var build = RequirePs2Build();
        var token = TestContext.Current.CancellationToken;
        await using var source = new FolderAssetSource(build);
        var reader = new BosLevelSceneModelReader();

        var probe = reader.Probe(await ModelSourceCandidate.CreateAsync(Item(source, build, "DATA/ALL.DDF"), token));
        Assert.Equal((ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed), (probe.Kind, probe.Confidence));
        Assert.Equal(
            "ALL.DDF: master table, not a level (7 level records in its first 65536 bytes, more may follow: open a " +
            "level's own .DDF).", probe.Reason);
        var error = await Assert.ThrowsAsync<NotSupportedException>(() => ReadAsync(build, "DATA/ALL.DDF"));
        Assert.Equal("ALL.DDF: master table, not a level (85 level records: open a level's own .DDF).", error.Message);
        var info = await BethesdaSceneWorkflow.InfoAsync(Path.Combine(build, "DATA", "ALL.DDF"), null, null, null,
            AmpleMemory(), token);
        Assert.Equal(ModelInfoStatus.Unsupported, info.Status);

        var bar = reader.Probe(await ModelSourceCandidate.CreateAsync(Item(source, build, Bar), token));
        Assert.Equal((ModelProbeKind.Supported, ModelProbeConfidence.Tentative), (bar.Kind, bar.Confidence));
    }

    /// <summary>
    ///     ⚑ <c>scene info &lt;disc&gt; --entry DATA/C1/BAR/BAR.DDF</c> on the PS2 disc image (the staged .iso, else the
    ///     corpus .chd, read natively) reads BAR with its clumps out of the image, GLOBAL.CLP included: 132,274 faces over
    ///     158,853 vertices, the loose build's figures: the world's 90,404 over 107,131, since slice S9 its 23 placed
    ///     object documents' 2,679 over 3,676 (each distinct mesh counted once; S9 census_objects.py), since slice S9c its
    ///     13 posed actor documents' 27,637 over 25,240 (two meshes rest in two animations each; S9b's 11 bind-pose
    ///     documents held 23,762 over 21,900) and the two held weapons' documents, 0xAC77E23F (303 over 380, from
    ///     GLOBAL.CLP) and 0x13211C5A (181 over 286) (S9c scratch/scripts/census_posed.py and bar_weapon_docs.py), and since
    ///     slice S7 its collision layer's 105 patch meshes, 11,070 triangles over 22,140 vertices (S7 scripts/pins.py).
    /// </summary>
    [Fact]
    public async Task DiscImage_ReadsBarThroughEntry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disc = RealAssetPaths.Consoles.BrotherhoodOfSteelIso();
        Assert.SkipWhen(disc is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 disc image"));

        var result = await BethesdaSceneWorkflow.InfoAsync(disc, Bar, null, null, AmpleMemory(),
            TestContext.Current.CancellationToken);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        Assert.Equal(BosLevelSceneFormat.FormatId, result.Document!.Format);
        Assert.Equal((132274L, 158853L), (result.Document.Faces, result.Document.Vertices));
    }

    private static async Task<ModelReadResult> ReadAsync(string build, string path)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = new FolderAssetSource(build);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);
        var item = Item(source, build, path);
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

    private static ModelSourceItem Item(FolderAssetSource source, string build, string path)
    {
        var full = Path.Combine(build, path.Replace('/', Path.DirectorySeparatorChar));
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

    private static string RequirePs2Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        Assert.SkipWhen(!Directory.Exists(Path.Combine(build, "DATA")),
            RealAssetPaths.SkipMessage("the PS2 build's DATA tree"));
        return build;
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
            var counts = new[] { orientation[0], orientation[2], orientation[3], orientation[4], orientation[5], orientation[6] };
            for (var i = 0; i < counts.Length; i++)
            {
                Orientation[i] += counts[i];
            }

            if (OptionalMessage(document, BosLevelSceneDiagnostics.Normals) is { } normals)
            {
                var values = Numbers(NormalsPattern, normals);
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

        private static string? OptionalMessage(ModelDocument document, string code)
        {
            var diagnostic = document.Diagnostics.SingleOrDefault(row => row.Code == code);
            return diagnostic?.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
        }
    }
}
