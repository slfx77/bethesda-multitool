using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The Details sort's keys of one listing, read once per listing, so that every later sort of it compares integers.
///     <para>
///         Each text a sort compares (the name, the folder, the type caption, the extension, the format, the source)
///         becomes a dense rank: the place of its value among the listing's distinct values in natural order ignoring
///         case (<see cref="NaturalStringComparer" />), where values that compare equal (case variants) share one rank.
///         So comparing two ranks gives what comparing the two texts gives. The ranks are found without comparing
///         texts with that comparer: each distinct text is folded once into a natural key (<see cref="NaturalKey" />)
///         whose ordinal order is the comparer's order up to its final tie-breaks, the keys are sorted ordinally, and
///         only texts with equal keys (leading-zero and case variants) are compared with the comparer itself.
///         Sizes and dates are kept as numbers. A picture's size and a movie's duration are the rows' own, replaced by
///         what an ordering request passes for the tiles the gallery has made.
///     </para>
///     <para>
///         The rows in name order (the name's rank, then the listing order) are kept too: a Name sort is a walk of
///         them, with no sort at all, and every other sort orders the visible rows taken in that order by the column
///         alone, the place in it breaking ties, which is the name ascending and then the source order.
///     </para>
///     <para>
///         <see cref="Order" /> returns exactly what <see cref="AssetGallerySort.Order{T}" /> returns for the same
///         rows and values: the column's values in the sort's direction with unknown values last in both directions,
///         then the name ascending, then the source order. Every key ends with the row's place in name order, so no
///         two keys are equal and the result does not depend on whether the sort algorithm is stable.
///     </para>
///     <para>
///         Immutable once built, so <see cref="Order" /> may run on any thread. It holds seven ints, a size and a date
///         per row: 44 bytes, about 22 MB at Fallout 4's root (505,630 rows).
///     </para>
/// </summary>
internal sealed class AssetGalleryOrderIndex
{
    /// <summary>The rank of an unknown text (a type caption or a source label nothing supplied).</summary>
    private const int UnknownRank = -1;

    /// <summary>The ticks of an unknown date; a known date's ticks are never negative.</summary>
    private const long UnknownTicks = -1;

    /// <summary>How many rows are read between two cancellation checks.</summary>
    private const int CancellationStride = 4096;

    private readonly int[] _byName;
    private readonly int[] _extensions;
    private readonly int[] _folders;
    private readonly int[] _formats;
    private readonly Dictionary<int, AssetGalleryLoadedValues> _loaded;
    private readonly long[] _modified;
    private readonly int[] _names;
    private readonly long[] _sizes;
    private readonly int[] _sources;
    private readonly int[] _types;

    /// <summary>Adopts the per-row keys a build made and puts the rows in name order.</summary>
    private AssetGalleryOrderIndex(int[] names, int nameRanks, int[] folders, int[] types, int[] extensions,
        int[] formats, int[] sources, long[] sizes, long[] modified, Dictionary<int, AssetGalleryLoadedValues> loaded)
    {
        _names = names;
        _folders = folders;
        _types = types;
        _extensions = extensions;
        _formats = formats;
        _sources = sources;
        _sizes = sizes;
        _modified = modified;
        _loaded = loaded;
        _byName = InRankOrder(names, nameRanks);
    }

    /// <summary>The number of rows of the listing the index was built for.</summary>
    internal int Count => _names.Length;

