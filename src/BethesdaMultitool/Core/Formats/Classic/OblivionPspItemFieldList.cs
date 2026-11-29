using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The fields of one part of an Oblivion PSP item, rule or icon record, in their order; a multi-line field longer than
///     the budget holds one sentence with its length, its entry count and the budget instead
///     (docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons").
/// </summary>
/// <param name="budget">The most characters a multi-line field holds.</param>
internal sealed class OblivionPspItemFieldList(int budget)
{
    /// <summary>The fields, in the order added.</summary>
    public List<KeyValuePair<string, object?>> Items { get; } = [];

    /// <summary>The names of the fields that hold the budget sentence.</summary>
    public List<string> OverBudget { get; } = [];

    /// <summary>Adds a one-line field; a null value adds nothing.</summary>
    /// <param name="field">The field's name.</param>
    /// <param name="value">The value, or null.</param>
    public void Text(string field, string? value)
    {
        if (value is not null)
        {
            Items.Add(new KeyValuePair<string, object?>(field, value));
        }
    }

    /// <summary>Adds a multi-line field, its lines joined by line feeds; no lines add nothing.</summary>
    /// <param name="field">The field's name.</param>
    /// <param name="lines">The lines.</param>
    public void Lines(string field, IReadOnlyList<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            return;
        }

        Items.Add(new KeyValuePair<string, object?>(field, Bounded(field, lines, budget, out var over)));
        if (over)
        {
            OverBudget.Add(field);
        }
    }

    /// <summary>The lines joined by line feeds, or the budget sentence when that is longer than the budget.</summary>
    /// <param name="field">The field's name.</param>
    /// <param name="lines">The lines.</param>
    /// <param name="budget">The most characters the field holds.</param>
    /// <param name="over">Whether the budget sentence was returned.</param>
    /// <returns>The text.</returns>
    public static string Bounded(string field, IReadOnlyList<string> lines, int budget, out bool over)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var text = string.Join("\n", lines);
        over = text.Length > budget;
        return over
            ? string.Create(CultureInfo.InvariantCulture,
                $"{field}: {text.Length:N0} characters in {lines.Count:N0} entries, over this field's budget of {budget:N0}; not shown")
            : text;
    }
}
