using BethesdaMultitool.Core.Orchestration;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Orchestration;

/// <summary>
///     Pins the drain the Data pane waits for before it releases the actor service it lent to the Assets pane (plan slice
///     A9): a retirement refuses new users at once and completes only when the last user in flight has left.
/// </summary>
public sealed class UserDrainTests
{
    private static readonly TimeSpan Brief = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    /// <summary>With nobody inside, retirement completes at once and nobody may enter afterwards.</summary>
    [Fact]
    public void RetiringAnIdleResourceCompletesAtOnceAndRefusesNewUsers()
    {
        var drain = new UserDrain();

        var retirement = drain.RetireAsync();

        Assert.True(retirement.IsCompletedSuccessfully);
        Assert.True(drain.IsRetired);
        Assert.False(drain.TryEnter());
        Assert.Equal(0, drain.Users);
        Assert.Same(retirement, drain.RetireAsync());
    }

    /// <summary>A user in flight holds the retirement open until it leaves, and the last to leave completes it.</summary>
    [Fact]
    public async Task RetirementWaitsForTheUsersInFlight()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var drain = new UserDrain();
        Assert.True(drain.TryEnter());
        Assert.True(drain.TryEnter());

        var retirement = drain.RetireAsync();
        Assert.False(drain.TryEnter());
        await Task.Delay(Brief, cancellationToken);
        Assert.False(retirement.IsCompleted);

        drain.Exit();
        await Task.Delay(Brief, cancellationToken);
        Assert.False(retirement.IsCompleted);
        Assert.Equal(1, drain.Users);

        drain.Exit();
        await retirement.WaitAsync(Generous, cancellationToken);
        Assert.Equal(0, drain.Users);
    }

    /// <summary>A user that leaves before retirement leaves nothing behind; leaving twice is a caller error.</summary>
    [Fact]
    public void ALeaveWithoutAnEntryIsRefused()
    {
        var drain = new UserDrain();
        Assert.True(drain.TryEnter());
        drain.Exit();

        Assert.Throws<InvalidOperationException>(drain.Exit);
        Assert.True(drain.RetireAsync().IsCompletedSuccessfully);
    }
}
