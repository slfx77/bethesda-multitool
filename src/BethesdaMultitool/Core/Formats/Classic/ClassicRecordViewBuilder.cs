using System.Collections;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     One classic record's view as it is built (<see cref="ClassicRecordViews" />). First the identity rows, all three
///     marked for the Advanced area (<see cref="RecordDetailEntry.IsAdvanced" />): the form ID the records analysis
///     composed, the editor ID the panel's header already shows, and the signature, once. Then sections of labeled
///     rows, each reading one or two of the record's stored fields (<see cref="GenericEsmRecord.Fields" />), and last,
///     under <see cref="ClassicRecordWords.Fields" />, every stored field no row read, labeled by its spaced name
///     (<see cref="SpacedWords" />), so a field a record source adds is never hidden; a numbered run of them (a
///     Battlespire text's <c>Line000</c> to <c>Line4673</c>) is one list (<see cref="TrySplitNumbered" />), which the
///     panel draws collapsed and caps as it caps every list. Labels are resource keys
///     (<see cref="ClassicRecordWords" />); values are the record's. A row whose value is absent or empty is left out,
///     and a section left empty is not shown (<see cref="RecordDetailHelpers" />). The presentation is ours: no game
///     shows these records.
/// </summary>
internal sealed class ClassicRecordViewBuilder
{
    /// <summary>A list of up to this many items opens expanded (as RecordDetailHelpers.ListSection's).</summary>
    internal const int ExpandedListLength = 8;

    private readonly GenericEsmRecord _record;
    private readonly HashSet<string> _read = new(StringComparer.Ordinal);
    private readonly List<RecordDetailSection> _sections = [];
    private List<RecordDetailEntry> _entries = [];
    private string _title;

    /// <summary>Starts the view of <paramref name="record" /> with its identity rows.</summary>
    /// <param name="record">The synthesized record.</param>
    internal ClassicRecordViewBuilder(GenericEsmRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        _record = record;
        _title = ClassicRecordWords.Get(ClassicRecordWords.Identity);
        Row(ClassicRecordWords.FormId, Hex(record.FormId), true);
        Row(ClassicRecordWords.EditorId, record.EditorId, true);
        Row(ClassicRecordWords.RecordType, record.RecordType, true);
    }

    /// <summary>Closes the current section and starts one titled by <paramref name="titleKey" />.</summary>
    /// <param name="titleKey">The title's resource key.</param>
    internal void Section(string titleKey)
    {
        Close();
        _title = ClassicRecordWords.Get(titleKey);
    }

    /// <summary>A stored field's value, marked read; null when the record does not store it.</summary>
    /// <param name="field">The field's name in <see cref="GenericEsmRecord.Fields" />.</param>
    /// <returns>The value, or null.</returns>
    internal object? Read(string field)
    {
        if (!_record.Fields.TryGetValue(field, out var value))
        {
            return null;
        }

        _read.Add(field);
        return value;
    }

    /// <summary>
    ///     The fields named <paramref name="prefix" /> followed by digits only (<c>Text007</c>, <c>Page01</c>), marked
    ///     read, by their number: the number and the value's text (<see cref="ValueText" />, empty for none).
    /// </summary>
    /// <param name="prefix">The fields' common name, for example <c>Text</c>.</param>
    /// <returns>The fields in ascending number.</returns>
    internal IReadOnlyList<(int Number, string Text)> ReadNumbered(string prefix)
    {
        var numbered = new List<(int Number, string Text)>();
        foreach (var (key, value) in _record.Fields)
        {
            if (key.Length <= prefix.Length || !key.StartsWith(prefix, StringComparison.Ordinal) ||
                !int.TryParse(key.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                    out var number))
            {
                continue;
            }

            _read.Add(key);
            numbered.Add((number, ValueText(value) ?? string.Empty));
        }

        numbered.Sort(static (left, right) => left.Number.CompareTo(right.Number));
        return numbered;
    }

