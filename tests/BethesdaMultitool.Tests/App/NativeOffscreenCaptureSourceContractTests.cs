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
        // The routed overload (palette light Stage A, then the display blends): the presenter options' long factory with
        // the application's draw route and the presenter's display-blend declaration, so the classic capture draws as
        // Explore > Maps' presenter draws; with no declaration it holds the values the four-argument overload gave.
        SourceContract.AssertContainsIgnoringWhitespace(
            "NativeSceneInput.CreateInSourceCoordinates(scene, drawRouteFactory, scene.DefaultSceneIndex, " +
            "NativeSceneColorDomain.LinearLightSrgb, sourceOwner, null, NativeSceneDepthFormat.D32Float, null, " +
            "displayBlends)", helper);
        // The type remark's cref, read whole (a doc line): it names the overload with the Shared pin's fifth parameter.
        Assert.Contains("NativeSceneInput.CreateInSourceCoordinates(ModelDocument, int, IAsyncDisposable, " +
                        "NativeSceneDepthFormat, NativeSceneDisplayBlends)", helper, StringComparison.Ordinal);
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
    ///     forms lowered once and its palette light streams restored after that lowering, as the composer's Stage A call
    ///     restores them, one placement per loaded model with the presenter's identity through the shared placement-name
    ///     contract, the composer over the document's units with no basis and the entry id, then the composition map; and
    ///     it acquires the composed document with no lease, through the palette light route over the source's registry.
    ///     ⛔ Near miss: <c>models[model] = source.Document</c> (the pre-Stage A line) drops the row streams a Redguard
    ///     terrain's programs read, and the route then refuses the document.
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
            "models[model] = WorldScenePaletteLightStreams.Restore(source, token)",
            "WorldScenePlacementName.Format(instance.Id, placement)",
            "new ModelScenePlacement(identity, model, instance.Transform)",
            "ModelSceneComposer.Compose(name, placements, document.Units, null, entry.Id, token)",
            "WorldSceneCompositionMap.Create(composition, elementIds, selectable, token)");
        SourceContract.AssertContainsIgnoringWhitespace(
            "WorldElementStates.Disabled | WorldElementStates.Helper | WorldElementStates.LodStandIn", source);
        Assert.DoesNotContain("models[model] = source.Document", source, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(source,
            "var blends = ClassicWorldDisplayBlends.Create(composed);",
            "ClassicWorldDrawRoutes.ForDocument(composed, source.PaletteLights.Resolve, " +
            "presentation.Document.PaletteLightLens)",
            "NativeOffscreenCapture.AdoptInSourceCoordinatesAsync(composed, null, routes, blends)");
        SourceContract.AssertContainsIgnoringWhitespace("IgnoreOutputAlpha = true", source);
        // The appearance carries the document's screen background (a Redguard world's sky), as the presenter's does:
        // without it a capture of a world with a sky is not the frame Explore > Maps shows (found 2026-10-20, when the
        // cycle 25 capture gate matched a sky-less Redguard START exactly). Since c837ea76e CreateAppearance builds it for
        // the capture and the catalog thumbnails, and the capture hands it the presentation's document.
        SourceContract.AssertContainsIgnoringWhitespace(
            "CreateAppearance(presentation.Document, camera, ShadowkeyDisplayBlends.FrameClear(composed))", source);
        SourceContract.AssertContainsIgnoringWhitespace(".WithScreenBackground(document.ScreenBackground)", source);
        SourceContract.AssertContainsIgnoringWhitespace("writer.WriteStartObject(\"screenBackground\")", source);
    }

    /// <summary>
    ///     The capture declares what Explore &gt; Maps' presenter declares over the same composed document: the display-blend
    ///     declaration of ClassicWorldDisplayBlends.Create, handed to the routed adoption and its digest to the request, and
    ///     a Shadowkey zone's black clear from ShadowkeyDisplayBlends.FrameClear as the appearance's clear (the presenter's
    ///     0.04 gray otherwise); the request carries the digest, and the receipt writes it after the background alpha.
    ///     Controls that must fail: a capture that declares nothing (Shared then mixes the effects in linear light and the
    ///     receipt names no declaration), a declaration made before the composed document exists, and a clear that stays the
    ///     presenter's 0.04 gray. The behavior of both factories is tested in Core (ShadowkeyDisplayBlendsTests).
    /// </summary>
    [Fact]
    public void ClassicCapture_DeclaresThePresentersDisplayBlendsAndClear()
    {
        var capture = CodeLines(SourceContract.ReadAppSource("ClassicWorldNativeCapture.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(capture,
            "var composed = composition.Map.Document;",
            "var blends = ClassicWorldDisplayBlends.Create(composed);",
            "ShadowkeyDisplayBlends.FrameClear(composed)",
            "blends?.Digest",
            "NativeOffscreenCapture.AdoptInSourceCoordinatesAsync(composed, null, routes, blends)");
        SourceContract.AssertContainsIgnoringWhitespace("DisplayBlendsDigest = displayBlendsDigest", capture);
        SourceContract.AssertContainsIgnoringWhitespace("background ?? Background", capture);
        SourceContract.AssertOrderIgnoringWhitespace(capture,
            "writer.WriteNumber(\"backgroundAlpha\", request.BackgroundAlpha);",
            "writer.WriteString(\"displayBlendsDigest\", displayBlends);");
    }

    /// <summary>
    ///     The receipt writes the Game lens's strength as request.gameLens after the display-blend digest, only when it
    ///     is above 0, from the validated options the capture drew with (the gate replays it as --game-lens; T95).
    ///     Controls that must fail: a receipt that never writes it (a lens capture compares equal to one without the
    ///     lens), one that writes it at 0 (every capture of every game would carry a member the reader refuses), and a
    ///     strength taken from anywhere but the options. The member's reading is tested in Core
    ///     (ClassicCaptureReceiptTests).
    /// </summary>
    [Fact]
    public void ClassicCapture_WritesTheGameLensStrength()
    {
        var capture = CodeLines(SourceContract.ReadAppSource("ClassicWorldNativeCapture.cs"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "ClassicWorldNativeCaptureSelection.DistanceFade(input.Options, source), input.Options.GameLens);",
            capture);
        SourceContract.AssertOrderIgnoringWhitespace(capture,
            "writer.WriteString(\"displayBlendsDigest\", displayBlends);",
            "if (gameLens > 0)",
            "writer.WriteNumber(\"gameLens\", gameLens);");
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

    /// <summary>
    ///     The receipt records what the palette light route draws, after the composed counts: the route's revision, the
    ///     programmed materials, each environment the composed document names with its digest and the state the capture's
    ///     eye selects, under the current receipt schema; and Explore &gt; Maps' presenter draws every source through the route factory over
    ///     the pane's one registry, which every source is opened over. ⛔ Near misses: a factory set only for lit sources
    ///     (the presenter is built once, from the first source, so a lit source shown second would fail pose admission), and
    ///     a receipt still at v1 (the comparer would read it as drawing no program).
    /// </summary>
    [Fact]
    public void ClassicCapture_ReceiptAndPaneDrawPaletteLightsThroughOneRegistry()
    {
        var capture = SourceContract.ReadAppSource("ClassicWorldNativeCapture.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "private const string Schema = ClassicCaptureReceipt.Schema;", capture);
        SourceContract.AssertOrderIgnoringWhitespace(capture,
            "writer.WriteString(\"schema\", Schema);",
            "WriteComposed(writer, input.Composition.Map.Document);",
            "WritePaletteLight(writer, input.Composition.Map.Document, source.PaletteLights,",
            "WriteCamera(writer, input.Camera, input.Options.Pose);");
        SourceContract.AssertOrderIgnoringWhitespace(capture,
            "writer.WriteStartObject(\"paletteLight\");",
            "writer.WriteString(\"programRevision\", ScenePaletteLightRoute.ProgramRevision);",
            "writer.WriteNumber(\"programmedMaterials\", programs.Length);",
            "writer.WriteStartArray(\"environments\");",
            "writer.WriteString(\"digest\", environment.Digest);",
            "writer.WriteString(\"state\", environment.States[environment.SelectState(eye)].Id);");
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        // Design d20 3.7: one scene-aware factory serves every source, each scene bringing its own lens control.
        SourceContract.AssertContainsIgnoringWhitespace(
            "SceneDrawRouteFactory = ClassicWorldDrawRoutes.ForScenes(paletteLights.Resolve)", pane);
        var routes = CodeLines(SourceContract.ReadAppSource("ClassicWorldDrawRoutes.cs"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "ScenePaletteLightRouteFactory.CreateForScenes(resolve)", routes);
        SourceContract.AssertContainsIgnoringWhitespace(
            "ScenePaletteLightRouteFactory.ForDocument(document, resolve, lens)", routes);
        SourceContract.AssertContainsIgnoringWhitespace(
            "ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, ++_generation, _paletteLights)", pane);
        Assert.Equal(1, SourceContract.CountOccurrences(pane, "ClassicPaletteLightRegistry _paletteLights = new()"));
        Assert.Equal(0, SourceContract.CountOccurrences(pane, "new ClassicPaletteLightRegistry("));
        Assert.Equal(1, SourceContract.CountOccurrences(pane, "SceneDrawRouteFactory ="));
        Assert.Equal(SourceContract.CountOccurrences(pane, "SceneDrawRouteFactory ="),
            SourceContract.CountOccurrences(pane, "DrawRouteFactory ="));
        Assert.Equal(0, SourceContract.CountOccurrences(pane, "ScenePaletteLightRouteFactory.Create("));
        Assert.DoesNotContain("if (source.OffersPaletteLights", pane, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The capture frames as Explore &gt; Maps frames by default: the request's fill flag decides the source aspect
    ///     before the camera, the camera's aspect is the framed rectangle's (never the output's own quotient) and reaches
    ///     the start camera, the thumbnail request takes the same default, the appearance carries the aspect, and the
    ///     receipt records it beside the framed <c>aspectRatio</c>, as a number or null; the command hands --fill-view to
    ///     the request; the pane creates its presenter with the switch's state, and its Settings and the switch read the
    ///     presenter's choice back; the choice takes the check's group out of the tree while Original Art covers the 3D view
    ///     (<c>SetCovered</c>), fills its texts from its two keys, has its automation id and is unhooked. Controls that
    ///     must fail: the capture's appearance without the framing; the camera at the output's aspect
    ///     (<c>width / (float)height</c>), or the framed aspect computed and not handed to the start camera; the fill
    ///     option parsed and never handed to the request; a pane presenter created with the constant instead of the
    ///     switch's state, or left at Shared's default (unframed); the check never hidden under Original Art, or the
    ///     covered branch inverted; a wrong resource key; the Settings without the read-back.
    /// </summary>
    [Fact]
    public void ClassicCapture_FramesAsTheViewDoes()
    {
        var capture = CodeLines(SourceContract.ReadAppSource("ClassicWorldNativeCapture.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(capture,
            "ClassicWorldNativeCaptureSelection.PreferredAspect(presentation.Document, options.FillsView)",
            "CreateCamera(presentation.Document, options.Width, options.Height, preferredAspect, options.Pose)",
            "CreateAppearance(presentation.Document, camera, ShadowkeyDisplayBlends.FrameClear(composed))");
        SourceContract.AssertOrderIgnoringWhitespace(capture,
            "ClassicWorldNativeCaptureSelection.PreferredAspect(document, false)",
            "CreateCamera(document, pixels, pixels, preferredAspect)");
        SourceContract.AssertOrderIgnoringWhitespace(capture,
            "var aspect = ClassicWorldNativeCaptureSelection.CameraAspect(width, height, preferredAspect);",
            "WorldSceneCameraPlan.CreateStartCamera(framed, up, motion, aspect);",
            "new ClassicWorldCamera(camera, up, front, motion, framing, preferredAspect)");
        Assert.DoesNotContain("width / (float)height", capture, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(".WithPreferredAspectRatio(camera.PreferredAspectRatio)", capture);
        SourceContract.AssertOrderIgnoringWhitespace(capture,
            "writer.WriteNumber(\"aspectRatio\", request.AspectRatio);",
            "writer.WriteNumber(\"preferredAspectRatio\", preferred);",
            "writer.WriteNull(\"preferredAspectRatio\");");
        var command = CodeLines(SourceContract.ReadSource("src", "BethesdaMultitool", "CLI", "Commands", "Render",
            "ClassicWorldNativeCaptureCommand.cs"));
        SourceContract.AssertContainsIgnoringWhitespace("command.Options.Add(fillView);", command);
        SourceContract.AssertContainsIgnoringWhitespace("FillsView = parsed.GetValue(fillView)", command);
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertContainsIgnoringWhitespace("private const bool FramesByDefault = true;", pane);
        SourceContract.AssertContainsIgnoringWhitespace("private bool _framed = FramesByDefault;", pane);
        SourceContract.AssertContainsIgnoringWhitespace(
            "new NativeWorldScenePresenter(graphics, PresenterOptions(source, _paletteLights, _framed))", pane);
        var options = SourceContract.Extract(pane,
            "private static NativeWorldScenePresenterOptions PresenterOptions(", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace("UsePreferredAspectRatio = framed,", options);
        var settings = SourceContract.Extract(pane, "private StackPanel TravelsSettings()", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(settings,
            "_viewChoice = new ClassicTravelsViewChoice(_framed, FrameChosen);",
            "if (_host?.Scene is NativeWorldScenePresenter native)",
            "_framed = native.UsePreferredAspectRatio;",
            "_viewChoice?.SetFramed(_framed);",
            "UpdateTravelsSettings();");
        SourceContract.AssertOrderIgnoringWhitespace(pane,
            "_ = native.SetUsePreferredAspectRatio(framed);",
            "_framed = native.UsePreferredAspectRatio;",
            "_viewChoice?.SetFramed(_framed);");
        var choice = CodeLines(SourceContract.ReadAppSource("ClassicTravelsViewChoice.cs"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "AutomationProperties.SetAutomationId(_frame, \"Explore.Maps.View.Frame\");", choice);
        SourceContract.AssertOrderIgnoringWhitespace(choice, "_frame.Checked += FrameToggled;",
            "_frame.Unchecked += FrameToggled;");
        SourceContract.AssertOrderIgnoringWhitespace(choice, "_frame.Checked -= FrameToggled;",
            "_frame.Unchecked -= FrameToggled;");
        SourceContract.AssertContainsIgnoringWhitespace(
            "_camera = new PanelSection(_composedIn, _frame, _lens, _fog);", choice);
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "internal void SetCovered(bool covered)", "\n    }\n"),
            "if (_covered == covered)", "return;", "_covered = covered;", "ShowGroups();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "private void ShowGroups()", "\n    }\n"),
            "if (_covered)", "_groups.Children.Add(_keys);", "return;", "_groups.Children.Add(_camera);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "private void RefreshTexts()", "\n    }\n"),
            "var frame = Strings.Get(\"ClassicMapFrame_Toggle\");", "SetCheckText(_frame, frame);",
            "AutomationProperties.SetName(_frame, frame);",
            "AutomationProperties.SetHelpText(_frame, Strings.Get(\"ClassicMapFrame_Help\"));");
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
