using System.Text;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     Builds the accessible name of a generated list or tree row from the texts the row shows.
///     <para>
///         A WinUI row whose item template has a panel at its root takes its UI Automation name from the ToString of
///         its data object (measured 2026-11-16: every record browser row announced itself as
///         "BethesdaMultitool.EsmBrowserNode"). Row types override ToString with these methods so a screen reader
///         announces what a sighted user reads: no type names, no ids the row does not show, no state (the
///         selection and toggle patterns expose that). The name is built from the row's own displayed strings, so
///         it needs no resource of its own and follows the language those strings are in.
///     </para>
/// </summary>
public static class RowAccessibleName
{
    /// <summary>
    ///     A display name followed by the detail text shown beside it, joined by one space, as the record browser
    ///     shows them: "Frag Mine" and "(MineFragProjectile) [Use 2]" read "Frag Mine (MineFragProjectile) [Use 2]".
    /// </summary>
    /// <param name="name">The row's display name.</param>
    /// <param name="detail">The detail text, or null when the row shows none.</param>
    /// <returns>The row's accessible name.</returns>
    public static string NameAndDetail(string? name, string? detail) => Join(" ", [name, detail]);

    /// <summary>
    ///     The visible column texts of a row in display order, joined by ", "; a column with no text is left out.
    /// </summary>
    /// <param name="texts">The texts of the row's columns, as its template binds them.</param>
    /// <returns>The row's accessible name.</returns>
    public static string Columns(params ReadOnlySpan<string?> texts) => Join(", ", texts);

    private static string Join(string separator, ReadOnlySpan<string?> texts)
    {
        var builder = new StringBuilder();
        foreach (var text in texts)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            if (builder.Length > 0)
            {
                builder.Append(separator);
            }

            builder.Append(text.Trim());
        }

        return builder.ToString();
    }
}
