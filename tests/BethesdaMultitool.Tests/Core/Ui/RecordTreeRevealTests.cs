using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The record tree reveal driven without WinUI: every Task.Delay and Task.Yield of the old
///     SelectAndScrollToNodeAsync is a pause the test can hold open. Each test names the wrong implementation it
///     catches.
/// </summary>
public sealed class RecordTreeRevealTests
{
    /// <summary>The bound on every wait of a test: a wrong implementation fails with a timeout, never hangs.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    private static readonly string[] UninterruptedEvents =
    [
        "ShowRecord R", "ClearSearchFilter", "Expand C", "Delay 50", "Expand T", "Delay 50", "Take",
        "Yield", "ReturnRemainder 500", "Layout", "Select", "Scroll", "Delay 50", "Layout", "Bring"
    ];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The uninterrupted reveal keeps the old steps and waits: two 50 ms expansion waits, one yield per 200
    ///     realized rows (target 450 of 1,000 with 200 loaded: rows 200 to 499 realized, one yield after row 399), the
    ///     remainder from row 500 handed back, one 50 ms scroll wait. Catches an added or a lost wait and a changed
    ///     batch rule.
    /// </summary>
    [Fact]
    public async Task An_uninterrupted_reveal_keeps_the_old_steps_and_waits()
    {
        var fixture = new Fixture(loaded: 200, count: 1_000, targetIndex: 450);

        Assert.Equal(RecordNavigationOutcome.Revealed, await fixture.RevealAsync().WaitAsync(Deadline, Token));
        Assert.Equal(UninterruptedEvents, fixture.Events);
        Assert.Equal(300, fixture.Realized);
    }

    /// <summary>An already expanded tree waits only for the scroll. Catches a wait added on the common path.</summary>
    [Fact]
    public async Task An_expanded_tree_waits_only_for_the_scroll()
    {
        var fixture = new Fixture(loaded: 0, count: 0, targetIndex: -1, expanded: true, pending: false);

        Assert.Equal(RecordNavigationOutcome.Revealed, await fixture.RevealAsync().WaitAsync(Deadline, Token));
        Assert.Single(fixture.Events, e => e.StartsWith("Delay", StringComparison.Ordinal));
        Assert.DoesNotContain("Yield", fixture.Events);
    }

    /// <summary>
    ///     File B replaces file A during the first expansion wait: nothing more is published. Catches a check after the
    ///     waits of the old SelectAndScrollToNodeAsync that was never made (it ran to the end on a detached tree).
    /// </summary>
    [Fact]
    public async Task A_replacement_during_expansion_stops_before_the_tree_selection()
    {
        var fixture = new Fixture(loaded: 200, count: 1_000, targetIndex: 450);
        var hold = fixture.Pause.HoldAt(1);
        var run = fixture.RevealAsync();
        await hold.Entered.WaitAsync(Deadline, Token);

        fixture.Authority.RenewSource();
        hold.Release();

        Assert.Equal(RecordNavigationOutcome.Superseded, await run.WaitAsync(Deadline, Token));
        Assert.DoesNotContain("Take", fixture.Events);
        Assert.DoesNotContain("Select", fixture.Events);
    }

    /// <summary>
    ///     A newer request in the same file during realization: the reveal stops and hands rows 400 to 999 back to the
    ///     scroll loader. Catches a reveal that keeps selecting, and one that drops the remainder (the rest of the
    ///     group could never be scrolled to).
    /// </summary>
    [Fact]
    public async Task A_newer_request_during_realization_hands_the_remainder_back()
    {
        var fixture = new Fixture(loaded: 200, count: 1_000, targetIndex: 450);
        var hold = fixture.Pause.HoldAt(3);
        var run = fixture.RevealAsync();
        await hold.Entered.WaitAsync(Deadline, Token);

        fixture.Authority.Begin();
        hold.Release();

        Assert.Equal(RecordNavigationOutcome.Superseded, await run.WaitAsync(Deadline, Token));
        Assert.Contains("ReturnRemainder 400", fixture.Events);
        Assert.DoesNotContain("Select", fixture.Events);
        Assert.Equal(200, fixture.Realized);
    }

    /// <summary>
    ///     A replacement during realization: nothing is handed back to a tree that no longer exists. Catches a
    ///     remainder registered on a detached tree item.
    /// </summary>
    [Fact]
    public async Task A_replacement_during_realization_hands_nothing_back()
    {
        var fixture = new Fixture(loaded: 200, count: 1_000, targetIndex: 450);
        var hold = fixture.Pause.HoldAt(3);
        var run = fixture.RevealAsync();
        await hold.Entered.WaitAsync(Deadline, Token);

        fixture.Authority.RenewSource();
        hold.Release();

        Assert.Equal(RecordNavigationOutcome.Superseded, await run.WaitAsync(Deadline, Token));
        Assert.DoesNotContain(fixture.Events, e => e.StartsWith("ReturnRemainder", StringComparison.Ordinal));
    }

    /// <summary>
    ///     A reveal whose ticket is already retired shows nothing. Catches a check made only after the waits.
    /// </summary>
    [Fact]
    public async Task A_retired_ticket_never_shows_the_record()
    {
        var fixture = new Fixture(loaded: 200, count: 1_000, targetIndex: 450);
        fixture.Authority.Begin();

        Assert.Equal(RecordNavigationOutcome.Superseded, await fixture.RevealAsync().WaitAsync(Deadline, Token));
        Assert.Empty(fixture.Events);
    }

