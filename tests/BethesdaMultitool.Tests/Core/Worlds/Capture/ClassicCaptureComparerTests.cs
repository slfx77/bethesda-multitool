using System.Text.Json;
using BethesdaMultitool.Core.Worlds.Capture;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     The classic capture parity gate's verdicts on synthetic captures: an identical capture passes exactly, a mirrored
///     one fails, one changed pixel scores exactly and is judged by the count bound, every differing fact refuses and is
///     named, an accepted image its own mirror cannot tell apart refuses everything, and a file that does not match its
///     receipt refuses.
/// </summary>
public sealed class ClassicCaptureComparerTests
{
    private const int Width = 32;
    private const int Height = 16;

    [Fact]
    public void AnIdenticalCapturePassesExactly()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);

        var comparison = Compare(image, (byte[])image.Clone());

        Assert.Equal(ClassicCaptureVerdict.Pass, comparison.Verdict);
        Assert.True(comparison.Exact);
        Assert.Empty(comparison.Refusals);
        Assert.Empty(comparison.Exceeded);
        Assert.True(comparison.ControlDiscriminates);
        Assert.Equal(0, comparison.ContextDifferenceCount);
        Assert.StartsWith("pass (exact) arena/mif/START.MIF", ClassicCaptureComparisonReport.Summarize(comparison),
            StringComparison.Ordinal);
    }

    /// <summary>The chirality regression the control stands for: the candidate is the accepted image mirrored.</summary>
    [Fact]
    public void AMirroredCaptureFails()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);

        var comparison = Compare(image, ClassicCaptureTestData.Mirror(image, Width, Height));

        Assert.Equal(ClassicCaptureVerdict.Fail, comparison.Verdict);
        Assert.False(comparison.Exact);
        Assert.Contains(ClassicCaptureTolerance.MeanBound, comparison.Exceeded);
        Assert.Contains(ClassicCaptureTolerance.AboveThresholdBound, comparison.Exceeded);
        Assert.Equal(comparison.Control.SumNumerator, comparison.Delta!.SumNumerator);
        Assert.StartsWith("fail arena/mif/START.MIF", ClassicCaptureComparisonReport.Summarize(comparison),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Pixel (0, 0) of the ramp is black; turned to (10, 20, 30) it moves by 18.596, above 8 where a 512-pixel image may
    ///     have no pixel above 8: the scores are exact and only the count bound fails. Green + 1 instead (0.7152) passes,
    ///     but not exactly.
    /// </summary>
    [Fact]
    public void OneChangedPixelScoresExactly()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);

        var moved = Compare(image, ClassicCaptureTestData.WithPixel(image, Width, 0, 0, (10, 20, 30, 255)));
        var nudged = Compare(image, ClassicCaptureTestData.WithPixel(image, Width, 0, 0, (0, 1, 0, 255)));

        Assert.Equal(ClassicCaptureVerdict.Fail, moved.Verdict);
        string[] aboveOnly = [ClassicCaptureTolerance.AboveThresholdBound];
        Assert.Equal(aboveOnly, moved.Exceeded);
        var delta = moved.Delta!;
        Assert.Equal(1, delta.DifferingPixels);
        Assert.Equal(185_960L, delta.SumNumerator);
        Assert.Equal(185_960, delta.MaximumDeltaNumerator);
        Assert.Equal(0, delta.P99Numerator);
        Assert.Equal(1, delta.PixelsAboveThreshold);
        Assert.Equal(0, delta.FirstX);
        Assert.Equal(0, delta.FirstY);
        Assert.Equal(ClassicCaptureVerdict.Pass, nudged.Verdict);
        Assert.False(nudged.Exact);
        Assert.Equal(7_152L, nudged.Delta!.SumNumerator);
        Assert.StartsWith("pass (within tolerance)", ClassicCaptureComparisonReport.Summarize(nudged),
            StringComparison.Ordinal);
    }

    [Fact]
    public void ADifferingInputHashRefusesAndNamesTheInput()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);

        var comparison = Compare(image, image, candidate => candidate.InputSha256 = new string('b', 64));

        Assert.Equal(ClassicCaptureVerdict.Refused, comparison.Verdict);
        var refusal = Assert.Single(comparison.Refusals);
        Assert.Equal("inputs", refusal.Category);
        Assert.Equal("inputs[0].sha256", refusal.Field);
        Assert.Equal(new string('a', 64), refusal.Expected);
        Assert.Equal(new string('b', 64), refusal.Actual);
        Assert.True(comparison.Exact, "the pixels are still scored and reported");
    }

    [Theory]
    [InlineData("entry", "entry.id")]
    [InlineData("profile", "profile")]
    [InlineData("length", "inputs[0].length")]
    [InlineData("budget", "request.budgets.geometryBytes")]
    [InlineData("faithful", "composition.pointSampledTextures")]
    [InlineData("hidden", "composition.hiddenLayerSets")]
    [InlineData("pose", "camera.explicitPose")]
    [InlineData("adapter", "adapter.name")]
    public void EveryDifferingFactRefusesAndIsNamed(string change, string field)
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);

        var comparison = Compare(image, image, candidate => Change(candidate, change));

        Assert.Equal(ClassicCaptureVerdict.Refused, comparison.Verdict);
        Assert.Equal(field, Assert.Single(comparison.Refusals).Field);
    }

    /// <summary>Even a preferred aspect equal to the target retains a different replay policy, despite identical pixels.</summary>
    [Fact]
    public void DifferingFramingRefusesEvenIdenticalPixels()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var comparison = Compare(image, image, candidate => candidate.PreferredAspectRatio = 2);
        Assert.Equal(ClassicCaptureVerdict.Refused, comparison.Verdict);
        Assert.True(comparison.Exact);
        Assert.Equal(new[] { ClassicCaptureReceipt.FramingPolicyPath, ClassicCaptureReceipt.PreferredAspectRatioPath },
            comparison.Refusals.Select(static refusal => refusal.Field));
        Assert.All(comparison.Refusals, static refusal => Assert.Equal("request", refusal.Category));
        Assert.Equal(0, comparison.ContextDifferenceCount);
    }

    /// <summary>
    ///     Two captures that differ only in request.distanceFade (D9: a Stormhold or Dawnstar scene with and without its
    ///     fog) refuse in category request, with the request message that names the fog, though their pixels agree; the
    ///     fade is never a context leaf. Controls that must fail: a fade read as context or not read at all (the
    ///     comparison passes); on against on passes.
    /// </summary>
    [Fact]
    public void DifferingDistanceFadeRefusesEvenIdenticalPixels()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.Image(image, Width, Height,
            static builder => builder.DistanceFade = ClassicCaptureReceipt.FadeOn);
        var candidate = ClassicCaptureTestData.Image(image, Width, Height,
            static builder => builder.DistanceFade = ClassicCaptureReceipt.FadeOff);
        var same = ClassicCaptureTestData.Image(image, Width, Height,
            static builder => builder.DistanceFade = ClassicCaptureReceipt.FadeOn);

        var comparison = ClassicCaptureComparer.Compare(accepted, candidate, ClassicCaptureTolerance.Gate);
        var control = ClassicCaptureComparer.Compare(accepted, same, ClassicCaptureTolerance.Gate);

        Assert.Equal(ClassicCaptureVerdict.Refused, comparison.Verdict);
        Assert.True(comparison.Exact);
        var refusal = Assert.Single(comparison.Refusals);
        Assert.Equal("request", refusal.Category);
        Assert.Equal("request.distanceFade", refusal.Field);
        Assert.Equal("on", refusal.Expected);
        Assert.Equal("off", refusal.Actual);
        Assert.Equal("The capture requests differ (size, framing, fog, alpha, display blends, clip policy or explicit pose).",
            refusal.Reason);
        Assert.Equal(0, comparison.ContextDifferenceCount);
        Assert.Equal(ClassicCaptureVerdict.Pass, control.Verdict);
        Assert.True(control.Exact);
        Assert.Empty(control.Refusals);
    }

    /// <summary>
    ///     Two captures that differ only in request.gameLens (a Stormhold or Dawnstar scene with and without the Game
    ///     lens, or under two strengths) refuse in category request though their pixels agree; the strength is never a
    ///     context leaf. Controls that must fail: a strength read as context or not read (the comparison passes); one
    ///     strength against itself passes.
    /// </summary>
    [Fact]
    public void DifferingGameLensRefusesEvenIdenticalPixels()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.Image(image, Width, Height);
        var candidate = ClassicCaptureTestData.Image(image, Width, Height, static builder => builder.GameLens = 1);
        var same = ClassicCaptureTestData.Image(image, Width, Height, static builder => builder.GameLens = 1);
        var half = ClassicCaptureTestData.Image(image, Width, Height, static builder => builder.GameLens = 0.5);

        var comparison = ClassicCaptureComparer.Compare(accepted, candidate, ClassicCaptureTolerance.Gate);
        var strengths = ClassicCaptureComparer.Compare(candidate, half, ClassicCaptureTolerance.Gate);
        var lens = ClassicCaptureComparer.Compare(candidate, same, ClassicCaptureTolerance.Gate);

        Assert.Equal(ClassicCaptureVerdict.Refused, comparison.Verdict);
        Assert.True(comparison.Exact);
        var refusal = Assert.Single(comparison.Refusals);
        Assert.Equal("request", refusal.Category);
        Assert.Equal(ClassicCaptureReceipt.GameLensPath, refusal.Field);
        Assert.Equal(ClassicCaptureReceipt.None, refusal.Expected);
        Assert.Equal("1", refusal.Actual);
        Assert.Equal(0, comparison.ContextDifferenceCount);
        var other = Assert.Single(strengths.Refusals);
        Assert.Equal(("1", "0.5"), (other.Expected, other.Actual));
        Assert.Equal(ClassicCaptureVerdict.Pass, lens.Verdict);
        Assert.Empty(lens.Refusals);
    }

    /// <summary>
    ///     Two captures that differ only in request.displayBlendsDigest (a Shadowkey zone's effects drawn before and after
    ///     the display-encoded mix) refuse in category request though their pixels agree; the digest is never a context
    ///     leaf. Controls that must fail: a digest read as context or not read (the comparison passes); none against none
    ///     and one digest against itself pass.
    /// </summary>
    [Fact]
    public void DifferingDisplayBlendsRefusesEvenIdenticalPixels()
    {
        const string digest = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.Image(image, Width, Height);
        var undeclared = ClassicCaptureTestData.Image(image, Width, Height);
        var candidate = ClassicCaptureTestData.Image(image, Width, Height,
            static builder => builder.DisplayBlendsDigest = digest);
        var same = ClassicCaptureTestData.Image(image, Width, Height,
            static builder => builder.DisplayBlendsDigest = digest);

        var comparison = ClassicCaptureComparer.Compare(accepted, candidate, ClassicCaptureTolerance.Gate);
        var none = ClassicCaptureComparer.Compare(accepted, undeclared, ClassicCaptureTolerance.Gate);
        var declared = ClassicCaptureComparer.Compare(candidate, same, ClassicCaptureTolerance.Gate);

        Assert.Equal(ClassicCaptureVerdict.Refused, comparison.Verdict);
        Assert.True(comparison.Exact);
        var refusal = Assert.Single(comparison.Refusals);
        Assert.Equal("request", refusal.Category);
        Assert.Equal(ClassicCaptureReceipt.DisplayBlendsDigestPath, refusal.Field);
        Assert.Equal(ClassicCaptureReceipt.None, refusal.Expected);
        Assert.Equal(digest, refusal.Actual);
        Assert.Equal(0, comparison.ContextDifferenceCount);
        Assert.Equal(ClassicCaptureVerdict.Pass, none.Verdict);
        Assert.Empty(none.Refusals);
        Assert.Equal(ClassicCaptureVerdict.Pass, declared.Verdict);
        Assert.Empty(declared.Refusals);
    }

    /// <summary>The actual camera aspect and the preferred source aspect are independent strict comparison facts.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DifferingAspectRefusesEvenIdenticalPixels(bool changePreferred)
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.Image(image, Width, Height,
            candidate => candidate.PreferredAspectRatio = 2);
        var candidate = ClassicCaptureTestData.Image(image, Width, Height, builder =>
        {
            builder.PreferredAspectRatio = changePreferred ? 1.5 : 2;
            builder.AspectRatio = changePreferred ? 2 : 1.5f;
        });
        var comparison = ClassicCaptureComparer.Compare(accepted, candidate, ClassicCaptureTolerance.Gate);
        Assert.Equal(ClassicCaptureVerdict.Refused, comparison.Verdict);
        Assert.True(comparison.Exact);
        Assert.Equal(changePreferred ? ClassicCaptureReceipt.PreferredAspectRatioPath : ClassicCaptureReceipt.AspectRatioPath,
            Assert.Single(comparison.Refusals).Field);
    }

    /// <summary>A historical full-target baseline still compares with an explicit fill capture without reacceptance.</summary>
    [Theory]
    [InlineData(ClassicCaptureReceipt.SchemaV1)]
    [InlineData(ClassicCaptureReceipt.SchemaV2)]
    public void LegacyFillBaselineComparesWithCurrentFill(string schema)
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.Image(image, Width, Height, builder =>
        {
            builder.Schema = schema;
            builder.ProgrammedMaterials = schema == ClassicCaptureReceipt.SchemaV1 ? null : 0;
        });
        var candidate = ClassicCaptureTestData.Image(image, Width, Height);
        var comparison = ClassicCaptureComparer.Compare(accepted, candidate, ClassicCaptureTolerance.Gate);
        Assert.Equal(ClassicCaptureVerdict.Pass, comparison.Verdict);
        Assert.True(comparison.Exact);
        Assert.Empty(comparison.Refusals);
    }

    /// <summary>An install moved to another directory is the same input set: only the context reports the new root.</summary>
    [Fact]
    public void AMovedInstallStillCompares()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var moved = Path.Combine(Path.GetTempPath(), "elsewhere", "ARENA");

        var comparison = Compare(image, image, candidate => candidate.InstallRoot = moved);

        Assert.Equal(ClassicCaptureVerdict.Pass, comparison.Verdict);
        Assert.Contains(comparison.ContextDifferences, difference => difference.Path == "installRoot");
    }

    /// <summary>Context explains and never decides: a changed material count over identical pixels still passes.</summary>
    [Fact]
    public void ContextDifferencesAreReportedNotRefused()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);

        var comparison = Compare(image, image, candidate =>
        {
            candidate.Materials = 26;
            candidate.ElapsedMilliseconds = 1;
            candidate.PngPath = "elsewhere.png";
        });

        Assert.Equal(ClassicCaptureVerdict.Pass, comparison.Verdict);
        var difference = Assert.Single(comparison.ContextDifferences);
        Assert.Equal("composition.models[0].materials", difference.Path);
        Assert.Equal("24", difference.Accepted);
        Assert.Equal("26", difference.Candidate);
        Assert.Equal(1, comparison.ContextDifferenceCount);
    }

    /// <summary>
    ///     A screen background (a Redguard world's sky, 2026-10-20) is context: a candidate recording one against an accepted
    ///     receipt from before it is compared, passes on equal pixels, and lists the new leaves as absent-to-value.
    /// </summary>
    [Fact]
    public void AScreenBackgroundIsContextNotAFact()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);

        var comparison = Compare(image, image, candidate => candidate.ScreenBackgroundSource = "RedguardSkyBackground");

        Assert.Equal(ClassicCaptureVerdict.Pass, comparison.Verdict);
        Assert.Empty(comparison.Refusals);
        Assert.Equal(4, comparison.ContextDifferenceCount);
        Assert.All(comparison.ContextDifferences, difference =>
        {
            Assert.StartsWith("appearance.screenBackground.", difference.Path, StringComparison.Ordinal);
            Assert.Equal(ClassicCaptureComparer.Absent, difference.Accepted);
        });
        Assert.Contains(comparison.ContextDifferences,
            difference => difference.Path == "appearance.screenBackground.frame" && difference.Candidate == "1");
    }

    /// <summary>Two captures recording the same screen background differ in nothing.</summary>
    [Fact]
    public void EqualScreenBackgroundsReportNoDifference()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.Image(image, Width, Height,
            builder => builder.ScreenBackgroundSource = "RedguardSkyBackground");
        var candidate = ClassicCaptureTestData.Image(image, Width, Height,
            builder => builder.ScreenBackgroundSource = "RedguardSkyBackground");

        var comparison = ClassicCaptureComparer.Compare(accepted, candidate, ClassicCaptureTolerance.Gate);

        Assert.Equal(ClassicCaptureVerdict.Pass, comparison.Verdict);
        Assert.Equal(0, comparison.ContextDifferenceCount);
    }

    /// <summary>
    ///     The control must discriminate: an accepted image equal to its own mirror cannot tell a mirrored capture from a
    ///     correct one, so even an identical candidate is refused.
    /// </summary>
    [Fact]
    public void AnAcceptedImageItsMirrorCannotTellApartRefusesEverything()
    {
        var symmetric = ClassicCaptureTestData.Symmetric(Width, Height);

        var comparison = Compare(symmetric, (byte[])symmetric.Clone());

        Assert.Equal(ClassicCaptureVerdict.Refused, comparison.Verdict);
        Assert.True(comparison.Exact);
        Assert.False(comparison.ControlDiscriminates);
        var refusal = Assert.Single(comparison.Refusals);
        Assert.Equal(ClassicCaptureComparer.ControlCategory, refusal.Category);
    }

    [Fact]
    public void ACaptureThatDoesNotMatchItsReceiptIsRefused()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var accepted = ClassicCaptureTestData.Image(image, Width, Height);
        var wrongPixels = ClassicCaptureTestData.Image(image, Width, Height,
            candidate => candidate.RgbaSha256 = new string('c', 64));
        var incomplete = ClassicCaptureTestData.Image(image, Width, Height,
            candidate => candidate.CaptureState = "failed");

        var pixels = ClassicCaptureComparer.Compare(accepted, wrongPixels, ClassicCaptureTolerance.Gate);
        var state = ClassicCaptureComparer.Compare(accepted, incomplete, ClassicCaptureTolerance.Gate);

        var pixelRefusal = Assert.Single(pixels.Refusals);
        Assert.Equal(ClassicCaptureComparer.IntegrityCategory, pixelRefusal.Category);
        Assert.Equal("candidate.output.rgbaSha256", pixelRefusal.Field);
        Assert.Equal("candidate.captureState", Assert.Single(state.Refusals).Field);
        Assert.Equal(ClassicCaptureVerdict.Refused, pixels.Verdict);
    }

    [Fact]
    public void CapturesOfDifferentSizesAreRefused()
    {
        var accepted = ClassicCaptureTestData.Image(ClassicCaptureTestData.Gradient(Width, Height), Width, Height);
        var candidate = ClassicCaptureTestData.Image(ClassicCaptureTestData.Gradient(16, 16), 16, 16);

        var comparison = ClassicCaptureComparer.Compare(accepted, candidate, ClassicCaptureTolerance.Gate);

        Assert.Equal(ClassicCaptureVerdict.Refused, comparison.Verdict);
        Assert.Null(comparison.Delta);
        Assert.Contains(comparison.Refusals, refusal => refusal.Field == "request.width");
        Assert.Contains(comparison.Refusals, refusal => refusal.Field == "output.size");
    }

    [Fact]
    public void TheReportIsDeterministicAndRecordsTheToleranceAndControl()
    {
        var image = ClassicCaptureTestData.Gradient(Width, Height);
        var comparison = Compare(image, ClassicCaptureTestData.Mirror(image, Width, Height));

        var first = ClassicCaptureComparisonReport.Write(comparison);
        var second = ClassicCaptureComparisonReport.Write(comparison);

        Assert.Equal(first, second);
        using var report = JsonDocument.Parse(first);
        var root = report.RootElement;
        Assert.Equal(ClassicCaptureComparisonReport.Schema, root.GetProperty("schema").GetString());
        Assert.Equal("fail", root.GetProperty("verdict").GetString());
        Assert.Equal(8d, root.GetProperty("tolerance").GetProperty("threshold").GetDouble());
        Assert.True(root.GetProperty("control").GetProperty("discriminates").GetBoolean());
        Assert.False(root.GetProperty("delta").GetProperty("withinTolerance").GetBoolean());
    }

    private static ClassicCaptureComparison Compare(byte[] accepted, byte[] candidate,
        Action<ClassicCaptureReceiptBuilder>? configureCandidate = null)
    {
        return ClassicCaptureComparer.Compare(ClassicCaptureTestData.Image(accepted, Width, Height),
            ClassicCaptureTestData.Image(candidate, Width, Height, configureCandidate), ClassicCaptureTolerance.Gate);
    }

    private static void Change(ClassicCaptureReceiptBuilder candidate, string change)
    {
        switch (change)
        {
            case "entry":
                candidate.EntryId = "arena/mif/MAGE6.MIF";
                break;
            case "profile":
                candidate.Profile = "Daggerfall";
                break;
            case "length":
                candidate.InputLength = 1;
                break;
            case "budget":
                candidate.GeometryBytes = 1_073_741_824;
                break;
            case "faithful":
                candidate.PointSampled = true;
                break;
            case "hidden":
                candidate.HiddenLayerSets = ["scene.ceilings"];
                break;
            case "pose":
                candidate.Pose = [1, 2, 3, 0, 0];
                break;
            default:
                candidate.Adapter = "Another Adapter";
                break;
        }
    }
}
