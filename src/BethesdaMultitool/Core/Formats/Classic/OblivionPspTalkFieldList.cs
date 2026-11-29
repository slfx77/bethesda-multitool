using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The fields of one Oblivion PSP conversation or quest record in their order; a multi-line field over the budget
///     holds a sentence with its length, its entry count and the budget instead (docs/formats/reference/oblivion-psp.md,
///     the conversation and quest records).
/// </summary>
/// <param name="budget">The most characters a multi-line field holds.</param>
internal sealed class OblivionPspTalkFieldList(int budget)
{
    /// <summary>The fields, in the order added.</summary>
    public List<KeyValuePair<string, object?>> Items { get; } = [];

    /// <summary>The names of the multi-line fields that were over the budget.</summary>
    public List<string> OverBudget { get; } = [];

    /// <summary>Adds a one-line field when the value is not null.</summary>
    /// <param name="field">The field name.</param>
    /// <param name="value">The value, or null.</param>
    public void Text(string field, string? value)
    {
        if (value is not null)
        {
            Items.Add(new KeyValuePair<string, object?>(field, value));
        }
    }

    /// <summary>Adds a multi-line field when it has a line, bounded by the budget.</summary>
    /// <param name="field">The field name.</param>
    /// <param name="lines">Its lines.</param>
    public void Lines(string field, IReadOnlyList<string> lines)
    {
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

    /// <summary>The lines joined with a line feed, or, over the budget, the sentence that says so.</summary>
    /// <param name="field">The field name.</param>
    /// <param name="lines">The lines.</param>
    /// <param name="budget">The most characters.</param>
    /// <param name="over">Whether the text was over the budget.</param>
    /// <returns>The value.</returns>
    public static string Bounded(string field, IReadOnlyList<string> lines, int budget, out bool over)
    {
        var text = string.Join("\n", lines);
        over = text.Length > budget;
        return over
            ? string.Create(CultureInfo.InvariantCulture,
                $"{field}: {text.Length:N0} characters in {lines.Count:N0} entries, over this field's budget of {budget:N0}; not shown")
            : text;
    }
}