    /// <summary>
    ///     A container that never realizes: three tries, 100 ms apart, as before. Catches a changed retry rule.
    /// </summary>
    [Fact]
    public async Task Bring_into_view_is_tried_three_times()
    {
        var fixture = new Fixture(loaded: 0, count: 0, targetIndex: -1, expanded: true, pending: false,
            bringSucceeds: false);

        Assert.Equal(RecordNavigationOutcome.Revealed, await fixture.RevealAsync().WaitAsync(Deadline, Token));
        Assert.Equal(3, fixture.Events.Count(e => e == "Bring"));
        Assert.Equal(3, fixture.Events.Count(e => e == "Delay 100"));
    }

    /// <summary>
    ///     Target index 2,001 jumps through the filter; 2,000 realizes rows 200 to 2,049 with 9 yields (1,850 rows,
    ///     one yield per 200). Catches the boundary moved from "greater than 2,000".
    /// </summary>
    /// <param name="targetIndex">The target's index in its group.</param>
    /// <param name="jumps">Whether the reveal jumps.</param>
    [Theory]
    [InlineData(2_001, true)]
    [InlineData(2_000, false)]
    public async Task A_deep_target_jumps_through_the_filter(int targetIndex, bool jumps)
    {
        var fixture = new Fixture(loaded: 200, count: 3_000, targetIndex: targetIndex);

        var outcome = await fixture.RevealAsync().WaitAsync(Deadline, Token);

        Assert.Equal(jumps ? RecordNavigationOutcome.Jumped : RecordNavigationOutcome.Revealed, outcome);
        Assert.Equal(jumps ? 0 : 1_850, fixture.Realized);
        Assert.Equal(jumps ? 0 : 9, fixture.Events.Count(e => e == "Yield"));
    }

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
    }

    /// <summary>Counts pauses from 1; the armed one waits on its gate, every other completes at once.</summary>
    private sealed class FakePause(List<string> events) : IRecordNavigationPause
    {
        private readonly Dictionary<int, Gate> _holds = [];
        private int _count;

        public Gate HoldAt(int pause)
        {
            var gate = new Gate();
            _holds[pause] = gate;
            return gate;
        }

        public Task DelayAsync(int milliseconds)
        {
            events.Add("Delay " + milliseconds);
            return Next();
        }

        public Task YieldAsync()
        {
            events.Add("Yield");
            return Next();
        }

        private Task Next() => _holds.TryGetValue(++_count, out var gate) ? gate.Wait() : Task.CompletedTask;
    }

    private sealed class Item(string content)
    {
        public string Content { get; } = content;

        public bool Expanded { get; set; }
    }

    private sealed class Fixture : IRecordTreeSurface<string, Item>
    {
        private readonly Item _category;
        private readonly Item _type;
        private readonly Item _record = new("R");
        private readonly bool _pending;
        private readonly bool _bringSucceeds;
        private readonly int _loaded;
        private readonly int _count;
        private readonly int _targetIndex;

        public Fixture(int loaded, int count, int targetIndex, bool expanded = false, bool pending = true,
            bool bringSucceeds = true)
        {
            _category = new Item("C") { Expanded = expanded };
            _type = new Item("T") { Expanded = expanded };
            _loaded = loaded;
            _count = count;
            _targetIndex = targetIndex;
            _pending = pending;
            _bringSucceeds = bringSucceeds;
            Pause = new FakePause(Events);
            Ticket = Authority.Begin();
        }

        public List<string> Events { get; } = [];

        public RecordNavigationAuthority Authority { get; } = new();

        public RecordNavigationTicket Ticket { get; }

        public FakePause Pause { get; }

        public int Realized { get; private set; }

        public bool HasTree => true;

        public Task<RecordNavigationOutcome> RevealAsync() =>
            RecordTreeReveal.RevealAsync(this, Pause, Authority, Ticket, "R");

        public void ShowRecord(string record) => Events.Add("ShowRecord " + record);

        public void ClearSearchFilter() => Events.Add("ClearSearchFilter");

        public bool TryFindParents(string record, out string? category, out string? type)
        {
            category = "C";
            type = "T";
            return true;
        }

        public Item? FindRoot(string category) => category == "C" ? _category : null;

        public Item? FindChild(Item parent, string content) =>
            ReferenceEquals(parent, _category) && content == "T" ? _type : null;

        public bool ExpandNow(Item item)
        {
            if (item.Expanded)
            {
                return false;
            }

            item.Expanded = true;
            Events.Add("Expand " + item.Content);
            return true;
        }

        public IRecordRealization? TakePendingRealization(Item typeItem, string target)
        {
            if (!_pending)
            {
                return null;
            }

            Events.Add("Take");
            return new Rows(this);
        }

        public bool TryJumpViaFilter(string target)
        {
            Events.Add("Jump");
            return true;
        }

        public void UpdateLayout() => Events.Add("Layout");

        public Item? FindRecordItem(Item typeItem, string target, out int index)
        {
            index = Math.Max(0, _targetIndex);
            return _record;
        }

        public void SelectItem(Item item) => Events.Add("Select");

        public bool ScrollNear(Item categoryItem, Item typeItem, int recordIndex)
        {
            Events.Add("Scroll");
            return true;
        }

        public bool TryBringIntoView(Item item)
        {
            Events.Add("Bring");
            return _bringSucceeds;
        }

        private sealed class Rows(Fixture owner) : IRecordRealization
        {
            public int Loaded => owner._loaded;

            public int Count => owner._count;

            public int TargetIndex => owner._targetIndex;

            public void Realize(int index) => owner.Realized++;

            public void ReturnRemainder(int realizedUntil) => owner.Events.Add("ReturnRemainder " + realizedUntil);
        }
    }
}
