using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     A measurement, never a gate (assets preview rework, design v2 section 8.1, package B0a): the collision-depth
///     census (<see cref="BosLevelSceneGroundDepthCensus" />) of PS2 BAR, PS2 T_GAZ and Xbox BAR, each level read as the
///     ground retail tests read one (an inspection read: no pixel decoded, the same nodes and meshes a conversion read
///     builds), written with its bins, percentiles, section 8.2's shares and decision, the surface kinds that came
///     nearest per bin and a few rectangles per bin, and the three pooled, to
///     <c>TestOutput/bos-collision-depth-census-&lt;yyyymmdd&gt;/census.json</c>. As section 8.1 states, it asserts
///     nothing beyond the run completing: a level none of whose rectangles has a surface within 64 units is written
///     with <c>measured</c> 0 and its decision's reason, not failed. Explicit, and needs <c>RUN_BUCKET_B=1</c>.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Tool)]
public sealed class BosCollisionDepthCensusTool
{
    /// <summary>The output folder's prefix under the repository's TestOutput; the run's local date follows.</summary>
    private const string OutputPrefix = "bos-collision-depth-census-";

    /// <summary>The rectangles listed per bin as examples.</summary>
    private const int ExamplesPerBin = 3;

    /// <summary>The census file's JSON layout.</summary>
    private static readonly JsonSerializerOptions CensusJson = new() { WriteIndented = true };

