namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The Records search box's text sets made by code whose TextChanged has not been handled yet. WinUI raises a
///     TextBox's TextChanged after the code that set its Text has returned, not inside the set, so a flag raised
///     around the set is down again when the handler runs. Look 114 (X1) showed the result: a link followed while a
///     search filter was active cleared the box and rebuilt the full tree (the reveal's ClearSearchFilter), expanded
///     the target's category, and the handler, arriving during the reveal's first wait, rebuilt the tree once more
///     and threw the expansion and the selection away. A set made by code is recorded here first; the handler asks
///     <see cref="IsOwnChange" /> before anything else, and a change that is a recorded set's own leaves standing the
///     tree that set built. Any other change is the user's and searches as before. UI thread only.
/// </summary>
internal sealed class SearchBoxTextSets
{
    private int _waiting;
    private string _text = string.Empty;

    /// <summary>
    ///     Records a set of the box from <paramref name="current" /> to <paramref name="text" />, made by code. A set
    ///     that changes nothing records nothing, since no TextChanged follows it.
    /// </summary>
    /// <param name="current">The box's text now (null reads as empty).</param>
    /// <param name="text">The text the code puts in the box.</param>
    /// <returns>True when the box must be set (its text changes); false when it already holds the text.</returns>
    public bool Begin(string? current, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (string.Equals(current ?? string.Empty, text, StringComparison.Ordinal))
        {
            return false;
        }

        _waiting++;
        _text = text;
        return true;
    }

    /// <summary>
    ///     Whether the change of the box now handled is a recorded set's own: a set still waits for its TextChanged and
    ///     the box holds the newest set's text. A change to any other text is the user's, and every set still waiting
    ///     is forgotten, since the box no longer holds what they wrote.
    /// </summary>
    /// <param name="boxText">The box's text as the handler reads it (null reads as empty).</param>
    /// <returns>True for a set's own change, which builds no tree of its own.</returns>
    public bool IsOwnChange(string? boxText)
    {
        if (_waiting == 0)
        {
            return false;
        }

        if (!string.Equals(boxText ?? string.Empty, _text, StringComparison.Ordinal))
        {
            _waiting = 0;
            return false;
        }

        _waiting--;
        return true;
    }
}
