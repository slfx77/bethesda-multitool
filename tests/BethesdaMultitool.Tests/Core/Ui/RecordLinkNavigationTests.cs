using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The record link navigation's stages driven without WinUI: each waiting stage is held open and released in a
///     chosen order. A request publishes exactly once, only while it is the latest under the current source, and its
///     history entry is pushed at the commit point only; while it waits, the history answers Back with its origin.
///     Each test names the wrong implementation it catches. Every wait of the test is bounded by
///     <see cref="Deadline" />, so a wrong implementation fails with a timeout instead of hanging.
/// </summary>
/// <remarks>
///     The fixture's history callback records "Push origin" when the back list grew since the request started and
///     "Buttons" otherwise (the pending origin set at the start, or dropped without a push).
/// </remarks>
public sealed class RecordLinkNavigationTests
{
    private const uint Target = 0x0001_0F00;

    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    private static readonly string[] UninterruptedEvents =
    [
        "Buttons", "SelectRecordsTab", "Prepare", "Populate", "BeginIndexWait", "EndIndexWait", "Push origin",
        "Reveal R"
    ];

    private static readonly string[] MissingRecordEvents =
        ["Buttons", "SelectRecordsTab", "Push origin", "ShowUnavailable 00000BAD"];

    private static readonly string[] AmbiguousEvents =
        ["Buttons", "SelectRecordsTab", "Push origin", "ShowOccurrences 00010F00"];

    private static readonly string[] DialogueEvents = ["Buttons", "Push origin", "RouteToDialogue 00010F00"];

    private static readonly string[] RequiredMissingEvents =
        ["Buttons", "BeginIndexWait", "EndIndexWait", "ShowUnresolved 00000014", "Buttons"];

    private static readonly string[] RequiredExistingEvents =
        ["Buttons", "SelectRecordsTab", "Push origin", "Reveal R"];

