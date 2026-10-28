using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection.Dump;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.OblivionPsp;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP zone scene reader (psp-zone-export) over the six dated
///     builds under <c>Sample/Builds</c> and the 2007-1-31 UMD under <c>../Media</c>. Expected figures are the binding
///     verifier's (TestOutput/psp-zone-export-20261027/verify/VERDICT.txt and out/v_census.txt, its own readers), never
///     this code's.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspZoneSceneRetailTests
{
    private const string January31 = "2007-1-31";

    private const string Umd = "iND-TESTO310107.chd";

    /// <summary>re-blend-14: drawn additive (table 2 or 3) atomics per build, placed and in sky domes.</summary>
    private static readonly (string Build, int Placed, int Dome)[] Additive =
    [
        ("2006-6-9", 117, 0), ("2006-11-21", 1_804, 12), ("2007-1-11", 2_899, 32), (January31, 2_931, 35),
        ("2007-2-1", 2_931, 35), ("2007-4-27", 265, 0)
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Every zone of every build read through the zone source: the drawn atomic nodes whose mesh draws Additive equal
    ///     the EBOOT census (re-blend-14, Measured by the verifier), placed 117 / 1,804 / 2,899 / 2,931 / 2,931 / 265 and
    ///     dome 0 / 12 / 32 / 35 / 35 / 0. Near miss: the "b = 2 only" rule gives 1,790 / 2,892 / 2,923 placed and 61 dome
    ///     atomics in all. And only Blend moved (review R-10, derived in the test, no production hook): every atomic's new
    ///     mode equals the pre-switch rule restated here (table 4 Opaque, every other deferred or in-place-table entry but
    ///     0 Blend, the rest the world's classes) except where that rule said Blend and the pack's rule says Additive; the
    ///     atomics that moved are exactly the additive census.
    /// </summary>
    [Fact]
    public async Task AdditiveCounts_MatchTheEbootCensus()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        foreach (var (build, expectedPlaced, expectedDome) in Additive)
        {
            var root = RealAssetPaths.Travels.OblivionPspBuild(build);
            Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
            await using var zones = OblivionPspZoneSource.TryOpen(root);
            Assert.NotNull(zones);
            int placed = 0, dome = 0, moved = 0;
            foreach (var path in await PathsAsync(zones))
            {
                OblivionPspZoneRead read;
                try
                {
                    read = zones.BuildModel(path, Token);
                }
                catch (NotSupportedException)
                {
                    continue;
                }

                var document = read.Document;
                var sky = OblivionPspWorldModelParts.SkyNodes(document);
                for (var node = 0; node < document.Nodes.Count; node++)
                {
                    if (node == OblivionPspWorldModelBuilder.WorldNode || document.Nodes[node].MeshIndex is not { } mesh ||
                        !document.Meshes[mesh].Primitives.Any(primitive => primitive.MaterialIndex is { } material &&
                            document.Materials[material].AlphaMode == SceneAlphaMode.Additive))
                    {
                        continue;
                    }

                    if (sky.Contains(node))
                    {
                        dome++;
                    }
                    else
                    {
                        placed++;
                    }
                }

                var rules = OblivionPspBlendTableRules.For(read.Geometry.Chain.Persistent.List);
                foreach (var atomic in read.Geometry.Objects.Placements.Concat(read.Geometry.Objects.SkyDomes)
                             .SelectMany(static placement => placement.Atomics)
                             .Where(static atomic => atomic.DrawClass.DrawsMesh))
                {
                    var now = OblivionPspPlacedObjectModel.AlphaMode(rules, atomic.DrawClass,
                        OblivionPspTexelAlpha.Opaque, 255, true, false);
                    var before = PreSwitchMode(atomic.DrawClass);
                    if (now == before)
                    {
                        continue;
                    }

                    Assert.Equal((SceneAlphaMode.Blend, SceneAlphaMode.Additive), (before, now));
                    Assert.True(rules.IsAdditive(atomic.DrawClass));
                    moved++;
                }
            }

            Assert.Equal((build, expectedPlaced, expectedDome), (build, placed, dome));
            Assert.Equal((build, expectedPlaced + expectedDome), (build, moved));
        }
    }

    /// <summary>
    ///     Export equals view: Rhalta_2 and rhalta_7 of 2007-1-31 read through the zone source equal the 3D view's
    ///     documents in model JSON bytes, from the tree, from its GR.ARC file and from the UMD image (each against the
    ///     world source over the same root), and the image's documents equal the tree's but for the source identity
    ///     (<see cref="OblivionPspDiscTestData.AssertSameModel" />).
    /// </summary>
    [Fact]
    public async Task ExportEqualsView()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var tree = RealAssetPaths.Travels.OblivionPspBuild(January31);
        Assert.SkipWhen(tree is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + January31));
        var image = RealAssetPaths.DiscMedia(Path.GetFileName(tree), Umd);
        var pack = OblivionPspWorldInstall.FindPack(tree);
        Assert.NotNull(pack);
        var roots = image is null ? new[] { tree, pack } : new[] { tree, pack, image };
        var byRoot = new Dictionary<string, ModelDocument[]>(StringComparer.Ordinal);
        foreach (var root in roots)
        {
            await using var zones = OblivionPspZoneSource.Open(root, OblivionPspPersistentStreamTable.Retail);
            await using var world = OblivionPspWorldSource.Open(root);
            await world.LoadCatalogAsync(Token);
            var documents = new List<ModelDocument>();
            foreach (var name in new[] { "Rhalta_2", "rhalta_7" })
            {
                var read = zones.BuildModel(name, Token).Document;
                var view = await world.LoadModelAsync(OblivionPspWorldIds.Zone(name), Token);
                Assert.NotNull(view);
                Assert.Equal(Json(view), Json(read));
                documents.Add(read);
            }

            byRoot[root] = documents.ToArray();
        }

        if (image is not null)
        {
            for (var index = 0; index < 2; index++)
            {
                OblivionPspDiscTestData.AssertSameModel(byRoot[tree][index], byRoot[image][index]);
            }
        }
    }

    /// <summary>
    ///     The gate entry's zone (census-9; the three values CONFIRMED by the verifier): Rhalta_2 is entry 127 of the
    ///     2007-1-31 pack, 3,805,456 bytes, SHA-256 38f1b294...; the 2007-2-1 entry of the same name has the same size and
    ///     another digest (449dcf1f...), so the gate names 2007-1-31; the 2007-1-31 pack's directory SHA-256 is its
    ///     persistent-stream row's.
    /// </summary>
    [Fact]
    public async Task ZoneIdentities()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var january = RealAssetPaths.Travels.OblivionPspBuild(January31);
        var february = RealAssetPaths.Travels.OblivionPspBuild("2007-2-1");
        Assert.SkipWhen(january is null || february is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP"));
        await using var first = OblivionPspZoneSource.Open(january, OblivionPspPersistentStreamTable.Retail);
        await using var second = OblivionPspZoneSource.Open(february, OblivionPspPersistentStreamTable.Retail);

        var zone = first.Catalog(Token).Zones[OblivionPspWorldIds.Key("Rhalta_2")];
        var twin = second.Catalog(Token).Zones[OblivionPspWorldIds.Key("Rhalta_2")];

        Assert.Equal((127, 3_805_456L), (zone.Entry.Index, zone.Entry.Size));
        Assert.Equal("38f1b29450bf484143462bf4a41b0e24310b3036f904d6c5888101d48c1afea4",
            Convert.ToHexStringLower(SHA256.HashData(first.Install.Read(zone.Entry))));
        Assert.Equal(zone.Entry.Size, twin.Entry.Size);
        Assert.Equal("449dcf1f677c006f3f40a0cc179f8769e04a5b31481727c830d303a257e0c8b6",
            Convert.ToHexStringLower(SHA256.HashData(second.Install.Read(twin.Entry))));
        var row = Assert.Single(OblivionPspPersistentStreamTable.Retail.Lists, static list => list.Build == January31);
        Assert.Equal(row.DirectorySha256, first.Install.Archive.DirectorySha256);
    }

    /// <summary>
    ///     The capture markers inside the 2007-1-31 UMD equal the tree's: the same relative paths, lengths and digests,
    ///     derived at run time from the tree (the verifier could not decode the CHD, census-9; this settles O-6, GR.ARC
    ///     inside the image byte-identical to the tree's). Near miss: the old rule's three absent markers.
    /// </summary>
    [Fact]
    public async Task ImageMarkers_EqualTheTree()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var tree = RealAssetPaths.Travels.OblivionPspBuild(January31);
        Assert.SkipWhen(tree is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + January31));
        var image = RealAssetPaths.DiscMedia(Path.GetFileName(tree), Umd);
        Assert.SkipWhen(image is null, RealAssetPaths.SkipMessage(January31 + " UMD image"));
        var markers = GameProfiles.For(BethesdaGame.OblivionPsp).InstallMarkers;
        const long bound = 256L * 1024 * 1024;

        var fromTree = await ClassicCaptureMarkers.HashAsync(markers, tree, ArchiveReader.Opener, bound, Token);
        var fromImage = await ClassicCaptureMarkers.HashAsync(markers, image, ArchiveReader.Opener, bound, Token);

        Assert.All(fromTree, static marker => Assert.NotNull(marker.Sha256));
        Assert.Equal(fromTree.Select(marker => (Path.GetRelativePath(tree, marker.Path), marker.Length, marker.Sha256)),
            fromImage.Select(marker => (Path.GetRelativePath(image, marker.Path), marker.Length, marker.Sha256)));
    }

    /// <summary>
    ///     Validates actual rhalta_7, Rhalta_2 and Hub_3 GLBs from the January 31 prototype through scene convert.
    ///     The Shared affine lowering must remove previously observed NODE_MATRIX_NON_TRS errors without loosening
    ///     its geometry bounds. The independent validator must report no errors; material/transmission counts and
    ///     output sizes remain visible in the test log. Missing original inputs or validator explicitly skip the test.
    /// </summary>
    [Fact]
    public async Task Validator_AcceptsConvertedOriginalZones()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var tree = RealAssetPaths.Travels.OblivionPspBuild(January31);
        Assert.SkipWhen(tree is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + January31));
        var validator = NifGlbKhronosValidator.FindExecutable();
        Assert.SkipWhen(validator is null, "The Khronos glTF validator is not installed (tools/gltf_validator_bin).");
        var output = Directory.CreateTempSubdirectory("bmt-psp-zone-validator-").FullName;
        try
        {
            foreach (var name in new[] { "rhalta_7", "Rhalta_2", "Hub_3" })
            {
                // A container entry's output is planned as a directory (<output>/<container stem>/<zone>.glb), so the
                // conversion takes a folder per zone and the test reads the one GLB under it.
                var directory = Path.Combine(output, name);
                var result = await BethesdaSceneWorkflow.ConvertAsync(tree, name, false, directory,
                    new ModelConvertOptions("glb"), null, cancellationToken: Token);
                var item = Assert.Single(result.Items);
                Assert.True(item.Outcome == ModelItemOutcome.Converted, $"{name}: {item.Outcome}; {item.Reason}");
                var target = Assert.Single(Directory.EnumerateFiles(directory, "*.glb", SearchOption.AllDirectories));
                var errors = await ErrorCodesAsync(validator, target);
                var model = SharpGLTF.Schema2.ModelRoot.Load(target);
                TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{name}: {new FileInfo(target).Length} bytes, {model.LogicalMaterials.Count} materials, " +
                    $"{model.LogicalMaterials.Count(static material => material.FindChannel("Transmission") is not null)} " +
                    $"with transmission; validator errors: {string.Join(", ", errors.GroupBy(static code => code).Select(static group => group.Key + " x" + group.Count()))}"));
                Assert.Empty(errors);
            }
        }
        finally
        {
            Directory.Delete(output, true);
        }
    }

    /// <summary>The pre-switch rule (BMT at d9fe6727b), restated: the invariant's reference, no production hook.</summary>
    private static SceneAlphaMode PreSwitchMode(OblivionPspAtomicDrawClass draw)
    {
        var table = draw.Kind is OblivionPspAtomicDrawKind.Deferred or OblivionPspAtomicDrawKind.InPlaceTable
            ? draw.BlendTable
            : null;
        if (table == OblivionPspAtomicDrawClass.OpaqueTable)
        {
            return SceneAlphaMode.Opaque;
        }

        return draw.Kind == OblivionPspAtomicDrawKind.Deferred ||
               (table is { } entry && entry != OblivionPspAtomicDrawClass.InheritedTable)
            ? SceneAlphaMode.Blend
            : SceneAlphaMode.Opaque;
    }

    /// <summary>Runs the validator and returns the code of every error-severity message (severity 0).</summary>
    private static async Task<List<string>> ErrorCodesAsync(string validator, string glb)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = validator,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("-o");
        startInfo.ArgumentList.Add(glb);
        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("The validator did not start.");
        var output = process.StandardOutput.ReadToEndAsync(Token);
        var error = process.StandardError.ReadToEndAsync(Token);
        try
        {
            await process.WaitForExitAsync(Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }

        var text = await output;
        var diagnostics = await error;
        Assert.True(process.ExitCode is 0 or 1 && !string.IsNullOrWhiteSpace(text),
            $"Validator exit {process.ExitCode}: {diagnostics}");
        using var document = JsonDocument.Parse(text);
        Assert.False(document.RootElement.GetProperty("issues").GetProperty("truncated").GetBoolean());
        var codes = new List<string>();
        foreach (var message in document.RootElement.GetProperty("issues").GetProperty("messages").EnumerateArray())
        {
            if (message.GetProperty("severity").GetInt32() == 0)
            {
                codes.Add(message.GetProperty("code").GetString() ?? "?");
            }
        }

        return codes;
    }

    private static async Task<List<string>> PathsAsync(OblivionPspZoneSource zones)
    {
        var paths = new List<string>();
        await foreach (var entry in zones.EnumerateAsync(cancellationToken: Token))
        {
            paths.Add(entry.Reference.Path);
        }

        return paths;
    }

    private static byte[] Json(ModelDocument document)
    {
        using var output = new MemoryStream();
        ModelDocumentJsonWriter.Write(output, document, Token);
        return output.ToArray();
    }
}
