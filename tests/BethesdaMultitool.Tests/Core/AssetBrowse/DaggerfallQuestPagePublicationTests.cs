using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Inspection;
using Xunit;
using static BethesdaMultitool.Tests.Core.AssetBrowse.DaggerfallQuestPreviewSourceTests;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Every decision a quest page host makes about its own page, over real prepared previews and real openings: which
///     opening the page acts for, whether a show leaves it alone, what a finished run publishes (success and failure
///     through one gate, late and stale results and those of a retiring service included) and what a followed link
///     does. The App hosts only act on these answers, so each test names the rival it catches.
/// </summary>
public sealed class DaggerfallQuestPagePublicationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     A page acts for the pane's opening only while it is also Explore's: not once Explore began retiring it, not
    ///     for another opening. ⛔ Rival: the pane's opening alone (a page of a closing source would still publish).
    /// </summary>
    [Fact]
    public async Task CurrentOf_IsThePanesOpeningWhileItIsExplores()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var other = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        var snapshot = fixture.Browser.Current!;

        Assert.Same(snapshot, DaggerfallQuestPagePublication.CurrentOf(snapshot, snapshot));
        Assert.Null(DaggerfallQuestPagePublication.CurrentOf(snapshot, null));
        Assert.Null(DaggerfallQuestPagePublication.CurrentOf(null, snapshot));
        Assert.Null(DaggerfallQuestPagePublication.CurrentOf(snapshot, other.Browser.Current));
    }

    /// <summary>
    ///     A show of the request in flight, or of the presented page, changes nothing; the same request after it ended
    ///     on a status document (Busy) is prepared again, and so is any other leaf, policy or opening. ⛔ Rival: leaving
    ///     every shown request alone (a Busy page could never be retried).
    /// </summary>
    [Fact]
    public async Task LeavesAlone_OnlyARequestInFlightOrPresented()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var other = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        var snapshot = fixture.Browser.Current!;
        var node = fixture.Node("A.QRC");
        var policy = DaggerfallQuestLinkPolicy.All;
        var request = new DaggerfallQuestPageRequest(snapshot, node, policy) { Preparing = true };

        Assert.True(DaggerfallQuestPagePublication.LeavesAlone(request, false, snapshot, node, policy));
        request.Preparing = false;
        Assert.True(DaggerfallQuestPagePublication.LeavesAlone(request, true, snapshot, node, policy));
        Assert.False(DaggerfallQuestPagePublication.LeavesAlone(request, false, snapshot, node, policy));
        Assert.False(DaggerfallQuestPagePublication.LeavesAlone(request, true, snapshot, fixture.Node("B.QRC"),
            policy));
        Assert.False(DaggerfallQuestPagePublication.LeavesAlone(request, true, snapshot, node,
            policy with { Records = false }));
        Assert.False(DaggerfallQuestPagePublication.LeavesAlone(request, true, other.Browser.Current!, node, policy));
        Assert.False(DaggerfallQuestPagePublication.LeavesAlone(null, true, snapshot, node, policy));
    }

    /// <summary>
    ///     Only the latest run of the request the host shows publishes: a superseded run, a run a later one or a cancel
    ///     overtook (a late error included) and a run of a request the host no longer shows change nothing, even when
    ///     their opening is no longer current or their service began retiring. ⛔ Rivals: no latest check (the late
    ///     error would replace the newer page), no request identity check, or clearing before ignoring (a late result
    ///     would wipe a newer page).
    /// </summary>
    [Fact]
    public async Task Decide_PublishesOnlyTheLatestRunOfTheShownRequest()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var other = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        var snapshot = fixture.Browser.Current!;
        var prepared = Prepared(await Wait(fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token)));
        var failed = new DaggerfallQuestPreparationResult(1, null, new IOException("Controlled late failure."), false);
        var superseded = new DaggerfallQuestPreparationResult(1, null, null, true);

        Assert.Equal(DaggerfallQuestPublication.Page,
            DaggerfallQuestPagePublication.Decide(prepared, true, true, true, snapshot, snapshot));
        Assert.Equal(DaggerfallQuestPublication.Ignore,
            DaggerfallQuestPagePublication.Decide(superseded, true, true, true, snapshot, snapshot));
        Assert.Equal(DaggerfallQuestPublication.Ignore,
            DaggerfallQuestPagePublication.Decide(prepared, false, true, true, snapshot, snapshot));
        Assert.Equal(DaggerfallQuestPublication.Ignore,
            DaggerfallQuestPagePublication.Decide(failed, false, true, true, snapshot, snapshot));
        Assert.Equal(DaggerfallQuestPublication.Ignore,
            DaggerfallQuestPagePublication.Decide(prepared, true, false, true, snapshot, snapshot));
        Assert.Equal(DaggerfallQuestPublication.Ignore,
            DaggerfallQuestPagePublication.Decide(prepared, false, true, true, snapshot, other.Browser.Current));
        Assert.Equal(DaggerfallQuestPublication.Ignore,
            DaggerfallQuestPagePublication.Decide(failed, false, true, false, snapshot, snapshot));
    }

    /// <summary>
    ///     The latest run of a request whose opening is no longer current (another opening, Explore retiring it, the
    ///     opening retired) clears the page, success and failure alike. ⛔ Rival: no current-opening check (a stale page
    ///     with live links, or a stale fault, would be published).
    /// </summary>
    [Fact]
    public async Task Decide_ClearsThePageOfAnOpeningNoLongerCurrent()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var other = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        var snapshot = fixture.Browser.Current!;
        var prepared = Prepared(await Wait(fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token)));
        var failed = new DaggerfallQuestPreparationResult(1, null, new IOException("Controlled failure."), false);

        Assert.Equal(DaggerfallQuestPublication.Clear,
            DaggerfallQuestPagePublication.Decide(prepared, true, true, true, snapshot, other.Browser.Current));
        Assert.Equal(DaggerfallQuestPublication.Clear,
            DaggerfallQuestPagePublication.Decide(prepared, true, true, true, snapshot, null));
        Assert.Equal(DaggerfallQuestPublication.Clear,
            DaggerfallQuestPagePublication.Decide(failed, true, true, true, snapshot, null));
        await fixture.Browser.DisposeAsync();
        Assert.Equal(DaggerfallQuestPublication.Clear,
            DaggerfallQuestPagePublication.Decide(prepared, true, true, true, snapshot, snapshot));
    }

    /// <summary>
    ///     For the live opening, a preparation that produced no quest shows its status, a fault shows the fault, and a
    ///     prepared preview stamped for another opening or generation (or carrying no document) shows the stale
    ///     message, never its page. ⛔ Rival: publishing every prepared preview (another opening's links would be live).
    /// </summary>
    [Fact]
    public async Task Decide_ShowsTheStatusTheFaultOrTheStaleMessage()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        var snapshot = fixture.Browser.Current!;
        var preview = await Wait(fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token));
        var failed = new DaggerfallQuestPreparationResult(1, null, new IOException("Controlled failure."), false);

        Assert.Equal(DaggerfallQuestPublication.Status, DaggerfallQuestPagePublication.Decide(
            Prepared(preview with { Status = DaggerfallQuestPreparationStatus.Busy }), true, true, true, snapshot,
            snapshot));
        Assert.Equal(DaggerfallQuestPublication.Failure,
            DaggerfallQuestPagePublication.Decide(failed, true, true, true, snapshot, snapshot));
        Assert.Equal(DaggerfallQuestPublication.Stale, DaggerfallQuestPagePublication.Decide(
            Prepared(preview with { SourceId = "another opening" }), true, true, true, snapshot, snapshot));
        Assert.Equal(DaggerfallQuestPublication.Stale, DaggerfallQuestPagePublication.Decide(
            Prepared(preview with { SourceGeneration = snapshot.Generation + 1 }), true, true, true, snapshot,
            snapshot));
        Assert.Equal(DaggerfallQuestPublication.Stale, DaggerfallQuestPagePublication.Decide(
            Prepared(preview with { Document = null }), true, true, true, snapshot, snapshot));
    }

    /// <summary>
    ///     A source replacement that fails after Explore began retiring the quest previews attaches the same opening
    ///     again, never its retiring service. The run that retirement canceled (held at the service's scheduling
    ///     boundary until then, so the cancellation is deterministic) is a failure, not a supersession, of a live
    ///     opening; it clears the page, as the service's Retired refusal and a page it prepared do, and the opening's
    ///     new service publishes again. ⛔ Rival: the opening check alone (the retirement's cancellation would be
    ///     shown, and logged, as a fault).
    /// </summary>
    [Fact]
    public async Task Decide_ClearsWhatARetiringServiceReturns_AfterAFailedReplacementAttachesItsOpeningAgain()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var owner = new DaggerfallQuestPreviewOwner();
        await using var preparation = new DaggerfallQuestPreparation();
        var snapshot = fixture.Browser.Current!;
        owner.Attach(snapshot);
        var service = owner.For(snapshot)!;
        var prepared = Prepared(await Wait(service.PrepareAsync(fixture.Node("B.QRC"), Token)));
        var context = new HeldContext();
        var previous = SynchronizationContext.Current;
        Task<DaggerfallQuestPreparationResult> run;
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            run = preparation.RunAsync(service, fixture.Node("A.QRC"), DaggerfallQuestLinkPolicy.All);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }

        owner.BeginRetire();
        context.ReleaseOne();
        // The replacement failed: Explore attaches the opening that is still current again.
        owner.Attach(snapshot);
        var canceled = await Wait(run);
        var refused = Prepared(await Wait(service.PrepareAsync(fixture.Node("B.QRC"), Token)));
        var current = DaggerfallQuestPagePublication.CurrentOf(snapshot, owner.Current);
        var serviceCurrent = owner.IsCurrent(service);

        Assert.IsAssignableFrom<OperationCanceledException>(canceled.Failure);
        Assert.False(canceled.Superseded);
        Assert.True(preparation.IsLatest(canceled.Version));
        Assert.Same(snapshot, current);
        Assert.False(serviceCurrent);
        Assert.Equal(DaggerfallQuestPublication.Failure,
            DaggerfallQuestPagePublication.Decide(canceled, true, true, true, snapshot, current));
        Assert.Equal(DaggerfallQuestPublication.Clear,
            DaggerfallQuestPagePublication.Decide(canceled, true, true, serviceCurrent, snapshot, current));
        Assert.Equal(DaggerfallQuestPreparationStatus.Retired, refused.Preview!.Status);
        Assert.Equal(DaggerfallQuestPublication.Clear,
            DaggerfallQuestPagePublication.Decide(refused, true, true, serviceCurrent, snapshot, current));
        Assert.Equal(DaggerfallQuestPublication.Clear,
            DaggerfallQuestPagePublication.Decide(prepared, true, true, serviceCurrent, snapshot, current));
        var next = owner.For(snapshot)!;
        var again = Prepared(await Wait(next.PrepareAsync(fixture.Node("B.QRC"), Token)));
        Assert.NotSame(service, next);
        Assert.Equal(DaggerfallQuestPublication.Page,
            DaggerfallQuestPagePublication.Decide(again, true, true, owner.IsCurrent(next), snapshot, current));
    }

    /// <summary>
    ///     A followed link of the shown page relays a movie, opens a record in Data and not in Assets, and says it is
    ///     stale once its opening is no longer the current, live one; another document's occurrence, a status page and
    ///     a page without a quest ignore it. ⛔ Rivals: no stale check (a retired opening's link would still relay), or
    ///     no domain check (another document's occurrence would open this page's target).
    /// </summary>
    [Fact]
    public async Task Follow_ActsOnlyForTheShownPageOfTheCurrentOpening()
    {
        using var directory = new PreviewDirectory();
        directory.Write("A.QBN", DaggerfallQbnFixture.Build(new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [DaggerfallQbnFixture.State(0, false, 0, DaggerfallQbnFixture.Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                DaggerfallQbnFixture.ActionRecord(50, 2, -1, DaggerfallQbnFixture.Reference(9, 0),
                    DaggerfallQbnFixture.Immediate(7))
            ]
        }));
        directory.Write("A.QRC", PreviewFixture.Text("readable"u8.ToArray()));
        directory.Write("ANIM0007.VID", [1]);
        await using var fixture = await PreviewFixture.CreateAsync(new LooseFileSystem(directory.Path));
        await using var other = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        var snapshot = fixture.Browser.Current!;
        var preview = await Wait(fixture.Previews.PrepareAsync(fixture.Node("A.QRC"), Token));
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, preview.Status);
        var document = preview.Document!;
        var movie = Occurrence(document, DaggerfallQuestLinkKind.Asset);
        var record = Occurrence(document, DaggerfallQuestLinkKind.Record);
        var foreign = new InspectionTarget(new InspectionDomain(new object(), snapshot.Generation, "A",
            DaggerfallQuestDocument.Provider, DaggerfallQuestDocument.Granularity, 1), 0);

        var relayed = DaggerfallQuestPagePublication.Follow(DaggerfallQuestPageHostKind.Assets, preview, movie,
            snapshot, snapshot);
        var stale = DaggerfallQuestPagePublication.Follow(DaggerfallQuestPageHostKind.Data, preview, record, snapshot,
            other.Browser.Current);

        Assert.Equal(DaggerfallQuestLinkAction.Relay, relayed.Action);
        Assert.Same(document.TargetOf(movie), relayed.Target);
        Assert.Equal(DaggerfallQuestLinkAction.NavigateRecord, DaggerfallQuestPagePublication.Follow(
            DaggerfallQuestPageHostKind.Data, preview, record, snapshot, snapshot).Action);
        Assert.Equal(DaggerfallQuestLinkAction.NotAvailable, DaggerfallQuestPagePublication.Follow(
            DaggerfallQuestPageHostKind.Assets, preview, record, snapshot, snapshot).Action);
        Assert.Equal(DaggerfallQuestLinkAction.Stale, stale.Action);
        Assert.Same(document.TargetOf(record), stale.Target);
        Assert.Equal(DaggerfallQuestLinkAction.Stale, DaggerfallQuestPagePublication.Follow(
            DaggerfallQuestPageHostKind.Data, preview, record, snapshot, null).Action);
        Assert.Same(DaggerfallQuestFollowedLink.Ignored, DaggerfallQuestPagePublication.Follow(
            DaggerfallQuestPageHostKind.Data, preview, foreign, snapshot, snapshot));
        Assert.Same(DaggerfallQuestFollowedLink.Ignored, DaggerfallQuestPagePublication.Follow(
            DaggerfallQuestPageHostKind.Data, null, record, snapshot, snapshot));
        Assert.Same(DaggerfallQuestFollowedLink.Ignored, DaggerfallQuestPagePublication.Follow(
            DaggerfallQuestPageHostKind.Data, preview with { Quest = null }, record, snapshot, snapshot));
        await fixture.Browser.DisposeAsync();
        Assert.Equal(DaggerfallQuestLinkAction.Stale, DaggerfallQuestPagePublication.Follow(
            DaggerfallQuestPageHostKind.Data, preview, record, snapshot, snapshot).Action);
    }

    /// <summary>A finished run that returned a preview.</summary>
    private static DaggerfallQuestPreparationResult Prepared(DaggerfallQuestPreview preview)
    {
        return new DaggerfallQuestPreparationResult(1, preview, null, false);
    }

    /// <summary>The first navigable occurrence of a kind on a page.</summary>
    private static InspectionTarget Occurrence(DaggerfallQuestDocument document, DaggerfallQuestLinkKind kind)
    {
        return document.Document.Links.Select(link => link.Target).OfType<InspectionTarget>()
            .First(target => document.TargetOf(target).Kind == kind);
    }
}
