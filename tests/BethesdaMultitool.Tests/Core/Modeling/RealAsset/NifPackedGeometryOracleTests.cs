using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Hop A3 for the console packed geometry (plan section 6, slice 10): every X360 and PS3 retail file listed here is
///     read beside the PC Steam Final file of the same path, and shape by shape (paired by ordinal among the geometry
///     blocks that yield a primitive; console files strip most shape names) the console primitive must reproduce the
///     PC one under the format's own precision: positions, normals, UVs and the tangent frame within one binary16 ulp
///     of the PC float (absolute floor 2^-12; float3 channels exact), and every half component is exactly the PC value
///     rounded to the nearest-even half, except the documented near-zero snapping residue, where both values are below
///     2^-12 (measured: every miss on these rows and on every measured X360 L1-L4 file is such a pair; the residue is
///     0.02% to 1.3% of the vertices per file, 25% on L6's 114 quads, all of it inside 2^-12; per file and channel on
///     these rows the exact rate is at least 0.99011, potdockbg3way01's tangents). Triangles are exact (static: the
///     identity; skinned: through the point indices, as a winding-preserving multiset), influences equal the PC
///     partition's weights and bone indices slot for slot within one half ulp, and colors equal the PC floats within
///     one byte under the platform's order. The oracle is the PC reader over the PC file plus the PC NiSkinPartition
///     read independently by <see cref="NifSkinPartitionView" />.
/// </summary>
/// <remarks>
///     <para>
///         Two or more files per layout (L1 to L6) from the measurement's file lists, plus PS3 files: a static L1 and a
///         skinned L3 and L4 file whose colors have R != B (the platform order is visible) and a skinned L3 and L4 file
///         whose colors are all grey. The pins are the SHA-256 of the archived bytes, computed 2026-09-24 with the
///         probe's BSA reader (tools/scripts/nif_feature_probe.py through TestOutput/packed-semantics-20260924/pkcommon.py).
///     </para>
///     <para>
///         Controls: one console vertex with |x| at least 1 moved by a single half ulp fails the exactness rule (the
///         near-zero branch cannot rescue it) and moved by two leaves the one-ulp tolerance; on a color layout whose
///         colors discriminate the consoles (asserted first from the decoded colors: some vertex has R, G, B not all
///         equal), the wrong platform's byte order fails the color comparison; the exact census of every channel is
///         non-empty, so the residue rule cannot pass vacuously; and an L1 or L4 shape with such colors reports a
///         positive color-order-sensitive count with ReverseEngineered provenance where every L6 shape reports zero
///         with Assumed provenance and the inferred-order diagnostic.
///     </para>
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifPackedGeometryOracleTests
{
    private const string X360Data = "Builds/Fallout - New Vegas (2010-8-22, X360 - Final)/Data";
    private const string Ps3Data = "Builds/Fallout - New Vegas (2010-9-5, PS3 - Final)/PS3_GAME/USRDIR/DATA";
    private const string PcData = "Builds/Fallout - New Vegas (2022-5-24, Steam - Final)/Data";

    /// <summary>2^-12: below it a console half and a PC float may disagree by the near-zero snap (the same floor Tolerance uses).</summary>
    private const double NearZero = 1.0 / 4096;

    [Theory]
    [InlineData("x360", "meshes/animobjects/aogenericmeal.nif", "L1",
        "b994fc22301e70e84c6aa0c12af768ea9673a2f9ee3e37126a923bd23b43496c",
        "c5963de8fc2cc553a408fecfadecec9ace43af2948f829f08d9650be943320f2", false)]
    [InlineData("x360", "meshes/architecture/wasteland/docks/potdockbg3way01.nif", "L1",
        "9bb9fdf1b01f9272654919f3910fb79de11f94f5dc74a1d9ba209a18110bafc0",
        "e4c5116ca978e4dbd2c085c990c34e8dc770f48cc89d6be719249996ba1f4461", true)]
    [InlineData("x360", "meshes/ammo/22lrammo.nif", "L2",
        "863d3f7459951df7ea51118c4476e0410cae5d3902d733cb98208c915410ac35",
        "36a4b9e49f8902ac8f28111c97ba82166b258f773b930baaecab36cc25887c19", false)]
    [InlineData("x360", "meshes/clutter/handradio/handradio.nif", "L2",
        "83315d517f0c7f07e46b936dcb0281be887ec89d24cd1892919be078abe8d05f",
        "67aa0f08ccb0598c82ad30f9c7d4693e05de784e8c43bbd458d7b431c3358137", false)]
    [InlineData("x360", "meshes/armor/enclavescientist/outfitf.nif", "L3",
        "c64cd01b4e52e5c3c0d1a24dae1e09e1b37bcb0508a3bfc9efac731fdc3365af",
        "c67fca71241a338b33a1616c6c982acdc9419dd9c241d5f37f123c67dd90cfb5", false)]
    [InlineData("x360", "meshes/armor/metalarmormkii/f/f_metmkii.nif", "L3,L4",
        "7366101fafe63ba6046d1f0761adf5945c35209093cb60ee72b16e51e9620d53",
        "8a1274b3f4dcaee98e492ae202e3a4b25900bf10d1a07ca04828b3b9a3c4ce73", false)]
    [InlineData("x360", "meshes/armor/enclavepowerarmor/backpack.nif", "L4",
        "9927274d3393f374556c0a49046edd93a08744bb09a5ebd38e5e0c3115571540",
        "47643712f96645334c03177acd536b53615e273d4b43b3bfc8dd167d824a2eb1", false)]
    [InlineData("x360", "meshes/dlcpitt/creatures/streettrog/streettrog.nif", "L3,L4",
        "d180b3bdcaf45a6a708c27b9757acf918c1a096bcd4be460cae63014785dd7d8",
        "912f071c55f97ef4a8162f0d4e13e78fe55c3d9ce0fe2727c98ec85e120fabf5", true)]
    [InlineData("x360", "meshes/interface/circular loading/loading01.nif", "L5",
        "e2919255b507633b8582fe176922813ee30251af651360a7eabd946bc963dd5b",
        "834811ef13b23b17788b4aa003bf0691c24282a648655f97eb291e6482901b08", false)]
    [InlineData("x360", "meshes/interface/hud/airtimer01.nif", "L5,L6",
        "125049c3eb3c8d711a9f9836210141f4ae4858fea87a28d467e295418d3c656f",
        "ff519a37373242bdfabac587276e7246d1e0b2c91bc66afc9f26b4a0341f7ef2", false)]
    [InlineData("x360", "meshes/interface/hud/stealthindicator01.nif", "L5,L6",
        "566e698f985b2a988e4787c680135a9754a6e6f365a61e0ec098b28eeed4f25c",
        "d6a9336098e6cc18422fe2d0c36e52698af3441d690ce81de3b9011accc01d6a", false)]
    [InlineData("x360", "meshes/interface/loading/loadinganim01.nif", "L5,L6",
        "8a5cb6434fe38e27c73d6128a3527aa66aa83fd7aaed039bdd00291de7d91f9f",
        "444af311a4251535b6e1560392c2e340ab9bf46299c534fd95fa80983b0dd6cf", false)]
    [InlineData("x360", "meshes/interface/pausescreen/pausescreen01.nif", "L5,L6",
        "c18d590153307165d0fb53fd0e7ac2315aebe170704f7dbfe3c0233cda62518c",
        "53f48745e5ab8bd6c1acaa09f151d5ad920ecf62ef4012376c1444d38688e3d9", false)]
    [InlineData("ps3", "meshes/architecture/wasteland/docks/potdockbg3way01.nif", "L1",
        "6eb4552597753451ebb755c61e287ebdfa798a19173fe57eb552a3745ebd19fe",
        "e4c5116ca978e4dbd2c085c990c34e8dc770f48cc89d6be719249996ba1f4461", true)]
    [InlineData("ps3", "meshes/armor/metalarmormkii/m/m_metmkii.nif", "L3,L4",
        "00679f0a54340e42af8fc65eada7c63d3ac32bb6a91b1efee58ce1c551d11e9b",
        "791be90b68737d7ba18a282ae218bf854eab09a63f21c766fb7ecb522cb9fec1", false)]
    [InlineData("ps3", "meshes/dlcpitt/creatures/streettrog/streettrog.nif", "L3,L4",
        "c4024b35891bee4f88d9a49e94aabb375102e153a0bfdee62eaf646ebea5929c",
        "912f071c55f97ef4a8162f0d4e13e78fe55c3d9ce0fe2727c98ec85e120fabf5", true)]
    public void PackedGeometry_ReproducesThePcFile_WithinHalfPrecision(string platform, string relativePath,
        string layouts, string consoleSha256, string pcSha256, bool colorsDiscriminatePlatform)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var consoleBytes = ReadFixture(platform == "ps3" ? Ps3Data : X360Data, relativePath);
        var pcBytes = ReadFixture(PcData, relativePath);
        Assert.Equal(consoleSha256, Convert.ToHexStringLower(SHA256.HashData(consoleBytes)));
        Assert.Equal(pcSha256, Convert.ToHexStringLower(SHA256.HashData(pcBytes)));

        var options = new Dictionary<string, string> { [BethesdaModelRegistration.PlatformOption] = platform };
        var console = Read(consoleBytes, options, path: relativePath).Document;
        var pc = Read(pcBytes, path: relativePath).Document;
        SceneValidation.ValidateStructure(console);
        Assert.DoesNotContain(console.Diagnostics, d => d.Code == NifPackedGeometryReader.PlatformAssumedDiagnostic);
        Assert.DoesNotContain(console.Diagnostics, d => d.Code == NifPackedGeometryReader.NotTypedDiagnostic);

        var consoleShapes = Shapes(console);
        var pcShapes = Shapes(pc);
        Assert.Equal(pcShapes.Count, consoleShapes.Count);
        Assert.True(consoleShapes.Count > 0, $"{relativePath}: no primitive was read.");
        var pcPartitions = PcPartitions(pcBytes);
        var expectedLayouts = layouts.Split(',');
        var seenLayouts = new HashSet<string>();
        var stats = new Tally();
        Vector3[]? firstPositions = null;
        Vector3[]? firstExpected = null;
        (Vector4[] Colors, Vector4[] Expected)? colorControl = null;
        var orderSensitiveDecoded = 0;
        var orderSensitiveReported = 0;

        for (var ordinal = 0; ordinal < consoleShapes.Count; ordinal++)
        {
            var (primitive, payload) = consoleShapes[ordinal];
            var (reference, pcPayload) = pcShapes[ordinal];
            var where = $"{relativePath} shape {ordinal} (console block {payload["geometryBlock"]}, PC block {pcPayload["geometryBlock"]})";
            var layout = (string)payload["packed"]!["layout"]!;
            seenLayouts.Add(layout);
            var halfFrame = layout is "L1" or "L2" or "L3" or "L4";
            var points = primitive.PointIndices?.Values;
            Assert.Equal(reference.Vertices.Count, points is null ? primitive.Vertices.Count : primitive.PointIndices!.PointCount);

            var expectedPositions = new Vector3[primitive.Vertices.Count];
            var consolePositions = new Vector3[primitive.Vertices.Count];
            for (var i = 0; i < primitive.Vertices.Count; i++)
            {
                var pcVertex = reference.Vertices[points is null ? i : points[i]];
                var vertex = primitive.Vertices[i];
                consolePositions[i] = vertex.Position;
                expectedPositions[i] = pcVertex.Position;
                Compare(stats.Positions, vertex.Position, pcVertex.Position, true, where, "position", i);
                Compare(stats.Normals, vertex.Normal, pcVertex.Normal, halfFrame, where, "normal", i);
                Compare(stats.Uvs, vertex.TexCoord.X, pcVertex.TexCoord.X, true, where, "u", i);
                Compare(stats.Uvs, vertex.TexCoord.Y, pcVertex.TexCoord.Y, true, where, "v", i);
            }

            firstPositions ??= consolePositions;
            firstExpected ??= expectedPositions;
            CompareTangents(stats, primitive, reference, points, halfFrame, where);
            CompareTriangles(primitive, reference, points, where);
            if (primitive.PrimaryColorAttributeIndex is not null)
            {
                Assert.NotNull(reference.PrimaryColorAttributeIndex);
                var consoleColors = primitive.Vertices.Select(v => v.Color).ToArray();
                var expectedColors = Enumerable.Range(0, primitive.Vertices.Count)
                    .Select(i => reference.Vertices[points is null ? i : points[i]].Color).ToArray();
                for (var i = 0; i < consoleColors.Length; i++)
                {
                    Assert.True(ColorsAgree(consoleColors[i], expectedColors[i]),
                        $"{where}: color {i} console {consoleColors[i]} pc {expectedColors[i]}");
                    stats.Colors++;
                }

                orderSensitiveDecoded += consoleColors.Count(IsOrderSensitive);
                orderSensitiveReported += AssertColorByteOrderFacts(payload, layout, console, where);
                if (colorsDiscriminatePlatform && colorControl is null)
                {
                    colorControl = (consoleColors, expectedColors);
                }
            }

            if (primitive.SkinInfluences is { } influences)
            {
                var pcPartition = pcPartitions[(int)pcPayload["geometryBlock"]!];
                CompareInfluences(stats, influences, primitive, pcPartition, where);
            }
        }

        Assert.Equal(expectedLayouts.Order(), seenLayouts.Order());
        AssertCensusNotVacuous(stats.Positions, "positions", relativePath);
        AssertCensusNotVacuous(stats.Normals, "normals", relativePath);
        AssertCensusNotVacuous(stats.Uvs, "uvs", relativePath);
        AssertCensusNotVacuous(stats.Tangents, "tangents", relativePath);
        Assert.Equal(seenLayouts.Contains("L6"),
            console.Diagnostics.Any(d => d.Code == NifPackedGeometryReader.ColorOrderInferredDiagnostic));
        Assert.Equal(orderSensitiveDecoded, orderSensitiveReported);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{relativePath} ({platform}, {layouts}): {consoleShapes.Count} shape(s); positions {stats.Positions}, " +
            $"normals {stats.Normals}, uvs {stats.Uvs}, tangents {stats.Tangents}, colors {stats.Colors} " +
            $"({orderSensitiveDecoded} order-sensitive), influence slots {stats.Influences}. The exact fractions " +
            $"are recorded facts, not gates: the gate is the per-component residue rule."));

        // Control 1: a console vertex whose |x| is at least 1 (well above 2^-12, so the near-zero branch cannot rescue
        // it) moved by a single half ulp fails the exactness rule, and moved by two it leaves the one-ulp tolerance
        // (the per-component gate sees it).
        var index = -1;
        for (var i = 0; i < firstPositions!.Length && index < 0; i++)
        {
            if (ExactMoved(firstPositions[i].X, firstExpected![i].X) && Math.Abs(firstExpected[i].X) >= 1f)
            {
                index = i;
            }
        }

        Assert.True(index >= 0, "no exactly matching console position with |x| >= 1 to move for the control");
        var pcX = firstExpected![index].X;
        var movedOnce = NextHalfAway(firstPositions![index].X);
        Assert.False(HalfAgrees(movedOnce, pcX), "a vertex moved by one half ulp still passed the exactness gate");
        var movedTwice = NextHalfAway(movedOnce);
        Assert.True(Math.Abs((double)movedTwice - pcX) > Tolerance(pcX),
            "a vertex moved by two half ulps stayed inside the one-ulp tolerance");

        // Control 2: on a color layout whose colors discriminate the consoles, the other platform's order fails. The
        // flag is claimed only where the decoded colors can tell the orders apart: a grey vertex (R, G, B all within
        // one byte of each other) reads the same under A,R,G,B and A,G,B,R.
        if (colorsDiscriminatePlatform)
        {
            Assert.NotNull(colorControl);
            Assert.True(orderSensitiveDecoded > 0,
                $"{relativePath}: every decoded vertex color is grey, so no vertex color can tell the platforms apart");
            var other = new Dictionary<string, string>
            {
                [BethesdaModelRegistration.PlatformOption] = platform == "ps3" ? "x360" : "ps3"
            };
            var misread = Shapes(Read(consoleBytes, other, path: relativePath).Document);
            var disagreeing = 0;
            for (var ordinal = 0; ordinal < misread.Count; ordinal++)
            {
                var (primitive, _) = misread[ordinal];
                if (primitive.PrimaryColorAttributeIndex is null)
                {
                    continue;
                }

                var (reference, _) = pcShapes[ordinal];
                var points = primitive.PointIndices?.Values;
                for (var i = 0; i < primitive.Vertices.Count; i++)
                {
                    if (!ColorsAgree(primitive.Vertices[i].Color, reference.Vertices[points is null ? i : points[i]].Color))
                    {
                        disagreeing++;
                    }
                }
            }

            Assert.True(disagreeing > 0, $"{relativePath}: the wrong platform's color order was not detected");
        }
    }

    /// <summary>Reads a fixture from a build's Data folder (loose files over archives).</summary>
    private static byte[] ReadFixture(string dataDirectory, string relativePath)
    {
        var data = RealAssetPaths.SampleDirectory(dataDirectory);
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage(dataDirectory));
        using var files = GameFileSystem.OpenDataFolder(data);
        var bytes = files.TryReadAllBytes(relativePath);
        Assert.True(bytes is not null, $"The named retail fixture is missing from {data}: {relativePath}");
        return bytes;
    }

    /// <summary>The first primitive of every geometry block that yielded one, in geometry-block order, with its facts.</summary>
    private static List<(ScenePrimitive Primitive, JsonObject Payload)> Shapes(ModelDocument document)
    {
        var byBlock = new SortedDictionary<int, (ScenePrimitive, JsonObject)>();
        foreach (var row in Rows(document, NifModelGeometryReader.PrimitiveKind))
        {
            var payload = JsonNode.Parse(row.PayloadJson)!.AsObject();
            var mesh = row.Target.Index!.Value;
            byBlock.TryAdd((int)payload["geometryBlock"]!, (document.Meshes[mesh].Primitives[0], payload));
        }

        return byBlock.Values.ToList();
    }

    /// <summary>
    ///     The PC file's partitions per skinned geometry block, read independently of the reader: the shape's Skin
    ///     Instance link, its Skin Partition link, then <see cref="NifSkinPartitionView.ReadAll" />.
    /// </summary>
    private static Dictionary<int, IReadOnlyList<NifSkinPartitionView>> PcPartitions(byte[] pcBytes)
    {
        var result = new Dictionary<int, IReadOnlyList<NifSkinPartitionView>>();
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(pcBytes));
        var schema = NifSchema.LoadEmbedded();
        var decoder = new NifBlockDecoder(schema, nif, pcBytes);
        for (var i = 0; i < nif.Blocks.Count; i++)
        {
            if (!NifModelGeometryReader.IsGeometryType(nif.Blocks[i].TypeName))
            {
                continue;
            }

            var shape = decoder.Decode(i, NifDecodeMode.Tolerant).Root;
            if (!shape.TryGet("Skin Instance", out var skin) || skin is not NifRefValue { IsNone: false } skinLink ||
                !shape.TryGet("Data", out var data) || data is not NifRefValue { IsNone: false } dataLink)
            {
                continue;
            }

            var instance = decoder.Decode(skinLink.Index, NifDecodeMode.Tolerant);
            var view = NifSkinInstanceView.Read(instance,
                schema.Inherits(instance.Type, NifModelSkinReader.DismemberType));
            if (view.PartitionLink < 0)
            {
                continue;
            }

            var vertexCount = (int)decoder.Decode(dataLink.Index, NifDecodeMode.Tolerant).Root
                .Get<NifIntegerValue>("Num Vertices").Value;
            result[i] = NifSkinPartitionView.ReadAll(decoder.Decode(view.PartitionLink, NifDecodeMode.Tolerant),
                view.Bones.Count, vertexCount);
        }

        return result;
    }

    /// <summary>
    ///     The color byte-order facts of one shape under a declared platform: an L1 or L4 shape's order was measured
    ///     (ReverseEngineered, no evidence text) while an L6 shape's is carried over (Assumed, the evidence text, and
    ///     zero order-sensitive vertices, because every retail L6 vertex is white). Returns the reported
    ///     order-sensitive count, which the caller reconciles with the decoded colors.
    /// </summary>
    private static int AssertColorByteOrderFacts(JsonObject payload, string layout, ModelDocument console, string where)
    {
        var platform = payload["packed"]!["platform"]!;
        var colors = payload["vertexColors"]!;
        Assert.False((bool)platform["assumed"]!);
        var reported = (int)platform["colorOrderSensitiveVertices"]!;
        Assert.Equal(reported, (int)colors["colorOrderSensitiveVertices"]!);
        if (layout == "L6")
        {
            Assert.Equal(nameof(SceneValueProvenance.Assumed), (string)platform["colorByteOrderProvenance"]!);
            Assert.Equal(nameof(SceneValueProvenance.Assumed), (string)colors["byteOrderProvenance"]!);
            Assert.Equal(NifPackedGeometryLayout.L6ColorInference, (string)platform["colorByteOrderEvidence"]!);
            Assert.Equal(NifPackedGeometryLayout.L6ColorInference, (string)colors["colorByteOrderEvidence"]!);
            Assert.True(reported == 0, $"{where}: an L6 shape reports {reported} order-sensitive vertices; the " +
                                       $"measurement found every retail L6 vertex white");
            Assert.Contains(console.Diagnostics, d => d.Code == NifPackedGeometryReader.ColorOrderInferredDiagnostic);
        }
        else
        {
            Assert.Equal(nameof(SceneValueProvenance.ReverseEngineered), (string)platform["colorByteOrderProvenance"]!);
            Assert.Equal(nameof(SceneValueProvenance.ReverseEngineered), (string)colors["byteOrderProvenance"]!);
            Assert.Null(platform["colorByteOrderEvidence"]);
            Assert.Null(colors["colorByteOrderEvidence"]);
        }

        return reported;
    }

    private static void CompareTangents(Tally stats, ScenePrimitive primitive, ScenePrimitive reference,
        IReadOnlyList<int>? points, bool halfFrame, string where)
    {
        Assert.NotNull(primitive.Tangents);
        Assert.NotNull(reference.Tangents);
        for (var i = 0; i < primitive.Vertices.Count; i++)
        {
            var console = primitive.Tangents.Values[i];
            var pcTangent = reference.Tangents.Values[points is null ? i : points[i]];
            Compare(stats.Tangents, new Vector3(console.X, console.Y, console.Z),
                new Vector3(pcTangent.X, pcTangent.Y, pcTangent.Z), halfFrame, where, "tangent", i);
        }
    }

    /// <summary>Static: the identity index buffer; skinned: the same winding-preserving triangle multiset through the points.</summary>
    private static void CompareTriangles(ScenePrimitive primitive, ScenePrimitive reference, IReadOnlyList<int>? points,
        string where)
    {
        if (points is null)
        {
            Assert.Equal(reference.Indices, primitive.Indices);
            return;
        }

        Assert.Equal(reference.Indices.Count, primitive.Indices.Count);
        var mapped = new List<(int, int, int)>();
        var expected = new List<(int, int, int)>();
        for (var t = 0; t + 2 < primitive.Indices.Count; t += 3)
        {
            mapped.Add(NifModelDismemberFaces.TriangleKey(points[primitive.Indices[t]], points[primitive.Indices[t + 1]],
                points[primitive.Indices[t + 2]]));
            expected.Add(NifModelDismemberFaces.TriangleKey(reference.Indices[t], reference.Indices[t + 1],
                reference.Indices[t + 2]));
        }

        mapped.Sort();
        expected.Sort();
        Assert.True(mapped.SequenceEqual(expected), $"{where}: the partition triangles are not the PC triangles.");
    }

    /// <summary>
    ///     Slot for slot against the PC partition: weights within one half ulp (the console's sentinel slot reads 0
    ///     where the PC slot is 0) and bone indices exactly, empty slots included.
    /// </summary>
    private static void CompareInfluences(Tally stats, SceneSkinInfluences influences, ScenePrimitive primitive,
        IReadOnlyList<NifSkinPartitionView> pcPartitions, string where)
    {
        Assert.Equal(4, influences.InfluencesPerVertex);
        var vertex = 0;
        foreach (var partition in pcPartitions)
        {
            Assert.NotNull(partition.Weights);
            Assert.NotNull(partition.BoneIndices);
            Assert.Equal(4, partition.WeightsPerVertex);
            for (var local = 0; local < partition.VertexCount; local++, vertex++)
            {
                for (var k = 0; k < 4; k++)
                {
                    var console = influences.Weights[vertex * 4 + k];
                    var pc = partition.Weights[local][k];
                    Assert.True(Math.Abs(console - pc) <= Tolerance(pc),
                        $"{where}: packed vertex {vertex} weight slot {k} console {console:R} pc {pc:R}");
                    Assert.True(influences.JointIndices[vertex * 4 + k] == partition.Bones[partition.BoneIndices[local][k]],
                        $"{where}: packed vertex {vertex} bone slot {k} console joint " +
                        $"{influences.JointIndices[vertex * 4 + k]} pc joint {partition.Bones[partition.BoneIndices[local][k]]}");
                    stats.Influences++;
                }
            }
        }

        Assert.Equal(primitive.Vertices.Count, vertex);
    }

    private static void Compare(Census census, Vector3 console, Vector3 pc, bool half, string where, string what,
        int vertex)
    {
        Compare(census, console.X, pc.X, half, where, what + ".x", vertex);
        Compare(census, console.Y, pc.Y, half, where, what + ".y", vertex);
        Compare(census, console.Z, pc.Z, half, where, what + ".z", vertex);
    }

    /// <summary>
    ///     One component: a float3 channel must be the PC bits; a half channel must lie within one half ulp of the PC
    ///     value AND be either the nearest-even half of it or a near-zero snapping pair (both below 2^-12), the
    ///     README's "Half-precision residue" rule. The exact count is a recorded fact.
    /// </summary>
    private static void Compare(Census census, float console, float pc, bool half, string where, string what,
        int vertex)
    {
        census.Compared++;
        if (!half)
        {
            Assert.True(BitConverter.SingleToUInt32Bits(console) == BitConverter.SingleToUInt32Bits(pc),
                $"{where}: vertex {vertex} {what} console {console:R} pc {pc:R} (float3 channel: exact copy required)");
            census.Exact++;
            return;
        }

        var error = Math.Abs((double)console - pc);
        Assert.True(error <= Tolerance(pc),
            $"{where}: vertex {vertex} {what} console {console:R} pc {pc:R} error {error:E2} exceeds one half ulp");
        var exact = ExactMoved(console, pc);
        Assert.True(exact || HalfAgrees(console, pc),
            $"{where}: vertex {vertex} {what} console {console:R} pc {pc:R} is neither the nearest-even half of the " +
            $"PC value nor a near-zero snapping pair (both below 2^-12)");
        if (exact)
        {
            census.Exact++;
        }
    }

    /// <summary>True when the console float is exactly the PC float rounded to the nearest-even half.</summary>
    private static bool ExactMoved(float console, float pc)
    {
        return BitConverter.SingleToUInt32Bits(console) ==
               BitConverter.SingleToUInt32Bits((float)BitConverter.UInt16BitsToHalf(BitConverter.HalfToUInt16Bits((Half)pc)));
    }

    /// <summary>The exactness gate: the nearest-even half of the PC value, or a near-zero snapping pair.</summary>
    private static bool HalfAgrees(float console, float pc)
    {
        return ExactMoved(console, pc) || (Math.Abs(console) < NearZero && Math.Abs(pc) < NearZero);
    }

    /// <summary>One binary16 ulp at the PC value, with an absolute floor of 2^-12 for near-zero values.</summary>
    private static double Tolerance(float pc)
    {
        var magnitude = Math.Abs((double)pc);
        if (magnitude == 0)
        {
            return Math.Pow(2, -12);
        }

        var exponent = Math.Max(Math.Floor(Math.Log2(magnitude)), -14);
        return Math.Max(Math.Pow(2, exponent - 10), Math.Pow(2, -12));
    }

    private static bool ColorsAgree(Vector4 console, Vector4 pc)
    {
        const float tolerance = 1f / 255f + 1e-6f;
        return Math.Abs(console.X - pc.X) <= tolerance && Math.Abs(console.Y - pc.Y) <= tolerance &&
               Math.Abs(console.Z - pc.Z) <= tolerance && Math.Abs(console.W - pc.W) <= tolerance;
    }

    /// <summary>True when a decoded color's R, G, B are not all within one byte of each other (the two orders then differ).</summary>
    private static bool IsOrderSensitive(Vector4 color)
    {
        const float tolerance = 1f / 255f + 1e-6f;
        return Math.Abs(color.X - color.Y) > tolerance || Math.Abs(color.Y - color.Z) > tolerance ||
               Math.Abs(color.X - color.Z) > tolerance;
    }

    /// <summary>The next half away from zero (one half ulp of larger magnitude), widened.</summary>
    private static float NextHalfAway(float value)
    {
        var bits = BitConverter.HalfToUInt16Bits((Half)value);
        return (float)BitConverter.UInt16BitsToHalf((ushort)(bits + 1));
    }

    /// <summary>A channel was compared and has at least one exact component, so the residue rule did not pass vacuously.</summary>
    private static void AssertCensusNotVacuous(Census census, string what, string relativePath)
    {
        Assert.True(census.Compared > 0, $"{relativePath}: no {what} compared.");
        Assert.True(census.Exact > 0, $"{relativePath}: no {what} component equals the half-rounded PC value.");
    }

    /// <summary>Compared and exactly matching components of one channel.</summary>
    private sealed class Census
    {
        /// <summary>The components compared.</summary>
        public int Compared { get; set; }

        /// <summary>The components equal to the half-rounded PC value.</summary>
        public int Exact { get; set; }

        /// <inheritdoc />
        public override string ToString()
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{Exact}/{Compared} exact ({(Compared == 0 ? 0 : (double)Exact / Compared):P3})");
        }
    }

    /// <summary>The per-file tally.</summary>
    private sealed class Tally
    {
        /// <summary>Positions.</summary>
        public Census Positions { get; } = new();

        /// <summary>Normals.</summary>
        public Census Normals { get; } = new();

        /// <summary>UV set 0.</summary>
        public Census Uvs { get; } = new();

        /// <summary>Tangent xyz.</summary>
        public Census Tangents { get; } = new();

        /// <summary>Colors compared.</summary>
        public int Colors { get; set; }

        /// <summary>Influence slots compared.</summary>
        public int Influences { get; set; }
    }
}
