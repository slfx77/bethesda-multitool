using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the one acquire-and-capture route of the window-free native captures (<c>NativeOffscreenCapture</c>): inputs
///     are created in source coordinates, as the Shared world presenter creates them, and both captures (Shadowkey's
///     pack slot, the classic world scene) go through it.
/// </summary>
/// <remarks>
///     A source contract because the helper is WinUI-bound: <c>App/**</c> is excluded from the portable target and the
///     helper's only work is to construct <c>NativeSceneInput</c> and own a <c>NativeSceneCapture</c>, neither of which the
///     portable test project can reach. Everything portable about the classic capture (options, entry selection, the
///     explicit pose through the shared camera plan, the portable refusal) is tested for real in
///     <c>ClassicWorldNativeCaptureCommandTests</c>.
/// </remarks>
public sealed class NativeOffscreenCaptureSourceContractTests
{
    /// <summary>The helper adopts every input through the source-coordinate factory and owns one capture per call.</summary>
    [Fact]
    public void Helper_AcquiresEveryCaptureInputInSourceCoordinates()
    {
        var helper = SourceContract.ReadAppSource("NativeOffscreenCapture.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "NativeSceneInput.CreateInSourceCoordinates(scene, scene.DefaultSceneIndex, sourceOwner)", helper);
        Assert.Equal(1, SourceContract.CountOccurrences(helper, "new NativeSceneCapture()"));
        Assert.DoesNotContain("new NativeSceneInput(", helper, StringComparison.Ordinal);
        SourceContract.AssertOrder(helper, "image = await capture.CaptureAsync(acquire, request, token)",
            "await capture.DisposeAsync()", "ExceptionDispatchInfo.Capture(failure).Throw()");
    }

    /// <summary>
    ///     Both captures acquire and capture only through the helper; neither constructs an input or a capture owner itself.
    ///     The pins read the code lines only (whole-line comments removed), so a capture that calls the factory still fails
    ///     while a doc comment may name it, as the classic capture's remarks do since f6fa349a7. ⛔ Read whole, the text
    ///     failed the factory pin on that cref with no call to the factory (package review PC-7).
    /// </summary>
    /// <param name="fileName">The capture's source file.</param>
    [Theory]
    [InlineData("ShadowkeyNativeCapture.cs")]
    [InlineData("ClassicWorldNativeCapture.cs")]
    public void Captures_RouteThroughTheHelper(string fileName)
    {
        var source = CodeLines(SourceContract.ReadAppSource(fileName));
        Assert.Contains("NativeOffscreenCapture.AdoptInSourceCoordinatesAsync(", source, StringComparison.Ordinal);
        Assert.Contains("NativeOffscreenCapture.CaptureAsync(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("new NativeSceneInput(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("NativeSceneInput.CreateInSourceCoordinates(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("new NativeSceneCapture()", source, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The classic capture composes as the presenter does: the plan with the presenter's exclusions and ceiling, each
    ///     loaded model's layer sets (with the sets turned off), then its point sampling when faithful, then its source
    ///     forms lowered once, one placement per loaded model with the
    ///     presenter's identity, the composer over the document's units with no basis and the entry id, then the
    ///     composition map; and it acquires the composed document with no lease.
    /// </summary>
    [Fact]
    public void ClassicCapture_ComposesAsThePresenterComposes()
    {
        var source = SourceContract.ReadAppSource("ClassicWorldNativeCapture.cs");
        SourceContract.AssertOrderIgnoringWhitespace(source,
            "WorldSceneCompositionPlan.Create(document, ExcludedStates, ClassicWorldNativeCaptureOptions.MaximumPlacements, token)",
            "content.LoadModelAsync(plan.ModelKeys[model], token)",
            "WorldSceneLayerLowering.Lower(loaded, plan.ModelKeys[model], hidden, token)",
            "WorldSceneTextureFiltering.PointSample(lowering.Document, token)",
            "WorldSceneSourceLowering.Lower(shown, plan.ModelKeys[model], token)",
            "models[model] = source.Document",
            "string.Create(CultureInfo.InvariantCulture, $\"{instance.Id:X16}#{placement}\")",
            "new ModelScenePlacement(identity, model, instance.Transform)",
            "ModelSceneComposer.Compose(name, placements, document.Units, null, entry.Id, token)",
            "WorldSceneCompositionMap.Create(composition, elementIds, selectable, token)");
        SourceContract.AssertContainsIgnoringWhitespace(
            "WorldElementStates.Disabled | WorldElementStates.Helper | WorldElementStates.LodStandIn", source);
        SourceContract.AssertContainsIgnoringWhitespace(
            "NativeOffscreenCapture.AdoptInSourceCoordinatesAsync(composed, null)", source);
        SourceContract.AssertContainsIgnoringWhitespace("IgnoreOutputAlpha = true", source);
        // The appearance carries the document's screen background (a Redguard world's sky), as the presenter's does:
        // without it a capture of a world with a sky is not the frame Explore > Maps shows (found 2026-10-20, when the
        // cycle 25 capture gate matched a sky-less Redguard START exactly). Since c837ea76e CreateAppearance builds it for
        // the capture and the catalog thumbnails, and the capture hands it the presentation's document.
        SourceContract.AssertContainsIgnoringWhitespace("CreateAppearance(presentation.Document, camera)", source);
        SourceContract.AssertContainsIgnoringWhitespace(".WithScreenBackground(document.ScreenBackground)", source);
        SourceContract.AssertContainsIgnoringWhitespace("writer.WriteStartObject(\"screenBackground\")", source);
    }

    /// <summary>
    ///     The receipt describes a Daggerfall exterior's sky as it describes a Redguard world's: the screen background's
    ///     source, frames and clock as for every source, then the renderer's summary (the moment, the set and time step,
    ///     the view, what is not drawn), inside the screenBackground object. ⛔ Before the sky landed an exterior receipt
    ///     held no screen background at all, and a description written outside the object would not be the background's.
    /// </summary>
    [Fact]
    public void ClassicCapture_ReceiptDescribesTheDaggerfallSky()
    {
        var source = SourceContract.ReadAppSource("ClassicWorldNativeCapture.cs");
        SourceContract.AssertOrderIgnoringWhitespace(source,
            "writer.WriteStartObject(\"screenBackground\")",
            "if (screenBackground is RedguardSkyBackground sky)",
            "else if (screenBackground is DaggerfallSkyBackground daggerfall)",
            "writer.WriteString(\"description\", daggerfall.Renderer.Summary());",
            "writer.WriteEndObject();");
    }

    /// <summary>
    ///     The receipt describes a Battlespire line's environment (its sky sheet, water plane and under-water state) as it
    ///     describes the skies: whether the clock moves it and the renderer's summary (what is drawn, from which files, what
    ///     is not), inside the screenBackground object, after the Daggerfall branch; the file imports the namespace the
    ///     branch's type lives in. ⛔ Without the branch a Battlespire receipt names the source alone, so a capture of a sky
    ///     line could not be told from one whose files did not read (which keeps the solid clear and names that source).
    /// </summary>
    [Fact]
    public void ClassicCapture_ReceiptDescribesTheBattlespireEnvironment()
    {
        var source = SourceContract.ReadAppSource("ClassicWorldNativeCapture.cs");
        SourceContract.AssertContainsIgnoringWhitespace("using BethesdaMultitool.Core.Worlds.Battlespire;", source);
        SourceContract.AssertOrderIgnoringWhitespace(source,
            "writer.WriteStartObject(\"screenBackground\")",
            "else if (screenBackground is DaggerfallSkyBackground daggerfall)",
            "else if (screenBackground is BattlespireEnvironmentBackground battlespire)",
            "writer.WriteBoolean(\"isAnimated\", battlespire.Renderer.IsAnimated);",
            "writer.WriteString(\"description\", battlespire.Renderer.Summary());",
            "writer.WriteEndObject();");
    }

    /// <summary>
    ///     The receipt describes an Arena exterior's background as it describes the Redguard and Daggerfall skies: the
    ///     renderer's summary (the moment, the strip window, the sky objects, what is not drawn) inside the screenBackground
    ///     object, after the Daggerfall branch; and the file imports the Arena worlds namespace, without which the Windows
    ///     build does not compile (review R-2: <c>App/**</c> compiles only in the -Full build, so this text check is the
    ///     default suite's one sight of it). ⛔ A description written outside the object would not be the background's, and
    ///     a missing using passes every build the default suite runs.
    /// </summary>
    [Fact]
    public void ClassicCapture_ReceiptDescribesTheArenaSky()
    {
        var source = SourceContract.ReadAppSource("ClassicWorldNativeCapture.cs");
        SourceContract.AssertContainsIgnoringWhitespace("using BethesdaMultitool.Core.Worlds.Arena;", source);
        SourceContract.AssertOrderIgnoringWhitespace(source,
            "writer.WriteStartObject(\"screenBackground\")",
            "if (screenBackground is RedguardSkyBackground sky)",
            "else if (screenBackground is DaggerfallSkyBackground daggerfall)",
            "else if (screenBackground is ArenaSkyBackground arena)",
            "writer.WriteString(\"description\", arena.Renderer.Summary());",
            "writer.WriteEndObject();");
    }

    /// <summary>The source without its whole-line comments (<c>//</c> and <c>///</c>): the code a pin is about.</summary>
    /// <param name="source">The source text, LF line endings (<see cref="SourceContract.ReadAppSource" />).</param>
    /// <returns>The other lines, joined with LF.</returns>
    private static string CodeLines(string source)
    {
        return string.Join('\n', source.Split('\n')
            .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }
}
