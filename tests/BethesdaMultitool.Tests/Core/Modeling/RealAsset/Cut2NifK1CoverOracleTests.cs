using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.NifModelOracleSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Bucket B, cut-2 slice K1 over its cover manifest (<see cref="Cut2NifK1CoverManifest" />): every 20.0.0.4 scene
///     graph (the 34 Oblivion skeletons and collisionboxstatic.nif) read through the reader contract against the
///     independent probe's record at scope <c>cut2</c> (<see cref="Cut2NifK1Expectations" />). The probe admits it with
///     the scene-graph evidence; hop A2: the coverage census is the probe's header block table, nothing is Dropped, Typed
///     is exactly the placed NiNode blocks and every other block is native with a K1 reason
///     (<see cref="Cut2NifK1Comparisons.ClassificationMismatches" />), every block decoded strictly and completely, and the
///     nodes-only diagnostic counts both; hop A1: the cut-1a node facts (<see cref="NifModelFieldComparisons.Nodes" />:
///     name, hidden bit and layer, the TRS rule, determinant sign, scale bits) and the node graph
///     (<see cref="Cut2NifK1Comparisons.NodeGraph" />: placement order, roots, children, flags, transform bits and the
///     typed transform). The two Oblivion skeletons outside the key are declined by both in the <c>other version</c>
///     category, and every copy of collisionboxstatic.nif the manifest names reads the same nodes.
/// </summary>
/// <remarks>
///     Controls, on every scene-graph row: a mutated name is reported by both name comparisons exactly once; the names
///     the 20.2.0.7 layout would read from the same bytes (the inline length taken as a string-table index into the
///     table a 20.0.0.4 header does not have) are reported on every placed block; a census one element short is detected
///     by the block-table comparison and refused by Shared's coverage; a Typed set one block short is reported; and a
///     translation one unit off is reported by the node-graph comparison. Fixtures resolve through
///     <see cref="Cut1aFixtureResolver" />, every candidate verified by SHA-256; an absent fixture or record skips.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut2NifK1CoverOracleTests
{
    private const string OtherVersion = "other version";
    private const string CollisionBoxEntry = "meshes/triggers/collisionboxstatic.nif";

    [Theory]
    [MemberData(nameof(Cut2NifK1CoverManifest.SceneGraphRows), MemberType = typeof(Cut2NifK1CoverManifest))]
    public void SceneGraph_IsReadForItsNodes_AsTheProbeWalksIt(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut2NifK1CoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var expectation = Cut2NifK1Expectations.Require(file);
        Assert.Null(expectation["declined"]);
        Assert.Empty(expectation["errors"]!.AsArray());
        var bytes = Cut1aFixtureResolver.Require(file);
        Assert.Equal(sha256, Cut1aFixtureResolver.Sha256(bytes));

        AssertAdmitted(file, bytes);
        var result = Read(bytes, file);
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        AssertNodesOnly(file, document);
        AssertCoverage(file, result, expectation);
        AssertNodes(file, document, expectation);

        AssertControls(file, bytes, result, expectation);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{file}: {document.Nodes.Count} nodes match the probe's graph; {result.Coverage.TypedCount} typed, " +
            $"{result.Coverage.NativeOnlyCount} native of {result.Coverage.TotalCount} blocks."));
    }

    /// <summary>
    ///     A decline control (the 10.1.0.106 and 10.2.0.0 Oblivion skeletons): the probe declines it by its version, the
    ///     reader's probe and read in the <c>other version</c> category, and the header's block count and type table agree
    ///     with the probe's. Controls: the category is not the K1 key's <c>later-cut(2)</c>, and the type table one name
    ///     short differs.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cut2NifK1CoverManifest.DeclinedRows), MemberType = typeof(Cut2NifK1CoverManifest))]
    public void DeclineControl_IsDeclinedByItsVersion(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut2NifK1CoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var expectation = Cut2NifK1Expectations.Require(file);
        var declined = Text(expectation["declined"]);
        Assert.NotNull(declined);
        Assert.DoesNotContain("20.0.0.4", declined, StringComparison.Ordinal);
        Assert.DoesNotContain("BS version", declined, StringComparison.Ordinal);
        var bytes = Cut1aFixtureResolver.Require(file);

        var probe = NifModelTestSupport.Probe(bytes);
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.StartsWith(OtherVersion, probe.Reason, StringComparison.Ordinal);
        Assert.False(probe.Reason!.StartsWith(NifModelProbe.LaterCutTwoCategory, StringComparison.Ordinal),
            $"{file}: the decline category comparison cannot discriminate ('{probe.Reason}').");
        var failure = Assert.Throws<NotSupportedException>(() => Read(bytes, file));
        Assert.StartsWith(OtherVersion, failure.Message, StringComparison.Ordinal);

        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        Assert.Equal(Int(expectation["header"]!["blockCount"]), info.BlockCount);
        var names = expectation["blockTypeNames"]!.AsArray().Select(static n => n!.GetValue<string>()).ToList();
        Assert.Equal(names, info.BlockTypeNames);
        Assert.NotEqual(names.Skip(1), info.BlockTypeNames);
    }

    /// <summary>
    ///     collisionboxstatic.nif is byte-identical in every archive the manifest names (FNV PC, X360 and PS3, FO3, the
    ///     installed FNV): each copy present on this machine is resolved on its own (the resolver must take it from that
    ///     archive, never from a Data-folder fallback) and reads the probe's four nodes. Skips when no copy is present.
    /// </summary>
    [Fact]
    public void CollisionBoxStatic_EveryCopyReadsTheSameNodes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Assert.Single(Cut2NifK1CoverManifest.Files, static f => f.Entry == CollisionBoxEntry);
        var expectation = Cut2NifK1Expectations.Require(file);
        var copies = 0;
        foreach (var candidate in file.Candidates)
        {
            var alone = file with { Source = candidate.Source, Entry = candidate.Entry, AlsoIn = [] };
            var fixture = Cut1aFixtureResolver.TryResolve(alone, out var tried);
            if (fixture is null || fixture.Step != "source")
            {
                TestContext.Current.TestOutputHelper?.WriteLine(
                    $"{candidate.Source}: not present here ({string.Join("; ", tried)}).");
                continue;
            }

            AssertAdmitted(alone, fixture.Bytes);
            var result = Read(fixture.Bytes, alone);
            var comparison = Cut2NifK1Comparisons.NodeGraph(result.Document, expectation);
            Assert.True(comparison.Mismatches.Count == 0,
                $"{candidate.Source}: {comparison.Mismatches.Count} node mismatch(es):{Environment.NewLine}{comparison.Report}");
            Assert.Equal(4, result.Document.Nodes.Count);
            copies++;
        }

        Assert.SkipWhen(copies == 0, $"No copy of {CollisionBoxEntry} is present. " +
                                    RealAssetPaths.SkipMessage("the cut-2 K1 cover corpus"));
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{copies} of {file.Candidates.Count()} copies read the probe's nodes."));
    }

    /// <summary>The reader's probe admits the file as a 20.0.0.4 scene graph, Confirmed, with the scene-graph evidence.</summary>
    private static void AssertAdmitted(Cut1aCoverFile file, byte[] bytes)
    {
        var probe = NifModelTestSupport.Probe(bytes);
        Assert.True(probe.Kind == ModelProbeKind.Supported, $"{file}: the probe says {probe.Kind}: {probe.Reason}");
        Assert.Equal(ModelProbeConfidence.Confirmed, probe.Confidence);
        Assert.Equal(NifModelProbe.DescribeLegacySceneGraph(NifModelProbe.LegacyKfVersion, 11,
            NifModelProbe.LegacyKfBsVersion, false), probe.Evidence!.Description);
    }

    /// <summary>
    ///     The document holds nodes, scenes and layer sets only: no mesh, material, image, skin, clip or camera, and one
    ///     nodes-only diagnostic.
    /// </summary>
    private static void AssertNodesOnly(Cut1aCoverFile file, ModelDocument document)
    {
        Assert.NotEmpty(document.Nodes);
        Assert.Empty(document.Meshes);
        Assert.Empty(document.Materials);
        Assert.Empty(document.Images);
        Assert.Empty(document.Skins);
        Assert.Empty(document.Animations);
        Assert.Empty(document.Cameras);
        Assert.True(document.Diagnostics.Count(static d => d.Code == NifModelLegacySceneGraphReader.NodesOnlyDiagnostic) ==
                    1, $"{file}: not exactly one nodes-only diagnostic.");
    }

    /// <summary>
    ///     Hop A2: the census is the probe's header block table, nothing is Dropped, the classification is the K1 one, every
    ///     block decoded strictly and completely, and the nodes-only diagnostic counts the Typed and native blocks.
    /// </summary>
    private static void AssertCoverage(Cut1aCoverFile file, ModelReadResult result, JsonObject expectation)
    {
        var coverage = result.Coverage;
        var types = coverage.Elements.Select(static e => e.Kind).ToList();
        Assert.Null(FirstBlockTableMismatch(types, expectation));
        Assert.Equal(Int(expectation["header"]!["blockCount"]), coverage.TotalCount);
        Assert.Equal(0, coverage.DroppedCount);
        Assert.Equal(coverage.TotalCount, coverage.TypedCount + coverage.NativeOnlyCount);
        var mismatches = Cut2NifK1Comparisons.ClassificationMismatches(coverage, expectation,
            Cut2NifK1Comparisons.ExpectedTyped(expectation));
        Assert.True(mismatches.Count == 0,
            $"{file}: {mismatches.Count} classification mismatch(es):{Environment.NewLine}" +
            string.Join(Environment.NewLine, mismatches));

        var rows = BlockRows(result.Document);
        Assert.Equal(coverage.TotalCount, rows.Count);
        foreach (var (index, row) in rows)
        {
            var decode = row["decode"]!.AsObject();
            Assert.True(Text(decode["mode"]) == nameof(NifDecodeMode.Strict) && Bool(decode["complete"]),
                $"{file}: block {index} ({Text(row["type"])}) was not decoded strictly and completely.");
        }

        var diagnostic = result.Document.Diagnostics.Single(static d =>
            d.Code == NifModelLegacySceneGraphReader.NodesOnlyDiagnostic);
        Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                $"{coverage.TypedCount} block(s) typed, {coverage.NativeOnlyCount} kept as native state"),
            NifModelTestSupport.DiagnosticText(diagnostic), StringComparison.Ordinal);
    }

    /// <summary>Hop A1: the cut-1a node facts and the K1 node graph agree with the probe on every placed block.</summary>
    private static void AssertNodes(Cut1aCoverFile file, ModelDocument document, JsonObject expectation)
    {
        var nodes = NifModelFieldComparisons.Nodes(document, expectation);
        Assert.True(nodes.Mismatches.Count == 0,
            $"{file}: {nodes.Mismatches.Count} node fact mismatch(es):{Environment.NewLine}{nodes.Report}");
        Assert.Empty(nodes.Notes);
        var graph = Cut2NifK1Comparisons.NodeGraph(document, expectation);
        Assert.True(graph.Mismatches.Count == 0,
            $"{file}: {graph.Mismatches.Count} node graph mismatch(es):{Environment.NewLine}{graph.Report}");
        Assert.Equal(expectation["nodeGraph"]!.AsObject().Count, graph.Compared);
        Assert.Equal(graph.Compared, nodes.Compared);
    }

    /// <summary>The controls of the scene-graph theory (see the remarks): each mutation must surface.</summary>
    private static void AssertControls(Cut1aCoverFile file, byte[] bytes, ModelReadResult result, JsonObject expectation)
    {
        var document = result.Document;
        var coverage = result.Coverage;
        var placed = Cut2NifK1Comparisons.ExpectedPlacements(expectation, new List<string>());
        var key = placed[0].ToString(CultureInfo.InvariantCulture);

        // Control 1: a mutated name is reported exactly once by both name comparisons.
        var renamed = Cut1aProbeExpectations.Clone(expectation);
        renamed["avObjects"]![key]!["name"] = Text(expectation["avObjects"]![key]!["name"]) + "#";
        renamed["nodeGraph"]![key]!["name"] = Text(expectation["nodeGraph"]![key]!["name"]) + "#";
        Assert.Single(NifModelFieldComparisons.Nodes(document, renamed).Mismatches);
        Assert.Single(Cut2NifK1Comparisons.NodeGraph(document, renamed).Mismatches);

        // Control 2: the 20.2.0.7 layout's reading of the same Name bytes (an index into a string table the 20.0.0.4
        // header does not have) disagrees on every placed block; the word it takes is the inline length on every one.
        var (indexed, named, lengthWords) = Cut2NifK1Comparisons.WithNamesReadAsStringIndices(expectation, bytes);
        var avObjects = expectation["avObjects"]!.AsObject().Count;
        Assert.Equal(avObjects, lengthWords);
        Assert.True(named > 0, $"{file}: no placed block is named, so the name control cannot discriminate.");
        Assert.Equal(placed.Count, NifModelFieldComparisons.Nodes(document, indexed).Mismatches.Count);

        // Control 3: a census one element short is detected, and Shared's coverage refuses a short classification list.
        var types = coverage.Elements.Select(static e => e.Kind).ToList();
        Assert.NotNull(FirstBlockTableMismatch(types.Take(types.Count - 1).ToList(), expectation));
        Assert.Throws<ArgumentException>(() => new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence,
            coverage.Elements, coverage.Classifications.Take(coverage.Classifications.Count - 1)));

        // Control 4: a Typed set one block short is reported.
        var shorter = Cut2NifK1Comparisons.ExpectedTyped(expectation).Skip(1).ToHashSet();
        Assert.NotEmpty(Cut2NifK1Comparisons.ClassificationMismatches(coverage, expectation, shorter));

        // Control 5: a stored translation one unit off is reported by the node-graph comparison.
        var moved = Cut1aProbeExpectations.Clone(expectation);
        var translation = moved["nodeGraph"]![key]!["translation"]!.AsArray();
        translation[0] = JsonValue.Create((double)(Float(translation[0]) + 1f));
        Assert.NotEmpty(Cut2NifK1Comparisons.NodeGraph(document, moved).Mismatches);
    }
}
