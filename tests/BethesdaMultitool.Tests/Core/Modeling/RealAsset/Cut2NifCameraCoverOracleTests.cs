using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.NifModelOracleSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Bucket B, the cut-2 NiCamera cover (<see cref="Cut2NifCameraCoverManifest" />, 26 files, one per class tuple of
///     TestOutput/cut2-nif-cameras-20261002/MEASURE.md section 8): every file read through the reader contract (a
///     big-endian file under the console its manifest source names) holds exactly the probe's cameras, Typed, each
///     matching the probe and the engine's arithmetic (<see cref="NifModelCameraComparisons.Cameras" />): stored fields bit
///     for bit, the lens against the engine's projection scales, every occurrence's -Z, +Y and +X against the engine's
///     view direction, up and right, the exporter's basis (602 of 627 census cameras) as the identity local rotation, and
///     the field-of-view controllers with their dropped-animation diagnostic.
/// </summary>
/// <remarks>
///     Controls, on every row: the same document with each camera node's authored transform restored (a reader that
///     skipped the basis change) fails the orientation check, and the probe's Frustum Top scaled by 1.01 fails the lens
///     check. Fixtures resolve through <see cref="Cut1aFixtureResolver" /> (every candidate verified by SHA-256) and the
///     expectations through <see cref="Cut2NifCameraExpectations" />.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut2NifCameraCoverOracleTests
{
    [Theory]
    [MemberData(nameof(Cut2NifCameraCoverManifest.Rows), MemberType = typeof(Cut2NifCameraCoverManifest))]
    public void EveryCoverCamera_MatchesTheProbeAndTheEngine(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut2NifCameraCoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var expectation = Cut2NifCameraExpectations.Require(file);
        Assert.Null(expectation["declined"]);
        var bytes = Cut1aFixtureResolver.Require(file);
        var result = Read(bytes, file, options: ConsoleReadOptions(file, expectation));
        var document = result.Document;
        SceneValidation.ValidateStructure(document);

        var probeCameras = expectation["cameras"]!.AsObject();
        Assert.Equal(probeCameras.Count, document.Cameras.Count);
        foreach (var (key, _) in probeCameras)
        {
            Assert.Equal(ModelSourceCoverageKind.Typed,
                result.Coverage.GetClassification(NifModelCoverage.Identity(int.Parse(key, CultureInfo.InvariantCulture)))
                    .Kind);
        }

        var comparison = NifModelCameraComparisons.Cameras(document, expectation);
        Assert.True(comparison.Compared == probeCameras.Count,
            $"{file}: compared {comparison.Compared} of {probeCameras.Count} camera(s).");
        Assert.True(comparison.Mismatches.Count == 0,
            $"{file}: {comparison.Mismatches.Count} camera mismatch(es):{Environment.NewLine}{comparison.Report}");
        AssertFieldOfViewDiagnostics(file, document, probeCameras);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{file}: {comparison.Compared} camera(s), basis {string.Join(", ", probeCameras.Select(p => Text(p.Value!["basis"])))}, " +
            $"local angles {string.Join(", ", CameraNodes(document).Select(n => Show(NifModelCameraComparisons.LocalAngle(document.Nodes[n]))))}."));

        // Control 1: the camera nodes' authored transforms restored (no basis change) fail the orientation check.
        var authored = AuthoredCameraTransforms(document, expectation);
        var skipped = NifModelCameraComparisons.Cameras(document, expectation,
            index => authored.TryGetValue(index, out var matrix) ? matrix : document.Nodes[index].LocalTransform);
        Assert.True(skipped.Mismatches.Count > 0,
            $"{file}: control 1 (the basis change undone) was not detected; the orientation check cannot discriminate.");

        // Control 2: the probe's Frustum Top scaled by 1.01 fails the lens check.
        var mutated = Cut1aProbeExpectations.Clone(expectation);
        var frustum = mutated["cameras"]!.AsObject().First().Value!["frustum"]!.AsArray();
        frustum[2] = JsonValue.Create((double)(Float(frustum[2]) * 1.01f));
        Assert.True(NifModelCameraComparisons.Cameras(document, mutated).Mismatches.Count > 0,
            $"{file}: control 2 (Frustum Top scaled) was not detected; the lens check cannot discriminate.");
    }

    /// <summary>Every BSFrustumFOVController the probe found has one dropped-animation diagnostic naming its block.</summary>
    private static void AssertFieldOfViewDiagnostics(Cut1aCoverFile file, ModelDocument document,
        JsonObject probeCameras)
    {
        var texts = document.Diagnostics.Where(d => d.Code == NifModelCameraReader.FieldOfViewDiagnostic)
            .Select(NifModelTestSupport.DiagnosticText).ToList();
        foreach (var (_, camera) in probeCameras)
        {
            foreach (var controller in camera!["fovControllers"]!.AsArray())
            {
                var block = Int(controller!["block"]);
                Assert.True(texts.Count(text => text.Contains($"BSFrustumFOVController block {block} ",
                        StringComparison.Ordinal)) == 1,
                    $"{file}: BSFrustumFOVController block {block} has no single field-of-view diagnostic.");
            }
        }
    }

    /// <summary>A local angle for the test output, or "matrix" for a matrix node.</summary>
    private static string Show(double? angle)
    {
        return angle is { } radians ? radians.ToString("R", CultureInfo.InvariantCulture) : "matrix";
    }

    /// <summary>The node indices that carry a camera.</summary>
    private static IEnumerable<int> CameraNodes(ModelDocument document)
    {
        return Enumerable.Range(0, document.Nodes.Count).Where(index => document.Nodes[index].CameraIndex is not null);
    }

    /// <summary>
    ///     Each camera node's local matrix as the stored transform alone gives it (the TRS rule over the stored translation,
    ///     rotation and scale the probe recorded, no basis change): what a reader that skipped P would place.
    /// </summary>
    private static Dictionary<int, Matrix4x4> AuthoredCameraTransforms(ModelDocument document, JsonObject expectation)
    {
        var authored = new Dictionary<int, Matrix4x4>();
        foreach (var row in IndexedRows(document, NifModelCameraReader.Kind))
        {
            var block = Int(row.Payload["block"]).ToString(CultureInfo.InvariantCulture);
            var probe = expectation["cameras"]![block]!.AsObject();
            var translation = probe["translation"]!.AsArray();
            var rotation = probe["rotation"]!.AsArray().Select(value => Float(value)).ToArray();
            var matrix = NifModelTransform.Resolve(
                new Vector3(Float(translation[0]), Float(translation[1]), Float(translation[2])), rotation,
                Float(probe["scale"])).Matrix;
            foreach (var node in row.Payload["occurrences"]!.AsArray())
            {
                authored[Int(node)] = matrix;
            }
        }

        return authored;
    }
}
