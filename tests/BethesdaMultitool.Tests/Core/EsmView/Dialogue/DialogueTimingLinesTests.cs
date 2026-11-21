using BethesdaMultitool.Core.EsmView.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     The Dialogue tab's timing lines, which the next look reads from app.log (after look 27 on build 34t): the rows
///     are numbered as the list numbers them (index + 1), a missing row reads "none", the time has one decimal in the
///     invariant culture.
/// </summary>
public sealed class DialogueTimingLinesTests
{
    /// <summary>
    ///     A step down from row 4 to row 5 (indexes 3 and 4) with its idle time, a first selection, a cleared one, and
    ///     the form without the idle part (the queue refused the callback). Near miss: the indexes printed as row
    ///     numbers ("3 to 4"), the handler's and the idle times swapped, or a comma decimal under another culture.
    /// </summary>
    [Fact]
    public void Selection_lines()
    {
        Assert.Equal("[Dialogue] Selection 4 to 5 handled in 12.3 ms, idle after 40.5 ms; rows realized 31; " +
                     "opened rows realized 1", DialogueTimingLines.Selection(3, 4, 12.34, 40.5, 31, 1));
        Assert.Equal("[Dialogue] Selection none to 1 handled in 0.0 ms, idle after 7.0 ms; rows realized 0; " +
                     "opened rows realized 0", DialogueTimingLines.Selection(null, 0, 0, 7, 0, 0));
        Assert.Equal("[Dialogue] Selection 2 to none handled in 1.5 ms; rows realized 9; opened rows realized 0",
            DialogueTimingLines.Selection(1, -1, 1.46, null, 9, 0));
    }

    /// <summary>The release lines name their counts in order. Near miss: two counts swapped.</summary>
    [Fact]
    public void Release_lines()
    {
        Assert.Equal("[Dialogue] Step reset: released 3 footer elements, 212 loop-back buttons; 40 selections, " +
                     "4 footer draws since the last reset", DialogueTimingLines.StepReset(3, 212, 40, 4));
        Assert.Equal("[Dialogue] Tab torn down: 1409 rows, 212 loop-back buttons held; 400 selections handled in all",
            DialogueTimingLines.TornDown(1409, 212, 400));
    }

    /// <summary>
    ///     A footer list's lines (DIALOGUE-FOOTER-LAZY) name its kind, its topics and how it is drawn, then its first
    ///     opening. Near miss: the rows made so far (0) printed for a collapsed list's topics, or "inline" and
    ///     "collapsed" swapped.
    /// </summary>
    [Fact]
    public void Footer_list_lines()
    {
        Assert.Equal("[Dialogue] Footer list Loopback: 2355 topics, collapsed",
            DialogueTimingLines.FooterList(DialogueFooterListKind.Loopback, 2355, true));
        Assert.Equal("[Dialogue] Footer list Unlocked: 3 topics, inline",
            DialogueTimingLines.FooterList(DialogueFooterListKind.Unlocked, 3, false));
        Assert.Equal("[Dialogue] Footer list Loopback opened: 2355 topics, list made in 4 ms",
            DialogueTimingLines.FooterListOpened(DialogueFooterListKind.Loopback, 2355, 4));
    }
}
