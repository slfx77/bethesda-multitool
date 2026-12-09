using System.Text;
using BethesdaMultitool.Core.Worlds.Capture;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     Reads synthetic receipts in the v4 layout (the v1/v2 layouts before required framing, v3 before the distance fade):
///     the identity a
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
            ClassicCaptureReceipt.PreferredAspectRatioPath, ClassicCaptureReceipt.AspectRatioPath,
            ClassicCaptureReceipt.DistanceFadePath, ClassicCaptureReceipt.DisplayBlendsDigestPath,
            ClassicCaptureReceipt.GameLensPath, ClassicCaptureReceipt.LensStatePath
        ];
        Assert.DoesNotContain(context.Keys, key => Array.Exists(excluded, prefix =>
            key == prefix || key.StartsWith(prefix + ".", StringComparison.Ordinal) ||
            key.StartsWith(prefix + "[", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("[]", "not a JSON object")]
    [InlineData("{", "not JSON")]
    [InlineData("{\"schema\":\"bmt-classic-world-native-capture-v5\"}", "v5")]
    [InlineData("{\"schema\":\"bmt-classic-world-native-capture-v4\"}", "'profile'")]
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

    /// <summary>
    ///     A v3 receipt without its framing choice is still refused now that the current schema is v4 (D9): v3 requires
    ///     the framing members as v4 does. Control that must fail: a reader whose framing check covers v4 only (it would
    ///     read the v3 receipt as a legacy fill).
    /// </summary>
    /// <param name="member">The member removed, with its comma.</param>
    /// <param name="path">The path the refusal names.</param>
    [Theory]
    [InlineData("\"framingPolicy\": \"fill\",", "request.framingPolicy")]
    [InlineData("\"preferredAspectRatio\": null,", "request.preferredAspectRatio")]
    public void AV3ReceiptWithoutItsFramingIsRefused(string member, string path)
    {
        var text = Encoding.UTF8.GetString(new ClassicCaptureReceiptBuilder { Schema = ClassicCaptureReceipt.SchemaV3 }
            .Build());
        Assert.Contains("bmt-classic-world-native-capture-v3", text, StringComparison.Ordinal);
        Assert.Contains(member, text, StringComparison.Ordinal);
        text = text.Replace(member, "", StringComparison.Ordinal);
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

    /// <summary>
    ///     A v4 receipt records the distance fade (D9) as one request fact, never as context: on for a Stormhold or Dawnstar
    ///     scene drawn with its fog, off without it. Control that must fail: on and off reading as one value.
    /// </summary>
    [Fact]
    public void DistanceFadeIsARequestFact()
    {
        var on = ClassicCaptureReceipt.Parse(
            new ClassicCaptureReceiptBuilder { DistanceFade = ClassicCaptureReceipt.FadeOn }.Build());
        var off = Facts(new ClassicCaptureReceiptBuilder { DistanceFade = ClassicCaptureReceipt.FadeOff });

        var fact = Assert.Single(on.Facts, static candidate => candidate.Path == "request.distanceFade");
        Assert.Equal(ClassicCaptureFactKind.Request, fact.Kind);
        Assert.Equal("on", fact.Value);
        Assert.Equal("off", off["request.distanceFade"]);
        Assert.DoesNotContain(on.Context, static leaf => leaf.Key == "request.distanceFade");
    }

    /// <summary>
    ///     A receipt written before D9 (v1, v2 or v3) records no fade and reads as none, no fade drawn, so its facts equal
    ///     those of a v4 receipt of a game whose scene draws none. Control that must fail: an older receipt read as on.
    /// </summary>
    /// <param name="schema">The older schema.</param>
    [Theory]
    [InlineData(ClassicCaptureReceipt.SchemaV1)]
    [InlineData(ClassicCaptureReceipt.SchemaV2)]
    [InlineData(ClassicCaptureReceipt.SchemaV3)]
    public void OlderReceiptsReadAsNoFade(string schema)
    {
        var older = Facts(new ClassicCaptureReceiptBuilder
        {
            Schema = schema,
            ProgrammedMaterials = schema == ClassicCaptureReceipt.SchemaV1 ? null : 0
        });

        Assert.Equal("none", older["request.distanceFade"]);
        Assert.Equal(Facts(new ClassicCaptureReceiptBuilder()), older);
    }

    /// <summary>
    ///     A v4 receipt without the distance fade, or with a value other than on, off or none, is malformed, and so is a v3
    ///     receipt that records one; each refusal names the member. Control that must fail: a v4 receipt recording off
    ///     is read.
    /// </summary>
    [Fact]
    public void AV4ReceiptWithoutOrWithAnotherFadeIsRefused()
    {
        var missing = new ClassicCaptureReceiptBuilder { DistanceFade = null }.Build();
        var other = new ClassicCaptureReceiptBuilder { DistanceFade = "dim" }.Build();
        var fadeOff = new ClassicCaptureReceiptBuilder { DistanceFade = ClassicCaptureReceipt.FadeOff }.Build();
        var legacy = Encoding.UTF8.GetString(fadeOff)
            .Replace("bmt-classic-world-native-capture-v4", "bmt-classic-world-native-capture-v3", StringComparison.Ordinal);
        Assert.Contains("\"distanceFade\"", legacy, StringComparison.Ordinal);
        Assert.Contains("bmt-classic-world-native-capture-v3", legacy, StringComparison.Ordinal);

        foreach (var bytes in new[] { missing, other, Encoding.UTF8.GetBytes(legacy) })
        {
            var error = Assert.Throws<InvalidDataException>(() => ClassicCaptureReceipt.Parse(bytes));
            Assert.Contains("'request.distanceFade'", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal("off",
            Facts(new ClassicCaptureReceiptBuilder { DistanceFade = ClassicCaptureReceipt.FadeOff })["request.distanceFade"]);
    }

    /// <summary>
    ///     The display-blend declaration's digest is one request fact, never context: a receipt without the member reads
    ///     as (none), as every receipt before it does; a v4 receipt that records 64 uppercase hexadecimal digits reads that
    ///     value. Controls that must fail: the digest read as context (the comparer would report it and never refuse), and
    ///     an absent member read as anything but (none) (every accepted capture would refuse).
    /// </summary>
    [Fact]
    public void DisplayBlendsDigest_IsARequestFact()
    {
        const string digest = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
        var without = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder().Build());
        var with = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder { DisplayBlendsDigest = digest }.Build());

        var absent = Assert.Single(without.Facts,
            static fact => fact.Path == ClassicCaptureReceipt.DisplayBlendsDigestPath);
        Assert.Equal(ClassicCaptureFactKind.Request, absent.Kind);
        Assert.Equal(ClassicCaptureReceipt.None, absent.Value);
        var present = Assert.Single(with.Facts,
            static fact => fact.Path == ClassicCaptureReceipt.DisplayBlendsDigestPath);
        Assert.Equal(ClassicCaptureFactKind.Request, present.Kind);
        Assert.Equal(digest, present.Value);
        Assert.DoesNotContain(with.Context, static leaf => leaf.Key == ClassicCaptureReceipt.DisplayBlendsDigestPath);
    }

    /// <summary>
    ///     A digest in lowercase, of 63 digits or written as a number is malformed, and so is a v3 receipt that records
    ///     one; each refusal names the member. Control that must fail: a v4 receipt recording 64 uppercase digits is read.
    /// </summary>
    [Fact]
    public void MalformedDisplayBlendsDigest_IsRefused()
    {
        const string digest = "0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF";
        const string lowercase = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        var lower = new ClassicCaptureReceiptBuilder { DisplayBlendsDigest = lowercase }.Build();
        var shortDigest = new ClassicCaptureReceiptBuilder { DisplayBlendsDigest = digest[..63] }.Build();
        var text = Encoding.UTF8.GetString(new ClassicCaptureReceiptBuilder { DisplayBlendsDigest = digest }.Build());
        var member = "\"displayBlendsDigest\": \"" + digest + "\"";
        Assert.Contains(member, text, StringComparison.Ordinal);
        var number = Encoding.UTF8.GetBytes(text.Replace(member, "\"displayBlendsDigest\": 7", StringComparison.Ordinal));
        var older = new ClassicCaptureReceiptBuilder { Schema = ClassicCaptureReceipt.SchemaV3, DisplayBlendsDigest = digest }
            .Build();

        foreach (var bytes in new[] { lower, shortDigest, number, older })
        {
            var error = Assert.Throws<InvalidDataException>(() => ClassicCaptureReceipt.Parse(bytes));
            Assert.Contains("'request.displayBlendsDigest'", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal(digest,
            Facts(new ClassicCaptureReceiptBuilder { DisplayBlendsDigest = digest })[ClassicCaptureReceipt.DisplayBlendsDigestPath]);
    }

    /// <summary>
    ///     The Game lens's strength is one request fact, never context: a receipt without the member reads as (none),
    ///     as every receipt before it does; a v4 receipt that records 1 or 0.5 reads "1" or "0.5". Controls that must
    ///     fail: the strength read as context (the comparer would report it and never refuse), an absent member read as
    ///     anything but (none) (every accepted capture would refuse), and two strengths read alike.
    /// </summary>
    [Fact]
    public void GameLens_IsARequestFact()
    {
        var without = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder().Build());
        var with = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder { GameLens = 1 }.Build());

        var absent = Assert.Single(without.Facts, static fact => fact.Path == ClassicCaptureReceipt.GameLensPath);
        Assert.Equal(ClassicCaptureFactKind.Request, absent.Kind);
        Assert.Equal(ClassicCaptureReceipt.None, absent.Value);
        var present = Assert.Single(with.Facts, static fact => fact.Path == ClassicCaptureReceipt.GameLensPath);
        Assert.Equal(ClassicCaptureFactKind.Request, present.Kind);
        Assert.Equal("1", present.Value);
        Assert.Equal("0.5",
            Facts(new ClassicCaptureReceiptBuilder { GameLens = 0.5 })[ClassicCaptureReceipt.GameLensPath]);
        Assert.DoesNotContain(with.Context, static leaf => leaf.Key == ClassicCaptureReceipt.GameLensPath);
    }

    /// <summary>
    ///     A strength of 0, above 1, below 0 or written as a string is malformed, and so is a v3 receipt that records
    ///     one; each refusal names the member. Control that must fail: a v4 receipt recording 1 is read.
    /// </summary>
    [Fact]
    public void MalformedGameLens_IsRefused()
    {
        var zero = new ClassicCaptureReceiptBuilder { GameLens = 0 }.Build();
        var above = new ClassicCaptureReceiptBuilder { GameLens = 1.5 }.Build();
        var below = new ClassicCaptureReceiptBuilder { GameLens = -0.5 }.Build();
        var text = Encoding.UTF8.GetString(new ClassicCaptureReceiptBuilder { GameLens = 1 }.Build());
        var member = "\"gameLens\": 1";
        Assert.Contains(member, text, StringComparison.Ordinal);
        var asText = Encoding.UTF8.GetBytes(text.Replace(member, "\"gameLens\": \"1\"", StringComparison.Ordinal));
        var older = new ClassicCaptureReceiptBuilder { Schema = ClassicCaptureReceipt.SchemaV3, GameLens = 1 }.Build();

        foreach (var bytes in new[] { zero, above, below, asText, older })
        {
            var error = Assert.Throws<InvalidDataException>(() => ClassicCaptureReceipt.Parse(bytes));
            Assert.Contains("'request.gameLens'", error.Message, StringComparison.Ordinal);
        }

        Assert.Equal("1", Facts(new ClassicCaptureReceiptBuilder { GameLens = 1 })[ClassicCaptureReceipt.GameLensPath]);
    }

    /// <summary>
    ///     Design d20 3.7: the palette light lens state the route used at the capture's camera is one lighting fact, never
    ///     context: a receipt without the member reads as (none), as every receipt before it does; a v4 receipt that
    ///     records one reads its fade, direction and art fade. Controls that must fail: the state read as context (the
    ///     comparer would report it and never refuse); an absent member read as anything but (none); two poses' states
    ///     read alike.
    /// </summary>
    [Fact]
    public void LensState_IsALightingFact()
    {
        var without = ClassicCaptureReceipt.Parse(new ClassicCaptureReceiptBuilder().Build());
        var lensed = new ClassicCaptureReceiptBuilder { LensState = (0.25, [0, 0, -1], 1) };
        var with = ClassicCaptureReceipt.Parse(lensed.Build());

        var absent = Assert.Single(without.Facts, static fact => fact.Path == ClassicCaptureReceipt.LensStatePath);
        Assert.Equal(ClassicCaptureFactKind.Lighting, absent.Kind);
        Assert.Equal(ClassicCaptureReceipt.None, absent.Value);
        var present = Assert.Single(with.Facts, static fact => fact.Path == ClassicCaptureReceipt.LensStatePath);
        Assert.Equal(ClassicCaptureFactKind.Lighting, present.Kind);
        Assert.Equal("fade=0.25;ahead=0,0,-1;artFade=1", present.Value);
        var turned = new ClassicCaptureReceiptBuilder { LensState = (0, [1, 0, 0], 0.5) };
        Assert.Equal("fade=0;ahead=1,0,0;artFade=0.5", Facts(turned)[ClassicCaptureReceipt.LensStatePath]);
        Assert.DoesNotContain(with.Context, static leaf => leaf.Key.StartsWith(ClassicCaptureReceipt.LensStatePath,
            StringComparison.Ordinal));
    }

    /// <summary>
    ///     A fade above 1, an art fade below 0, a direction of two axes, and a v3 receipt that records a state are
    ///     malformed; each refusal names the member. Control that must fail: the same v4 state well formed is read.
    /// </summary>
    [Fact]
    public void MalformedLensState_IsRefused()
    {
        var receipts = new[]
        {
            new ClassicCaptureReceiptBuilder { LensState = (1.5, [0, 0, -1], 1) }.Build(),
            new ClassicCaptureReceiptBuilder { LensState = (0, [0, 0, -1], -0.1) }.Build(),
            new ClassicCaptureReceiptBuilder { LensState = (0, [0, -1], 1) }.Build(),
            new ClassicCaptureReceiptBuilder { Schema = ClassicCaptureReceipt.SchemaV3, LensState = (0, [0, 0, -1], 1) }
                .Build()
        };

        foreach (var bytes in receipts)
        {
            var error = Assert.Throws<InvalidDataException>(() => ClassicCaptureReceipt.Parse(bytes));
            Assert.Contains("'paletteLight.lens", error.Message, StringComparison.Ordinal);
        }

        var wellFormed = new ClassicCaptureReceiptBuilder { LensState = (0, [0, 0, -1], 1) };
        Assert.Equal("fade=0;ahead=0,0,-1;artFade=1", Facts(wellFormed)[ClassicCaptureReceipt.LensStatePath]);
    }

    private static Dictionary<string, string> Facts(ClassicCaptureReceiptBuilder builder)
    {
        return ClassicCaptureReceipt.Parse(builder.Build()).Facts.ToDictionary(static fact => fact.Path,
            static fact => fact.Value, StringComparer.Ordinal);
    }
}
