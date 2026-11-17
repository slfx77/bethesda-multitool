namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     Type-ahead for a browser tree: the letters a person types while the tree has focus pick the next visible row
///     whose name starts with them. Case is ignored and the search wraps past the last row. The typed prefix resets
///     after <see cref="ResetAfter" /> without a key, read from the injected clock. Typing the same letter again
///     moves to the next row that starts with it (the list's usual cycling), so "n", "n" steps through the rows
///     starting with N; typing more letters ("ne") keeps the current row while it still matches. The rows are the
///     names in display order, as the tree shows them; the result is an index into them.
/// </summary>
internal sealed class TreeTypeAhead
{
    /// <summary>How long a pause starts a new prefix.</summary>
    public static readonly TimeSpan ResetAfter = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _clock;
    private DateTimeOffset _lastKey = DateTimeOffset.MinValue;
    private string _prefix = "";

    /// <summary>Creates the type-ahead.</summary>
    /// <param name="clock">The clock the reset reads (the system clock in the app, a manual one in tests).</param>
    public TreeTypeAhead(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        _clock = clock;
    }

    /// <summary>The letters typed since the last reset.</summary>
    public string Prefix => _prefix;

    /// <summary>
    ///     Takes one typed character and returns the row to select, or null when the character is not printable or no
    ///     row matches (the selection then stays where it is; the prefix keeps the character).
    /// </summary>
    /// <param name="character">The character typed.</param>
    /// <param name="names">The visible rows' names in display order.</param>
    /// <param name="current">The selected row's index, or -1 when none is selected.</param>
    /// <returns>The index of the row to select, or null.</returns>
    public int? Next(char character, IReadOnlyList<string?> names, int current)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (char.IsControl(character))
        {
            return null;
        }

        var now = _clock.GetUtcNow();
        if (now - _lastKey > ResetAfter)
        {
            _prefix = "";
        }

        _lastKey = now;
        _prefix += character;
        if (names.Count == 0)
        {
            return null;
        }

        // A repeated single letter cycles from the row after the current one; a longer prefix starts at the current
        // row, so the row already found stays selected while the typed name still matches it.
        var cycling = _prefix.All(letter => char.ToUpperInvariant(letter) == char.ToUpperInvariant(_prefix[0]));
        var search = cycling ? _prefix[..1] : _prefix;
        var start = cycling || current < 0 ? current + 1 : current;
        for (var step = 0; step < names.Count; step++)
        {
            var index = ((start + step) % names.Count + names.Count) % names.Count;
            var name = names[index];
            if (name is not null && name.TrimStart().StartsWith(search, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return null;
    }
}
