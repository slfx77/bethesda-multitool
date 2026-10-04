using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.RealAsset.NifModelOracleSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Hop A1, the camera family (cut 2), over every model of the cut-1a cover manifest: the files whose probe record
///     carries <c>cameras</c> (the seven with an NiCamera: <c>vatscameras/stationary.nif</c>, both
///     <c>snipercamshoot02.nif</c>, both <c>gambler_pillbox_03_go.nif</c> and both <c>nv_roulette-table.nif</c>) are
///     compared by <see cref="NifModelCameraComparisons.Cameras" />: stored fields bit for bit, the lens against the
///     engine's projection, every occurrence's axes against the engine's camera vectors, the exporter basis as the
///     identity local rotation, and the field-of-view controllers. Every other row skips (no camera to compare).
/// </summary>
/// <remarks>
///     Control: Frustum Top of one compared camera moved by one ulp in a copy of the expectation is detected (the stored
///     field and the lens both disagree), so the comparison cannot pass by comparing nothing. Declined controls and
///     <c>.kf</c> streams are skipped with a reason naming hop A2, as the other A1 families skip them.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifModelCameraFieldOracleTests
{
    [Theory]
    [MemberData(nameof(Cut1aCoverManifest.Rows), MemberType = typeof(Cut1aCoverManifest))]
    public void Cameras_MatchTheProbe(string entry, string sha256)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var file = Cut1aCoverManifest.Require(sha256);
        Assert.Equal(entry, file.Entry);
        var expectation = Cut1aProbeExpectations.Require(file);
        SkipUnlessComparableModel(file, expectation);
        Assert.SkipWhen(expectation["cameras"] is null, $"{file}: no NiCamera for the camera family to compare.");
        var bytes = Cut1aFixtureResolver.Require(file);
        var document = Read(bytes, file, options: ConsoleReadOptions(file, expectation)).Document;
        SceneValidation.ValidateStructure(document);

        var comparison = NifModelCameraComparisons.Cameras(document, expectation);
        Assert.True(comparison.Compared > 0, $"{file}: the probe lists cameras but none was compared.");
        Assert.True(comparison.Mismatches.Count == 0,
            $"{file}: {comparison.Mismatches.Count} camera mismatch(es):{Environment.NewLine}{comparison.Report}");
        TestContext.Current.TestOutputHelper?.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{file}: {comparison.Compared} camera(s) match the probe and the engine arithmetic."));

        var mutated = Cut1aProbeExpectations.Clone(expectation);
        var camera = mutated["cameras"]!.AsObject().First().Value!.AsObject();
        var frustum = camera["frustum"]!.AsArray();
        frustum[2] = JsonValue.Create((double)MathF.BitIncrement(Float(frustum[2])));
        var control = NifModelCameraComparisons.Cameras(document, mutated);
        Assert.True(control.Mismatches.Count > comparison.Mismatches.Count,
            $"{file}: the control (Frustum Top one ulp up) was not detected; the comparison cannot discriminate.");
    }
}
