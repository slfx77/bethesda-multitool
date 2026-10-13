using System.Globalization;
using System.Numerics;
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
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the placed objects (BoS level plan, slice S9) on both discs. Every figure
///     was measured beforehand by the S9 package's census (TestOutput/bos-s9-20261012/scratch/scripts/census_objects.py,
///     a Python port of the S9 rules over the retail data using BMT's own S2, S5 and S8 mirrors, never reading back from
///     the code under test). Reads are inspection reads (no pixel decoded), which build the same nodes and bindings.
///     Since slice S9b the objects rows also hold the placed actors (class 0); this census counts the placements of
///     classes 1, 2, 3 and 13 and the documents they place, so its figures are S9's (the actors are
///     <see cref="BosLevelSceneActorRetailTests" />'), and class 0 is no longer a marker-only class.
/// </summary>
/// <remarks>
///     <para>
///         The containment control, as the plan asks (placed object bounds against their level's element extent), defined
///         here: a placed object's drawn vertices in the level frame, their bounding box inside the union of every element's
///         stored box widened by 0.5 on every axis. ⛔ Rival: the model unit read as the stored integer / 4 instead of / 16
///         (the world elements' unit). ⚠ The control is blind to rotation (V-OBJ: every rotation rival scores within 3 of
///         the code), so the sign is settled by the coincidence control, PS2 only: a placed object's distinct vertex
///         positions within 0.25 on every axis of a world element vertex, under the code's angle against the sign flip
///         (-a + 0x4000).
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BosLevelSceneObjectRetailTests
{
    private const string Ps2Bar = "DATA/C1/BAR/BAR.DDF";

    private const string XboxBar = "resx/c1/BAR/BAR.ddf";

    private const double Slack = 0.5;

    private const double Coincidence = 0.25;

    /// <summary>
    ///     ⚑ PS2 BAR: 75 placements of class 1 and 3 records, 73 placed (71 class 1, 2 class 3, the two class-3 meshes in
    ///     GLOBAL.CLP), 2 meshless; 23 object documents of 2,679 kept triangles and 3,676 vertices; none untextured (the
    ///     two flies01 placements' 10 x 10 #CCA91BA3 is a 1,616-byte section whose header declares 1,552, read through its
    ///     64-byte zero pad since TestOutput/bos-texture-trailing-pad-20261012; S9 measured 2 untextured before it);
    ///     68 of 73 placed bounding boxes inside the element extent. ⛔ Control: the model unit read as / 4 leaves 11 inside.
    /// </summary>
    [Fact]
    public async Task Ps2Bar_PlacesItsObjects()
    {
        var build = RequirePs2Build();
        var census = new ObjectCensus();
        census.Add((await ReadAsync(build, Ps2Bar)).Document);

        Assert.Equal("Meshless 2, Placed 73", census.Outcomes());
        Assert.Equal("1: 71, 3: 2", census.PlacedClasses());
        Assert.Equal((23, 2679L, 3676L), (census.Documents, census.Triangles, census.Vertices));
        Assert.Equal(0, census.Untextured);
        Assert.Equal((68, 11), (census.Inside, census.InsideQuarterUnit));
    }

    /// <summary>
    ///     ⚑ Every PS2 level: 8,189 placements of class 1, 2, 3 and 13 records; 7,799 placed (class 1 6,938, class 2 52,
    ///     class 3 612, class 13 197) and 390 meshless (293 class 1 on 7 invisible records, 97 class 2), none refused;
    ///     1,196 object documents of 246,255 kept triangles and 313,498 vertices; none untextured (the 27 fly-swarm
    ///     placements S9 measured untextured read through their 64-byte zero pad since the trailing-pad package; their
    ///     vertices are welded on the raw UV words, so no count above moves); 288 drawn at a record scale other than 1; at
    ///     most 390 objects in one level (WARE_2). Markers only: 6 class-5, 2,096 class-6, 6 class-10, 7 class-11 and 2
    ///     class-12 placements (the 2,568 actor placements are drawn since slice S9b). Containment: 7,755 of 7,799 inside
    ///     (class 1: 6,895, V-OBJ's figure).
    ///     ⛔ Control: / 4 leaves 3,298 (class 1: 2,445, V-OBJ's). The sign: 53,153 placed distinct object vertex positions
    ///     coincide with a world vertex under the code (census, each axis within 0.25), 36,340 under the sign flip; pinned
    ///     within 1 percent each (float32 entries against the census's doubles), and the flip must lose by 15,000.
    /// </summary>
    [Fact]
    public async Task EveryPs2Level_PlacesTheCensusObjectsByTheCodeAngle()
    {
        var build = RequirePs2Build();
        var census = new ObjectCensus { Coincidences = true };
        foreach (var level in new BosLevelLocator(build).Levels)
        {
            census.Add((await ReadAsync(build, level.DataFilePath)).Document);
        }

        Assert.Equal("Meshless 390, Placed 7799", census.Outcomes());
        Assert.Equal("1: 6938, 2: 52, 3: 612, 13: 197", census.PlacedClasses());
        Assert.Equal((1196, 246255L, 313498L), (census.Documents, census.Triangles, census.Vertices));
        Assert.Equal((0, 288, 390), (census.Untextured, census.Scaled, census.MostPlaced));
        Assert.Equal("5: 6, 6: 2096, 10: 6, 11: 7, 12: 2", census.MarkerClasses());
        Assert.Equal((7755, 3298), (census.Inside, census.InsideQuarterUnit));
        Assert.Equal((6895, 2445), (census.InsideClass1, census.InsideQuarterUnitClass1));
        Assert.InRange(census.CoincideCode, 52621L, 53685L);
        Assert.InRange(census.CoincideFlip, 35976L, 36704L);
        Assert.True(census.CoincideCode - census.CoincideFlip >= 15000,
            string.Create(CultureInfo.InvariantCulture, $"code {census.CoincideCode}, flip {census.CoincideFlip}"));
    }

    /// <summary>
    ///     ⚑ Every Xbox level (53 worlds; LAB_2b refused as before): 8,091 placements of class 1, 2, 3 and 13 records;
    ///     7,701 placed (class 1 6,840, class 2 52, class 3 612, class 13 197), 390 meshless; 1,183 object documents of
    ///     242,354 kept triangles and 279,491 vertices; none untextured (the Xbox fly-swarm textures read); 284 scaled;
    ///     containment 7,657 of 7,701. ⛔ Control: / 4 leaves 3,281.
    /// </summary>
    [Fact]
    public async Task EveryXboxLevel_PlacesTheCensusObjects()
    {
        var root = RequireXboxTree();
        var census = new ObjectCensus();
        var refused = new List<string>();
        foreach (var level in new BosLevelLocator(root).Levels)
        {
            try
            {
                census.Add((await ReadAsync(root, level.DataFilePath)).Document);
            }
            catch (NotSupportedException)
            {
                refused.Add(level.Code);
            }
        }

        Assert.Equal(["LAB_2b"], refused);
        Assert.Equal("Meshless 390, Placed 7701", census.Outcomes());
        Assert.Equal("1: 6840, 2: 52, 3: 612, 13: 197", census.PlacedClasses());
        Assert.Equal((1183, 242354L, 279491L), (census.Documents, census.Triangles, census.Vertices));
        Assert.Equal((0, 284, 390), (census.Untextured, census.Scaled, census.MostPlaced));
        Assert.Equal((7657, 3281), (census.Inside, census.InsideQuarterUnit));
    }

    /// <summary>
    ///     ⚑ The Xbox BAR places the same 73 objects as the PS2 BAR (the placement lists are byte-identical, spec 14.5), all
    ///     textured: 23 documents of 2,680 kept triangles and 3,508 vertices (one per vertex-buffer entry a drawn segment
    ///     uses); 68 inside, / 4 11.
    /// </summary>
    [Fact]
    public async Task XboxBar_PlacesItsObjects()
    {
        var root = RequireXboxTree();
        var census = new ObjectCensus();
        census.Add((await ReadAsync(root, XboxBar)).Document);

        Assert.Equal("Meshless 2, Placed 73", census.Outcomes());
        Assert.Equal((23, 2680L, 3508L, 0), (census.Documents, census.Triangles, census.Vertices, census.Untextured));
        Assert.Equal((68, 11), (census.Inside, census.InsideQuarterUnit));
    }

    private static async Task<ModelReadResult> ReadAsync(string root, string path)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = new FolderAssetSource(root);
        await using var levels = BethesdaSceneWorkflow.OpenLevelCompanions(null);
        var full = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        var item = new ModelSourceItem(source,
            new AssetEntry(new AssetReference(source.Id, path), new FileInfo(full).Length, Provenance: full));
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

    /// <summary>The sums over every level read, over the placements of classes 1, 2, 3 and 13 and their documents.</summary>
    private sealed class ObjectCensus
    {
        private readonly SortedDictionary<long, int> _markerClasses = new();
        private readonly SortedDictionary<string, int> _outcomes = new(StringComparer.Ordinal);
        private readonly SortedDictionary<long, int> _placedClasses = new();

        /// <summary>Whether to run the PS2 coincidence control (it costs a world vertex grid per level).</summary>
        public bool Coincidences { get; init; }

        public int Documents { get; private set; }

        public long Triangles { get; private set; }

        public long Vertices { get; private set; }

        public int Untextured { get; private set; }

        public int Scaled { get; private set; }

        public int MostPlaced { get; private set; }

        public int Inside { get; private set; }

        public int InsideQuarterUnit { get; private set; }

        public int InsideClass1 { get; private set; }

        public int InsideQuarterUnitClass1 { get; private set; }

        public long CoincideCode { get; private set; }

        public long CoincideFlip { get; private set; }

        public void Add(ModelDocument document)
        {
            var parents = Parents(document);
            var objects = Rows(document, BosLevelSceneObjectNativeState.ObjectsKind)
                .SelectMany(static row => row["objects"]!.AsArray()).Select(static entry => entry!.AsArray())
                .Where(static entry => entry[2]!.GetValue<long>() != 0).ToList();
            var placedDocuments = objects.Where(static entry => entry[5]!.GetValue<string>() == "Placed")
                .Select(static entry => entry[7]!.GetValue<int>()).ToHashSet();
            var documents = Rows(document, BosLevelSceneObjectNativeState.DocumentsKind)
                .SelectMany(static row => row["documents"]!.AsArray()).Select(static entry => entry!.AsArray())
                .Where(entry => entry[2]!.GetValue<string>() == "Placed" &&
                                placedDocuments.Contains(entry[0]!.GetValue<int>())).ToList();
            foreach (var marker in Rows(document, BosLevelSceneObjectNativeState.ObjectsKind).Take(1)
                         .SelectMany(static row => row["markerClasses"]!.AsObject()))
            {
                var type = long.Parse(marker.Key, CultureInfo.InvariantCulture);
                _markerClasses[type] = _markerClasses.GetValueOrDefault(type) + marker.Value!.GetValue<int>();
            }

            Documents += documents.Count;
            Triangles += documents.Sum(static entry => entry[11]!.GetValue<long>());
            Vertices += documents.Sum(static entry => entry[12]!.GetValue<long>());
            var untexturedDocuments = documents.Where(static entry => entry[28] is null)
                .Select(static entry => entry[0]!.GetValue<int>()).ToHashSet();
            var (lo, hi) = Extent(document);
            var grid = Coincidences ? WorldGrid(document, parents) : null;
            var placed = 0;
            foreach (var entry in objects)
            {
                var outcome = entry[5]!.GetValue<string>();
                _outcomes[outcome] = _outcomes.GetValueOrDefault(outcome) + 1;
                if (outcome != "Placed")
                {
                    continue;
                }

                placed++;
                var type = entry[2]!.GetValue<long>();
                _placedClasses[type] = _placedClasses.GetValueOrDefault(type) + 1;
                Untextured += untexturedDocuments.Contains(entry[7]!.GetValue<int>()) ? 1 : 0;
#pragma warning disable S1244 // The record scale is a stored value, compared as stored.
                Scaled += entry[12]!.GetValue<float>() != 1f ? 1 : 0;
#pragma warning restore S1244
                var helper = entry[6]!.GetValue<int>();
                var root = Assert.Single(document.Nodes[helper].Children);
                var matrix = WorldMatrix(document, parents, root);
                var model = document.Meshes[document.Nodes[root].MeshIndex!.Value].Primitives
                    .SelectMany(static primitive => primitive.Vertices).Select(static vertex => vertex.Position)
                    .Distinct().ToList();
                var inside = Contained(model.Select(position => Transform(matrix, position)), lo, hi);
                var quarter = Contained(model.Select(position => Transform(matrix, position * 4f)), lo, hi);
                Inside += inside ? 1 : 0;
                InsideQuarterUnit += quarter ? 1 : 0;
                if (type == 1)
                {
                    InsideClass1 += inside ? 1 : 0;
                    InsideQuarterUnitClass1 += quarter ? 1 : 0;
                }

                if (grid is not null)
                {
                    var flip = Flipped(entry, matrix);
                    CoincideCode += model.Count(position => grid.Near(Transform(matrix, position)));
                    CoincideFlip += model.Count(position => grid.Near(Transform(flip, position)));
                }
            }

            MostPlaced = Math.Max(MostPlaced, placed);
        }

        public string Outcomes()
        {
            return string.Join(", ", _outcomes.Select(static pair => string.Create(CultureInfo.InvariantCulture,
                $"{pair.Key} {pair.Value}")));
        }

        public string PlacedClasses()
        {
            return Join(_placedClasses);
        }

        public string MarkerClasses()
        {
            return Join(_markerClasses);
        }

        private static string Join(SortedDictionary<long, int> counts)
        {
            return string.Join(", ", counts.Select(static pair => string.Create(CultureInfo.InvariantCulture,
                $"{pair.Key}: {pair.Value}")));
        }

        /// <summary>
        ///     The sign-flipped placement transform, written out here (not the production code): the stored angle a of
        ///     the row turned by 2 pi (-a + 0x4000) / 65536, the record scale and position of the composed transform.
        /// </summary>
        private static Matrix4x4 Flipped(JsonArray entry, Matrix4x4 code)
        {
            var angle = entry[8]!.GetValue<int>();
            var scale = entry[12]!.GetValue<float>();
            var phi = 2.0 * Math.PI * ((-angle + 0x4000) & 0xFFFF) / 65536.0;
            var cos = (float)(scale * Math.Cos(phi));
            var sin = (float)(scale * Math.Sin(phi));
            return new Matrix4x4(cos, sin, 0f, 0f, -sin, cos, 0f, 0f, 0f, 0f, scale, 0f, code.M41, code.M42, code.M43,
                1f);
        }

        /// <summary>The union of every element's stored box (the element rows' bounds, as stored floats).</summary>
        private static ((double X, double Y, double Z) Lo, (double X, double Y, double Z) Hi) Extent(ModelDocument document)
        {
            double[] lo = [double.MaxValue, double.MaxValue, double.MaxValue];
            double[] hi = [double.MinValue, double.MinValue, double.MinValue];
            foreach (var element in Rows(document, BosLevelSceneNativeState.ElementsKind)
                         .SelectMany(static row => row["elements"]!.AsArray()))
            {
                var min = element![12]!.AsArray();
                var max = element[13]!.AsArray();
                for (var k = 0; k < 3; k++)
                {
                    lo[k] = Math.Min(lo[k], min[k]!.GetValue<float>());
                    hi[k] = Math.Max(hi[k], max[k]!.GetValue<float>());
                }
            }

            return ((lo[0], lo[1], lo[2]), (hi[0], hi[1], hi[2]));
        }

        private static bool Contained(IEnumerable<(double X, double Y, double Z)> points,
            (double X, double Y, double Z) lo, (double X, double Y, double Z) hi)
        {
            return points.All(p => p.X >= lo.X - Slack && p.X <= hi.X + Slack && p.Y >= lo.Y - Slack &&
                                   p.Y <= hi.Y + Slack && p.Z >= lo.Z - Slack && p.Z <= hi.Z + Slack);
        }

        /// <summary>A row-vector transform evaluated in double from its float entries: M11 x + M21 y + M31 z + M41, ...</summary>
        private static (double X, double Y, double Z) Transform(Matrix4x4 m, Vector3 v)
        {
            double x = v.X, y = v.Y, z = v.Z;
            return ((double)m.M11 * x + (double)m.M21 * y + (double)m.M31 * z + m.M41,
                (double)m.M12 * x + (double)m.M22 * y + (double)m.M32 * z + m.M42,
                (double)m.M13 * x + (double)m.M23 * y + (double)m.M33 * z + m.M43);
        }

        /// <summary>The world positions of every drawn world element's vertices, in a 0.5-unit grid.</summary>
        private static PointGrid WorldGrid(ModelDocument document, Dictionary<int, int> parents)
        {
            var grid = new PointGrid();
            for (var i = 0; i < document.Nodes.Count; i++)
            {
                var node = document.Nodes[i];
                if (!node.Name.StartsWith("element:", StringComparison.Ordinal) || node.MeshIndex is not { } mesh)
                {
                    continue;
                }

                var matrix = WorldMatrix(document, parents, i);
                foreach (var vertex in document.Meshes[mesh].Primitives.SelectMany(static primitive => primitive.Vertices))
                {
                    grid.Add(Transform(matrix, vertex.Position));
                }
            }

            return grid;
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

        private static IEnumerable<JsonObject> Rows(ModelDocument document, string kind)
        {
            return document.NativeStates.Where(row => row.Kind == kind)
                .Select(static row => JsonNode.Parse(row.PayloadJson)!.AsObject());
        }
    }

    /// <summary>Points hashed into 0.5-unit cells, asked whether any lies within 0.25 on every axis.</summary>
    private sealed class PointGrid
    {
        private const double Cell = 0.5;

        private readonly Dictionary<(long X, long Y, long Z), List<(double X, double Y, double Z)>> _cells = new();

        public void Add((double X, double Y, double Z) point)
        {
            var key = Key(point);
            if (!_cells.TryGetValue(key, out var list))
            {
                list = [];
                _cells.Add(key, list);
            }

            list.Add(point);
        }

        public bool Near((double X, double Y, double Z) point)
        {
            var (cx, cy, cz) = Key(point);
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    for (var dz = -1; dz <= 1; dz++)
                    {
                        if (!_cells.TryGetValue((cx + dx, cy + dy, cz + dz), out var list))
                        {
                            continue;
                        }

                        if (list.Exists(q => Math.Abs(q.X - point.X) <= Coincidence &&
                                             Math.Abs(q.Y - point.Y) <= Coincidence &&
                                             Math.Abs(q.Z - point.Z) <= Coincidence))
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static (long, long, long) Key((double X, double Y, double Z) point)
        {
            return ((long)Math.Floor(point.X / Cell), (long)Math.Floor(point.Y / Cell), (long)Math.Floor(point.Z / Cell));
        }
    }
}