    /// <summary>A row of a computed value; none when the value is absent or empty.</summary>
    /// <param name="labelKey">The label's resource key.</param>
    /// <param name="value">The value as shown.</param>
    /// <param name="advanced">Whether the row belongs to the Advanced area.</param>
    internal void Row(string labelKey, string? value, bool advanced = false)
    {
        Add(RecordDetailEntryKind.Scalar, ClassicRecordWords.Get(labelKey), value, null, advanced);
    }

    /// <summary>A whole number with thousands separators (<see cref="CountText" />).</summary>
    internal void Count(string labelKey, string field, bool advanced = false)
    {
        Row(labelKey, CountText(Read(field)), advanced);
    }

    /// <summary>A count that stands for a list beside it: no row for 0, so an empty list says nothing.</summary>
    internal void ListCount(string labelKey, string field)
    {
        var value = Read(field);
        if (TryInteger(value, out var count) && count > 0)
        {
            Row(labelKey, CountText(value));
        }
    }

    /// <summary>A whole number as stored, with no separator: an id or a position (<see cref="NumberText" />).</summary>
    internal void Number(string labelKey, string field, bool advanced = false)
    {
        Row(labelKey, NumberText(Read(field)), advanced);
    }

    /// <summary>The stored value as text (<see cref="ValueText" />).</summary>
    internal void Text(string labelKey, string field, bool advanced = false)
    {
        Row(labelKey, ValueText(Read(field)), advanced);
    }

    /// <summary>A stored name in spaced words (<see cref="SpacedWords" />): "TownCity" is "Town City".</summary>
    internal void Words(string labelKey, string field)
    {
        var value = Read(field);
        Row(labelKey, value is string name ? SpacedWords(name) : ValueText(value));
    }

    /// <summary>A stored flag as Yes or No.</summary>
    internal void YesNo(string labelKey, string field)
    {
        var value = Read(field);
        Row(labelKey, value is bool flag ? YesNoText(flag) : ValueText(value));
    }

    /// <summary>A stored length in seconds (<see cref="SecondsText" />).</summary>
    internal void Seconds(string labelKey, string field)
    {
        Row(labelKey, SecondsText(Read(field)));
    }

    /// <summary>A stored size in bytes (<see cref="BytesText" />).</summary>
    internal void Bytes(string labelKey, string field)
    {
        Row(labelKey, BytesText(Read(field)));
    }

    /// <summary>
    ///     Two stored numbers in one value, <paramref name="valueKey" /> formatting them ("{0}, {1}" for a position,
    ///     "{0} x {1}" for a size); no row unless both are stored.
    /// </summary>
    internal void Pair(string labelKey, string valueKey, string first, string second)
    {
        var a = NumberText(Read(first));
        var b = NumberText(Read(second));
        Row(labelKey, a is null || b is null ? null : ClassicRecordWords.Format(valueKey, a, b));
    }

    /// <summary>Three stored numbers in one value; no row unless all three are stored.</summary>
    internal void Triple(string labelKey, string valueKey, string first, string second, string third)
    {
        var a = ValueText(Read(first));
        var b = ValueText(Read(second));
        var c = ValueText(Read(third));
        Row(labelKey, a is null || b is null || c is null ? null : ClassicRecordWords.Format(valueKey, a, b, c));
    }

    /// <summary>
    ///     A stored name that names another record: a link to <paramref name="target" /> labeled by the stored name, or
    ///     the name alone when the load holds no such record (<paramref name="target" /> null).
    /// </summary>
    internal void Link(string labelKey, string field, uint? target)
    {
        var value = ValueText(Read(field));
        Add(target is null ? RecordDetailEntryKind.Scalar : RecordDetailEntryKind.Link,
            ClassicRecordWords.Get(labelKey), value, target, false);
    }

