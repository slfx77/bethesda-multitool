using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the pane's side of design d20 step P0.6, the lazy doorway hand-off (D25; the owner's "wall (but not door)
///     collision in walk mode", 2026-11-30): the pane follows the presenter's camera input, asks the planner on every
///     camera move with the scene snapshot's hand-off table, and opens the map the planner names with its own request,
///     carrying the camera moved through the map's place, the motion mode and the split view; the entered scene's
///     viewport takes the keys once the carry is applied; a scene that does not show (or faults before its first
///     frame) sends the view back to the map left.
/// </summary>
/// <remarks>
///     A source contract because the pane is WinUI-bound (<c>App/**</c> is excluded from the portable target). The
///     rules it calls are tested for real: <c>TravelsWalkHandOffTests</c> (the table, the planner's trigger, body
///     guard, gates and failure suppression, the carried camera and the hand-off branch of
///     <c>TravelsLensCarryRules.Decide</c>) and <c>TravelsHandOffSourceTests</c> (the table the source builds with each
///     scene's snapshot).
/// </remarks>
public sealed class TravelsDoorwayHandOffSourceContractTests
{
    /// <summary>
    ///     The pane follows the camera input the presenter binds now, from the presenter's creation and on every
    ///     presenter state (never the first input kept: the presenter makes a new one for another world up), and
    ///     leaves it on disposal. On a camera move the trigger acts only with the presenter ready on the attached
    ///     source's generation, reads the hand-off table once per presentation, reads the camera's state before its
    ///     mode (an unbound input reports Orbit), and asks the planner with the eye, whether the view walks in 3D,
    ///     whether Original Art covers it and whether a carry or a hand-off is pending (D25's "one at a time"); it
    ///     allocates nothing, opens nothing itself and never waits on the walk's pending pose. Controls that must fail:
    ///     the table read on every move; a hand-off while a carry is pending; a hand-off in Fly (the walking test's
    ///     <c>&amp;&amp;</c> turned into <c>||</c>) or under Original Art; an allocation per move written in the trigger (a
    ///     <c>new</c> expression, a lambda, an interpolated string or a log call); a <c>busy</c> that also waits on
    ///     <c>_returnOnNextPose</c> or <c>_pendingPose</c>,
    ///     which a failed return to 3D leaves set for the source's life and so silences every doorway; the input left
    ///     subscribed after disposal.
    /// </summary>
    [Fact]
    public void HandOff_FollowsTheCameraInput_AndAllocatesNothingPerMove()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void FollowState(NativeWorldScenePresenter native)", "\n    }\n"),
            "native.StateChanged += SceneStateChanged;", "_coveredPresenter = native;", "FollowCameraInput();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void SceneStateChanged(", "\n    }\n"),
            "if (_disposed || _closingSource)", "return;", "FollowCameraInput();", "ApplyLensCarry();", "Resplit();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void FollowCameraInput()", "\n    }\n"),
            "var input = _disposed ? null : _coveredPresenter?.CameraInput;",
            "if (ReferenceEquals(input, _handOffInput))", "return;",
            "previous.StateChanged -= CameraInputChanged;", "_handOffInput = input;",
            "input.StateChanged += CameraInputChanged;");

        var trigger = SourceContract.Extract(pane, "private void CameraInputChanged(", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(trigger,
            "_coveredPresenter is not { IsReady: true } native",
            "presentation.Entry.SourceGeneration != source.CurrentGeneration",
            "if (!ReferenceEquals(presentation, _handOffPresentation))",
            "source.TryGetTravelsSnapshot(presentation.Entry.Id, out var snapshot)", "snapshot.HandOffs",
            "input.State is not { } camera",
            "(host.Mode == WorldViewerMode.Scene3D || host.IsSplitView)", "input.Mode == CameraMotionMode.Walk",
            "var busy = _lensCarry is not null || _handOffInFlight;",
            "_handOff.Next(table, camera.Pose.Position, walking, _faithful, busy)",
            "_ = HandOffAsync(host, source, presentation.Entry.Id, camera, input.Mode, next);");
        // The table is read once per presentation: the one snapshot lookup sits inside the presentation's change.
        SourceContract.AssertContainsIgnoringWhitespace(
            "if (!ReferenceEquals(presentation, _handOffPresentation)) { _handOffPresentation = presentation; " +
            "_handOffTable = source.TryGetTravelsSnapshot(presentation.Entry.Id, out var snapshot) " +
            "? snapshot.HandOffs : null; }", trigger);
        Assert.Equal(1, SourceContract.CountOccurrences(trigger, "TryGetTravelsSnapshot("));
        // Walking is the 3D view AND the Walk mode: a Fly camera in 3D never hands off.
        SourceContract.AssertContainsIgnoringWhitespace(
            "var walking = (host.Mode == WorldViewerMode.Scene3D || host.IsSplitView) && " +
            "input.Mode == CameraMotionMode.Walk;", trigger);
        // No allocation per move: no new expression, lambda, interpolated string or log call.
        Assert.DoesNotContain("new ", trigger, StringComparison.Ordinal);
        Assert.DoesNotContain("=>", trigger, StringComparison.Ordinal);
        Assert.DoesNotContain("$", trigger, StringComparison.Ordinal);
        Assert.DoesNotContain("Logger.", trigger, StringComparison.Ordinal);
        Assert.DoesNotContain("SelectAsync(", trigger, StringComparison.Ordinal);
        Assert.DoesNotContain("SelectEntryAsync(", trigger, StringComparison.Ordinal);
        Assert.DoesNotContain("SetMode(", trigger, StringComparison.Ordinal);
        Assert.DoesNotContain("_pendingPose", trigger, StringComparison.Ordinal);
        Assert.DoesNotContain("_returnOnNextPose", trigger, StringComparison.Ordinal);

        SourceContract.AssertContainsIgnoringWhitespace("handOffInput.StateChanged -= CameraInputChanged;",
            SourceContract.Extract(pane, "private async Task DisposeCoreAsync()", "\n    }\n"));
    }

    /// <summary>
    ///     The hand-off records its carry (the entered map's entry, the camera left, its mode, the split view, the map
    ///     left and the translation through the place) and its start time before anything else, leaves the camera
    ///     input's own notification, checks after every await that the carry is still its own, replaces a walk pose
    ///     still pending, and opens the entered map with the host's request in 3D (not <c>SelectAsync</c>, which
    ///     falls to the entered map's 2D view). A request the host reports shown (prepared and bound) waits for the
    ///     carry, unless the entered scene already faulted. When the host opens nothing, the map left stays, the carry
    ///     and the split view go and the planner silences that map; when the entered scene does not show, the fall back
    ///     forgets the forward carry, silences the map and opens the map left again in 3D with the untranslated camera,
    ///     its own carry marked by the map that failed. The flag that the hand-off runs clears in every case. The close
    ///     of a source forgets the table, the forward carry and the planner's suppression. Controls that must fail: the
    ///     hand-off through <c>SelectAsync</c>; the carry set after the request; no fall back to the map left; the entry
    ///     requested inside the input's own notification (no <c>Task.Yield</c> before the request); a stale
    ///     <c>_returnOnNextPose</c> left set across a hand-off; a carry left waiting on the map left when the host opens
    ///     nothing (it would hold <c>busy</c> true for good); a request reported shown taken as the end of the hand-off
    ///     whatever the entered scene's state (a first-frame fault would then wait for good); the old focus of the
    ///     presenter's root grid, which takes no keys (a <c>View.Focus</c> call); a translated fall back.
    /// </summary>
    [Fact]
    public void HandOff_OpensTheEnteredMapWithTheCarry_AndFallsBackToTheMapLeft()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        var handOff = SourceContract.Extract(pane, "private async Task HandOffAsync(", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(handOff,
            "var entryId = handOff.EntryId();",
            "new TravelsLensCarry(entryId, source.CurrentGeneration, _gameLens, left, mode, split, false, null)",
            "LeftEntryId = leftEntryId,", "Translation = handOff.Translation", "_lensCarry = carry;",
            "_handOffCarry = carry;", "_pendingSplit = split ? new TravelsSplitView(entryId) : null;",
            "_handOffInFlight = true;",
            "_handOffStarted = Stopwatch.GetTimestamp();", "await Task.Yield();",
            "!ReferenceEquals(_lensCarry, carry)", "_pendingPose = null;", "_pendingReturn = false;",
            "_returnOnNextPose = false;", "_returnMode = null;",
            "var shown = await host.SelectEntryAsync(entryId, WorldViewerMode.Scene3D, CancellationToken.None);",
            "!ReferenceEquals(_lensCarry, carry)", "if (shown && !EnteredSceneFailed(carry))", "return;",
            "if (string.Equals(host.CurrentEntry?.Id, leftEntryId, StringComparison.Ordinal))", "_lensCarry = null;",
            "_pendingSplit = null;", "_handOff.Failed(handOff.MapId);", "return;",
            "await FallBackAsync(host, source, carry, leftEntryId, handOff.MapId);", "finally",
            "_handOffInFlight = false;");
        Assert.DoesNotContain("SelectAsync(host, entryId", handOff, StringComparison.Ordinal);
        Assert.DoesNotContain("_handOffCarry = back", handOff, StringComparison.Ordinal);
        Assert.DoesNotContain("View.Focus(", handOff, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(pane, "_handOffCarry = carry;"));

        var fallBack = SourceContract.Extract(pane, "private async Task FallBackAsync(", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(fallBack,
            "var entryId = carry.EntryId;", "var split = carry.Split;", "_handOffCarry = null;",
            "_handOff.Failed(mapId);",
            "new TravelsLensCarry(leftEntryId, source.CurrentGeneration, _gameLens, carry.Camera, carry.Mode, split, " +
            "false, null)",
            "LeftEntryId = entryId", "_lensCarry = back;",
            "_pendingSplit = split ? new TravelsSplitView(leftEntryId) : null;",
            "await SelectAsync(host, leftEntryId, WorldViewerMode.Scene3D);",
            "if (ReferenceEquals(_lensCarry, back) && host.Mode == WorldViewerMode.Map2D && !host.IsSplitView)",
            "_lensCarry = null;", "_pendingSplit = null;");
        Assert.DoesNotContain("_handOffCarry = back", fallBack, StringComparison.Ordinal);
        Assert.DoesNotContain("Translation", fallBack, StringComparison.Ordinal);

        var close = SourceContract.Extract(pane, "internal Task CloseSourceAsync()", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace("_handOffTable = null;", close);
        SourceContract.AssertContainsIgnoringWhitespace("_handOffPresentation = null;", close);
        SourceContract.AssertContainsIgnoringWhitespace("_handOffCarry = null;", close);
        SourceContract.AssertContainsIgnoringWhitespace("_handOff = new TravelsWalkHandOff();", close);
    }

    /// <summary>
    ///     The applied forward carry, by reference, gives the entered scene's mounted viewport the keyboard focus (the
    ///     camera input takes keys only on its viewport, and the viewport the walk had focused retired with the map
    ///     left) and writes T2 (the time from the hand-off to the walk going on); the carry back into the map left
    ///     focuses that map's viewport and writes its own line. Both focus calls run outside Original Art: the view
    ///     choice refuses Original Art while a doorway carry, the forward one or the fall back's, is pending (D25:
    ///     outside Original Art, one at a time). A forward carry whose entered scene the host counted shown but which
    ///     faulted before its first frame is not waited on: once no hand-off request runs, the pane sets the flag and
    ///     falls back after the presenter's notification, only while the pane, host, source and carry are still the
    ///     hand-off's and the scene still failed, clearing the flag in every case; the failure is the host on the
    ///     carry's entry and the presenter on that entry of the attached source, not ready, with a failure. Controls
    ///     that must fail: the T2 line written for the fall back's carry (it would count a failed load plus the reopen
    ///     as a hand-off); no focus (the walk would stop at every doorway until a click); Original Art accepted
    ///     while a hand-off's carry waits (the walk would begin at the entered scene's start, not at the doorway, and
    ///     the applied carry would move the keys to the 3D viewport under the cover); a fault check keyed on
    ///     <c>LeftEntryId</c> alone (the fall back's own carry would fall back again) or run while the request is in
    ///     flight (two fall backs); the fall back started inside the presenter's notification (no <c>Task.Yield</c>),
    ///     or after the source closed or on another host (the pane and host checks dropped).
    /// </summary>
    [Fact]
    public void AppliedCarry_FocusesTheViewport_AndAFirstFrameFaultFallsBack()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        var apply = SourceContract.Extract(pane, "private void ApplyLensCarry()", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(apply,
            "if (!_handOffInFlight && ReferenceEquals(carry, _handOffCarry) && carry.LeftEntryId is { } left &&",
            "_host is { } host && EnteredSceneFailed(carry))", "_handOffInFlight = true;",
            "_ = FallBackAfterFaultAsync(host, source, carry, left);", "return;",
            "var decision = TravelsLensCarryRules.Decide(",
            "if (!carry.OriginalArt && decision.Camera is { } camera && !native.TryApplyCamera(camera))",
            "carry.LeftEntryId is null", "\"[Maps] The 3D camera could not be carried across the Game lens switch.\"",
            "\"[Maps] The 3D camera could not be carried through the doorway.\"", "ApplyMode(native, carry.Mode);",
            "if (ReferenceEquals(carry, _handOffCarry))", "_handOffCarry = null;",
            "_ = (native.SceneView.Content as Control)?.Focus(FocusState.Programmatic);",
            "\"[Maps] Doorway hand-off into {0}: the walk goes on after {1:N0} ms\"",
            "Stopwatch.GetElapsedTime(_handOffStarted)", "else if (carry.LeftEntryId is { } failed)",
            "_ = (native.SceneView.Content as Control)?.Focus(FocusState.Programmatic);",
            "\"[Maps] Back in {0} after the doorway hand-off into {1} failed\"");
        Assert.Equal(2, SourceContract.CountOccurrences(apply, "(native.SceneView.Content as Control)?.Focus("));
        Assert.DoesNotContain("View.Focus(", apply, StringComparison.Ordinal);

        // D25's "outside Original Art, one at a time" holds for the whole hand-off: Original Art is refused while a
        // doorway carry (the forward one, or the fall back's) waits, so the two focus calls above never run under the
        // cover.
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void ViewChosen(bool faithful)", "\n    }\n"),
            "if (!FaithfulOffered(out var sceneMapId) || _walkView is not { } view || _source is not { } source || " +
            "_lensCarry is { LeftEntryId: not null })",
            "_viewChoice?.SetFaithful(false);", "return;", "_faithful = true;");

        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private async Task FallBackAfterFaultAsync(", "\n    }\n"),
            "await Task.Yield();",
            "if (_disposed || _closingSource || !ReferenceEquals(host, _host) || " +
            "!ReferenceEquals(source, _source) ||",
            "!ReferenceEquals(_lensCarry, carry)", "!EnteredSceneFailed(carry)",
            "!TravelsWorldIds.TryParseMap(carry.EntryId, out var mapId)", "return;",
            "await FallBackAsync(host, source, carry, leftEntryId, mapId);", "finally", "_handOffInFlight = false;");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private bool EnteredSceneFailed(TravelsLensCarry carry)", "\n    }\n"),
            "string.Equals(host.CurrentEntry?.Id, carry.EntryId, StringComparison.Ordinal)",
            "host.Scene is NativeWorldScenePresenter { IsReady: false, Failure: not null } native",
            "string.Equals(entry.Id, carry.EntryId, StringComparison.Ordinal)",
            "entry.SourceGeneration == source.CurrentGeneration");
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
