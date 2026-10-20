using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Browsing;
using Xunit;
using static BethesdaMultitool.Tests.Core.AssetBrowse.DaggerfallQuestPreviewSourceTests;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Explore's quest preview services: one per current Daggerfall opening and shared by both panes (one index build),
///     retired before the source is replaced (the retirement begun before the panes drain, closing the service's
///     admission at once, and completed after), a service whose disposal failed retained and retried until it retires,
///     and a service current only until its retirement begins.
/// </summary>
public sealed class DaggerfallQuestPreviewOwnerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The current Daggerfall opening gets one service, the same one every time; another opening, a source of
    ///     another game and a retired opening get none. ⛔ Rival: a service per call (an index build per page).
    /// </summary>
    [Fact]
    public async Task For_OneServicePerCurrentDaggerfallOpening()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var other = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var owner = new DaggerfallQuestPreviewOwner();
        var snapshot = fixture.Browser.Current!;
        owner.Attach(snapshot);

        var service = owner.For(snapshot);

        Assert.NotNull(service);
        Assert.Same(service, owner.For(snapshot));
        Assert.Null(owner.For(other.Browser.Current));
        Assert.Null(owner.For(null));
        await fixture.Browser.DisposeAsync();
        Assert.Null(owner.For(snapshot));

        var arenaFiles = new PreviewFilesystem();
        await using var arena = new BrowserSession();
        await arena.ReplaceAsync(new BethesdaBrowseSource(new AssetBrowseSession(arenaFiles, "arena", "arena",
            AssetTreeBuilder.Build(arenaFiles, "arena"), GameProfiles.For(BethesdaGame.Arena))), Token);
        await using var arenaOwner = new DaggerfallQuestPreviewOwner();
        arenaOwner.Attach(arena.Current!);
        Assert.Null(arenaOwner.For(arena.Current));
    }

    /// <summary>Retiring disposes the service and forgets the opening; the next opening gets a new service.</summary>
    [Fact]
    public async Task Retire_DisposesAndForgets_AndANewOpeningGetsANewService()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var next = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var owner = new DaggerfallQuestPreviewOwner();
        var snapshot = fixture.Browser.Current!;
        owner.Attach(snapshot);
        var service = owner.For(snapshot)!;

        Assert.Null(await owner.RetireAsync());

        Assert.True(service.IsRetired);
        Assert.Null(owner.Current);
        Assert.Equal(0, owner.RetainedCount);
        Assert.Null(owner.For(snapshot));
        owner.Attach(next.Browser.Current!);
        var replacement = owner.For(next.Browser.Current);
        Assert.NotNull(replacement);
        Assert.NotSame(service, replacement);
    }

    /// <summary>
    ///     A service whose final lease cleanup keeps failing (the operation's two attempts and the service disposal's
    ///     third) is retained, not retired, and its failure returned; the next retirement makes the fourth attempt and
    ///     retires it. ⛔ Rival: dropping the service after a failed disposal (it would never be retried).
    /// </summary>
    [Fact]
    public async Task Retire_KeepsAFailedServiceAndRetriesIt()
    {
        var filesystem = new PreviewFilesystem { CleanupFailures = 3 };
        var entered = Signal();
        var finish = Signal();
        filesystem.OnRead = path =>
        {
            if (path == "A.QRC")
            {
                entered.TrySetResult();
                Block(finish.Task);
            }
        };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var owner = new DaggerfallQuestPreviewOwner();
        var snapshot = fixture.Browser.Current!;
        owner.Attach(snapshot);
        var service = owner.For(snapshot)!;
        var operation = service.PrepareAsync(fixture.Node("A.QRC"), Token);
        try
        {
            await Wait(entered.Task);
            await fixture.Browser.DisposeAsync();
            finish.TrySetResult();
            await Assert.ThrowsAsync<AggregateException>(async () => await Wait(operation));
            Assert.Equal(2, filesystem.CleanupAttempts);

            var failure = await Wait(owner.RetireAsync());

            Assert.IsType<IOException>(failure);
            Assert.Equal(3, filesystem.CleanupAttempts);
            Assert.Equal(1, owner.RetainedCount);
            Assert.False(service.IsRetired);

            Assert.Null(await Wait(owner.RetireAsync()));
            Assert.Equal(4, filesystem.CleanupAttempts);
            Assert.Equal(1, filesystem.CleanupSuccesses);
            Assert.Equal(0, owner.RetainedCount);
            Assert.True(service.IsRetired);
        }
        finally { finish.TrySetResult(); }
    }

    /// <summary>
    ///     Beginning a retirement forgets the opening and closes its service's admission at once, before any pane
    ///     drains: the service answers Retired without reading, and the retirement then completes on that disposal.
    ///     ⛔ Rival: forgetting the opening only (the service would still admit the page and read A.QRC).
    /// </summary>
    [Fact]
    public async Task BeginRetire_ClosesTheServicesAdmissionAtOnce()
    {
        var filesystem = new PreviewFilesystem();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var owner = new DaggerfallQuestPreviewOwner();
        var snapshot = fixture.Browser.Current!;
        owner.Attach(snapshot);
        var service = owner.For(snapshot)!;

        owner.BeginRetire();
        var refused = service.PrepareAsync(fixture.Node("A.QRC"), Token);

        Assert.Null(owner.Current);
        Assert.Null(owner.For(snapshot));
        Assert.True(refused.IsCompletedSuccessfully);
        Assert.Equal(DaggerfallQuestPreparationStatus.Retired, (await refused).Status);
        Assert.Empty(filesystem.Reads);
        Assert.Null(await Wait(owner.RetireAsync()));
        Assert.True(service.IsRetired);
        Assert.Equal(0, owner.RetainedCount);
    }

    /// <summary>
    ///     The disposal a begun retirement started is that retirement's one attempt: when it fails, the retirement
    ///     returns its failure and keeps the service, and the next retirement retries it. The service's settlement
    ///     signal advances as a disposal attempt starts and again as it ends, so the test waits for the end before it
    ///     completes the retirement. ⛔ Rival: disposing the begun service again in the same retirement (a fourth
    ///     attempt would retire it at once).
    /// </summary>
    [Fact]
    public async Task BeginRetire_IsTheRetirementsOneDisposalAttempt()
    {
        var filesystem = new PreviewFilesystem { CleanupFailures = 3 };
        var entered = Signal();
        var finish = Signal();
        filesystem.OnRead = path =>
        {
            if (path == "A.QRC")
            {
                entered.TrySetResult();
                Block(finish.Task);
            }
        };
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var owner = new DaggerfallQuestPreviewOwner();
        var snapshot = fixture.Browser.Current!;
        owner.Attach(snapshot);
        var service = owner.For(snapshot)!;
        var operation = service.PrepareAsync(fixture.Node("A.QRC"), Token);
        try
        {
            await Wait(entered.Task);
            await fixture.Browser.DisposeAsync();
            finish.TrySetResult();
            await Assert.ThrowsAsync<AggregateException>(async () => await Wait(operation));
            var before = await Wait(service.PrepareAsync(fixture.Node("A.QRC"), Token));
            Assert.Equal(DaggerfallQuestPreparationStatus.CleanupRequired, before.Status);

            owner.BeginRetire();
            await Wait(service.WaitForSettlementAsync(before.SettlementVersion + 1, Token));
            var failure = await Wait(owner.RetireAsync());

            Assert.IsType<IOException>(failure);
            Assert.Equal(3, filesystem.CleanupAttempts);
            Assert.Equal(1, owner.RetainedCount);
            Assert.False(service.IsRetired);
            Assert.Null(await Wait(owner.RetireAsync()));
            Assert.Equal(4, filesystem.CleanupAttempts);
            Assert.True(service.IsRetired);
        }
        finally { finish.TrySetResult(); }
    }

    /// <summary>
    ///     A service is current from its creation until its retirement begins and never again: not after a failed
    ///     replacement attaches its opening again (that opening's next page gets a new service, which is current), and
    ///     not after the retirement completes; a service the owner did not create never is. ⛔ Rival: currency by
    ///     opening (the attached-again opening would make the retiring service current again, and what it returned
    ///     would be published).
    /// </summary>
    [Fact]
    public async Task IsCurrent_UntilItsRetirementBegins_EvenWhenItsOpeningIsAttachedAgain()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var owner = new DaggerfallQuestPreviewOwner();
        var snapshot = fixture.Browser.Current!;
        owner.Attach(snapshot);
        var service = owner.For(snapshot)!;

        Assert.True(owner.IsCurrent(service));
        Assert.False(owner.IsCurrent(fixture.Previews));
        owner.BeginRetire();
        Assert.False(owner.IsCurrent(service));
        owner.Attach(snapshot);
        Assert.False(owner.IsCurrent(service));
        var next = owner.For(snapshot)!;
        Assert.NotSame(service, next);
        Assert.True(owner.IsCurrent(next));
        Assert.False(owner.IsCurrent(service));
        Assert.Null(await Wait(owner.RetireAsync()));
        Assert.False(owner.IsCurrent(next));
        Assert.Throws<ArgumentNullException>(() => owner.IsCurrent(null!));
    }

    /// <summary>
    ///     Two panes' preparations through the owner share the opening's one service, so its install index is built
    ///     once. ⛔ Rival: one service per pane (COUNT.DAT read twice).
    /// </summary>
    [Fact]
    public async Task TwoHostsShareOneIndexBuild()
    {
        var filesystem = new PreviewFilesystem();
        await using var fixture = await PreviewFixture.CreateAsync(filesystem);
        await using var owner = new DaggerfallQuestPreviewOwner();
        var snapshot = fixture.Browser.Current!;
        owner.Attach(snapshot);
        await using var data = new DaggerfallQuestPreparation();
        await using var assets = new DaggerfallQuestPreparation();

        var first = await Wait(data.RunAsync(owner.For(snapshot)!, fixture.Node("A.QRC"),
            DaggerfallQuestLinkPolicy.All));
        var second = await Wait(assets.RunAsync(owner.For(snapshot)!, fixture.Node("B.QRC"),
            DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Assets, mapsAvailable: true)));

        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, first.Preview!.Status);
        Assert.Equal(DaggerfallQuestPreparationStatus.Prepared, second.Preview!.Status);
        Assert.Equal(first.Preview.ServiceId, second.Preview.ServiceId);
        Assert.Equal(1, filesystem.Reads["COUNT.DAT"]);
    }

    /// <summary>
    ///     An opening is attached only after the previous one retired; a disposed owner attaches nothing.
    /// </summary>
    [Fact]
    public async Task Attach_RequiresRetirement()
    {
        await using var fixture = await PreviewFixture.CreateAsync(new PreviewFilesystem());
        await using var owner = new DaggerfallQuestPreviewOwner();
        var snapshot = fixture.Browser.Current!;
        owner.Attach(snapshot);

        Assert.Throws<InvalidOperationException>(() => owner.Attach(snapshot));
        Assert.Null(await owner.RetireAsync());
        owner.Attach(snapshot);
        Assert.Same(snapshot, owner.Current);
        await owner.DisposeAsync();
        Assert.Throws<ObjectDisposedException>(() => owner.Attach(snapshot));
        Assert.Null(owner.For(snapshot));
    }
}