    /// <summary>A list, none with no item; up to <see cref="ExpandedListLength" /> items open expanded.</summary>
    internal void List(string labelKey, IReadOnlyList<RecordDetailListItem> items)
    {
        AddList(ClassicRecordWords.Get(labelKey), items);
    }

    /// <summary>A stored text that is a program's listing, shown as code; none when it is absent or empty.</summary>
    internal void Code(string labelKey, string field)
    {
        if (Read(field) is not string { Length: > 0 } text)
        {
            return;
        }

        _entries.Add(new RecordDetailEntry
        {
            Kind = RecordDetailEntryKind.CodeBlock,
            Label = ClassicRecordWords.Get(labelKey),
            Value = text
        });
    }

    /// <summary>
    ///     The model: the sections in their order, then a <see cref="ClassicRecordWords.Fields" /> section of every
    ///     stored field no row read, in stored order, each labeled by its spaced name, except a numbered run: two or
    ///     more unread fields whose names differ only in their number (<see cref="TrySplitNumbered" />: <c>Line000</c>,
    ///     <c>Line001</c>; <c>Item000Id</c>, <c>Item001Id</c>) are one list where the first of them stands, labeled by
    ///     the name without its number in spaced words ("Line", "Item Id"), its items the numbers in ascending order
    ///     with their values. A number alone (<c>Unknown1</c>) stays a row.
    /// </summary>
    /// <param name="game">The originating game when its fields list knows named codes.</param>
    /// <returns>The record's view.</returns>
    internal RecordDetailModel Build(BethesdaGame game = BethesdaGame.Unknown)
    {
        var unread = _record.Fields.Where(pair => !_read.Contains(pair.Key)).ToList();
        if (unread.Count > 0)
        {
            Section(ClassicRecordWords.Fields);
            AddUnread(unread, game);
        }

        Close();
        return RecordDetailHelpers.Model(_record.RecordType, _record.FormId, _record.EditorId, _record.FullName,
            _sections);
    }

