using System.Text;
using BethesdaMultitool.Core.Worlds.Capture;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     Reads synthetic receipts in the v3 layout (and the v1/v2 layouts before required framing): the identity a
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
        Assert.Equal(ClassicCaptureReceipt.FillPolicy, facts[ClassicCaptureReceipt.FramingPolicyPath]);
        Assert.Equal("null", facts[ClassicCaptureReceipt.PreferredAspectRatioPath]);
        Assert.Equal("2", facts[ClassicCaptureReceipt.AspectRatioPath]);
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
            "captureState", ClassicCaptureReceipt.HiddenLayerSetsPath, ClassicCaptureReceipt.FramingPolicyPath,
            ClassicCaptureReceipt.PreferredAspectRatioPath, ClassicCaptureReceipt.AspectRatioPath
        ];
        Assert.DoesNotContain(context.Keys, key => Array.Exists(excluded, prefix =>
            key == prefix || key.StartsWith(prefix + ".", StringComparison.Ordinal) ||
            key.StartsWith(prefix + "[", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("[]", "not a JSON object")]
    [InlineData("{", "not JSON")]
    [InlineData("{\"schema\":\"bmt-classic-world-native-capture-v4\"}", "v4")]
    [InlineData("{\"schema\":\"bmt-classic-world-native-capture-v3\"}", "'profile'")]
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
    [Theory]
    [InlineData(ClassicCaptureReceipt.SchemaV2)]
    [InlineData(ClassicCaptureReceipt.Schema)]
    public void ProgrammedReceiptsReadTheRevisionAndEveryEnvironment(string schema)
    {
        var digest = new string('d', 64);
        var builder = new ClassicCaptureReceiptBuilder
        {
            Schema = schema,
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

    /// <summary>Every palette-light schema requires its light object independently of the framing version.</summary>
    [Theory]
    [InlineData(ClassicCaptureReceipt.SchemaV2)]
    [InlineData(ClassicCaptureReceipt.Schema)]
    public void AReceiptWithoutTheRequiredPaletteLightObjectIsRefused(string schema)
    {
        var bytes = new ClassicCaptureReceiptBuilder { Schema = schema, ProgrammedMaterials = null }.Build();

        var error = Assert.Throws<InvalidDataException>(() => ClassicCaptureReceipt.Parse(bytes));
        Assert.Contains("'paletteLight'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Old omitted or null source aspects mean full-target framing, not the viewer's newer default.</summary>
    [Theory]
    [InlineData(ClassicCaptureReceipt.SchemaV1, false)]
    [InlineData(ClassicCaptureReceipt.SchemaV1, true)]
    [InlineData(ClassicCaptureReceipt.SchemaV2, false)]
    [InlineData(ClassicCaptureReceipt.SchemaV2, true)]
    public void LegacyFullTargetReceiptsKeepTheirRequestFacts(string schema, bool recordNullAspect)
    {
        var legacy = Facts(new ClassicCaptureReceiptBuilder
        {
            Schema = schema,
            ProgrammedMaterials = schema == ClassicCaptureReceipt.SchemaV1 ? null : 0,
            RecordPreferredAspectRatio = recordNullAspect
        });
        Assert.Equal(Facts(new ClassicCaptureReceiptBuilder()), legacy);
    }

    /// <summary>The first FRAME receipts already record the source aspect even though their schema predates the policy.</summary>
    [Fact]
    public void TransitionalFramedReceiptKeepsItsRequestFacts()
    {
        var legacy = Facts(new ClassicCaptureReceiptBuilder
        {
            Schema = ClassicCaptureReceipt.SchemaV2,
            PreferredAspectRatio = 176d / 156,
            AspectRatio = 18f / 16
        });
        var current = Facts(new ClassicCaptureReceiptBuilder
        {
            PreferredAspectRatio = 176d / 156,
            AspectRatio = 18f / 16
        });
        Assert.Equal(current, legacy);
        Assert.Equal(ClassicCaptureReceipt.SourceAspectPolicy, legacy[ClassicCaptureReceipt.FramingPolicyPath]);
    }

    /// <summary>Equivalent JSON number spellings retain the actual float/double identities, without text-only refusals.</summary>
    [Fact]
    public void FramingFactsNormalizeNumbersAndNeverRemainContext()
    {
        var bytes = new ClassicCaptureReceiptBuilder { PreferredAspectRatio = 2 }.Build();
        var text = Encoding.UTF8.GetString(bytes)
            .Replace("\"aspectRatio\": 2", "\"aspectRatio\": 2.000", StringComparison.Ordinal)
            .Replace("\"preferredAspectRatio\": 2", "\"preferredAspectRatio\": 2e0", StringComparison.Ordinal);
        var original = ClassicCaptureReceipt.Parse(bytes);
        var equivalent = ClassicCaptureReceipt.Parse(Encoding.UTF8.GetBytes(text));
        Assert.Equal(original.Facts, equivalent.Facts);
        string[] paths = [ClassicCaptureReceipt.FramingPolicyPath, ClassicCaptureReceipt.PreferredAspectRatioPath,
            ClassicCaptureReceipt.AspectRatioPath];
        Assert.All(equivalent.Facts.Where(fact => paths.Contains(fact.Path)),
            static fact => Assert.Equal(ClassicCaptureFactKind.Request, fact.Kind));
        Assert.DoesNotContain(equivalent.Context, leaf => paths.Contains(leaf.Key));
    }

    /// <summary>A valid source aspect written as an integer beyond Int64 keeps the same double identity during replay.</summary>
    [Fact]
    public void LargeIntegerSourceAspectKeepsItsNumericIdentity()
    {
        var text = Encoding.UTF8.GetString(new ClassicCaptureReceiptBuilder { PreferredAspectRatio = 2 }.Build())
            .Replace("\"preferredAspectRatio\": 2", "\"preferredAspectRatio\": 10000000000000000000", StringComparison.Ordinal);
        var integer = ClassicCaptureReceipt.Parse(Encoding.UTF8.GetBytes(text));
        var floating = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder { PreferredAspectRatio = 1e19 }.Build());
        Assert.Equal(floating.Facts, integer.Facts);
    }

    /// <summary>Neither a missing v3 choice nor a contradictory choice can inherit a later viewer default.</summary>
    [Theory]
    [InlineData("\"framingPolicy\": \"fill\",", "", "request.framingPolicy")]
    [InlineData("\"preferredAspectRatio\": null,", "", "request.preferredAspectRatio")]
    [InlineData("\"framingPolicy\": \"fill\"", "\"framingPolicy\": \"source-aspect\"", "request.framingPolicy")]
    [InlineData("\"framingPolicy\": \"fill\"", "\"framingPolicy\": \"future-policy\"", "request.framingPolicy")]
    [InlineData("\"framingPolicy\": \"fill\"", "\"framingPolicy\": null", "request.framingPolicy")]
    [InlineData("\"preferredAspectRatio\": null", "\"preferredAspectRatio\": 2", "request.framingPolicy")]
    public void MissingOrContradictoryFramingIsRefused(string before, string after, string path)
    {
        var text = Encoding.UTF8.GetString(new ClassicCaptureReceiptBuilder().Build());
        Assert.Contains(before, text, StringComparison.Ordinal);
        text = text.Replace(before, after, StringComparison.Ordinal);
        var error = Assert.Throws<InvalidDataException>(() => ClassicCaptureReceipt.Parse(Encoding.UTF8.GetBytes(text)));
        Assert.Contains("'" + path + "'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Strict numeric admission rejects strings, nonnumbers, overflow and values that cannot represent an aspect.</summary>
    [Theory]
    [InlineData("preferredAspectRatio", "null", "0")]
    [InlineData("preferredAspectRatio", "null", "-1")]
    [InlineData("preferredAspectRatio", "null", "\"1\"")]
    [InlineData("preferredAspectRatio", "null", "true")]
    [InlineData("preferredAspectRatio", "null", "[]")]
    [InlineData("preferredAspectRatio", "null", "1e9999")]
    [InlineData("preferredAspectRatio", "null", "1e-4000")]
    [InlineData("aspectRatio", "2", "0")]
    [InlineData("aspectRatio", "2", "-1")]
    [InlineData("aspectRatio", "2", "\"1\"")]
    [InlineData("aspectRatio", "2", "null")]
    [InlineData("aspectRatio", "2", "[]")]
    [InlineData("aspectRatio", "2", "1e9999")]
    [InlineData("aspectRatio", "2", "1e-4000")]
    public void MalformedAspectsAreRefused(string member, string before, string after)
    {
        var text = Encoding.UTF8.GetString(new ClassicCaptureReceiptBuilder().Build());
        var original = "\"" + member + "\": " + before;
        Assert.Contains(original, text, StringComparison.Ordinal);
        text = text.Replace(original, "\"" + member + "\": " + after, StringComparison.Ordinal);
        var error = Assert.Throws<InvalidDataException>(() => ClassicCaptureReceipt.Parse(Encoding.UTF8.GetBytes(text)));
        Assert.Contains("'request." + member + "'", error.Message, StringComparison.Ordinal);
    }

    private static Dictionary<string, string> Facts(ClassicCaptureReceiptBuilder builder)
    {
        return ClassicCaptureReceipt.Parse(builder.Build()).Facts.ToDictionary(static fact => fact.Path,
            static fact => fact.Value, StringComparer.Ordinal);
    }
}
