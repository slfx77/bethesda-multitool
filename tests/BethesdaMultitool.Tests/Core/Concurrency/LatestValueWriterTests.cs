using BethesdaMultitool.Core.Concurrency;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Concurrency;

/// <summary>
///     Pins the chained latest-value writer that keeps the gallery's Include subfolders choice and its Details sort in
///     the workflow store (ASSET-RECURSIVE M1). Each write is a TaskCompletionSource the test completes by hand, so no
///     test depends on timing: a write "ends" exactly when the test says so.
/// </summary>
public sealed class LatestValueWriterTests
{
    /// <summary>The writes of "off" then "on".</summary>
    private static readonly bool[] OffThenOn = [false, true];

    /// <summary>One write of "off".</summary>
    private static readonly bool[] OnlyOff = [false];

    /// <summary>Three numbers written in order.</summary>
    private static readonly int[] OneTwoThree = [1, 2, 3];

    /// <summary>
    ///     The stored value is on; the person turns it off and on again before the first write ends. Both writes run,
    ///     in order, and "on" is written last. Near miss: comparing with the last value WRITTEN (still on while "off"
    ///     is running), which queues nothing for "on" and leaves "off" in the store.
    /// </summary>
    [Fact]
    public Task OffThenOnBeforeTheFirstWriteEnds_WritesOnLast() => WithoutContext(async () =>
    {
        var store = new HandStore();
        var writer = new LatestValueWriter<bool>(store.Write, store.Failed);
        writer.SetStored(true);

        Assert.True(writer.Queue(false));
        Assert.True(writer.Queue(true));
        Assert.Single(store.Started);

        store.Finish(0);
        Assert.Equal(OffThenOn, store.Started);
        store.Finish(1);
        await writer.Tail;

        Assert.True(store.Value);
        Assert.Empty(store.Failures);
    });

    /// <summary>The same value twice queues one write; the stored one queues none. Near miss: one per click.</summary>
    [Fact]
    public Task TheSameValueTwice_QueuesOnce() => WithoutContext(async () =>
    {
        var store = new HandStore();
        var writer = new LatestValueWriter<bool>(store.Write, store.Failed);
        writer.SetStored(true);

        Assert.False(writer.Queue(true));
        Assert.True(writer.Queue(false));
        Assert.False(writer.Queue(false));
        store.Finish(0);
        await writer.Tail;
        Assert.False(writer.Queue(false));

        Assert.Equal(OnlyOff, store.Started);
    });

    /// <summary>
    ///     A value queued before the stored value is known wins: the stored value read later does not hide it. Near
    ///     miss: SetStored overwriting the last queued value, so choosing the stored value again would write nothing.
    /// </summary>
    [Fact]
    public Task AValueQueuedBeforeTheStoredOneIsKnown_IsKept() => WithoutContext(async () =>
    {
        var store = new HandStore();
        var writer = new LatestValueWriter<bool>(store.Write, store.Failed);

        Assert.True(writer.Queue(false));
        writer.SetStored(true);
        Assert.False(writer.Queue(false));
        store.Finish(0);
        await writer.Tail;

        Assert.Equal(OnlyOff, store.Started);
        Assert.True(writer.Queue(true));
    });

    /// <summary>
    ///     A failed write is reported and does not stop the next one; the failed value can be queued again. Near
    ///     misses: a fault that breaks the chain (the second write never starts, the tail faults) and a failed value
    ///     that still counts as queued.
    /// </summary>
    [Fact]
    public Task AFailedWrite_IsReportedAndDoesNotBlockTheNext() => WithoutContext(async () =>
    {
        var store = new HandStore();
        var writer = new LatestValueWriter<bool>(store.Write, store.Failed);
        writer.SetStored(true);

        Assert.True(writer.Queue(false));
        Assert.True(writer.Queue(true));
        store.Fail(0, new IOException("locked"));
        Assert.Equal(OffThenOn, store.Started);
        store.Finish(1);
        await writer.Tail;

        Assert.Equal("locked", Assert.Single(store.Failures).Message);
        Assert.True(store.Value);
        Assert.True(writer.Queue(false));
        store.Fail(2, new IOException("again"));
        await writer.Tail;
        Assert.True(writer.Queue(false));
        Assert.Equal(4, store.Started.Count);
    });

    /// <summary>
    ///     Awaiting the tail waits for every queued write, not only the first or the newest one started. Near miss: a
    ///     tail that is the newest write's own task without the chain behind it.
    /// </summary>
    [Fact]
    public Task TheTail_WaitsForEveryQueuedWrite() => WithoutContext(async () =>
    {
        var store = new HandStore();
        var writer = new LatestValueWriter<int>(store.WriteNumber, store.Failed);

        Assert.True(writer.Queue(1));
        Assert.True(writer.Queue(2));
        Assert.True(writer.Queue(3));
        var tail = writer.Tail;

        Assert.False(tail.IsCompleted);
        store.Finish(0);
        Assert.False(tail.IsCompleted);
        store.Finish(1);
        Assert.False(tail.IsCompleted);
        store.Finish(2);
        await tail;
        Assert.Equal(OneTwoThree, store.Numbers);
    });

    /// <summary>
    ///     Runs a test body with no synchronization context, so the writer's continuations run inline when the test
    ///     ends a write: the next write has started by the time the test's next line runs.
    /// </summary>
    private static Task WithoutContext(Func<Task> body) => Task.Run(body, TestContext.Current.CancellationToken);

    /// <summary>A store whose writes the test ends by hand, one TaskCompletionSource per write.</summary>
    private sealed class HandStore
    {
        private readonly List<(TaskCompletionSource Write, Action Done)> _writes = [];

        /// <summary>The boolean values whose writes have started, in order.</summary>
        internal List<bool> Started { get; } = [];

        /// <summary>The numbers whose writes have started, in order.</summary>
        internal List<int> Numbers { get; } = [];

        /// <summary>The failures the writer reported.</summary>
        internal List<Exception> Failures { get; } = [];

        /// <summary>The value of the last write that ended well.</summary>
        internal bool? Value { get; private set; }

        /// <summary>Starts one boolean write; it ends when the test says so.</summary>
        internal Task Write(bool value)
        {
            Started.Add(value);
            return Begin(() => Value = value);
        }

        /// <summary>Starts one number write; it ends when the test says so.</summary>
        internal Task WriteNumber(int value)
        {
            Numbers.Add(value);
            return Begin(static () => { });
        }

        /// <summary>Records a reported failure.</summary>
        internal void Failed(Exception failure) => Failures.Add(failure);

        /// <summary>Ends write <paramref name="index" /> well.</summary>
        internal void Finish(int index)
        {
            _writes[index].Done();
            _writes[index].Write.SetResult();
        }

        /// <summary>Ends write <paramref name="index" /> with a failure.</summary>
        internal void Fail(int index, Exception failure) => _writes[index].Write.SetException(failure);

        private Task Begin(Action done)
        {
            var write = new TaskCompletionSource();
            _writes.Add((write, done));
            return write.Task;
        }
    }
}
