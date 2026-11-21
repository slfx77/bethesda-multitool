using System.Globalization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The Dialogue tab's own timing lines (Debug, not localized: a look reads them from app.log). Look 27 on build 34t
///     measured the time of a UI Automation Select creeping from 18 ms to 70 ms over 300 steps while the footer's own
///     draw times stayed flat; these lines give the app's side of each step and of each release, so the next look can
///     tell the app's cost from the automation client's.
/// </summary>
internal static class DialogueTimingLines
{
    /// <summary>
    ///     "[Dialogue] Selection 4 to 5 handled in 12.3 ms, idle after 40.5 ms; rows realized 31; opened rows realized
    ///     1": the handler's own work (the two refills and the footer), then the time until the UI thread was idle
    ///     again after the layout and drawing they caused (from the same start; null when it could not be measured:
    ///     the part is left out), the list's realized containers, and how many of them hold an opened row (one, or
    ///     none after a cleared selection; more would be a container left opened).
    /// </summary>
    internal static string Selection(int? closed, int? opened, double handledMilliseconds,
        double? idleMilliseconds, int realized, int openedRealized)
    {
        var c = CultureInfo.InvariantCulture;
        var idle = idleMilliseconds is { } ms ? ", idle after " + ms.ToString("0.0", c) + " ms" : "";
        return string.Create(c,
            $"[Dialogue] Selection {Row(closed)} to {Row(opened)} handled in " +
            $"{handledMilliseconds.ToString("0.0", c)} ms{idle}; rows realized {realized}; " +
            $"opened rows realized {openedRealized}");
    }

    /// <summary>
    ///     "[Dialogue] Step reset: released 3 footer elements, 212 loop-back buttons; 40 selections, 4 footer draws
    ///     since the last reset".
    /// </summary>
    internal static string StepReset(int footerElements, int loopbackButtons, int selections, int footerDraws) =>
        string.Create(CultureInfo.InvariantCulture,
            $"[Dialogue] Step reset: released {footerElements} footer elements, {loopbackButtons} loop-back buttons; " +
            $"{selections} selections, {footerDraws} footer draws since the last reset");

    /// <summary>
    ///     "[Dialogue] Tab torn down: 1409 rows, 212 loop-back buttons held; 400 selections handled in all".
    /// </summary>
    internal static string TornDown(int rows, int loopbackButtons, int selections) =>
        string.Create(CultureInfo.InvariantCulture,
            $"[Dialogue] Tab torn down: {rows} rows, {loopbackButtons} loop-back buttons held; " +
            $"{selections} selections handled in all");

    /// <summary>
    ///     "[Dialogue] Footer list Loopback: 2355 topics, collapsed" (or "inline"): a footer topic list as it is drawn
    ///     (DIALOGUE-FOOTER-LAZY). A collapsed list holds no row until it is opened, so the step reset's loop-back
    ///     buttons are then the rows its opened list holds realized, never the topics it lists.
    /// </summary>
    internal static string FooterList(DialogueFooterListKind kind, int topics, bool collapsed) =>
        string.Create(CultureInfo.InvariantCulture,
            $"[Dialogue] Footer list {kind}: {topics} topics, {(collapsed ? "collapsed" : "inline")}");

    /// <summary>"[Dialogue] Footer list Loopback opened: 2355 topics, list made in 4 ms" (its first opening).</summary>
    internal static string FooterListOpened(DialogueFooterListKind kind, int topics, long milliseconds) =>
        string.Create(CultureInfo.InvariantCulture,
            $"[Dialogue] Footer list {kind} opened: {topics} topics, list made in {milliseconds} ms");

    private static string Row(int? index) =>
        index is { } row && row >= 0 ? (row + 1).ToString(CultureInfo.InvariantCulture) : "none";
}
