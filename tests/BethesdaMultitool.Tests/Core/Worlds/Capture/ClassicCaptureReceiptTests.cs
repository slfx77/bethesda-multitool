using System.Text;
using BethesdaMultitool.Core.Worlds.Capture;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     Reads synthetic receipts in the v2 layout (and the v1 layout before palette light programs): the identity a
///     comparison needs, the facts that must match (inputs relative to the install root, every budget, the display settings
///     as a set, the request, the adapter, the palette light revision and environments), the context that only explains,
///     the viewer defaults for receipts written before the display settings existed, and the refusals.
/// </summary>
public sealed class ClassicCaptureReceiptTests
{
    [Fact]
    public void ReadsTheIdentityAComparisonNeeds()
    {
        var receipt = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder { Adapter = "Adapter A" }.Build());

        Assert.Equal("Arena", receipt.Profile);
        Assert.Equal(ClassicCaptureTestData.StartEntry, receipt.EntryId);
        Assert.Equal(ClassicCaptureTestData.DefaultInstallRoot, receipt.InstallRoot);
        Assert.Equal("Adapter A", receipt.Adapter);
        Assert.Equal("completed", receipt.CaptureState);
        Assert.True(receipt.NativeDisposalSucceeded);
        Assert.True(receipt.InputHashesUnchanged);
        Assert.Equal(32, receipt.RequestWidth);
        Assert.Equal(16, receipt.OutputHeight);
        Assert.Equal(ClassicCaptureTestData.SyntheticPngSha256, receipt.PngSha256);
    }

    [Fact]
    public void FactsNameInputsRelativeToTheInstallRootAndCarryEveryBudget()
    {
        var facts = Facts(new ClassicCaptureReceiptBuilder());

        Assert.Equal("1", facts["inputs.count"]);
        Assert.Equal("GLOBAL.BSA", facts["inputs[0].path"]);
        Assert.Equal("16802136", facts["inputs[0].length"]);
        Assert.Equal(new string('a', 64), facts["inputs[0].sha256"]);
        Assert.Equal(ClassicCaptureReceipt.None, facts["inputs[0].note"]);
        Assert.Equal("268435456", facts["request.budgets.geometryBytes"]);
        Assert.Equal("4096", facts["request.budgets.maximumPlacements"]);
        Assert.Equal("4096", facts["composition.maximumPlacements"]);
        Assert.Equal("Disabled, Helper, LodStandIn", facts["composition.excludedStates"]);
        Assert.Equal("false", facts[ClassicCaptureReceipt.PointSampledPath]);
        Assert.Equal(ClassicCaptureReceipt.None, facts[ClassicCaptureReceipt.HiddenLayerSetsPath]);
        Assert.Equal("32", facts["request.width"]);
        Assert.Equal("true", facts["request.ignoreOutputAlpha"]);
        Assert.Equal(ClassicCaptureReceipt.None, facts[ClassicCaptureReceipt.ExplicitPosePath]);
        Assert.Equal("Synthetic Adapter", facts[ClassicCaptureReceipt.AdapterPath]);
    }

    /// <summary>A moved install keeps every input fact: the paths are relative to the root the receipt names.</summary>
    [Fact]
    public void AMovedInstallKeepsItsInputFacts()
    {
        var moved = Path.Combine(Path.GetTempPath(), "elsewhere", "ARENA");

        var here = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder().Build()).Facts;
        var there = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder { InstallRoot = moved }.Build()).Facts;

        Assert.Equal(here, there);
    }

    [Fact]
    public void HiddenLayerSetsAreOneFactReadAsASet()
    {
        var first = Facts(new ClassicCaptureReceiptBuilder
            { HiddenLayerSets = ["scene.markers", "scene.ceilings", "scene.markers"] });
        var second = Facts(new ClassicCaptureReceiptBuilder { HiddenLayerSets = ["scene.ceilings", "scene.markers"] });

        Assert.Equal("scene.ceilings,scene.markers", first[ClassicCaptureReceipt.HiddenLayerSetsPath]);
        Assert.Equal(first[ClassicCaptureReceipt.HiddenLayerSetsPath], second[ClassicCaptureReceipt.HiddenLayerSetsPath]);
    }

    [Fact]
    public void AnExplicitPoseIsOneFact()
    {
        var facts = Facts(new ClassicCaptureReceiptBuilder { Pose = [1, -2.5, 3, 45, -10] });

        Assert.Equal("x=1;y=-2.5;z=3;yawDegrees=45;pitchDegrees=-10", facts[ClassicCaptureReceipt.ExplicitPosePath]);
    }

    /// <summary>
    ///     A receipt from before 2026-10-10 has no display settings; it was captured with the viewer's defaults, so its facts
    ///     equal a receipt that records them.
    /// </summary>
    [Fact]
    public void AReceiptWithoutDisplaySettingsReadsAsTheViewerDefaults()
    {
        var old = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder
            { PointSampled = null, HiddenLayerSets = null }.Build()).Facts;
        var current = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder().Build()).Facts;

        Assert.Equal(current, old);
    }

    [Fact]
    public void AScreenBackgroundIsContextAndAbsentWhenNoneWasDrawn()
    {
        var without = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder().Build());
        var with = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder
            { ScreenBackgroundSource = "RedguardSkyBackground" }.Build());
        var context = with.Context.ToDictionary(static leaf => leaf.Key, static leaf => leaf.Value, StringComparer.Ordinal);

        Assert.Equal(without.Facts, with.Facts);
        Assert.Equal("RedguardSkyBackground", context["appearance.screenBackground.source"]);
        Assert.Equal("1", context["appearance.screenBackground.frame"]);
        Assert.Equal("12", context["appearance.screenBackground.framesPerSecond"]);
        Assert.DoesNotContain(without.Context,
            leaf => leaf.Key.StartsWith("appearance.screenBackground", StringComparison.Ordinal));
    }

    [Fact]
    public void ContextHoldsEveryOtherLeafButNoTimingOrOutputIdentity()
    {
        var receipt = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder().Build());
        var context = receipt.Context.ToDictionary(static leaf => leaf.Key, static leaf => leaf.Value,
            StringComparer.Ordinal);

        Assert.Equal("24", context["composition.models[0].materials"]);
        Assert.Equal("1570", context["catalog.entries"]);
        Assert.Equal("START", context["entry.label"]);
        Assert.Equal("null", context["entry.parentId"]);
        Assert.Equal("[]", context["composition.notes"]);
        Assert.Equal("First non-software adapter.", context["adapter.selection"]);
        Assert.Equal("60", context["camera.eye[1]"]);
        string[] excluded =
        [
            "elapsedMilliseconds", "output", "inputs", "request.budgets", "adapter.name", "entry.id", "schema",
            "captureState", ClassicCaptureReceipt.HiddenLayerSetsPath
        ];
        Assert.DoesNotContain(context.Keys, key => Array.Exists(excluded, prefix =>
            key == prefix || key.StartsWith(prefix + ".", StringComparison.Ordinal) ||
            key.StartsWith(prefix + "[", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("[]", "not a JSON object")]
    [InlineData("{", "not JSON")]
    [InlineData("{\"schema\":\"bmt-classic-world-native-capture-v3\"}", "v3")]
    [InlineData("{\"schema\":\"bmt-classic-world-native-capture-v2\"}", "'profile'")]
    [InlineData("{\"schema\":\"bmt-classic-world-native-capture-v1\"}", "'profile'")]
    public void MalformedReceiptsAreRefused(string json, string message)
    {
        var failure = Assert.Throws<InvalidDataException>(() => ClassicCaptureReceipt.Parse(Encoding.UTF8.GetBytes(json)));

        Assert.Contains(message, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMemberOfTheWrongKindIsNamedByItsPath()
    {
        var text = Encoding.UTF8.GetString(new ClassicCaptureReceiptBuilder().Build())
            .Replace("\"width\": 32", "\"width\": \"32\"", StringComparison.Ordinal);

        var failure = Assert.Throws<InvalidDataException>(() => ClassicCaptureReceipt.Parse(Encoding.UTF8.GetBytes(text)));

        Assert.Contains("'request.width'", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A v2 receipt with no programmed material and a v1 receipt read the same two lighting facts, (none), so an
    ///     accepted v1 capture of a world that draws no palette light program stays comparable. ⛔ Near miss: the revision
    ///     read even with no program would make every v1 baseline refuse.
    /// </summary>
    [Fact]
    public void AReceiptWithoutProgramsAndAV1ReceiptReadTheSameLightingFacts()
    {
        var v1 = Facts(new ClassicCaptureReceiptBuilder
            { Schema = ClassicCaptureReceipt.SchemaV1, ProgrammedMaterials = null });
        var unlit = Facts(new ClassicCaptureReceiptBuilder());

        Assert.Equal(ClassicCaptureReceipt.None, v1[ClassicCaptureReceipt.ProgramRevisionPath]);
        Assert.Equal(ClassicCaptureReceipt.None, v1[ClassicCaptureReceipt.EnvironmentsPath]);
        Assert.Equal(v1, unlit);
        Assert.Equal(ClassicCaptureReceipt.Schema,
            ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder().Build()).SchemaVersion);
    }

    /// <summary>
    ///     A receipt that draws programs reads the revision and each environment as id=digest@state, in receipt order; the
    ///     programmed material count and the camera-member flag are context. ⛔ Near miss: an environment of other content
    ///     (one digest character) is a different fact.
    /// </summary>
    [Fact]
    public void ProgrammedReceiptsReadTheRevisionAndEveryEnvironment()
    {
        var digest = new string('d', 64);
        var builder = new ClassicCaptureReceiptBuilder
        {
            ProgrammedMaterials = 2,
            Environments = [("bmt.redguard.scape/0123456789abcdef", digest, "default")]
        };
        var receipt = ClassicCaptureReceipt.Parse(builder.Build());
        var facts = receipt.Facts.ToDictionary(static fact => fact.Path, static fact => fact.Value);

        Assert.Equal("shared.palette-light/1", facts[ClassicCaptureReceipt.ProgramRevisionPath]);
        Assert.Equal("bmt.redguard.scape/0123456789abcdef=" + digest + "@default",
            facts[ClassicCaptureReceipt.EnvironmentsPath]);
        Assert.All(receipt.Facts.Where(static fact => fact.Path.StartsWith("paletteLight", StringComparison.Ordinal)),
            static fact => Assert.Equal(ClassicCaptureFactKind.Lighting, fact.Kind));
        Assert.Contains(receipt.Context, static leaf => leaf.Key == "paletteLight.programmedMaterials" && leaf.Value == "2");
        Assert.Contains(receipt.Context,
            static leaf => leaf.Key == "paletteLight.uncorrectedCameraMembers" && leaf.Value == "true");
        Assert.DoesNotContain(receipt.Context,
            static leaf => leaf.Key.StartsWith(ClassicCaptureReceipt.EnvironmentsPath, StringComparison.Ordinal));
        var other = Facts(new ClassicCaptureReceiptBuilder
        {
            ProgrammedMaterials = 2,
            Environments = [("bmt.redguard.scape/0123456789abcdef", "e" + digest[1..], "default")]
        });
        Assert.NotEqual(facts[ClassicCaptureReceipt.EnvironmentsPath], other[ClassicCaptureReceipt.EnvironmentsPath]);
    }

    /// <summary>A v2 receipt without its palette light object is malformed and names the member.</summary>
    [Fact]
    public void AV2ReceiptWithoutThePaletteLightObjectIsRefused()
    {
        var bytes = new ClassicCaptureReceiptBuilder { ProgrammedMaterials = null }.Build();

        var error = Assert.Throws<InvalidDataException>(() => ClassicCaptureReceipt.Parse(bytes));
        Assert.Contains("'paletteLight'", error.Message, StringComparison.Ordinal);
    }

    private static Dictionary<string, string> Facts(ClassicCaptureReceiptBuilder builder)
    {
        return ClassicCaptureReceipt.Parse(builder.Build()).Facts.ToDictionary(static fact => fact.Path,
            static fact => fact.Value, StringComparer.Ordinal);
    }
}