    /// <summary>Measures the three levels and writes the census (see the type summary).</summary>
    [Fact(Explicit = true)]
    public async Task WritesTheCollisionDepthCensusOfBarAndTGaz()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var ps2 = RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build();
        Assert.SkipWhen(ps2 is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel PS2 build tree"));
        var xbox = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(xbox is null, RealAssetPaths.SkipMessage("Fallout: Brotherhood of Steel Xbox tree"));
        var token = TestContext.Current.CancellationToken;
        Level[] targets = [new("PS2", ps2, "BAR"), new("PS2", ps2, "T_GAZ"), new("Xbox", xbox, "BAR")];

        var rows = new JsonArray();
        var pooled = new List<BosLevelSceneGroundDepthSample>();
        var summaries = new List<BosLevelSceneGroundDepthSummary>();
        foreach (var target in targets)
        {
            var directory = Assert.Single(new BosLevelLocator(target.Root).Levels,
                candidate => string.Equals(candidate.Code, target.Code, StringComparison.OrdinalIgnoreCase));
            var clock = Stopwatch.StartNew();
            var document = await ReadAsync(target.Root, directory.DataFilePath, token);
            var read = clock.Elapsed;
            clock.Restart();
            var measurement = BosLevelSceneGroundDepthCensus.Measure(document, token);
            var summary = BosLevelSceneGroundDepthCensus.Summarize(measurement.Samples);
            var measured = clock.Elapsed;
            var label = target.Platform + " " + directory.Code;
            pooled.AddRange(measurement.Samples);
            summaries.Add(summary);
            rows.Add((JsonNode)new JsonObject
            {
                ["platform"] = target.Platform,
                ["code"] = directory.Code,
                ["path"] = directory.DataFilePath,
                ["document"] = document.Name,
                ["nodes"] = document.Nodes.Count,
                ["collisionRoot"] = measurement.Root,
                ["surfaceTriangles"] = measurement.SurfaceTriangles,
                ["verticalTriangles"] = measurement.VerticalTriangles,
                ["readMilliseconds"] = Math.Round(read.TotalMilliseconds),
                ["censusMilliseconds"] = Math.Round(measured.TotalMilliseconds),
                ["summary"] = Summary(summary),
                ["nearestSurfaceKinds"] = SurfaceKinds(document, measurement),
                ["examples"] = Examples(document, measurement)
            });
            TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{label}: {summary.Rectangles:N0} rectangles, {summary.Measured:N0} measured, {summary.None:N0} none; " +
                $"{measurement.SurfaceTriangles:N0} surface triangles; read {read.TotalSeconds:0.0} s, census " +
                $"{measured.TotalSeconds:0.0} s; {summary.Reason}"));
        }

        var first = summaries[0];
        var agree = summaries.TrueForAll(row => row.Rule == first.Rule && Nullable.Equals(row.Offset, first.Offset));
        var census = new JsonObject
        {
            ["generated"] = DateTime.Now.ToString("O", CultureInfo.InvariantCulture),
            ["design"] = "TestOutput/assets-preview-rework-20261016/DESIGN-v2.txt sections 8.1 (census) and 8.2 (rule)",
            ["rules"] = new JsonObject
            {
                ["up"] = "+Z, the level document's declared up (BosLevelSceneUnits.Basis, not normalized by the reader)",
                ["terraces"] = "every quad under the node named " + BosLevelSceneGround.RootNodeName +
                               ", its center the mean of its four corners through its node's world matrix",
                ["surfaces"] = "every other drawn triangle with an XY area (world elements, water, objects, actors, " +
                               "weapons); vertical triangles are counted and never searched",
                ["searchRange"] = BosLevelSceneGroundDepthCensus.SearchRange,
                ["gridSize"] = BosLevelSceneGroundDepthCensus.GridSize,
                ["coplanarTolerance"] = BosLevelSceneGroundDepthCensus.CoplanarTolerance,
                ["tie"] = "the higher surface",
                ["percentile"] = "99th by nearest rank: the value of rank ceil(0.99 n) of the n values in ascending order",
                ["read"] = "inspection: no pixel decoded; the same nodes and meshes as a conversion read"
            },
            ["levels"] = rows,
            ["pooled"] = Summary(BosLevelSceneGroundDepthCensus.Summarize(pooled)),
            ["pooledNote"] = "the three levels' rectangles together; PS2 BAR and Xbox BAR are the same level on two " +
                             "consoles, so BAR counts twice",
            ["decisionsAgree"] = agree
        };
        var path = await WriteCensusAsync(census, token);
        TestContext.Current.TestOutputHelper?.WriteLine("Census written to " + path);
    }

    /// <summary>
    ///     Reads one level with the production reader as the ground retail tests do (BosLevelSceneGroundRetailTests):
    ///     an inspection read with the level companions, the document's structure checked.
    /// </summary>
    private static async Task<ModelDocument> ReadAsync(string root, string path, CancellationToken cancellationToken)
    {
        await using var source = new FolderAssetSource(root);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);
        var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        var item = new ModelSourceItem(source,
            new AssetEntry(new AssetReference(source.Id, path), new FileInfo(full).Length, Provenance: full));
        await using var stream = await item.OpenReadAsync(cancellationToken);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata,
                companionResolver: levels.ResolveAsync, purpose: ModelReadPurpose.Inspection);
            var result = new BosLevelSceneModelReader().Read(item, context, cancellationToken);
            SceneValidation.ValidateStructure(result.Document, cancellationToken);
            return result.Document;
        }
        finally
        {
            await cache.DisposeAsync();
        }
    }

    /// <summary>A summary as JSON: counts per bin and class, percentiles, shares and the rule's decision.</summary>
    private static JsonObject Summary(BosLevelSceneGroundDepthSummary summary)
    {
        var byClass = new JsonObject();
        for (var k = 0; k < summary.ByClass.Count; k++)
        {
            byClass[((BosLevelSceneGroundClass)k).ToString()] = Counts(summary.ByClass[k]);
        }

        var bins = new JsonArray();
        for (var bin = 0; bin < BosLevelSceneGroundDepthCensus.BinCount; bin++)
        {
            bins.Add((JsonNode)BosLevelSceneGroundDepthCensus.BinLabel(bin));
        }

        return new JsonObject
        {
            ["rectangles"] = summary.Rectangles,
            ["measured"] = summary.Measured,
            ["none"] = summary.None,
            ["bins"] = bins,
            ["total"] = Counts(summary.Totals),
            ["byClass"] = byClass,
            ["p99AbsDepthBelowHalf"] = summary.PercentileBelowHalf,
            ["p99AbsDepthBelowTwo"] = summary.PercentileBelowTwo,
            ["c"] = summary.CoplanarShare,
            ["s"] = summary.SpreadShare,
            ["decision"] = new JsonObject
            {
                ["rule"] = summary.Rule switch
                {
                    BosLevelSceneGroundDepthRule.Coplanar => "P1",
                    BosLevelSceneGroundDepthRule.Spread => "P2",
                    _ => null
                },
                ["presentation"] = summary.Rule?.ToString(),
                ["p"] = summary.Offset,
                ["reason"] = summary.Reason
            }
        };
    }

    /// <summary>Counts as a JSON array.</summary>
    private static JsonArray Counts(IReadOnlyList<long> counts)
    {
        var array = new JsonArray();
        foreach (var count in counts)
        {
            array.Add((JsonNode)count);
        }

        return array;
    }

    /// <summary>
    ///     Per bin, how many rectangles each kind of surface came nearest to: the placement it belongs to (the name of its
    ///     composed root before the first colon: world, object or weapon), a world node also by its own kind (element or
    ///     water).
    /// </summary>
    private static JsonObject SurfaceKinds(ModelDocument document, BosLevelSceneGroundDepthMeasurement measurement)
    {
        var parents = Parents(document);
        var counts = new SortedDictionary<int, SortedDictionary<string, long>>();
        foreach (var sample in measurement.Samples.Where(static candidate => candidate.SurfaceNode is not null))
        {
            var bin = BosLevelSceneGroundDepthCensus.Bin(sample.Depth);
            var kind = SurfaceKind(document, parents, sample.SurfaceNode.GetValueOrDefault());
            if (!counts.TryGetValue(bin, out var kinds))
            {
                kinds = new SortedDictionary<string, long>(StringComparer.Ordinal);
                counts.Add(bin, kinds);
            }

            kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
        }

        var json = new JsonObject();
        foreach (var (bin, kinds) in counts)
        {
            var row = new JsonObject();
            foreach (var (kind, count) in kinds)
            {
                row[kind] = count;
            }

            json[BosLevelSceneGroundDepthCensus.BinLabel(bin)] = row;
        }

        return json;
    }

    /// <summary>The kind of the surface a node draws (see <see cref="SurfaceKinds" />).</summary>
    private static string SurfaceKind(ModelDocument document, Dictionary<int, int> parents, int node)
    {
        var top = node;
        while (parents.TryGetValue(top, out var parent))
        {
            top = parent;
        }

        var placement = document.Nodes[top].Name.Split(':')[0];
        return string.Equals(placement, BosLevelSceneComposition.WorldIdentity, StringComparison.Ordinal)
            ? placement + "/" + document.Nodes[node].Name.Split(':')[0]
            : placement;
    }

    /// <summary>The first rectangles of each bin: node, class, center, depth and the surface's node.</summary>
    private static JsonArray Examples(ModelDocument document, BosLevelSceneGroundDepthMeasurement measurement)
    {
        var examples = new JsonArray();
        for (var bin = 0; bin < BosLevelSceneGroundDepthCensus.BinCount; bin++)
        {
            var first = new JsonArray();
            var wanted = bin;
            foreach (var sample in measurement.Samples
                         .Where(candidate => BosLevelSceneGroundDepthCensus.Bin(candidate.Depth) == wanted)
                         .Take(ExamplesPerBin))
            {
                first.Add((JsonNode)new JsonObject
                {
                    ["node"] = document.Nodes[sample.Node].Name,
                    ["class"] = sample.Class.ToString(),
                    ["x"] = sample.X,
                    ["y"] = sample.Y,
                    ["z"] = sample.Z,
                    ["d"] = sample.Depth,
                    ["surface"] = sample.SurfaceNode is { } surface ? document.Nodes[surface].Name : null
                });
            }

            examples.Add((JsonNode)new JsonObject
            {
                ["bin"] = BosLevelSceneGroundDepthCensus.BinLabel(bin),
                ["first"] = first
            });
        }

        return examples;
    }

    /// <summary>Each node's parent, by index.</summary>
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

    /// <summary>Writes the census under the repository's TestOutput, in a folder named for the run's local date.</summary>
    /// <returns>The file written.</returns>
    private static async Task<string> WriteCensusAsync(JsonObject census, CancellationToken cancellationToken)
    {
        var directory = Path.Combine(SourceContract.RepoRoot, "TestOutput",
            OutputPrefix + DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "census.json");
        await File.WriteAllTextAsync(path, census.ToJsonString(CensusJson), cancellationToken);
        return path;
    }

    /// <summary>One level to measure: its platform, the build tree it is read from and its directory code.</summary>
    private sealed record Level(string Platform, string Root, string Code);
}
