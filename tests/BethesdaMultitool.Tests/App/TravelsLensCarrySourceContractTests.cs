using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the pane's side of design d20 step C2 (the owner's direction of 2026-11-30: the Game lens is "just a toggle
///     for the normal 3D mode", and "your position would be kept in sync between these"): the Game lens switch carries
///     the 3D camera, its motion mode and the split view across the install's reopen; the return from Original Art
///     keeps the motion mode and, back where the walk began, the exact camera; a walk that opens another map's entry
///     shows the split view again.
/// </summary>
/// <remarks>
///     A source contract because the pane is WinUI-bound (<c>App/**</c> is excluded from the portable target). The
///     rules it calls are tested for real: <c>TravelsLensCarryTests</c> (wait, drop, apply, the landing and the exact
///     camera), <c>TravelsOriginalArtReturnTests</c> (the return plan) and <c>TravelsSceneSnapshotTests</c> (the
///     snapshot the landing reads, never opening the adapter).
/// </remarks>
public sealed class TravelsLensCarrySourceContractTests
{
    /// <summary>
    ///     The switch reads the carry before it changes Fog or frame (a fog change cancels the camera's binding at
    ///     once) and the reopen hands it over after the attach, with the switch's state then and the split view asked
    ///     again (a doorway hand-off's carry still waiting becomes the switch's: its <c>LeftEntryId</c> is cleared, or
    ///     the hand-off rule would wait on it for good); the close of any source forgets a carry; the carry holds the
    ///     closed source's generation, the switch's state, the camera and mode of a presenter ready on the entry, the
    ///     split view and the walk; each presenter
    ///     state, followed from the presenter's creation, decides it by the rules, with both generations and the
    ///     snapshot read through the classic source, applies the camera and the mode, and forgets it once applied or
    ///     dropped; another entry chosen gives the carry and the split view up, and 2D chosen the split view. Controls
    ///     that must fail: the carry read after the Fog change or the close; a carry never forgotten; the generations
    ///     left out of the decision; the mode never carried; a split view forced back after the user chose 2D.
    /// </summary>
    [Fact]
    public void LensSwitch_CarriesTheCameraModeAndSplitAcrossTheReopen()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void LensChosen(bool lens)", "\n    }\n"),
            "_gameLens = lens;", "var carry = _lensCarry is { } waiting && _source is { } open",
            "? waiting with { FromGeneration = open.CurrentGeneration, LeftEntryId = null }",
            ": CarryFor(_host?.CurrentEntry?.Id);",
            "if (lens)", "FogChosen(true);",
            "FrameChosen(true);", "_ = ReopenForLensAsync(carry);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private async Task ReopenForLensAsync(TravelsLensCarry? carry)", "\n    }\n"),
            "var entryId = _host?.CurrentEntry?.Id;", "await CloseSourceAsync();", "Attach(session);",
            "_lensCarry = carry is null ? null : carry with { LensOn = _gameLens };",
            "_resplitEntry = carry is { Split: true } ? carry.EntryId : null;", "SetShown(shown);");
        var close = SourceContract.Extract(pane, "internal Task CloseSourceAsync()", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace("_lensCarry = null;", close);
        SourceContract.AssertContainsIgnoringWhitespace("_originalArtEntry = null;", close);
        SourceContract.AssertContainsIgnoringWhitespace("_resplitEntry = null;", close);
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private TravelsLensCarry? CarryFor(string? entryId)", "\n    }\n"),
            "_host?.Scene is NativeWorldScenePresenter { IsReady: true } native",
            "string.Equals(native.Presentation?.Entry.Id, entryId, StringComparison.Ordinal)",
            "camera = native.CaptureCamera();", "mode = ModeOf(native);",
            "return new TravelsLensCarry(entryId, source.CurrentGeneration, _gameLens, camera, mode, " +
            "_host?.IsSplitView == true, _faithful, _lastState);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void ApplyLensCarry()", "\n    }\n"),
            "_ = source.TryGetTravelsSnapshot(entry.Id, out snapshot);",
            "var decision = TravelsLensCarryRules.Decide(carry, ready, entry?.Id, entry?.SourceGeneration ?? -1, " +
            "source.CurrentGeneration, snapshot, ready ? native.CaptureCamera() : null);",
            "if (decision.Verdict == TravelsCarryVerdict.Wait)", "return;", "_lensCarry = null;",
            "if (decision.Verdict == TravelsCarryVerdict.Drop)", "return;",
            "if (!carry.OriginalArt && decision.Camera is { } camera && !native.TryApplyCamera(camera))",
            "ApplyMode(native, carry.Mode);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void SceneStateChanged(", "\n    }\n"),
            "ApplyLensCarry();", "Resplit();", "ApplyWalkCamera(pose, false);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private NativeWorldScenePresenter WithFog(", "\n    }\n"),
            "FollowState(presenter);", "return presenter;");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void FollowState(NativeWorldScenePresenter native)", "\n    }\n"),
            "previous.StateChanged -= SceneStateChanged;", "native.StateChanged += SceneStateChanged;",
            "_coveredPresenter = native;");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void HostEntryChanged(", "\n    }\n"),
            "if (_pending is null && _host?.CurrentEntry?.Id is { } shown)",
            "!string.Equals(carry.EntryId, shown, StringComparison.Ordinal)", "_lensCarry = null;",
            "!string.Equals(split, shown, StringComparison.Ordinal)", "_resplitEntry = null;", "SyncFaithful();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void HostModeChanged(", "\n    }\n"),
            "if (_host is { Mode: WorldViewerMode.Map2D, IsSplitView: false })", "_resplitEntry = null;",
            "SyncFaithful();");
    }

    /// <summary>
    ///     Original Art records the 3D camera, its mode and the scene before the walk begins, and the walk's first
    ///     place; the return plans by <c>TravelsOriginalArtReturn.Plan</c>, puts the recorded camera back exactly (on
    ///     the walk's scene, ready, no walk pose left pending) with its mode, else carries the planned mode to the
    ///     walk's pose, and names Walk in the pane's code only where it asks it of a scene that can walk and where the
    ///     doorway trigger (design d20 D25) compares the camera's mode with it, never in a mode it sets. Controls that
    ///     must fail: the old forced <c>SetMode(CameraMotionMode.Walk)</c> (a third occurrence, and a set Walk); the
    ///     entry recorded after the walk began (its camera would be the walk's); the plan's mode dropped on the
    ///     walk-pose path.
    /// </summary>
    [Fact]
    public void OriginalArt_ReturnKeepsTheModeAndTheExactCamera()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        var chosen = SourceContract.Extract(pane, "private void ViewChosen(bool faithful)", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(chosen,
            "var camera = _host?.Scene?.CaptureCamera();",
            "new TravelsOriginalArtEntry(camera, ModeOf(_coveredPresenter), sceneMapId, null);",
            "BeginWalk(view, source, sceneMapId, camera?.Pose.Position, camera?.Pose.Forward ?? -Vector3.UnitZ);",
            "var plan = TravelsOriginalArtReturn.Plan(_originalArtEntry, _lastState, _walkSceneMap);",
            "_originalArtEntry = null;",
            "string.Equals(native.Presentation?.Entry.Id, TravelsWorldIds.Map(shownMap), StringComparison.Ordinal)",
            "native.TryApplyCamera(recorded)", "_pendingPose = null;", "_returnOnNextPose = false;",
            "_returnMode = null;",
            "ApplyMode(native, plan.Mode);", "return;",
            "_returnMode = plan.Mode;", "_returnOnNextPose = true;",
            "_ = SelectAsync(host, TravelsWorldIds.Map(state.MapId), WorldViewerMode.Scene3D);",
            "ApplyWalkCamera(pose, true);");
        Assert.Equal(2, SourceContract.CountOccurrences(pane, "CameraMotionMode.Walk"));
        Assert.Equal(0, SourceContract.CountOccurrences(pane, "SetMode(CameraMotionMode.Walk)"));
        SourceContract.AssertContainsIgnoringWhitespace("input.Mode == CameraMotionMode.Walk",
            SourceContract.Extract(pane, "private void CameraInputChanged(", "\n    }\n"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void WalkPresented(", "\n    }\n"),
            "_lastState = state;", "if (_faithful && _originalArtEntry is { Start: null } entry)",
            "_originalArtEntry = entry with { Start = state };");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void ApplyWalkCamera(CameraPose pose, bool returning)", "\n    }\n"),
            "_pendingReturn |= returning;", "if (!native.TryApplyCamera(camera) || !returning)",
            "_returnOnNextPose = false;", "var mode = _returnMode;", "_returnMode = null;", "ApplyMode(native, mode);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private static void ApplyMode(", "\n    }\n"),
            "(wanted == CameraMotionMode.Walk && !native.CanWalk)", "input.SetMode(wanted);");
    }

    /// <summary>
    ///     A walk that opens another map's entry while the split view is shown asks for it again on that entry, from
    ///     Original Art and from the return to 3D; the split view comes back once the presenter is ready on that entry
    ///     of the attached source, once. Controls that must fail: the split view asked on any ready entry; asked again
    ///     after it was shown.
    /// </summary>
    [Fact]
    public void Walk_ShowsTheSplitViewAgainOnTheEntryItOpens()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void WalkPresented(", "\n    }\n"),
            "_walkOpenedMap = state.MapId;",
            "_resplitEntry = host.IsSplitView ? TravelsWorldIds.Map(state.MapId) : null;",
            "_ = SelectAsync(host, TravelsWorldIds.Map(state.MapId), WorldViewerMode.Scene3D);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void ViewChosen(bool faithful)", "\n    }\n"),
            "_resplitEntry = host.IsSplitView ? TravelsWorldIds.Map(state.MapId) : null;",
            "_ = SelectAsync(host, TravelsWorldIds.Map(state.MapId), WorldViewerMode.Scene3D);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void Resplit()", "\n    }\n"),
            "host.Scene is not NativeWorldScenePresenter { IsReady: true } native",
            "!string.Equals(entry.Id, entryId, StringComparison.Ordinal)",
            "entry.SourceGeneration != source.CurrentGeneration", "return;", "_resplitEntry = null;",
            "if (!host.IsSplitView)", "_ = host.TrySetSplitView();");
    }

    /// <summary>
    ///     The source's code lines (comment lines dropped, so a commented-out line cannot satisfy a contract), with
    ///     line endings made LF so the extracts' "\n    }\n" ends match either checkout.
    /// </summary>
    private static string CodeLines(string source)
    {
        return string.Join('\n', source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }
}
