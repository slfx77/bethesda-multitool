using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the Game lens switch of Explore &gt; Maps for a Stormhold or Dawnstar scene (2026-11-20, the owner's goal:
///     "standing at an exact spot the game puts you, it will look close to a scaled shot of the original"): a code-built
///     check box in the "Camera and display" group with the Game's frame and Fog checks, off by default, with its
///     automation id, its accessible name and help text from two resource keys and its tooltip, shown exactly when the
///     Fog check is; and the pane's side: the source opened with the game's depth scale while the check is on, and a
///     change reopening the install with the shown entry requested again in 3D.
/// </summary>
/// <remarks>
///     A source contract because the control and the pane are WinUI-bound (<c>App/**</c> is excluded from the portable
///     target) and the XAML accessibility ratchet scans only XAML files. The portable half is tested for real: the
///     source's floor and ceiling rule (<c>TravelsGameLensLayerSetsTests</c>), the lens scene path
///     (<c>TravelsGameLensSceneTests</c>) and the CLI's <c>--game-lens</c> checks
///     (<c>ClassicWorldNativeCaptureGameLensTests</c>).
/// </remarks>
public sealed class TravelsLensSwitchSourceContractTests
{
    /// <summary>
    ///     The choice builds the Game lens check off, hooks and unhooks it, places it in the "Camera and display" group,
    ///     takes that group out of the tree while Original Art covers the 3D view (<c>SetCovered</c>, which the pane calls
    ///     on every settled cover change), fills its texts from <c>ClassicMapLens_Toggle</c> and
    ///     <c>ClassicMapLens_Help</c> and reports a user's change alone. Controls that must fail: the check never hidden
    ///     under Original Art (a lens reopen there would drop the cover); an unchanged cover report regrouping the panel
    ///     (it would unload the game screen and could move focus); a wrong resource key; a change reported while the
    ///     state is set in code.
    /// </summary>
    [Fact]
    public void LensSwitch_IsBuiltLabeledAndWired()
    {
        var choice = CodeLines(SourceContract.ReadAppSource("ClassicTravelsViewChoice.cs"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "AutomationProperties.SetAutomationId(_lens, \"Explore.Maps.View.Lens\");", choice);
        SourceContract.AssertOrderIgnoringWhitespace(choice, "_lens.Checked -= LensToggled;",
            "_lens.Unchecked -= LensToggled;");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "internal ClassicTravelsViewChoice(", "\n    }\n"),
            "_lens = PanelRow.Check(Strings.Get(\"ClassicMapLens_Toggle\"), false);", "_lens.Checked += LensToggled;",
            "_lens.Unchecked += LensToggled;");
        SourceContract.AssertContainsIgnoringWhitespace(
            "_camera = new PanelSection(_composedIn, _frame, _lens, _fog);", choice);
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "internal void SetCovered(bool covered)", "\n    }\n"),
            "if (_covered == covered)", "return;", "_covered = covered;", "ShowGroups();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "private void ShowGroups()", "\n    }\n"),
            "if (_covered)", "_groups.Children.Add(_keys);", "return;", "_groups.Children.Add(_camera);");
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void UpdateTravelsSettings()", "\n    }\n"),
            "var covered = OriginalArtShown;", "_viewChoice?.SetCovered(covered);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void HostCoverModeChanged(", "\n    }\n"),
            "_cover.CoverChanged(host.IsSceneCoverShown, host.CurrentEntry?.Id, _closingSource)",
            "UpdateTravelsSettings();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "private void RefreshTexts()", "\n    }\n"),
            "var lens = Strings.Get(\"ClassicMapLens_Toggle\");", "SetCheckText(_lens, lens);",
            "AutomationProperties.SetName(_lens, lens);", "var lensHelp = Strings.Get(\"ClassicMapLens_Help\");",
            "AutomationProperties.SetHelpText(_lens, lensHelp);", "ToolTipService.SetToolTip(_lens, lensHelp);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "private void LensToggled(", "\n    }\n"),
            "if (_updating || _disposed)", "return;", "_lensChosen?.Invoke(_lens.IsChecked == true);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "internal void SetLens(bool lens)", "\n    }\n"),
            "_updating = true;", "_lens.IsChecked = lens;", "_updating = false;");
    }

    /// <summary>
    ///     The pane keeps the session, opens a source with the scale while the switch is on (before any scene loads),
    ///     hands the choice its callback and state, and on a toggle closes the source, attaches the same session again
    ///     and requests the shown entry in 3D. Controls that must fail: the scale set after the source's first scene (a
    ///     call outside <c>Attach</c>); a reopen that attaches before the close completes; the entry not requested again
    ///     (the view would fall back to the catalog's first entry).
    /// </summary>
    [Fact]
    public void LensSwitch_ReopensTheInstallWithTheScale()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertContainsIgnoringWhitespace("private bool _gameLens;", pane);
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "internal void Attach(AssetBrowseSession session)", "\n    }\n"),
            "_session = session;", "_source = ClassicWorldAdapters.TryOpen(", "if (_gameLens)",
            "_ = _source?.TrySetTravelsGameLens(1.0);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private StackPanel TravelsSettings()", "\n    }\n"),
            "_viewChoice.SetLensChosen(LensChosen);", "_viewChoice?.SetLens(_gameLens);", "UpdateTravelsSettings();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void LensChosen(bool lens)", "\n    }\n"),
            "_gameLens = lens;", "_ = ReopenForLensAsync(carry);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private async Task ReopenForLensAsync(TravelsLensCarry? carry)", "\n    }\n"),
            "var entryId = carry?.EntryId ?? _host?.CurrentEntry?.Id;", "var closing = CloseSourceAsync();", "await closing;", "Attach(session);",
            "_pending = new PendingEntry(entryId, WorldViewerMode.Scene3D, Explicit: true)", "SetShown(_shown);");
    }

    /// <summary>The focus observer lives until the reopened source and its requested scene have finished.</summary>
    [Fact]
    public void LensFocus_ObservesTheAttachedSettingsAndTheRequestedScene()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private async Task ReopenForLensAsync(", "\n    }\n"),
            "using var focus = _viewChoice?.ObserveLensFocus(_travelsSettings, _host?.Scene?.SettingsPanel);",
            "var closing = CloseSourceAsync();", "focus?.CaptureFallback();", "await closing;", "Attach(session);",
            "_pending = new PendingEntry(entryId, WorldViewerMode.Scene3D, Explicit: true)",
            "{ LensFocus = _shown ? focus : null };", "SetShown(_shown);",
            "if (focus?.Opening is { } opening) { await opening;",
            "if (focus.Selection is { } selection) { await selection; } }");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void Open(ClassicWorldSource source)", "\n    }\n"),
            "if (_pending?.LensFocus is { } focus) { focus.Opening = OpenSourceAsync(host, source); }",
            "else { _ = OpenSourceAsync(host, source); }");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void ApplyPendingEntry()", "\n    }\n"),
            "if (pending.LensFocus is { } focus) { var source = _source;",
            "focus.Selection = SelectAsync(host, pending.EntryId, pending.Mode, () => focus.RestoreAsync(() =>",
            "ReferenceEquals(source, _source)", "string.Equals(host.CurrentEntry?.Id, pending.EntryId,",
            "else { _ = SelectAsync(host, pending.EntryId, pending.Mode); }");
        SourceContract.AssertContainsIgnoringWhitespace("if (shown && onShown is not null) { await onShown(); }",
            SourceContract.Extract(pane, "private async Task SelectAsync(", "\n    }\n"));
    }

    /// <summary>WinUI passes focus and input to the portable rule and retries once after layout.</summary>
    [Fact]
    public void LensFocus_ConnectsWinUiFocusToThePortableRule()
    {
        var choice = CodeLines(SourceContract.ReadAppSource("ClassicTravelsViewChoice.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "internal LensFocusRequest? ObserveLensFocus(", "\n    }\n"),
            "FocusManager.GetFocusedElement(root.XamlRoot) as UIElement",
            "FocusReturnRule.TryBegin<UIElement>(focused, _lens, consumerSettings, sceneSettings,",
            "VisualTreeHelper.GetParent(element) as UIElement", "new LensFocusRequest(_lens, root, rule)");

        var request = SourceContract.Extract(choice,
            "internal sealed class LensFocusRequest : IDisposable", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(request, "internal LensFocusRequest(", "\n        }"),
            "_keyDown = (_, _) => _interrupted = true;",
            "_pointerPressed = (_, _) => _interrupted = true;",
            "_root.AddHandler(UIElement.PreviewKeyDownEvent, _keyDown, true);",
            "_root.AddHandler(UIElement.PointerPressedEvent, _pointerPressed, true);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(request, "internal void CaptureFallback()", "\n        }"),
            "_rule.CaptureFallback(FocusManager.GetFocusedElement(_root.XamlRoot),",
            "() => FocusManager.FindFirstFocusableElement(_root)");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(request, "internal async Task RestoreAsync(", "\n        }"),
            "DispatcherQueuePriority.Low", "await layout.Task;", "if (MayRestore(isCurrent))", "_ = TryFocus();");
        SourceContract.AssertContainsIgnoringWhitespace(
            "_rule.MayRestore(FocusManager.GetFocusedElement(xamlRoot), _disposed, _interrupted, isCurrent())",
            SourceContract.Extract(request, "private bool MayRestore(", "\n        }"));
        SourceContract.AssertContainsIgnoringWhitespace("_target.Focus(FocusState.Programmatic)",
            SourceContract.Extract(request, "private bool TryFocus()", "\n        }"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(request, "public void Dispose()", "\n        }"),
            "_root.RemoveHandler(UIElement.PreviewKeyDownEvent, _keyDown);",
            "_root.RemoveHandler(UIElement.PointerPressedEvent, _pointerPressed);");
    }

    /// <summary>
    ///     While the lens is on, the Fog and Game's frame switches are on and locked (the scale draws through the fog's
    ///     faded copy only, as <c>render classic-world</c> refuses <c>--game-lens</c> with <c>--no-fog</c>, and its
    ///     background is the game's 176 x 156 view). No source hides the floor and ceiling under the lens any more (design
    ///     d20 3.7: they are lens doors; the rule is tested for real in <c>TravelsGameLensLayerSetsTests</c>), so a source
    ///     opened on a presenter an earlier lens source left has nothing to show again, and the pane turns only its own
    ///     default-off sets off. Controls that must fail: the lens turned on with the fog left off; the switches left
    ///     enabled under the lens; a pane that still turns the floor and ceiling back on (the retired branch); the user's
    ///     own Fog and frame choices not recorded when the lens turns on, or not restored when it turns off (this app's
    ///     reading of the owner's "just a toggle", 2026-11-30).
    /// </summary>
    [Fact]
    public void LensSwitch_LocksFogAndFrame()
    {
        var choice = CodeLines(SourceContract.ReadAppSource("ClassicTravelsViewChoice.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(choice, "internal void SetLens(bool lens)", "\n    }\n"),
            "_lens.IsChecked = lens;", "_fog.IsEnabled = !lens;", "_frame.IsEnabled = !lens;");
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void LensChosen(bool lens)", "\n    }\n"),
            "_gameLens = lens;", "if (lens)", "_fogBeforeLens = _fogged;", "_frameBeforeLens = _framed;",
            "if (!_fogged)", "FogChosen(true);", "if (!_framed)", "FrameChosen(true);", "else",
            "if (_fogBeforeLens is { } fogged && fogged != _fogged)", "FogChosen(fogged);",
            "if (_frameBeforeLens is { } framed && framed != _framed)", "FrameChosen(framed);",
            "_fogBeforeLens = null;", "_frameBeforeLens = null;", "_viewChoice?.SetFogged(_fogged);",
            "_viewChoice?.SetFramed(_framed);", "_viewChoice?.SetLens(lens);", "_ = ReopenForLensAsync(carry);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void Open(ClassicWorldSource source)", "\n    }\n"),
            "_ = HideLayerSetsAsync(presenter, TravelsSceneFog.HiddenSets(source.HiddenLayerSets, _fogged));",
            "if (_pending?.LensFocus is { } focus)");
        Assert.Equal(0, SourceContract.CountOccurrences(pane, "ShowLayerSetsAsync"));
        Assert.Equal(0, SourceContract.CountOccurrences(pane, "ReplacedLayerSets"));
        Assert.Equal(0, SourceContract.CountOccurrences(pane, "SetLayerSetVisibleAsync(setId, true)"));
    }

    /// <summary>
    ///     The Faithful walk follows the lens: the pane hands the source's lens switch to the walk view's Begin, and the
    ///     view makes a new walk under that rule when the walk it holds has another, so the poses the walk hands back to
    ///     the 3D camera are level and unturned under the lens (tested for real in <c>TravelsFaithfulWalkTests</c> and
    ///     <c>TravelsScreenWorldWalkTests</c>). Controls that must fail: the lens left out of the Begin call; a walk made
    ///     without the lens (the constructor's lens is optional, so dropping it still compiles); the view's own guard
    ///     against a walk of another rule removed (a defensive guard: every lens switch already clears the walk and
    ///     raises the source generation).
    /// </summary>
    [Fact]
    public void FaithfulWalk_PosesByTheLensRule()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "view.Begin(source.Profile.Game, source.InstallRoot, source.CurrentGeneration, _gameLens, sceneMapId, " +
            "eye, forward);",
            SourceContract.Extract(pane, "private void BeginWalk(", "\n    }\n"));
        var view = CodeLines(SourceContract.ReadAppSource("ClassicFaithfulWalkView.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(view, "internal void Begin(", "\n    }\n"),
            "_walk.Generation != generation || _walk.GameLens != gameLens)", "Clear();",
            "_walk = new TravelsFaithfulWalk(game, root, generation, gameLens);");
    }

    /// <summary>
    ///     The source's code lines (comment lines dropped, so a commented-out line cannot satisfy a contract), with line
    ///     endings made LF so the extracts' "\n    }\n" ends match either checkout.
    /// </summary>
    private static string CodeLines(string source)
    {
        return string.Join('\n', source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }
}
