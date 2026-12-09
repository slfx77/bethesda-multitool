using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins how the Faithful view of Explore &gt; Maps (<c>ClassicFaithfulWalkView</c>) takes its keys and queues its
///     work, and how <c>ClassicWorldMapPane</c> covers the 3D view with it.
/// </summary>
/// <remarks>
///     A source contract because none of it runs headless: <c>App/**</c> is excluded from the portable target, and the
///     view is a WinUI control over a Direct3D 12 presenter. The decisions themselves are Core and tested for real: the
///     walk's steps (<c>TravelsWalkerTests</c>), its keys (<c>TravelsWalkKeysTests</c>), its updates
///     (<c>TravelsFaithfulWalkTests</c>) and the picture's scale (<c>TravelsScreenFitTests</c>).
/// </remarks>
public sealed class ClassicFaithfulWalkSourceContractTests
{
    /// <summary>The walk's calls that must be queued as updates, never dropped.</summary>
    private static readonly string[] Updates = ["walk.Begin(", "walk.Rescene(", "walk.ShowObjects("];

    /// <summary>
    ///     The key handler gives way to a text box and to Ctrl or Alt chords, maps a key and the Shift state through the
    ///     Core table (Shift with A, D or a side arrow sidesteps), marks it handled and moves only on the first KeyDown of
    ///     a press (a held key does not repeat, as in the games). Controls: a handler with its own key switch, one that
    ///     takes Ctrl or Alt chords, one that moves on every repeat, one that treats Shift as an app chord (no sidestep),
    ///     or one that never reads Shift.
    /// </summary>
    [Fact]
    public void Keys_GoThroughTheCoreTable_AndNeverATextBox()
    {
        var view = SourceContract.ReadAppSource("ClassicFaithfulWalkView.cs");
        var keys = SourceContract.Extract(view, "private void ViewKeyDown(", "\n    }\n");

        SourceContract.AssertOrder(keys, "if (args.OriginalSource is TextBox || ModifiersHeld())",
            "TravelsWalkKeys.ActionFor(args.Key.ToString(), ShiftHeld())", "args.Handled = true;",
            "args.KeyStatus.WasKeyDown", "Move(action);");
        Assert.DoesNotContain("VirtualKey.", keys, StringComparison.Ordinal);
        var modifiers = SourceContract.Extract(view, "private static bool ModifiersHeld()", "\n    }\n");
        Assert.Contains("VirtualKey.Control", modifiers, StringComparison.Ordinal);
        Assert.Contains("VirtualKey.Menu", modifiers, StringComparison.Ordinal);
        Assert.DoesNotContain("VirtualKey.Shift", modifiers, StringComparison.Ordinal);
        var shift = SourceContract.Extract(view, "private static bool ShiftHeld()", "\n    }\n");
        Assert.Contains("VirtualKey.Shift", shift, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The view keeps an ordered queue of updates and one move slot; Begin, Rescene and ShowObjects go through
    ///     <c>QueueUpdate(</c>, a move through <c>QueueMove(</c>; no work item reads the objects switch or the scene's map
    ///     itself (each captures them on the UI thread). Controls: a single replaceable slot for every update; a lambda
    ///     that reads UI state on the thread pool.
    /// </summary>
    [Fact]
    public void TheWalkNeverDropsAnUpdate()
    {
        var view = SourceContract.ReadAppSource("ClassicFaithfulWalkView.cs");

        Assert.Contains("private readonly Queue<WalkWork> _pendingUpdates", view, StringComparison.Ordinal);
        Assert.Contains("private WalkWork? _pendingMove;", view, StringComparison.Ordinal);
        var lines = view.Split('\n');
        foreach (var call in Updates)
        {
            var holders = lines.Where(line => line.Contains(call, StringComparison.Ordinal)).ToList();
            Assert.NotEmpty(holders);
            Assert.All(holders, line => Assert.Contains("QueueUpdate((walk, token) =>", line, StringComparison.Ordinal));
        }

        var stepping = Assert.Single(lines, line => line.Contains("walk.Step(", StringComparison.Ordinal));
        Assert.Contains("QueueMove((walk, token) =>", stepping, StringComparison.Ordinal);
        var queued = lines.Where(line => line.Contains("Queue", StringComparison.Ordinal) &&
                                         line.Contains("((walk, token) =>", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, queued.Count);
        Assert.All(queued, line =>
        {
            Assert.DoesNotContain("_objectsShown()", line, StringComparison.Ordinal);
            Assert.DoesNotContain("SceneMapId", line, StringComparison.Ordinal);
        });
    }

    /// <summary>
    ///     A Begin cancels the update still running for the last beginning and installs a new cancellation source
    ///     before it queues its own update, and an update is presented only while its walk and its source are the
    ///     view's, so a result from the previous entry is dropped. Controls: a Begin of the same walk that keeps the
    ///     old source; a present test that compares only the walk.
    /// </summary>
    [Fact]
    public void ABeginDropsTheUpdateStillRunning()
    {
        var view = SourceContract.ReadAppSource("ClassicFaithfulWalkView.cs");
        var begin = SourceContract.Extract(view, "internal void Begin(", "\n    }\n");
        var running = SourceContract.Extract(view, "private async Task RunAsync(", "\n    }\n");

        SourceContract.AssertOrder(begin, "_cancellation?.Cancel();", "_cancellation = new CancellationTokenSource();",
            "QueueUpdate((walk, token) => walk.Begin(");
        Assert.Equal(1, SourceContract.CountOccurrences(begin, "_cancellation = new CancellationTokenSource();"));
        SourceContract.AssertOrder(running, "ReferenceEquals(cancellation, _cancellation)", "Present(update);");
    }

    /// <summary>
    ///     The pane builds one Original Art view and hands it to the host only through
    ///     <c>WorldViewerHost.SetSceneCover</c>, shown, for every entry the cover mode offers, never into a panel of the
    ///     presenter; registers Original Art as the host's scene cover mode (design d20 4.2) with its caption, offer and
    ///     veto after hooking the cover's settled event; takes the view back before disposing it and before the host
    ///     goes; unhooks the host's entry, mode and cover events on disposal; and never focuses the presenter's view
    ///     itself (the host moves the focus into the cover and back into the 3D viewport). Controls: a second view per
    ///     entry; a cover added to the presenter's root panel; a view disposed while the host still holds it; the view
    ///     handed over collapsed (the host's focus would fail on it); the cover event left hooked; the old focus call on
    ///     the presenter's root (<c>_coveredPresenter?.View.Focus</c>).
    /// </summary>
    [Fact]
    public void ThePaneCoversTheSceneThroughTheHost()
    {
        var pane = SourceContract.ReadAppSource("ClassicWorldMapPane.cs");

        Assert.Equal(1, SourceContract.CountOccurrences(pane, "new ClassicFaithfulWalkView("));
        Assert.Contains("host.SetSceneCover(view);", pane, StringComparison.Ordinal);
        Assert.Contains("host.SetSceneCover(null);", pane, StringComparison.Ordinal);
        Assert.DoesNotContain("is not Panel", pane, StringComparison.Ordinal);
        Assert.DoesNotContain("Children.Add(_walkView)", pane, StringComparison.Ordinal);
        var disposal = SourceContract.Extract(pane, "private async Task DisposeCoreAsync()", "\n    }\n");
        SourceContract.AssertOrder(disposal, "DetachCover();", "_walkView?.Dispose();", "await host.DisposeAsync();");
        Assert.Contains("host.EntryChanged -= HostEntryChanged;", pane, StringComparison.Ordinal);
        Assert.Contains("host.ModeChanged -= HostModeChanged;", pane, StringComparison.Ordinal);
        Assert.Contains("host.CoverModeChanged -= HostCoverModeChanged;", pane, StringComparison.Ordinal);
        SourceContract.AssertOrder(SourceContract.Extract(pane, "private WorldViewerHost EnsureHost()", "\n    }\n"),
            "host.CoverModeChanged += HostCoverModeChanged;", "host.SetSceneCoverMode(new WorldSceneCoverMode(",
            "Strings.Get(\"ClassicMapFaithful_Faithful\")", "CoverOffered, true,",
            "_ => _lensCarry is not { LeftEntryId: not null }");
        SourceContract.AssertOrder(SourceContract.Extract(pane, "private void AttachCover()", "\n    }\n"),
            "var view = EnsureWalkView();", "view.Visibility = Visibility.Visible;", "host.SetSceneCover(view);");
        Assert.DoesNotContain("View.Focus(", pane, StringComparison.Ordinal);
        Assert.DoesNotContain("FaithfulFirst", pane, StringComparison.Ordinal);
    }
}
