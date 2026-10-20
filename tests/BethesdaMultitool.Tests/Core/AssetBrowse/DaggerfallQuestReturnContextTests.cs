using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The way back to a quest page a place or movie link left: valid only for the exact live opening it came from
///     (never for another opening of an identical tree), taken once, replaced by a newer relay, dropped when stale; and
///     the restore that waits for a Data record applies to its own node or DQST record only.
/// </summary>
public sealed class DaggerfallQuestReturnContextTests
{
    private static readonly DaggerfallQuestPageState QuestTop =
        new(DaggerfallQuestPageMode.Quest, new DaggerfallQuestPageAnchor(0, null));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     Two openings of identical trees: the context is valid for its own only, and not after a replacement retired
    ///     it. ⛔ Rival: a name or path identity, which the second opening would satisfy.
    /// </summary>
    [Fact]
    public async Task IsValidFor_OnlyTheExactOpenOpening()
    {
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(Source(), Token);
        var first = browser.Current!;
        await using var otherBrowser = new BrowserSession();
        await otherBrowser.ReplaceAsync(Source(), Token);
        var context = Context(first, "S0000002");

        Assert.True(context.IsValidFor(first));
        Assert.False(context.IsValidFor(otherBrowser.Current));
        Assert.False(context.IsValidFor(null));
        await browser.ReplaceAsync(Source(), Token);
        Assert.False(context.IsValidFor(first));
        Assert.False(context.IsValidFor(browser.Current));
    }

    /// <summary>
    ///     The slot keeps the newest context, gives it up once, and drops one whose opening is not the current one.
    /// </summary>
    [Fact]
    public async Task Slot_TakesOnce_ReplacesAndDropsStaleContexts()
    {
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(Source(), Token);
        var current = browser.Current!;
        await using var otherBrowser = new BrowserSession();
        await otherBrowser.ReplaceAsync(Source(), Token);
        var slot = new DaggerfallQuestReturnSlot();
        var first = Context(current, "S0000002");
        var second = Context(current, "S0000977");
        var third = Context(current, "P0B10L08");

        slot.Set(first);
        Assert.Same(first, slot.Peek(current));
        slot.Set(second);
        Assert.Same(second, slot.TryTake(current));
        Assert.Null(slot.TryTake(current));
        slot.Set(third);
        Assert.Null(slot.TryTake(otherBrowser.Current));
        Assert.Null(slot.Peek(current));
        slot.Set(first);
        slot.Clear();
        Assert.Null(slot.Peek(current));
    }

    /// <summary>
    ///     The context carries the host, the quest, its leaf, the record, the mode and the anchor unchanged.
    /// </summary>
    [Fact]
    public async Task TheContextCarriesHostModeAndAnchor()
    {
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(Source(), Token);
        var snapshot = browser.Current!;
        var slot = new DaggerfallQuestReturnSlot();
        var state = new DaggerfallQuestPageState(DaggerfallQuestPageMode.Fields,
            new DaggerfallQuestPageAnchor(512.5, 3));
        slot.Set(new DaggerfallQuestReturnContext(snapshot, DaggerfallQuestPageHostKind.Data, "S0000002",
            "S0000002.QBN", 0x0F123456, state));

        var context = slot.TryTake(snapshot)!;

        Assert.Same(snapshot, context.Snapshot);
        Assert.Equal(DaggerfallQuestPageHostKind.Data, context.Host);
        Assert.Equal("S0000002", context.QuestName);
        Assert.Equal("S0000002.QBN", context.SelectedPath);
        Assert.Equal(0x0F123456u, context.RecordFormId);
        Assert.Equal(DaggerfallQuestPageMode.Fields, context.State.Mode);
        Assert.Equal(512.5, context.State.Anchor.VerticalOffset, 6);
        Assert.Equal(3, context.State.Anchor.Occurrence);
    }

    /// <summary>
    ///     A history restore applies to exactly its node; the way back's FormID restore applies only to the DQST record
    ///     with that FormID. ⛔ Rivals: a FormID match on a record of another type (a DLOC with the same FormID), or a
    ///     history restore matching another node of the same record.
    /// </summary>
    [Fact]
    public void PendingRestore_MatchesItsNodeOrItsQuestRecordOnly()
    {
        var quest = Record(DaggerfallRecordSource.QuestRecordType, "S0000002", 0x0F000002);
        var node = new object();
        var history = DaggerfallQuestPendingRestore.ForNode(node, QuestTop);
        var back = DaggerfallQuestPendingRestore.ForRecord(0x0F000002, QuestTop);

        Assert.True(history.Matches(node, quest));
        Assert.False(history.Matches(new object(), quest));
        Assert.True(back.Matches(new object(), quest));
        Assert.False(back.Matches(node, Record(DaggerfallRecordSource.LocationRecordType, "S0000002", 0x0F000002)));
        Assert.False(back.Matches(node, Record(DaggerfallRecordSource.QuestRecordType, "S0000003", 0x0F000003)));
        Assert.False(back.Matches(node, Record(DaggerfallRecordSource.QuestRecordType, null, 0x0F000002)));
        Assert.False(back.Matches(node, null));
        Assert.Same(QuestTop, back.State);
    }

    private static GenericEsmRecord Record(string type, string? editorId, uint formId)
    {
        return new GenericEsmRecord { RecordType = type, EditorId = editorId, FormId = formId };
    }

    private static DaggerfallQuestReturnContext Context(BrowserSnapshot snapshot, string quest)
    {
        return new DaggerfallQuestReturnContext(snapshot, DaggerfallQuestPageHostKind.Assets, quest, quest + ".QBN", 0,
            QuestTop);
    }

    /// <summary>A Daggerfall-profiled opening of one quest; every call is a new opening of the same tree.</summary>
    private static BethesdaBrowseSource Source()
    {
        var files = new FakeGameFileSystem(("S0000002.QBN", 1), ("S0000977.QRC", 2));
        return new BethesdaBrowseSource(new AssetBrowseSession(files, "return", "return",
            AssetTreeBuilder.Build(files, "return"), GameProfiles.For(BethesdaGame.Daggerfall)));
    }
}