    /// <summary>
    ///     A stored field name of one run of ASCII digits after a name that starts with a letter: <c>Line042</c> is
    ///     ("Line", 42, ""), <c>Item003Id</c> ("Item", 3, "Id"). False for a name with no digit, one that starts with
    ///     a digit, one with a second run of digits (<c>Map1X2</c>) or a number past <see cref="int.MaxValue" />. For
    ///     a name with nothing after its number it reads what <see cref="ReadNumbered" /> reads.
    /// </summary>
    /// <param name="key">The field's name.</param>
    /// <param name="prefix">The name before the number.</param>
    /// <param name="number">The number.</param>
    /// <param name="suffix">The name after the number, empty for none.</param>
    /// <returns>Whether the name is numbered.</returns>
    internal static bool TrySplitNumbered(string key, out string prefix, out int number, out string suffix)
    {
        ArgumentNullException.ThrowIfNull(key);
        prefix = string.Empty;
        suffix = string.Empty;
        number = 0;
        var start = 0;
        while (start < key.Length && !char.IsAsciiDigit(key[start]))
        {
            start++;
        }

        if (start == 0 || start == key.Length || !char.IsAsciiLetter(key[0]))
        {
            return false;
        }

        var end = start;
        while (end < key.Length && char.IsAsciiDigit(key[end]))
        {
            end++;
        }

        for (var i = end; i < key.Length; i++)
        {
            if (char.IsAsciiDigit(key[i]))
            {
                return false;
            }
        }

        if (!int.TryParse(key.AsSpan(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture,
                out number))
        {
            return false;
        }

        prefix = key[..start];
        suffix = key[end..];
        return true;
    }

    /// <summary>A form ID as the panel writes one: "0x" and eight upper-case hex digits.</summary>
    internal static string Hex(uint value)
    {
        return "0x" + value.ToString("X8", CultureInfo.InvariantCulture);
    }

    /// <summary>Whether a stored value is a whole number of one of the integer types, and its value.</summary>
    internal static bool TryInteger(object? value, out long number)
    {
        switch (value)
        {
            case int stored:
                number = stored;
                return true;
            case long stored:
                number = stored;
                return true;
            case uint stored:
                number = stored;
                return true;
            case short stored:
                number = stored;
                return true;
            case ushort stored:
                number = stored;
                return true;
            case byte stored:
                number = stored;
                return true;
            case sbyte stored:
                number = stored;
                return true;
            default:
                number = 0;
                return false;
        }
    }

    /// <summary>A whole number with thousands separators ("1,833"); else as <see cref="ValueText" />.</summary>
    internal static string? CountText(object? value)
    {
        return TryInteger(value, out var number)
            ? number.ToString("N0", CultureInfo.InvariantCulture)
            : ValueText(value);
    }

    /// <summary>A whole number as stored ("50026", a uint included); else as <see cref="ValueText" />.</summary>
    internal static string? NumberText(object? value)
    {
        return TryInteger(value, out var number)
            ? number.ToString(CultureInfo.InvariantCulture)
            : ValueText(value);
    }

    /// <summary>A length in seconds to three places at most ("6.89 s"); else as <see cref="ValueText" />.</summary>
    internal static string? SecondsText(object? value)
    {
        return value switch
        {
            double seconds => ClassicRecordWords.Format(ClassicRecordWords.SecondsValue,
                seconds.ToString("0.###", CultureInfo.InvariantCulture)),
            float seconds => ClassicRecordWords.Format(ClassicRecordWords.SecondsValue,
                seconds.ToString("0.###", CultureInfo.InvariantCulture)),
            _ => ValueText(value)
        };
    }

    /// <summary>A size in bytes with thousands separators ("12,288 bytes"); else as <see cref="ValueText" />.</summary>
    internal static string? BytesText(object? value)
    {
        return TryInteger(value, out var number)
            ? ClassicRecordWords.Format(ClassicRecordWords.BytesValue,
                number.ToString("N0", CultureInfo.InvariantCulture))
            : ValueText(value);
    }

    /// <summary>Yes or No.</summary>
    internal static string YesNoText(bool value)
    {
        return ClassicRecordWords.Get(value ? ClassicRecordWords.Yes : ClassicRecordWords.No);
    }

    /// <summary>
    ///     Any stored value as text, invariant: a string as it is; a flag Yes or No; a uint as a form ID is written
    ///     (the record panel's earlier fields list did the same); a float to two places and a double to three at
    ///     most; a byte array by its size; any other number as stored; a map as "key=value" pairs and a sequence as
    ///     its items, each joined by ", "; null for none.
    /// </summary>
    internal static string? ValueText(object? value)
    {
        return value switch
        {
            null => null,
            string text => text,
            bool flag => YesNoText(flag),
            uint number => Hex(number),
            float number => number.ToString("0.##", CultureInfo.InvariantCulture),
            double number => number.ToString("0.###", CultureInfo.InvariantCulture),
            byte[] bytes => ClassicRecordWords.Format(ClassicRecordWords.BytesValue,
                bytes.Length.ToString("N0", CultureInfo.InvariantCulture)),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            IDictionary<string, object?> map => string.Join(", ",
                map.Select(pair => pair.Key + "=" + ValueText(pair.Value))),
            IEnumerable sequence => string.Join(", ", sequence.Cast<object?>().Select(ValueText)),
            _ => value.ToString()
        };
    }

    /// <summary>
    ///     A stored name in words (ours): a space before an upper-case letter that follows a lower-case letter or a
    ///     digit, and before a digit that follows a letter. "TownCity" is "Town City", "HomeYourShips" "Home Your
    ///     Ships", "House1" "House 1", "SecondDescriptionId" "Second Description Id"; "RMB" stays "RMB". Every letter
    ///     keeps its case.
    /// </summary>
    internal static string SpacedWords(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length + 8);
        for (var i = 0; i < text.Length; i++)
        {
            var character = text[i];
            if (i > 0)
            {
                var previous = text[i - 1];
                var startsWord = char.IsUpper(character) && (char.IsLower(previous) || char.IsDigit(previous));
                var startsNumber = char.IsDigit(character) && char.IsLetter(previous);
                if (startsWord || startsNumber)
                {
                    builder.Append(' ');
                }
            }

            builder.Append(character);
        }

        return builder.ToString();
    }

