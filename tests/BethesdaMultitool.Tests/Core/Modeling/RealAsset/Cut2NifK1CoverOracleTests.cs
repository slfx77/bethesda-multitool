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
///     Bucket B source-oracle checks for the 35 pinned 20.0.0.4 graphs in the K1 cover manifest.
///     Bear, twenty retained graphs, six constant graphs, two keyed graphs, Mehrunesdagon, collisionboxstatic and
///     stormatronach, wraith, ghost and willothewisp use source-derived K3 expectations; this is not renderer or engine acceptance.
///     Every row compares exact census, per-block classification, source node graph, names and transforms.
///     Migrated rows additionally compare their independently qualified geometry/material/animation obligations;
///     full-detail migrations compare retained original block bytes and explicit TRS components.
///     The two Gamebryo 10.x Oblivion skeletons, the probe scope's decline controls, are read since cut-2 package K9 and
///     decline by version once patched out of the ten 10.x keys. Every available collision-box copy is
///     resolved independently from its declared source and compared against the same geometry/material oracle.
/// </summary>
/// <remarks>
///     Existing name, inline-string-index, census and translation mutation controls are preserved on every row.
///     Each migrated domain adds discriminating identity and numeric controls. Missing fixture bytes may skip;
///     missing or changed pinned migration evidence fails. These are source-contract assertions, not evidence
///     of engine-equivalent rendering, physics, particle simulation or runtime animation arbitration.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut2NifK1CoverOracleTests
{
    private const string OtherVersion = "other version";
    private const string CollisionBoxEntry = "meshes/triggers/collisionboxstatic.nif";

    [Theory]
    [MemberData(nameof(Cut2NifK1CoverManifest.SceneGraphRows), MemberType = typeof(Cut2NifK1CoverManifest))]
    public async Task SceneGraph_IsReadForItsNodes_AsTheProbeWalksIt(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut2NifK1CoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var retained = Cut2NifK1RetainedExpectations.Pins.ContainsKey(sha256);
        var constants = Cut2NifK1ConstantExpectations.Pins.ContainsKey(sha256);
        var keyed = Cut2NifK1KeyedExpectations.Pins.ContainsKey(sha256);
        var simple = Cut2NifK1SimpleExpectations.Pins.ContainsKey(sha256);
        var storm = sha256 == Cut2NifK1StormExpectations.Sha256;
        var wraith = sha256 == Cut2NifK1WraithExpectations.Sha256;
        var ghost = sha256 == Cut2NifK1GhostExpectations.Sha256;
        var willo = sha256 == Cut2NifK1WilloExpectations.Sha256;
        var refreshed = retained || constants || keyed || simple || storm || wraith || ghost || willo || sha256 == Cut2NifK3MigrationExpectations.BearSha256;
        JsonObject expectation;
        if (retained)
        {
            expectation = Cut2NifK1RetainedExpectations.Require(file);
        }
        else if (constants)
        {
            expectation = Cut2NifK1ConstantExpectations.Require(file);
        }
        else if (keyed)
        {
            expectation = Cut2NifK1KeyedExpectations.Require(file);
        }
        else if (simple)
        {
            expectation = Cut2NifK1SimpleExpectations.Require(file);
        }
        else if (willo)
        {
            expectation = Cut2NifK1WilloExpectations.Require(file);
        }
        else if (ghost)
        {
            expectation = Cut2NifK1GhostExpectations.Require(file);
        }
        else if (wraith)
        {
            expectation = Cut2NifK1WraithExpectations.Require(file);
        }
        else if (storm)
        {
            expectation = Cut2NifK1StormExpectations.Require(file);
        }
        else if (refreshed)
        {
            expectation = Cut2NifK3MigrationExpectations.Require(file);
        }
        else
        {
            expectation = Cut2NifK1Expectations.Require(file);
        }

        Assert.Null(expectation["declined"]);
        Assert.Empty(expectation["errors"]!.AsArray());
        var bytes = Cut1aFixtureResolver.Require(file);
        Assert.Equal(sha256, Cut1aFixtureResolver.Sha256(bytes));

        AssertAdmitted(file, bytes);
        var result = willo ? await Cut2NifK1WilloExpectations.ReadAsync(bytes, file) : ghost ? await Cut2NifK1GhostExpectations.ReadAsync(bytes, file) : wraith ? await Cut2NifK1WraithExpectations.ReadAsync(bytes, file) : storm ? await Cut2NifK1StormExpectations.ReadAsync(bytes, file) : retained || constants || keyed || simple
            ? NifModelTestSupport.Read(bytes, detail: ModelNativeDetail.Full, path: file.DataRelativePath)
            : Read(bytes, file);
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        AssertContentShape(file, document, refreshed, willo || ghost || wraith || constants || keyed || sha256 == Cut2NifK1SimpleExpectations.ParticleSha256,
            sha256 == Cut2NifK1SimpleExpectations.CollisionSha256, storm, wraith, ghost, willo);
        AssertCoverage(file, result, expectation);
        AssertNodes(file, document, expectation);
        if (retained || constants || keyed || simple || storm || wraith || ghost || willo)
        {
            Assert.Empty(Cut2NifK3SkeletonComparisons.Compare(document, expectation));
            Assert.Empty(Cut2NifK1RetainedComparisons.NativeRows(document.NativeStates, expectation));
        }

        if (retained)
        {
            Cut2NifK1RetainedControls.AssertAll(result, expectation);
        }
        else if (constants)
        {
            Assert.Empty(Cut2NifK1ConstantComparisons.Animation(document.Animations, expectation));
            Cut2NifK1ConstantControls.AssertAll(result, expectation);
        }

        if (keyed)
        {
            Assert.Empty(Cut2NifK1KeyedComparisons.Animation(document.Animations, expectation));
            Cut2NifK1KeyedControls.AssertAll(result, expectation);
        }

        if (sha256 == Cut2NifK1SimpleExpectations.ParticleSha256)
        {
            Assert.Empty(Cut2NifK1ParticleComparisons.Animation(document.Animations, expectation));
            Assert.Empty(Cut2NifK1ParticleComparisons.Nodes(document.Nodes, expectation));
            Cut2NifK1ParticleControls.AssertAll(result, expectation);
        }
        else if (sha256 == Cut2NifK1SimpleExpectations.CollisionSha256)
        {
            Assert.Empty(Cut2NifK1CollisionComparisons.Content(document, expectation));
            Cut2NifK1CollisionControls.AssertAll(result, expectation);
        }
        else if (storm)
        {
            Assert.Empty(Cut2NifK1StormComparisons.Content(document, expectation));
            Cut2NifK1StormControls.AssertAll(result, expectation);
        }

        if (wraith)
        {
            Assert.Empty(Cut2NifK1WraithComparisons.Content(document, expectation));
            Assert.Empty(Cut2NifK1WraithAnimation.Compare(document.Animations, expectation));
            Cut2NifK1WraithControls.AssertAll(result, expectation);
        }

        if (ghost)
        {
            Assert.Empty(Cut2NifK1GhostComparisons.Content(document, expectation));
            Assert.Empty(Cut2NifK1GhostAnimation.Compare(document.Animations, expectation));
            Cut2NifK1GhostControls.AssertAll(result, expectation);
        }

        if (willo)
        {
            Assert.Empty(Cut2NifK1WilloComparisons.Content(document, expectation));
            Assert.Empty(Cut2NifK1WilloAnimation.Compare(document.Animations, expectation));
            Cut2NifK1WilloControls.AssertAll(result, expectation);
        }
        AssertControls(file, bytes, result, expectation);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{file}: {document.Nodes.Count} nodes match the probe's graph; {result.Coverage.TypedCount} typed, " +
            $"{result.Coverage.NativeOnlyCount} native of {result.Coverage.TotalCount} blocks."));
    }

    /// <summary>
    ///     A decline control (the 10.1.0.106 and 10.2.0.0 BS 6 Oblivion skeletons): the probe scope that wrote the K1
    ///     expectations declines it by its version, and since cut-2 package K9 its key is one of the ten Gamebryo 10.x
    ///     scene-graph keys, so the reader's probe admits it with the scene-graph evidence and the read places its nodes;
    ///     the header's block count and type table agree with the expectation's. Controls: the same bytes with the BS
    ///     version patched to 10, outside the ten keys and nothing else changed, probe and read in the <c>other version</c>
    ///     category, not the K1 key's <c>later-cut(2)</c>; and the type table one name short differs.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cut2NifK1CoverManifest.DeclinedRows), MemberType = typeof(Cut2NifK1CoverManifest))]
    public void DeclineControl_IsReadAtItsGamebryoTenKey(string entry, string sha256)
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

        var info = NifParser.Parse(bytes);
        Assert.NotNull(info);
        Assert.True(NifModelProbe.IsOblivionTenKey(info.BinaryVersion, info.UserVersion, info.BsVersion,
            info.IsBigEndian), $"{file}: not one of the ten Gamebryo 10.x keys.");
        var probe = NifModelTestSupport.Probe(bytes);
        Assert.Equal(ModelProbeKind.Supported, probe.Kind);
        Assert.Equal(NifModelProbe.DescribeLegacySceneGraph(info.BinaryVersion, info.UserVersion, info.BsVersion, false),
            probe.Evidence!.Description);
        var document = Read(bytes, file).Document;
        SceneValidation.ValidateStructure(document);
        Assert.NotEmpty(document.Nodes);

        Assert.Equal(Int(expectation["header"]!["blockCount"]), info.BlockCount);
        var names = expectation["blockTypeNames"]!.AsArray().Select(static n => n!.GetValue<string>()).ToList();
        Assert.Equal(names, info.BlockTypeNames);
        Assert.NotEqual(names.Skip(1), info.BlockTypeNames);

        // Control: the BS version (the last identity field: version, user version and Num Blocks precede it) patched to
        // 10 leaves the layout as it is and the key outside the ten.
        var patched = (byte[])bytes.Clone();
        var bsVersion = Array.IndexOf(patched, (byte)0x0A) + 1 + 12;
        Assert.Equal(info.BsVersion, BitConverter.ToUInt32(patched, bsVersion));
        BitConverter.TryWriteBytes(patched.AsSpan(bsVersion, 4), 10u);
        var outside = NifModelTestSupport.Probe(patched);
        Assert.Equal(ModelProbeKind.Unsupported, outside.Kind);
        Assert.StartsWith(OtherVersion, outside.Reason, StringComparison.Ordinal);
        Assert.False(outside.Reason!.StartsWith(NifModelProbe.LaterCutTwoCategory, StringComparison.Ordinal),
            $"{file}: the decline category comparison cannot discriminate ('{outside.Reason}').");
        var failure = Assert.Throws<NotSupportedException>(() => Read(patched, file));
        Assert.StartsWith(OtherVersion, failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     collisionboxstatic.nif is byte-identical in every archive the manifest names (FNV PC, X360 and PS3, FO3, the
    ///     installed FNV): each copy present on this machine is resolved on its own (the resolver must take it from that
    ///     archive, never from a Data-folder fallback) and compares all source geometry/material/node obligations.
    /// </summary>
    [Fact]
    public void CollisionBoxStatic_EveryCopyReadsTheSameNodes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Assert.Single(Cut2NifK1CoverManifest.Files, static f => f.Entry == CollisionBoxEntry);
        var expectation = Cut2NifK1SimpleExpectations.Require(file);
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
            var result = NifModelTestSupport.Read(fixture.Bytes, detail: ModelNativeDetail.Full, path: alone.DataRelativePath);
            SceneValidation.ValidateStructure(result.Document);
            AssertContentShape(alone, result.Document, true, false, true);
            AssertCoverage(alone, result, expectation);
            Assert.Empty(Cut2NifK3SkeletonComparisons.Compare(result.Document, expectation));
            Assert.Empty(Cut2NifK1RetainedComparisons.NativeRows(result.Document.NativeStates, expectation));
            Assert.Empty(Cut2NifK1CollisionComparisons.Content(result.Document, expectation));
            var comparison = Cut2NifK1Comparisons.NodeGraph(result.Document, expectation);
            Assert.True(comparison.Mismatches.Count == 0,
                $"{candidate.Source}: {comparison.Mismatches.Count} node mismatch(es):{Environment.NewLine}{comparison.Report}");
            Assert.Equal(4, result.Document.Nodes.Count);
            copies++;
        }

        Assert.SkipWhen(copies == 0, $"No copy of {CollisionBoxEntry} is present. " +
                                    RealAssetPaths.SkipMessage("the cut-2 K1 cover corpus"));
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{copies} of {file.Candidates.Count()} copies match the retained source geometry, material and node oracle."));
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
    ///     Collision and storm fixtures have drawable geometry/materials; the qualified animated sources have one
    ///     independently compared clip. Migrated sources must omit the retired nodes-only diagnostic.
    /// </summary>
    private static void AssertContentShape(Cut1aCoverFile file, ModelDocument document, bool refreshed, bool animated,
        bool collision, bool storm = false, bool wraith = false, bool ghost = false, bool willo = false)
    {
        Assert.NotEmpty(document.Nodes);
        if (ghost || willo)
        {
            Assert.Equal(willo ? 19 : 11, document.Meshes.Count);
            Assert.Equal(3, document.Materials.Count);
        }
        else if (storm)
        {
            Assert.Equal(53, document.Meshes.Count);
            Assert.Single(document.Materials);
        }
        else if (collision || wraith)
        {
            Assert.Single(document.Meshes);
            Assert.Single(document.Materials);
        }
        else
        {
            Assert.Empty(document.Meshes);
            Assert.Empty(document.Materials);
        }
        if (ghost || willo)
        {
            Assert.Equal(4, document.Images.Count);
            Assert.Single(document.Samplers);
        }
        else if (storm || wraith)
        {
            Assert.Equal(2, document.Images.Count);
            Assert.Single(document.Samplers);
        }
        else
        {
            Assert.Empty(document.Images);
            Assert.Empty(document.Samplers);
        }
        Assert.Empty(document.Skins);
        if (animated)
        {
            Assert.Single(document.Animations);
        }
        else
        {
            Assert.Empty(document.Animations);
        }

        Assert.Empty(document.Cameras);
        var expectedDiagnostics = refreshed ? 0 : 1;
        Assert.True(document.Diagnostics.Count(static d => d.Code == NifModelLegacySceneGraphReader.NodesOnlyDiagnostic) ==
                    expectedDiagnostics, $"{file}: unexpected nodes-only diagnostic count.");
    }

    /// <summary>
    ///     Hop A2: the census is the probe's header block table, nothing is Dropped and every block decoded strictly and
    ///     completely. Migrated pins use exact measured reasons; unresolved pins keep the original K1 contract.
    /// </summary>
    private static void AssertCoverage(Cut1aCoverFile file, ModelReadResult result, JsonObject expectation)
    {
        var coverage = result.Coverage;
        var types = coverage.Elements.Select(static e => e.Kind).ToList();
        Assert.Null(FirstBlockTableMismatch(types, expectation));
        Assert.Equal(Int(expectation["header"]!["blockCount"]), coverage.TotalCount);
        Assert.Equal(0, coverage.DroppedCount);
        Assert.Equal(coverage.TotalCount, coverage.TypedCount + coverage.NativeOnlyCount);
        var retained = Cut2NifK1RetainedExpectations.Pins.ContainsKey(file.Sha256);
        var constants = Cut2NifK1ConstantExpectations.Pins.ContainsKey(file.Sha256);
        var keyed = Cut2NifK1KeyedExpectations.Pins.ContainsKey(file.Sha256);
        var refreshed = file.Sha256 == Cut2NifK3MigrationExpectations.BearSha256;
        List<string> mismatches;
        if (retained)
        {
            mismatches = Cut2NifK1RetainedComparisons.Classifications(coverage, expectation);
        }
        else if (constants)
        {
            mismatches = Cut2NifK1ConstantComparisons.Classifications(coverage, expectation);
        }
        else if (keyed)
        {
            mismatches = Cut2NifK1KeyedComparisons.Classifications(coverage, expectation);
        }
        else if (file.Sha256 == Cut2NifK1SimpleExpectations.ParticleSha256)
        {
            mismatches = Cut2NifK1ParticleComparisons.Classifications(coverage, expectation);
        }
        else if (file.Sha256 == Cut2NifK1SimpleExpectations.CollisionSha256)
        {
            mismatches = Cut2NifK1CollisionComparisons.Classifications(coverage, expectation);
        }
        else if (file.Sha256 == Cut2NifK1WilloExpectations.Sha256)
        {
            mismatches = Cut2NifK1WilloSource.Classifications(coverage, expectation);
        }
        else if (file.Sha256 == Cut2NifK1GhostExpectations.Sha256)
        {
            mismatches = Cut2NifK1GhostSource.Classifications(coverage, expectation);
        }
        else if (file.Sha256 == Cut2NifK1WraithExpectations.Sha256)
        {
            mismatches = Cut2NifK1WraithSource.Classifications(coverage, expectation);
        }
        else if (file.Sha256 == Cut2NifK1StormExpectations.Sha256)
        {
            mismatches = Cut2NifK1StormSource.Classifications(coverage, expectation);
        }
        else if (refreshed)
        {
            mismatches = Cut2NifK3BearClassifications.Compare(coverage, expectation);
        }
        else
        {
            mismatches = Cut2NifK1Comparisons.ClassificationMismatches(coverage, expectation,
                Cut2NifK1Comparisons.ExpectedTyped(expectation));
        }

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

        if (retained)
        {
            var pin = Cut2NifK1RetainedExpectations.Pins[file.Sha256];
            Assert.Equal(pin.Nodes, coverage.TypedCount);
            Assert.Equal(pin.Blocks - pin.Nodes, coverage.NativeOnlyCount);
        }
        else if (constants)
        {
            var pin = Cut2NifK1ConstantExpectations.Pins[file.Sha256];
            var typed = pin.Nodes + 2 * pin.LinkedControllers;
            Assert.Equal(typed, coverage.TypedCount);
            Assert.Equal(pin.Blocks - typed, coverage.NativeOnlyCount);
        }
        else if (keyed)
        {
            var pin = Cut2NifK1KeyedExpectations.Pins[file.Sha256];
            var typed = pin.Nodes + 2 * pin.LinkedControllers + pin.DataBlocks;
            Assert.Equal(typed, coverage.TypedCount);
            Assert.Equal(pin.Blocks - typed, coverage.NativeOnlyCount);
        }
        else if (Cut2NifK1SimpleExpectations.Pins.ContainsKey(file.Sha256))
        {
            var reasons = file.Sha256 == Cut2NifK1SimpleExpectations.ParticleSha256
                ? Cut2NifK1ParticleComparisons.Derive(expectation).Reasons
                : Cut2NifK1CollisionComparisons.Derive(expectation).Reasons;
            Assert.Equal(reasons.Values.Count(static reason => reason is null), coverage.TypedCount);
            Assert.Equal(reasons.Values.Count(static reason => reason is not null), coverage.NativeOnlyCount);
        }
        else if (file.Sha256 == Cut2NifK1WilloExpectations.Sha256)
        {
            var reasons = Cut2NifK1WilloSource.Derive(expectation).Reasons;
            Assert.Equal(reasons.Values.Count(static reason => reason is null), coverage.TypedCount);
            Assert.Equal(reasons.Values.Count(static reason => reason is not null), coverage.NativeOnlyCount);
        }
        else if (file.Sha256 == Cut2NifK1GhostExpectations.Sha256)
        {
            var reasons = Cut2NifK1GhostSource.Derive(expectation).Reasons;
            Assert.Equal(reasons.Values.Count(static reason => reason is null), coverage.TypedCount);
            Assert.Equal(reasons.Values.Count(static reason => reason is not null), coverage.NativeOnlyCount);
        }
        else if (file.Sha256 == Cut2NifK1WraithExpectations.Sha256)
        {
            var reasons = Cut2NifK1WraithSource.Derive(expectation).Reasons;
            Assert.Equal(reasons.Values.Count(static reason => reason is null), coverage.TypedCount);
            Assert.Equal(reasons.Values.Count(static reason => reason is not null), coverage.NativeOnlyCount);
        }
        else if (file.Sha256 == Cut2NifK1StormExpectations.Sha256)
        {
            var reasons = Cut2NifK1StormSource.Derive(expectation).Reasons;
            Assert.Equal(reasons.Values.Count(static reason => reason is null), coverage.TypedCount);
            Assert.Equal(reasons.Values.Count(static reason => reason is not null), coverage.NativeOnlyCount);
        }
        else if (refreshed)
        {
            Assert.Equal(33, coverage.TypedCount);
            Assert.Equal(155, coverage.NativeOnlyCount);
        }
        else
        {
            var diagnostic = result.Document.Diagnostics.Single(static d =>
                d.Code == NifModelLegacySceneGraphReader.NodesOnlyDiagnostic);
            Assert.Contains(string.Create(CultureInfo.InvariantCulture,
                    $"{coverage.TypedCount} block(s) typed, {coverage.NativeOnlyCount} kept as native state"),
                NifModelTestSupport.DiagnosticText(diagnostic), StringComparison.Ordinal);
        }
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

        // Control 4: equal aggregate counts cannot hide a Havok block promoted in place of a typed node.
        if (file.Sha256 == Cut2NifK3MigrationExpectations.BearSha256)
        {
            var node = coverage.Classifications.First(static row => row.Kind == ModelSourceCoverageKind.Typed);
            var havok = coverage.Classifications.First(static row => row.Reason == "Havok (later-cut 2)");
            var changedRows = coverage.Classifications.Select(row => row == node
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, havok.Reason)
                : row == havok
                    ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Typed)
                    : row);
            var changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements, changedRows);
            Assert.Equal(coverage.TypedCount, changed.TypedCount);
            Assert.Equal(2, Cut2NifK3BearClassifications.Compare(changed, expectation).Count);

            // Same NativeOnly kind and counts, wrong source-family reason.
            changedRows = coverage.Classifications.Select(row => row == havok
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, "other extra data")
                : row);
            changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements, changedRows);
            Assert.Single(Cut2NifK3BearClassifications.Compare(changed, expectation));
        }
        else if (!Cut2NifK1RetainedExpectations.Pins.ContainsKey(file.Sha256) &&
                 !Cut2NifK1ConstantExpectations.Pins.ContainsKey(file.Sha256) &&
                 !Cut2NifK1KeyedExpectations.Pins.ContainsKey(file.Sha256) &&
                 !Cut2NifK1SimpleExpectations.Pins.ContainsKey(file.Sha256) &&
                 file.Sha256 != Cut2NifK1StormExpectations.Sha256 &&
                 file.Sha256 != Cut2NifK1WraithExpectations.Sha256 &&
                 file.Sha256 != Cut2NifK1WilloExpectations.Sha256)
        {
            var shorter = Cut2NifK1Comparisons.ExpectedTyped(expectation).Skip(1).ToHashSet();
            Assert.NotEmpty(Cut2NifK1Comparisons.ClassificationMismatches(coverage, expectation, shorter));
        }

        // Control 5: a stored translation one unit off is reported by the node-graph comparison.
        var moved = Cut1aProbeExpectations.Clone(expectation);
        var translation = moved["nodeGraph"]![key]!["translation"]!.AsArray();
        translation[0] = JsonValue.Create((double)(Float(translation[0]) + 1f));
        Assert.NotEmpty(Cut2NifK1Comparisons.NodeGraph(document, moved).Mismatches);
    }
}