    /// <summary>Builds the index of a list of rows.</summary>
    /// <param name="rows">The listing's rows in listing order.</param>
    /// <param name="token">Stops the build.</param>
    /// <returns>The index.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static AssetGalleryOrderIndex Build(IReadOnlyList<AssetGalleryRowValues> rows, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return Build(rows.Count, row => rows[row], token);
    }

    /// <summary>
    ///     Builds the index of a gallery listing from what a new tile of each node reports
    ///     (<see cref="AssetGalleryUnloadedValues" />): no decoded size and no duration.
    /// </summary>
    /// <param name="listing">The projection's listed nodes in listing order.</param>
    /// <param name="typeTexts">Each kind's Type caption in the display language, read on the UI thread.</param>
    /// <param name="token">Stops the build.</param>
    /// <param name="formatText">
    ///     A node's Format text from the header census, safe to call off the UI thread; null when no census has been
    ///     published, which gives every row an empty Format text.
    /// </param>
    /// <returns>The index.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static AssetGalleryOrderIndex ForNodes(IReadOnlyList<AssetNode> listing,
        Dictionary<AssetNodeKind, string> typeTexts, CancellationToken token,
        Func<AssetNode, string>? formatText = null)
    {
        ArgumentNullException.ThrowIfNull(listing);
        ArgumentNullException.ThrowIfNull(typeTexts);
        var unloaded = new AssetGalleryUnloadedValues(kind => typeTexts.GetValueOrDefault(kind, string.Empty),
            formatText);
        return Build(listing.Count, row => unloaded.For(listing[row]), token);
    }

    /// <summary>
    ///     Builds the index of <paramref name="count" /> rows, reading each row once: one linear pass collects each
    ///     distinct text once (the extension without a string per row), then each text column is ranked.
    /// </summary>
    /// <param name="count">The number of rows.</param>
    /// <param name="rowAt">Reads one row by its place in the listing.</param>
    /// <param name="token">Stops the build.</param>
    /// <returns>The index.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal static AssetGalleryOrderIndex Build(int count, Func<int, AssetGalleryRowValues> rowAt,
        CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentNullException.ThrowIfNull(rowAt);
        var names = new TextRanks(count, false);
        var folders = new TextRanks(count, false);
        var types = new TextRanks(count, true);
        var extensions = new TextRanks(count, false);
        var formats = new TextRanks(count, true);
        var sources = new TextRanks(count, true);
        var sizes = new long[count];
        var modified = new long[count];
        var loaded = new Dictionary<int, AssetGalleryLoadedValues>();
        for (var row = 0; row < count; row++)
        {
            if (row % CancellationStride == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            var values = rowAt(row);
            names.Add(row, values.Name);
            folders.Add(row, values.FolderText);
            types.Add(row, values.TypeText);
            extensions.Add(row, ExtensionOf(values.Name));
            formats.Add(row, values.FormatText);
            sources.Add(row, values.SourceText);
            sizes[row] = values.Size;
            modified[row] = values.ModifiedUtc?.Ticks ?? UnknownTicks;
            if (values.Image is not null || values.Duration is not null)
            {
                loaded.Add(row, new AssetGalleryLoadedValues(values.Image, values.Duration));
            }
        }

        var nameRanks = names.Finish(token);
        return new AssetGalleryOrderIndex(nameRanks, names.RankCount, folders.Finish(token), types.Finish(token),
            extensions.Finish(token), formats.Finish(token), sources.Finish(token), sizes, modified, loaded);
    }

    /// <summary>
    ///     Orders rows of this listing under a sort: what <see cref="AssetGallerySort.Order{T}" /> returns for the same
    ///     rows in the same order. No sort returns the rows in the order given. A Name sort walks the rows in name
    ///     order (no sort); any other sort orders the visible rows, taken in name order, by the column alone.
    /// </summary>
    /// <param name="sort">The sort in effect.</param>
    /// <param name="rows">Rows of this listing (their places in it) in source order: the visible ones.</param>
    /// <param name="loaded">
    ///     What the loader has published for the made tiles, by row; it replaces a row's own picture size and duration.
    ///     Null when the sort reads neither.
    /// </param>
    /// <param name="token">Stops the ordering before the sort itself.</param>
    /// <returns>A new array of the rows in display order.</returns>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal int[] Order(AssetGallerySort sort, List<int> rows,
        Dictionary<int, AssetGalleryLoadedValues>? loaded, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(sort);
        ArgumentNullException.ThrowIfNull(rows);
        if (sort.Column is not { } column || rows.Count < 2)
        {
            return [.. rows];
        }

        var inNameOrder = VisibleInNameOrder(rows, token);
        if (column == AssetGalleryColumn.Name)
        {
            return sort.Ascending ? inNameOrder : NameGroupsReversed(inNameOrder);
        }

        var keys = new OrderKey[inNameOrder.Length];
        for (var place = 0; place < keys.Length; place++)
        {
            if (place % CancellationStride == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            keys[place] = Key(column, inNameOrder[place], place, loaded);
        }

        token.ThrowIfCancellationRequested();
        keys.AsSpan().Sort(new OrderKeyComparer(sort.Ascending));
        var ordered = new int[keys.Length];
        for (var place = 0; place < ordered.Length; place++)
        {
            ordered[place] = inNameOrder[keys[place].Place];
        }

        return ordered;
    }

    /// <summary>
    ///     The extension a row's name gives, without making a string: what
    ///     <see cref="AssetGalleryRowValues.Extension" /> returns, as a span of the name.
    /// </summary>
    /// <param name="name">The name, or null.</param>
    /// <returns>The text after the last dot; empty when there is none or the dot is last.</returns>
    private static ReadOnlySpan<char> ExtensionOf(string? name)
    {
        var text = (name ?? string.Empty).AsSpan();
        var dot = text.LastIndexOf('.');
        return dot < 0 || dot == text.Length - 1 ? ReadOnlySpan<char>.Empty : text[(dot + 1)..];
    }

    /// <summary>Every row in name order: by the name's rank, then by the listing order (a counting sort).</summary>
    /// <param name="ranks">Each row's name rank.</param>
    /// <param name="rankCount">The number of distinct ranks.</param>
    /// <returns>The rows in name order.</returns>
    private static int[] InRankOrder(int[] ranks, int rankCount)
    {
        var starts = new int[rankCount + 1];
        foreach (var rank in ranks)
        {
            starts[rank + 1]++;
        }

        for (var rank = 0; rank < rankCount; rank++)
        {
            starts[rank + 1] += starts[rank];
        }

        var ordered = new int[ranks.Length];
        for (var row = 0; row < ranks.Length; row++)
        {
            ordered[starts[ranks[row]]++] = row;
        }

        return ordered;
    }

    /// <summary>The visible rows in name order: a walk of all rows in name order keeping the visible ones.</summary>
    /// <param name="rows">The visible rows.</param>
    /// <param name="token">Stops the walk.</param>
    /// <returns>The visible rows by name rank, then listing order.</returns>
    private int[] VisibleInNameOrder(List<int> rows, CancellationToken token)
    {
        var visible = new bool[_names.Length];
        foreach (var row in rows)
        {
            visible[row] = true;
        }

        var ordered = new int[rows.Count];
        var next = 0;
        for (var place = 0; place < _byName.Length; place++)
        {
            if (place % CancellationStride == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            var row = _byName[place];
            if (visible[row])
            {
                ordered[next++] = row;
            }
        }

        return ordered;
    }

    /// <summary>
    ///     A descending Name sort: the groups of equal names from the last to the first, each group still in listing
    ///     order (the tie-break, the name ascending and the source order, does not take the direction).
    /// </summary>
    /// <param name="inNameOrder">The visible rows in name order.</param>
    /// <returns>The rows in display order.</returns>
    private int[] NameGroupsReversed(int[] inNameOrder)
    {
        var ordered = new int[inNameOrder.Length];
        var next = 0;
        var end = inNameOrder.Length;
        while (end > 0)
        {
            var start = end - 1;
            var rank = _names[inNameOrder[start]];
            while (start > 0 && _names[inNameOrder[start - 1]] == rank)
            {
                start--;
            }

            Array.Copy(inNameOrder, start, ordered, next, end - start);
            next += end - start;
            end = start;
        }

        return ordered;
    }

    /// <summary>
    ///     One row's key under a column other than Name: unknown or not, up to three numbers compared in the sort's
    ///     direction (the column's value; the Type column's extension; the dimensions' width and height), and the row's
    ///     place in name order, which breaks every tie as the name ascending and then the source order do.
    /// </summary>
    /// <param name="column">The sorted column.</param>
    /// <param name="row">The row's place in the listing.</param>
    /// <param name="place">The row's place among the visible rows in name order.</param>
    /// <param name="loaded">The made tiles' published values by row, or null.</param>
    /// <returns>The key.</returns>
    private OrderKey Key(AssetGalleryColumn column, int row, int place,
        Dictionary<int, AssetGalleryLoadedValues>? loaded)
    {
        var known = new OrderKey(false, 0, 0, 0, place);
        var unknown = known with { Unknown = true };
        return column switch
        {
            AssetGalleryColumn.Folder => known with { First = _folders[row] },
            AssetGalleryColumn.Modified => _modified[row] == UnknownTicks
                ? unknown
                : known with { First = _modified[row] },
            AssetGalleryColumn.Type => TypeKey(row, known, unknown),
            AssetGalleryColumn.Format => _formats[row] == UnknownRank ? unknown : known with { First = _formats[row] },
            AssetGalleryColumn.Size => known with { First = _sizes[row] },
            AssetGalleryColumn.Dimensions => Loaded(row, loaded).Image is { } image
                ? known with { First = (long)image.Width * image.Height, Second = image.Width, Third = image.Height }
                : unknown,
            AssetGalleryColumn.Frames => Loaded(row, loaded).Image is { } frames
                ? known with { First = frames.FrameCount }
                : unknown,
            AssetGalleryColumn.Duration => Loaded(row, loaded).Duration is { } duration
                ? known with { First = duration.Ticks }
                : unknown,
            AssetGalleryColumn.Source => _sources[row] == UnknownRank ? unknown : known with { First = _sources[row] },
            _ => throw new InvalidOperationException($"No comparison for the {column} column.")
        };
    }

    /// <summary>
    ///     The Type column's key: the caption's rank, unknown when the row has none, then the extension's rank, which
    ///     the present comparison applies in the sort's direction even when both captions are unknown.
    /// </summary>
    /// <param name="row">The row's place in the listing.</param>
    /// <param name="known">The row's key with no value yet.</param>
    /// <param name="unknown">The same key marked unknown.</param>
    /// <returns>The key.</returns>
    private OrderKey TypeKey(int row, OrderKey known, OrderKey unknown)
    {
        var caption = _types[row] == UnknownRank ? unknown : known with { First = _types[row] };
        return caption with { Second = _extensions[row] };
    }

    /// <summary>A row's picture size and duration: the made tile's when the request has one, else its own.</summary>
    /// <param name="row">The row's place in the listing.</param>
    /// <param name="loaded">The made tiles' published values by row, or null.</param>
    /// <returns>The values, unknown when neither has them.</returns>
    private AssetGalleryLoadedValues Loaded(int row, Dictionary<int, AssetGalleryLoadedValues>? loaded)
    {
        if (loaded is not null && loaded.TryGetValue(row, out var made))
        {
            return made;
        }

        return _loaded.GetValueOrDefault(row);
    }

    /// <summary>One row's sort key; see <see cref="Key" />.</summary>
    /// <param name="Unknown">Whether the column's value is unknown: it sorts last in both directions.</param>
    /// <param name="First">The column's value, or its rank.</param>
    /// <param name="Second">The Type column's extension rank, or the dimensions' width.</param>
    /// <param name="Third">The dimensions' height.</param>
    /// <param name="Place">The row's place in name order: the ascending tie-break.</param>
    private readonly record struct OrderKey(bool Unknown, long First, long Second, long Third, int Place);

    /// <summary>
    ///     Compares two keys as the present comparison compares two rows: unknown last, then the values in the sort's
    ///     direction, then the place in name order (the name ascending, then the source order).
    /// </summary>
    private readonly struct OrderKeyComparer : IComparer<OrderKey>
    {
        private readonly bool _ascending;

        /// <summary>A comparer for one direction.</summary>
        /// <param name="ascending">The sort's direction.</param>
        internal OrderKeyComparer(bool ascending) => _ascending = ascending;

        /// <summary>Compares two keys.</summary>
        /// <param name="x">The first key.</param>
        /// <param name="y">The second key.</param>
        /// <returns>A negative value when <paramref name="x" /> comes first; never zero for two rows.</returns>
        public int Compare(OrderKey x, OrderKey y)
        {
            if (x.Unknown != y.Unknown)
            {
                return x.Unknown ? 1 : -1;
            }

            var comparison = x.First.CompareTo(y.First);
            if (comparison == 0)
            {
                comparison = x.Second.CompareTo(y.Second);
            }

            if (comparison == 0)
            {
                comparison = x.Third.CompareTo(y.Third);
            }

            if (comparison != 0)
            {
                return _ascending ? comparison : -comparison;
            }

            return x.Place.CompareTo(y.Place);
        }
    }

    /// <summary>
    ///     Gives each row the dense natural rank of one of its texts: the texts are collected once (each distinct
    ///     text once, by ordinal identity), each distinct text is folded once into its natural key and the keys are
    ///     sorted ordinally; texts with equal keys are then ordered by the comparer itself, and texts that compare
    ///     equal there share a rank. Null is a value of its own and sorts first, as the comparer orders it.
    /// </summary>
    private sealed class TextRanks
    {
        private readonly bool _emptyIsUnknown;
        private readonly Dictionary<string, int> _slotOf = new(StringComparer.Ordinal);
        private readonly int[] _slots;
        private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> _spans;
        private readonly List<string?> _values = [];
        private int _nullSlot = -1;

        /// <summary>Starts the ranks of <paramref name="count" /> rows.</summary>
        /// <param name="count">The number of rows.</param>
        /// <param name="emptyIsUnknown">Whether a null or empty text is unknown (no rank) rather than a value.</param>
        internal TextRanks(int count, bool emptyIsUnknown)
        {
            _slots = new int[count];
            _emptyIsUnknown = emptyIsUnknown;
            _spans = _slotOf.GetAlternateLookup<ReadOnlySpan<char>>();
        }

        /// <summary>The number of distinct ranks, known after <see cref="Finish" />.</summary>
        internal int RankCount { get; private set; }

        /// <summary>Records one row's text.</summary>
        /// <param name="row">The row's place in the listing.</param>
        /// <param name="value">Its text.</param>
        internal void Add(int row, string? value)
        {
            if (_emptyIsUnknown && string.IsNullOrEmpty(value))
            {
                _slots[row] = UnknownRank;
                return;
            }

            if (value is null)
            {
                if (_nullSlot < 0)
                {
                    _nullSlot = _values.Count;
                    _values.Add(null);
                }

                _slots[row] = _nullSlot;
                return;
            }

            if (!_slotOf.TryGetValue(value, out var slot))
            {
                slot = _values.Count;
                _slotOf.Add(value, slot);
                _values.Add(value);
            }

            _slots[row] = slot;
        }

        /// <summary>Records one row's text given as a span; a string is made only for a text not seen before.</summary>
        /// <param name="row">The row's place in the listing.</param>
        /// <param name="value">Its text.</param>
        internal void Add(int row, ReadOnlySpan<char> value)
        {
            if (_emptyIsUnknown && value.IsEmpty)
            {
                _slots[row] = UnknownRank;
                return;
            }

            if (!_spans.TryGetValue(value, out var slot))
            {
                var text = value.ToString();
                slot = _values.Count;
                _slotOf.Add(text, slot);
                _values.Add(text);
            }

            _slots[row] = slot;
        }

        /// <summary>Ranks the distinct texts and gives every row its text's rank.</summary>
        /// <param name="token">Stops the ranking before the sort.</param>
        /// <returns>The rank of each row, <see cref="UnknownRank" /> for an unknown text.</returns>
        internal int[] Finish(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var rankOf = RanksOf(_values.ToArray(), _nullSlot, out var rankCount, token);
            RankCount = rankCount;
            for (var row = 0; row < _slots.Length; row++)
            {
                if (_slots[row] != UnknownRank)
                {
                    _slots[row] = rankOf[_slots[row]];
                }
            }

            return _slots;
        }

        /// <summary>
        ///     The dense natural rank of each distinct text: null first (rank 0, when present), then the texts in
        ///     the ordinal order of their natural keys (<see cref="NaturalKey" />), and, among texts with an equal
        ///     key, in the comparer's own order; texts the comparer finds equal share a rank.
        /// </summary>
        /// <param name="values">The distinct texts.</param>
        /// <param name="nullSlot">The slot of null, or -1 when no row has a null text.</param>
        /// <param name="rankCount">The number of distinct ranks.</param>
        /// <param name="token">Stops the ranking between its steps.</param>
        /// <returns>The rank of each text, by its slot.</returns>
        private static int[] RanksOf(string?[] values, int nullSlot, out int rankCount, CancellationToken token)
        {
            var rankOf = new int[values.Length];
            var texts = new List<int>(values.Length);
            for (var slot = 0; slot < values.Length; slot++)
            {
                if (slot != nullSlot)
                {
                    texts.Add(slot);
                }
            }

            var slots = texts.ToArray();
            var keys = new string[slots.Length];
            for (var place = 0; place < slots.Length; place++)
            {
                keys[place] = NaturalKey.Of(values[slots[place]]!);
            }

            token.ThrowIfCancellationRequested();
            Array.Sort(keys, slots, StringComparer.Ordinal);
            token.ThrowIfCancellationRequested();
            // Null orders before every text, the empty one included (the comparer's null rule).
            var rank = nullSlot >= 0 ? 0 : -1;
            var start = 0;
            while (start < slots.Length)
            {
                var end = start + 1;
                while (end < slots.Length && string.Equals(keys[end], keys[start], StringComparison.Ordinal))
                {
                    end++;
                }

                // Texts with equal keys differ only where the comparer's final tie-breaks look: its own order there.
                if (end - start > 1)
                {
                    Array.Sort(slots, start, end - start,
                        Comparer<int>.Create((left, right) =>
                            NaturalStringComparer.OrdinalIgnoreCase.Compare(values[left], values[right])));
                }

                for (var place = start; place < end; place++)
                {
                    if (place == start || NaturalStringComparer.OrdinalIgnoreCase.Compare(values[slots[place - 1]],
                            values[slots[place]]) != 0)
                    {
                        rank++;
                    }

                    rankOf[slots[place]] = rank;
                }

                start = end;
            }

            rankCount = rank + 1;
            return rankOf;
        }
    }
}
