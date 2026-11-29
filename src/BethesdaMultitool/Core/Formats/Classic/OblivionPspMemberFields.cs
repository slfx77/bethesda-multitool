using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Fields that other Oblivion PSP readers add to the record of a pack entry (<c>OPAK</c>), keyed by the entry's index
///     in the pack's record table. The record source appends them, in the order they were added, after the entry's own
///     fields. One mechanism for every reader that adds such fields (the placed spawners and templates add
///     <c>Actors</c> and <c>Template</c>); it holds nothing specific to any of them.
/// </summary>
internal sealed class OblivionPspMemberFields
{
    private readonly Dictionary<int, List<KeyValuePair<string, object?>>> _fields = new();

    /// <summary>Adds one field to an entry's record.</summary>
    /// <param name="entryIndex">The entry's index in the pack's record table.</param>
    /// <param name="field">The field's name.</param>
    /// <param name="value">The field's value.</param>
    /// <exception cref="InvalidOperationException">The entry already has a field of that name.</exception>
    public void Add(int entryIndex, string field, object? value)
    {
        ArgumentException.ThrowIfNullOrEmpty(field);
        if (!_fields.TryGetValue(entryIndex, out var list))
        {
            list = [];
            _fields[entryIndex] = list;
        }

        foreach (var pair in list)
        {
            if (string.Equals(pair.Key, field, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The pack entry {entryIndex} already has the field '{field}'."));
            }
        }

        list.Add(new KeyValuePair<string, object?>(field, value));
    }

    /// <summary>The fields of an entry, in the order they were added; empty when none was added.</summary>
    /// <param name="entryIndex">The entry's index in the pack's record table.</param>
    /// <returns>The fields.</returns>
    public IReadOnlyList<KeyValuePair<string, object?>> For(int entryIndex)
    {
        return _fields.TryGetValue(entryIndex, out var list)
            ? list.AsReadOnly()
            : Array.Empty<KeyValuePair<string, object?>>();
    }
}
