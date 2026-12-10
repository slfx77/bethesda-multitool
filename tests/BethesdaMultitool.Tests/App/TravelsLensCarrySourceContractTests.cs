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
    ///     The switch reads the camera and split map before Fog or frame changes can rebind the scene. A repeat
    ///     toggle keeps a pending lens target. A doorway supplies its camera only after the destination is shown.
    ///     The pane checks the entry and source generation before applying the carry and discards the pending split
    ///     when the user chooses another entry or solo 2D.
    /// </summary>
    [Fact]
    public void LensSwitch_CarriesTheCameraModeAndSplitAcrossTheReopen()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void LensChosen(bool lens)", "\n    }\n"),
            "_gameLens = lens;", "var shownEntryId = _host?.CurrentEntry?.Id;",
            "_lensCarry?.ForLensReopen(shownEntryId, _pending?.EntryId, open.CurrentGeneration)",
            "carry ??= CarryFor(shownEntryId);", "carry is { Split: true } && _host is { IsSplitView: true } host",
            "TravelsSplitView.ViewFor(carry.EntryId, carry.FromGeneration, host.MapPresentation?.Entry,",
            "host.Map.ViewState) is { } mapView", "carry = carry with { MapView = mapView };",
            "if (lens)", "FogChosen(true);",
            "FrameChosen(true);", "_ = ReopenForLensAsync(carry);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private async Task ReopenForLensAsync(TravelsLensCarry? carry)", "\n    }\n"),
            "var entryId = carry?.EntryId ?? _host?.CurrentEntry?.Id;", "var closing = CloseSourceAsync();", "await closing;", "Attach(session);",
            "_lensCarry = carry is null ? null : carry with { LensOn = _gameLens };",
            "_pendingSplit = carry is { Split: true } ? new TravelsSplitView(carry.EntryId, carry.MapView) : null;",
            "SetShown(_shown);");
        var close = SourceContract.Extract(pane, "internal Task CloseSourceAsync()", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace("_lensCarry = null;", close);
        SourceContract.AssertContainsIgnoringWhitespace("_originalArtEntry = null;", close);
        SourceContract.AssertContainsIgnoringWhitespace("_pendingSplit = null;", close);
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private TravelsLensCarry? CarryFor(string? entryId)", "\n    }\n"),
            "_host?.Scene is NativeWorldScenePresenter { IsReady: true } native",
            "string.Equals(native.Presentation?.Entry.Id, entryId, StringComparison.Ordinal)",
            "camera = native.CaptureCamera();", "mode = ModeOf(native);",
            "return new TravelsLensCarry(entryId, source.CurrentGeneration, _gameLens, camera, mode, " +
            "_host?.IsSplitView == true, OriginalArtShown, _lastState);");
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
            "!string.Equals(split.EntryId, shown, StringComparison.Ordinal)", "_pendingSplit = null;",
            "var offered = CoverOffered(args.Entry);",
            "_cover.EntryChanged(args.Entry?.Id, offered, args.Mode == WorldViewerMode.Scene3D);", "AttachCover();",
            "SyncFaithful();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void HostModeChanged(", "\n    }\n"),
            "if (host is { Mode: WorldViewerMode.Map2D, IsSplitView: false })", "_pendingSplit = null;",
            "var place = CarriedPlace(host);",
            "_cover.ModeChanged(host.Mode == WorldViewerMode.Scene3D, host.IsSplitView, " +
            "host.LastSwitchTransfersFocus, host.IsSceneCoverShown, place is not null);",
            "EnterFromMap(place);", "return;", "SyncFaithful();");
    }

    /// <summary>
    ///     Original Art chosen while the 3D view shows records the 3D camera, its mode and the scene before the walk
    ///     begins there, and the walk's first place; chosen from the solo 2D map it records nothing and the walk takes
    ///     the place the map carried; the return plans by <c>TravelsOriginalArtReturn.Plan</c>, puts the recorded
    ///     camera back exactly (on the walk's scene, ready, no walk pose left pending) with its mode, else carries the
    ///     planned mode to the walk's pose, opening the walk's map one dispatcher turn later, and names Walk in the
    ///     pane's code only where it asks it of a scene that can walk and where the doorway trigger (design d20 D25)
    ///     compares the camera's mode with it, never in a mode it sets. Controls that must fail: the old forced
    ///     <c>SetMode(CameraMotionMode.Walk)</c> (a third occurrence, and a set Walk); the entry recorded after the walk
    ///     began (its camera would be the walk's); a record kept from an earlier entry into Original Art when it is
    ///     entered from 2D; the plan's mode dropped on the walk-pose path; the walk's map opened inside the host's own
    ///     notification.
    /// </summary>
    [Fact]
    public void OriginalArt_ReturnKeepsTheModeAndTheExactCamera()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void EnterFromScene()", "\n    }\n"),
            "if (SceneCamera(sceneMapId) is not { } camera)", "_originalArtEntry = null;",
            "KeepWalk(view, source, sceneMapId);", "return;",
            "_originalArtEntry = new TravelsOriginalArtEntry(camera, ModeOf(_coveredPresenter), sceneMapId, null);",
            "BeginWalk(view, source, sceneMapId, camera.Pose.Position, camera.Pose.Forward);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void EnterFromMap(Vector3? place)", "\n    }\n"),
            "_originalArtEntry = null;", "KeepWalk(view, source, sceneMapId);", "return;",
            "BeginWalk(view, source, sceneMapId, eye, SceneCamera(sceneMapId)?.Pose.Forward ?? -Vector3.UnitZ);");
        var leaving = SourceContract.Extract(pane, "private void ReturnFromOriginalArt()", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(leaving,
            "var plan = TravelsOriginalArtReturn.Plan(_originalArtEntry, _lastState, _walkSceneMap);",
            "_originalArtEntry = null;",
            "string.Equals(native.Presentation?.Entry.Id, TravelsWorldIds.Map(shownMap), StringComparison.Ordinal)",
            "native.TryApplyCamera(recorded)", "_pendingPose = null;", "_returnOnNextPose = false;",
            "_returnMode = null;",
            "ApplyMode(native, plan.Mode);", "return;",
            "_returnMode = plan.Mode;", "_returnOnNextPose = true;", "_ = OpenWalkMapAsync(host, state.MapId);",
            "ApplyWalkCamera(pose, true);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private async Task OpenWalkMapAsync(", "\n    }\n"),
            "await Task.Yield();", "!ReferenceEquals(host, _host) || !_returnOnNextPose", "_walkOpenedMap != mapId",
            "await SelectAsync(host, TravelsWorldIds.Map(mapId), WorldViewerMode.Scene3D);");
        Assert.Equal(2, SourceContract.CountOccurrences(pane, "CameraMotionMode.Walk"));
        Assert.Equal(0, SourceContract.CountOccurrences(pane, "SetMode(CameraMotionMode.Walk)"));
        SourceContract.AssertContainsIgnoringWhitespace("input.Mode == CameraMotionMode.Walk",
            SourceContract.Extract(pane, "private void CameraInputChanged(", "\n    }\n"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void WalkPresented(", "\n    }\n"),
            "_lastState = state;", "var covered = OriginalArtShown;",
            "if (covered && _originalArtEntry is { Start: null } entry)",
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
            "if (covered && update.MapToOpen(_walkSceneMap, previousState) is { } mapId && _host is { } host)",
            "_walkOpenedMap = mapId;",
            "var entryId = TravelsWorldIds.Map(mapId);",
            "_pendingSplit = host.IsSplitView ? new TravelsSplitView(entryId) : null;",
            "_ = SelectAsync(host, entryId, WorldViewerMode.Scene3D);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void ReturnFromOriginalArt()", "\n    }\n"),
            "_pendingSplit = host.IsSplitView ? new TravelsSplitView(TravelsWorldIds.Map(state.MapId)) : null;",
            "_ = OpenWalkMapAsync(host, state.MapId);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void Resplit()", "\n    }\n"),
            "host.Scene is not NativeWorldScenePresenter { IsReady: true } native",
            "!string.Equals(entry.Id, split.EntryId, StringComparison.Ordinal)",
            "entry.SourceGeneration != source.CurrentGeneration", "return;", "_pendingSplit = null;",
            "if (!host.IsSplitView && !host.TrySetSplitView())", "return;",
            "TravelsSplitView.ViewFor(split.EntryId, source.CurrentGeneration, host.MapPresentation?.Entry,",
            "split.MapView) is { } view", "host.Map.TrySetView(view.Center, view.Scale)");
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