    /// <summary>
    ///     The "name=value" parts of a stored summary joined by ", " ("Tavern=2, Palace=1", "12=DOOR.VOC"), each split
    ///     at its last '='; a part with no '=' (or nothing on one side) is the name with an empty value.
    /// </summary>
    internal static IReadOnlyList<(string Name, string Value)> Pairs(object? value)
    {
        if (value is not string { Length: > 0 } text)
        {
            return [];
        }

        var pairs = new List<(string Name, string Value)>();
        foreach (var part in text.Split(", ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var equals = part.LastIndexOf('=');
            pairs.Add(equals <= 0 || equals == part.Length - 1
                ? (part, string.Empty)
                : (part[..equals], part[(equals + 1)..]));
        }

        return pairs;
    }

    /// <summary>An item of a list: a label and a value, a link when <paramref name="target" /> is given.</summary>
    internal static RecordDetailListItem Item(string label, string value, uint? target = null)
    {
        return new RecordDetailListItem
        {
            Label = label,
            Value = value,
            LinkedFormId = target
        };
    }

    /// <summary>The unread fields in stored order, a numbered run as one list (<see cref="Build" />).</summary>
    private void AddUnread(List<KeyValuePair<string, object?>> unread, BethesdaGame game)
    {
        var runs = new Dictionary<(string Prefix, string Suffix), List<(int Number, string Text)>>();
        foreach (var (key, value) in unread)
        {
            if (!TrySplitNumbered(key, out var prefix, out var number, out var suffix))
            {
                continue;
            }

            if (!runs.TryGetValue((prefix, suffix), out var run))
            {
                run = [];
                runs[(prefix, suffix)] = run;
            }

            run.Add((number, ValueText(value) ?? string.Empty));
        }

        var listed = new HashSet<(string Prefix, string Suffix)>();
        foreach (var (key, value) in unread)
        {
            if (TrySplitNumbered(key, out var prefix, out _, out var suffix) && runs[(prefix, suffix)].Count > 1)
            {
                if (listed.Add((prefix, suffix)))
                {
                    AddList(SpacedWords(prefix + suffix), runs[(prefix, suffix)]
                        .OrderBy(item => item.Number)
                        .Select(item => Item(item.Number.ToString(CultureInfo.InvariantCulture), item.Text))
                        .ToList());
                }

                continue;
            }

            if (ClassicRecordFieldLabels.Describe(game, _record.RecordType, key, value) is { } entry)
            {
                _entries.Add(entry);
            }
            else
            {
                Add(RecordDetailEntryKind.Scalar, SpacedWords(key), ValueText(value), null, false);
            }
        }
    }

    private void AddList(string label, IReadOnlyList<RecordDetailListItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (items.Count == 0)
        {
            return;
        }

        _entries.Add(new RecordDetailEntry
        {
            Kind = RecordDetailEntryKind.List,
            Label = label,
            Items = items,
            ExpandByDefault = items.Count <= ExpandedListLength
        });
    }

    private void Add(RecordDetailEntryKind kind, string label, string? value, uint? target, bool advanced)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        _entries.Add(new RecordDetailEntry
        {
            Kind = kind,
            Label = label,
            Value = value,
            LinkedFormId = target,
            IsAdvanced = advanced
        });
    }

    private void Close()
    {
        if (_entries.Count > 0)
        {
            _sections.Add(RecordDetailHelpers.Section(_title, _entries));
        }

        _entries = [];
    }
}
