using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the Fog switch of Explore &gt; Maps for a Stormhold or Dawnstar scene (D9 ruling 5): a code-built toggle
///     switch under the Game's frame switch, on by default, with its automation id, its accessible name and help text
///     from two resource keys and its tooltip, shown exactly when the Game's frame switch is; and the pane's side of it:
///     the default, the read-back, and the two layer set calls that show one copy of the scene and hide the other; and
///     the capture's receipt writer of the fade.
/// </summary>
/// <remarks>
///     A source contract because the control and the pane are WinUI-bound (<c>App/**</c> is excluded from the portable
///     target) and the XAML accessibility ratchet scans only XAML files; the portable halves (the layer sets, the
///     capture's <c>--no-fog</c>, the receipt) are tested for real in <c>ClassicWorldNativeCaptureCommandTests</c> and
///     <c>ClassicCaptureReceiptTests</c>. The Game's frame switch keeps its own pins in
///     <c>NativeOffscreenCaptureSourceContractTests</c>; this file adds none there.
/// </remarks>
public sealed class TravelsFogSwitchSourceContractTests
{
    /// <summary>The call that shows the chosen copy, as the pane writes it.</summary>
    private const string ShownCall = "presenter.SetLayerSetVisibleAsync(TravelsSceneFog.ShownSet(fogged), true)";

    /// <summary>The call that hides the other copy, as the pane writes it.</summary>
    private const string HiddenCall = "presenter.SetLayerSetVisibleAsync(TravelsSceneFog.HiddenSet(fogged), false)";

    /// <summary>
    ///     The choice builds the Fog check on, hooks and unhooks it, places it in the "Camera and display" group with the
    ///     Game's frame and Game lens checks, takes that group out of the tree while Original Art covers the 3D view
    ///     (<c>SetCovered</c>, <c>ShowGroups</c>), fills its texts from <c>ClassicMapFog_Toggle</c> and
    ///     <c>ClassicMapFog_Help</c> and reports a user's change alone. Controls that must fail: the check never hidden
    ///     under Original Art (the covered branch missing); a wrong resource key; a change reported while the state is set
    ///     in code.
    /// </summary>
    [Fact]
    public void FogSwitch_IsBuiltLabeledAndWired()
    {
        var choice = CodeLines(SourceContract.ReadAppSource("ClassicTravelsViewChoice.cs"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "AutomationProperties.SetAutomationId(_fog, \"Explore.Maps.View.Fog\");", choice);
        SourceContract.AssertContainsIgnoringWhitespace("_fog.Unchecked -= FogToggled;", choice);
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "internal ClassicTravelsViewChoice(", "\n    }\n"),
            "_fog = PanelRow.Check(Strings.Get(\"ClassicMapFog_Toggle\"), true);", "_fog.Checked += FogToggled;",
            "_fog.Unchecked += FogToggled;");
        SourceContract.AssertOrderIgnoringWhitespace(choice, "_fog.Checked -= FogToggled;", "_fog.Unchecked -= FogToggled;");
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
            "var fog = Strings.Get(\"ClassicMapFog_Toggle\");", "SetCheckText(_fog, fog);",
            "AutomationProperties.SetName(_fog, fog);", "var fogHelp = Strings.Get(\"ClassicMapFog_Help\");",
            "AutomationProperties.SetHelpText(_fog, fogHelp);", "ToolTipService.SetToolTip(_fog, fogHelp);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "private void FogToggled(", "\n    }\n"),
            "if (_updating || _disposed)", "return;", "_fogChosen?.Invoke(_fog.IsChecked == true);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "internal void SetFogged(bool fogged)", "\n    }\n"),
            "_updating = true;", "_fog.IsChecked = fogged;", "_updating = false;");
    }

    /// <summary>
    ///     The pane opens the fog on (<c>FogsByDefault</c>), hands the choice its callback, reads the presenter's state back
    ///     into the switch, applies the switch to a new presenter and to the sets a later source hides, and flips the fog
    ///     with both layer set calls started before either is awaited. Controls that must fail: the fog default off; the
    ///     second call awaited before the first returns (an "await" between the two calls); the presenter factory without
    ///     <c>WithFog(</c> (a fog turned off would come back on with a new presenter); the Open path handing the
    ///     adapter's sets unchanged (a later source would show the fog while the switch says off).
    /// </summary>
    [Fact]
    public void FogSwitch_FlipsBothCopiesAndKeepsTheChoice()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertContainsIgnoringWhitespace("using BethesdaMultitool.Core.Modeling.Scene.Travels;", pane);
        SourceContract.AssertContainsIgnoringWhitespace("private const bool FogsByDefault = true;", pane);
        SourceContract.AssertContainsIgnoringWhitespace("private bool _fogged = FogsByDefault;", pane);
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private StackPanel TravelsSettings()", "\n    }\n"),
            "_viewChoice = new ClassicTravelsViewChoice(_framed, FrameChosen);",
            "_viewChoice.SetFogChosen(FogChosen);",
            "if (_host?.Scene is NativeWorldScenePresenter native)",
            "_fogged = !native.HiddenLayerSets.Contains(TravelsSceneFog.FadedSet);",
            "_viewChoice?.SetFogged(_fogged);",
            "UpdateTravelsSettings();");
        var open = SourceContract.Extract(pane, "private void Open(ClassicWorldSource source)", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace("WithFog(new NativeWorldScenePresenter(", open);
        SourceContract.AssertContainsIgnoringWhitespace(
            "_ = HideLayerSetsAsync(presenter, TravelsSceneFog.HiddenSets(source.HiddenLayerSets, _fogged));", open);
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private NativeWorldScenePresenter WithFog(", "\n    }\n"),
            "if (!_fogged)", "_ = ApplyFogAsync(presenter, false);", "return presenter;");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void FogChosen(bool fogged)", "\n    }\n"),
            "_fogged = fogged;", "if (_host?.Scene is NativeWorldScenePresenter native)",
            "_ = ApplyFogAsync(native, fogged);");
        var apply = SourceContract.Extract(pane, "private static async Task ApplyFogAsync(", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(apply, ShownCall, HiddenCall, "await Task.WhenAll(shown, hidden);");
        var between = SourceContract.Extract(apply, ShownCall, HiddenCall);
        Assert.DoesNotContain("await", between, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The capture's receipt writer records the request's fade (D9): the request is written with the selection's
    ///     answer, <c>ClassicWorldNativeCaptureSelection.DistanceFade(input.Options, source)</c> (then the Game lens's
    ///     strength, T95), and <c>WriteRequest</c> writes <c>distanceFade</c> after the framing members. Controls that
    ///     must fail: a writer that passes a literal instead of the selection's answer, or one that drops the member
    ///     (the comparer would then refuse every v4 receipt as malformed, seen only at the first real capture).
    /// </summary>
    [Fact]
    public void CaptureReceipt_WritesTheRequestsFade()
    {
        var capture = CodeLines(SourceContract.ReadAppSource("ClassicWorldNativeCapture.cs"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "WriteRequest(writer, input.Request, " +
            "ClassicWorldNativeCaptureSelection.DistanceFade(input.Options, source), input.Options.GameLens);",
            capture);
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(capture, "private static void WriteRequest(", "\n    }\n"),
            "writer.WriteNull(\"preferredAspectRatio\");", "writer.WriteString(\"distanceFade\", distanceFade);",
            "writer.WriteBoolean(\"ignoreOutputAlpha\", request.IgnoreOutputAlpha);");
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
