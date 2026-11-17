using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     QUEST-DIALOGUE-UI P3 (design 5.2): the one rule a browser pane uses to choose its state. Each case flips one
///     input against the case before it, so a rule that checks the inputs in another order fails one of them.
/// </summary>
public sealed class PaneStateTests
{
    /// <summary>
    ///     Loading first, then no data, stale, nothing found, content, empty. Near miss: a stale step shown as the
    ///     empty state, or content drawn while the data is still loading.
    /// </summary>
    [Theory]
    [InlineData(true, true, true, true, true, PaneContent.Loading)]
    [InlineData(false, false, true, true, true, PaneContent.NoData)]
    [InlineData(false, true, true, true, true, PaneContent.Stale)]
    [InlineData(false, true, false, true, true, PaneContent.NothingFound)]
    [InlineData(false, true, false, false, true, PaneContent.Content)]
    [InlineData(false, true, false, false, false, PaneContent.Empty)]
    internal void The_state_follows_the_design_order(bool loading, bool hasData, bool stale, bool nothingFound,
        bool selected, PaneContent expected)
    {
        Assert.Equal(expected, PaneState.For(loading, hasData, stale, nothingFound, selected));
    }
}