    private static readonly string[] NoOriginEvents = ["SelectRecordsTab", "Reveal R"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     An uninterrupted click: the stages in their order, one push after the waits, one reveal; during the waits
    ///     Back is already on (the origin is pending) although nothing is pushed yet. Catches a push made before the
    ///     waits, a reveal published twice, and a Back left off during the wait.
    /// </summary>
    [Fact]
    public async Task An_uninterrupted_click_waits_then_pushes_once_and_reveals_once()
    {
        var fixture = new Fixture(treeMissing: true, indexReady: false);
        var run = fixture.NavigateAsync(Target, "origin");

        await fixture.Host.Prepare.Entered.WaitAsync(Deadline, Token);
        fixture.Host.Prepare.Release();
        await fixture.Host.Populate.Entered.WaitAsync(Deadline, Token);
        fixture.Host.Populate.Release();
        await fixture.Host.Index.Entered.WaitAsync(Deadline, Token);
        Assert.Equal(0, fixture.History.BackCount);
        Assert.True(fixture.History.CanGoBack(fixture.Authority.Latest));
        fixture.Host.PublishIndex();
        fixture.Host.Index.Release();

        Assert.Equal(RecordNavigationOutcome.Revealed, await run.WaitAsync(Deadline, Token));
        Assert.Equal(UninterruptedEvents, fixture.Host.Events);
        Assert.Equal(1, fixture.History.BackCount);
    }

    /// <summary>
    ///     While a click waits, Forward is off even though the forward list holds an entry (the old click cleared it
    ///     at once), and the commit then clears it. Catches Forward left on during the wait.
    /// </summary>
    [Fact]
    public async Task While_a_click_waits_Forward_is_off()
    {
        var fixture = new Fixture(treeMissing: false, indexReady: false);
        fixture.History.Push("A", 0);
        Assert.True(fixture.History.TryBack("B", 0, out _));
        Assert.True(fixture.History.CanGoForward(fixture.Authority.Latest));

        var run = fixture.NavigateAsync(Target, "A");
        await fixture.Host.Index.Entered.WaitAsync(Deadline, Token);
        Assert.False(fixture.History.CanGoForward(fixture.Authority.Latest));
        Assert.True(fixture.History.CanGoBack(fixture.Authority.Latest));
        fixture.Host.PublishIndex();
        fixture.Host.Index.Release();

        Assert.Equal(RecordNavigationOutcome.Revealed, await run.WaitAsync(Deadline, Token));
        Assert.Equal(0, fixture.History.ForwardCount);
        Assert.Equal(1, fixture.History.BackCount);
    }

    /// <summary>
    ///     Back pressed while a link waits returns to the place the click left and retires the click, leaving the
    ///     stacks HEAD left after its click and Back.
    /// </summary>
    /// <remarks>
    ///     The review's example. Dialogue topic T1, then T2: history back [T1], forward []. A record link clicked in T2
    ///     while the Records tree is still built. HEAD: the click pushed T2 at once (back [T1, T2], forward cleared,
    ///     []); Back captured the current location (Records with no record selected: null, so forward stayed []),
    ///     popped T2 and restored it: back [T1], forward []. Staged: T2 is pending, Back returns it, nothing pushed or
    ///     popped: back [T1], forward [] (cleared, then nothing added for a null current); the click is retired. The
    ///     staging before this pass (no pending origin) returned T1 and lost T2: TryReturnToPending false, and a Back
    ///     then gives T1, which this test catches.
    /// </remarks>
    [Fact]
    public async Task A_back_during_the_wait_returns_to_the_origin()
    {
        var fixture = new Fixture(treeMissing: true, indexReady: false);
        fixture.History.Push("T1", 0);
        var run = fixture.NavigateAsync(Target, "T2");
        await fixture.Host.Prepare.Entered.WaitAsync(Deadline, Token);

        var latest = fixture.Authority.Latest;
        Assert.True(fixture.History.CanGoBack(latest));
        Assert.True(fixture.History.TryReturnToPending(null, latest, out var restored));
        Assert.Equal("T2", restored);
        fixture.Authority.Begin(); // the Back's own request
        fixture.Host.Prepare.Release();

        Assert.Equal(RecordNavigationOutcome.Superseded, await run.WaitAsync(Deadline, Token));
        Assert.Equal(1, fixture.History.BackCount);
        Assert.Equal(0, fixture.History.ForwardCount);
        Assert.DoesNotContain(fixture.Host.Events, e => e.StartsWith("Push", StringComparison.Ordinal) ||
                                                        e.StartsWith("Reveal", StringComparison.Ordinal));
        Assert.True(fixture.History.TryBack(null, 0, out var older));
        Assert.Equal("T1", older);
    }

    /// <summary>
    ///     The reported race at each stage boundary: file B replaces file A while the click waits; the pending origin
    ///     goes with the ticket. Catches a check made only when the click starts, a check after one wait but not after
    ///     the others, and a pending origin that survives the replacement (a Back into file A's place).
    /// </summary>
    /// <param name="stage">0: semantic records, 1: tree, 2: index.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_source_replacement_at_any_stage_stops_the_old_click(int stage)
    {
        var fixture = new Fixture(treeMissing: true, indexReady: false);
        var run = fixture.NavigateAsync(Target, "origin");
        var gates = new[] { fixture.Host.Prepare, fixture.Host.Populate, fixture.Host.Index };
        for (var i = 0; i < stage; i++)
        {
            await gates[i].Entered.WaitAsync(Deadline, Token);
            gates[i].Release();
        }

        await gates[stage].Entered.WaitAsync(Deadline, Token);
        fixture.Authority.RenewSource();
        Assert.False(fixture.History.CanGoBack(fixture.Authority.Latest));
        Assert.False(fixture.History.TryReturnToPending(null, fixture.Authority.Latest, out _));
        fixture.Host.PublishIndex();
        gates[stage].Release();

        Assert.Equal(RecordNavigationOutcome.Superseded, await run.WaitAsync(Deadline, Token));
        Assert.Equal(0, fixture.History.BackCount);
        Assert.DoesNotContain(fixture.Host.Events, e => e.StartsWith("Reveal", StringComparison.Ordinal) ||
                                                        e.StartsWith("Show", StringComparison.Ordinal) ||
                                                        e.StartsWith("Push", StringComparison.Ordinal) ||
                                                        e == "EndIndexWait" || e == "BuildIndexNow");
    }

    /// <summary>
    ///     Two clicks waiting on the index: the newer wins, the older publishes nothing, whichever wait ends first, and
    ///     one history entry results. Catches a newer request that cancels itself (or is dropped by a single flight),
    ///     an older one that still reveals, and two entries for one place. (Each click has its own gate so the two
    ///     continuations never run at the same time in the test; in the app both await the one build on the UI
    ///     thread.)
    /// </summary>
    [Fact]
    public async Task The_newer_of_two_waiting_clicks_wins()
    {
        var fixture = new Fixture(treeMissing: false, indexReady: false);
        var older = fixture.NavigateAsync(Target, "first");
        await fixture.Host.IndexGates[0].Entered.WaitAsync(Deadline, Token);
        var newer = fixture.NavigateAsync(Target, "second");
        await fixture.Host.IndexGates[1].Entered.WaitAsync(Deadline, Token);
        Assert.True(fixture.History.CanGoBack(fixture.Authority.Latest));

        fixture.Host.PublishIndex();
        fixture.Host.IndexGates[0].Release();
        Assert.Equal(RecordNavigationOutcome.Superseded, await older.WaitAsync(Deadline, Token));
        fixture.Host.IndexGates[1].Release();
        Assert.Equal(RecordNavigationOutcome.Revealed, await newer.WaitAsync(Deadline, Token));
        Assert.Single(fixture.Host.Events, e => e == "Reveal R");
        Assert.Single(fixture.Host.Events, e => e.StartsWith("Push", StringComparison.Ordinal));
        Assert.Contains("Push second", fixture.Host.Events);
        Assert.Equal(2, fixture.Host.Events.Count(e => e == "EndIndexWait"));
        Assert.Equal(1, fixture.History.BackCount);
    }

    /// <summary>
    ///     A direct selection in the record tree while the click waits. Catches an older click that overrides the
    ///     user's own later choice.
    /// </summary>
    [Fact]
    public async Task A_direct_selection_while_the_click_waits_wins()
    {
        var fixture = new Fixture(treeMissing: false, indexReady: false);
        var run = fixture.NavigateAsync(Target, "origin");
        await fixture.Host.Index.Entered.WaitAsync(Deadline, Token);

        fixture.Authority.Supersede();
        fixture.Host.PublishIndex();
        fixture.Host.Index.Release();

        Assert.Equal(RecordNavigationOutcome.Superseded, await run.WaitAsync(Deadline, Token));
        Assert.Equal(0, fixture.History.BackCount);
        Assert.DoesNotContain("Reveal R", fixture.Host.Events);
    }

    /// <summary>
    ///     A failing stage leaves the history and the selection as they were, and the failure surfaces unchanged; the
    ///     pending origin is dropped and the buttons are told. Catches a push before the waits, a run that swallows
    ///     the failure, and a pending origin left behind.
    /// </summary>
    [Fact]
    public async Task A_failing_stage_keeps_the_prior_history_and_selection()
    {
        var fixture = new Fixture(treeMissing: true, indexReady: false);
        var run = fixture.NavigateAsync(Target, "origin");
        await fixture.Host.Prepare.Entered.WaitAsync(Deadline, Token);
        fixture.Host.Prepare.Release();
        await fixture.Host.Populate.Entered.WaitAsync(Deadline, Token);
        fixture.Host.Populate.Fail(new InvalidOperationException("tree"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(Deadline, Token));
        Assert.Equal("tree", error.Message);
        Assert.Equal(0, fixture.History.BackCount);
        Assert.False(fixture.History.CanGoBack(fixture.Authority.Latest));
        Assert.Equal("Buttons", fixture.Host.Events[^1]);
        Assert.DoesNotContain(fixture.Host.Events, e => e.StartsWith("Reveal", StringComparison.Ordinal));
    }

    /// <summary>A record missing from the same source keeps today's message and push. Catches a silent drop.</summary>
    [Fact]
    public async Task A_missing_record_keeps_the_message_and_the_push()
    {
        var fixture = new Fixture(treeMissing: false, indexReady: true);

        Assert.Equal(RecordNavigationOutcome.Unavailable,
            await fixture.NavigateAsync(0x0BAD, "origin").WaitAsync(Deadline, Token));
        Assert.Equal(MissingRecordEvents, fixture.Host.Events);
    }

    /// <summary>
    ///     An ambiguous placement lists its occurrences after the push. Catches the list shown without history.
    /// </summary>
    [Fact]
    public async Task An_ambiguous_placement_lists_its_occurrences()
    {
        var fixture = new Fixture(treeMissing: false, indexReady: true);
        fixture.Host.Ambiguous.Add(Target);

        Assert.Equal(RecordNavigationOutcome.Ambiguous,
            await fixture.NavigateAsync(Target, "origin").WaitAsync(Deadline, Token));
        Assert.Equal(AmbiguousEvents, fixture.Host.Events);
    }

    /// <summary>
    ///     A dialogue record routes at once, after the push, as before. Catches a route that waits for the tree.
    /// </summary>
    [Fact]
    public async Task A_dialogue_record_routes_without_waiting()
    {
        var fixture = new Fixture(treeMissing: true, indexReady: false);
        fixture.Host.Dialogue.Add(Target);

        Assert.Equal(RecordNavigationOutcome.RoutedToDialogue,
            await fixture.NavigateAsync(Target, "origin").WaitAsync(Deadline, Token));
        Assert.Equal(DialogueEvents, fixture.Host.Events);
    }

    /// <summary>
    ///     A Dialogue Views reference to a FormID that only a name map knows (0x00000014, the synthetic PlayerRef
    ///     name): no tab change, no push, the sidecar's own notice. Catches the old order (Records selected and
    ///     history pushed before existence is known).
    /// </summary>
    [Fact]
    public async Task A_required_record_that_does_not_exist_leaves_tab_and_history_alone()
    {
        var fixture = new Fixture(treeMissing: false, indexReady: false);
        var run = fixture.NavigateAsync(0x0000_0014, "origin", requireExistingRecord: true);
        await fixture.Host.Index.Entered.WaitAsync(Deadline, Token);
        fixture.Host.PublishIndex();
        fixture.Host.Index.Release();

        Assert.Equal(RecordNavigationOutcome.Unresolved, await run.WaitAsync(Deadline, Token));
        Assert.Equal(RequiredMissingEvents, fixture.Host.Events);
        Assert.Equal(0, fixture.History.BackCount);
    }

    /// <summary>
    ///     A Dialogue Views reference to an existing record without any name: Records is selected once the record is
    ///     found, then the push and the reveal. Catches a gate that refuses records without names.
    /// </summary>
    [Fact]
    public async Task A_required_record_that_exists_opens_after_the_index()
    {
        var fixture = new Fixture(treeMissing: false, indexReady: true);

        Assert.Equal(RecordNavigationOutcome.Revealed,
            await fixture.NavigateAsync(Target, "origin", requireExistingRecord: true).WaitAsync(Deadline, Token));
        Assert.Equal(RequiredExistingEvents, fixture.Host.Events);
    }

    /// <summary>
    ///     The quest page's way back navigates without a push and holds no pending origin. Catches a push of a null
    ///     origin.
    /// </summary>
    [Fact]
    public async Task No_origin_pushes_nothing()
    {
        var fixture = new Fixture(treeMissing: false, indexReady: true);

        Assert.Equal(RecordNavigationOutcome.Revealed,
            await fixture.NavigateAsync(Target, null).WaitAsync(Deadline, Token));
        Assert.Equal(0, fixture.History.BackCount);
        Assert.Equal(NoOriginEvents, fixture.Host.Events);
    }

    /// <summary>One held-open wait: the test awaits <see cref="Entered" />, then releases or fails it.</summary>
    private sealed class Gate
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Entered => _entered.Task;

        public Task Wait()
        {
            _entered.TrySetResult();
            return _release.Task;
        }

        public void Release() => _release.TrySetResult();

        public void Fail(Exception error) => _release.TrySetException(error);
    }

    private sealed class Fixture(bool treeMissing, bool indexReady)
    {
        public RecordNavigationAuthority Authority { get; } = new();

        public RecordNavigationHistory<string> History { get; } = new();

        public FakeHost Host { get; } = new(treeMissing, indexReady);

        public Task<RecordNavigationOutcome> NavigateAsync(uint formId, string? origin,
            bool requireExistingRecord = false)
        {
            // The back list's length when this request starts: a callback after it grew reports this request's push.
            var backBefore = History.BackCount;
            return RecordLinkNavigation.NavigateAsync(Host, Authority, History,
                new RecordLinkRequest<string>(formId, origin, requireExistingRecord),
                () => Host.Events.Add(History.BackCount > backBefore ? "Push " + origin : "Buttons"),
                (record, _) =>
                {
                    Host.Events.Add("Reveal " + record);
                    return Task.FromResult(RecordNavigationOutcome.Revealed);
                });
        }
    }

    private sealed class FakeHost(bool treeMissing, bool indexReady) : IRecordLinkHost<string>
    {
        private bool _indexPublished;
        private int _indexWaits;

        public List<string> Events { get; } = [];

        public HashSet<uint> Dialogue { get; } = [];

        public HashSet<uint> Ambiguous { get; } = [];

        public Gate Prepare { get; } = new();

        public Gate Populate { get; } = new();

        /// <summary>One gate per index wait, in the order the requests reach it.</summary>
        public Gate[] IndexGates { get; } = [new(), new()];

        public Gate Index => IndexGates[0];

        public bool TreeMissing { get; private set; } = treeMissing;

        public bool RecordsPrepared => true;

        public bool IndexReady => indexReady || _indexPublished;

        public Task? IndexBuild => IndexReady ? null : IndexGates[_indexWaits++].Wait();

        public void PublishIndex() => _indexPublished = true;

        public bool RoutesToDialogue(uint formId) => Dialogue.Contains(formId);

        public void RouteToDialogue(uint formId) => Events.Add($"RouteToDialogue {formId:X8}");

        public void SelectRecordsTab() => Events.Add("SelectRecordsTab");

        public Task PrepareRecordsAsync()
        {
            Events.Add("Prepare");
            return Prepare.Wait();
        }

        public async Task PopulateTreeAsync()
        {
            Events.Add("Populate");
            await Populate.Wait();
            TreeMissing = false;
        }

        public void BeginIndexWait() => Events.Add("BeginIndexWait");

        public void EndIndexWait() => Events.Add("EndIndexWait");

        public void BuildIndexNow() => Events.Add("BuildIndexNow");

        public bool IsAmbiguous(uint formId) => Ambiguous.Contains(formId);

        public string? Find(uint formId) => formId == Target ? "R" : null;

        public void ShowOccurrences(uint formId) => Events.Add($"ShowOccurrences {formId:X8}");

        public void ShowUnavailable(uint formId) => Events.Add($"ShowUnavailable {formId:X8}");

        public void ShowUnresolved(uint formId) => Events.Add($"ShowUnresolved {formId:X8}");
    }
}
