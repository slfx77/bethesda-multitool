using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The asset gallery's sort: one Details column and a direction, or none, which keeps the source's own order (folders
///     first, then names ordinal ignoring case, as <see cref="AssetTreeBuilder" /> sorted them). Like Explorer's, it is
///     chosen in the toolbar or a Details header and applies to both gallery views; it persists in the workflow settings beside the
///     gallery's view mode.
///     <para>
///         Names compare naturally (<c>TEXTURE.2</c> before <c>TEXTURE.10</c>). Sizes, dates, dimensions (pixel area,
///         then width, then height), frame counts and durations compare by value, never by their display text. Type
///         compares by its caption, then by extension. Format and Source compare their text naturally. A value that is
///         unknown sorts after every known value in BOTH directions, so reversing a sort never fills the top of the list
///         with rows that have not loaded yet. Every tie falls back to the name ascending and then to the source order,
///         so the result is deterministic.
///     </para>
///     <para>
///         The sort reads the values a row has at the moment it is applied. A dimension or duration the loader publishes
///         later does not move its row until the sort is applied again, so rows never jump under the pointer.
///     </para>
/// </summary>
/// <param name="Column">The sorted column, or null for the source order.</param>
/// <param name="Ascending">The direction; ignored when <paramref name="Column" /> is null.</param>
internal sealed record AssetGallerySort(AssetGalleryColumn? Column, bool Ascending)
{
    /// <summary>The workflow-settings key, beside Shared's <c>Browser.Assets.Images.ViewMode</c>.</summary>
    internal const string SettingsKey = "Browser.Assets.Images.Sort";

    private const string AscendingText = "ascending";
    private const string DescendingText = "descending";

    /// <summary>No sort: the source's own order.</summary>
    internal static AssetGallerySort None { get; } = new(null, true);

    /// <summary>The next sort after a header activation: the same column reverses, another column starts ascending.</summary>
    /// <param name="column">The activated column.</param>
    /// <returns>The replacement sort.</returns>
    internal AssetGallerySort Toggle(AssetGalleryColumn column) =>
        Column == column ? this with { Ascending = !Ascending } : new AssetGallerySort(column, true);

    /// <summary>
    ///     The sort a column set can show: this one, or none when its column is not among <paramref name="shown" />. The
    ///     stored preference is kept, so a later source that shows the column sorts by it again.
    /// </summary>
    /// <param name="shown">The columns the gallery currently shows.</param>
    /// <returns>This sort or <see cref="None" />.</returns>
    internal AssetGallerySort EffectiveFor(IReadOnlyList<AssetGalleryColumn> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        return Column is { } column && !shown.Contains(column) ? None : this;
    }

    /// <summary>
    ///     Reads a stored sort. A missing, malformed or unknown value is no sort; only the exact spellings
    ///     <see cref="ToSetting" /> writes are accepted.
    /// </summary>
    /// <param name="values">The workflow settings as stored; unknown keys are ignored.</param>
    /// <returns>The stored sort, or <see cref="None" />.</returns>
    internal static AssetGallerySort Parse(IReadOnlyDictionary<string, string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (!values.TryGetValue(SettingsKey, out var text))
        {
            return None;
        }

        var separator = text.IndexOf(':', StringComparison.Ordinal);
        if (separator <= 0 || !AssetGalleryColumns.TryParseId(text[..separator], out var column))
        {
            return None;
        }

        return text[(separator + 1)..] switch
        {
            AscendingText => new AssetGallerySort(column, true),
            DescendingText => new AssetGallerySort(column, false),
            _ => None
        };
    }

    /// <summary>The one setting this sort persists: <c>column:ascending</c> or <c>column:descending</c>, or null to remove it.</summary>
    /// <returns>The key and its value; a null value removes the key from the store.</returns>
    internal KeyValuePair<string, string?> ToSetting()
    {
        if (Column is not { } column)
        {
            return new(SettingsKey, null);
        }

        var direction = Ascending ? AscendingText : DescendingText;
        return new(SettingsKey, AssetGalleryColumns.Id(column) + ":" + direction);
    }

    /// <summary>
    ///     Orders a copy of <paramref name="items" />; the input is not changed, and no sort returns the input order.
    ///     The gallery orders a listing above <see cref="AssetGalleryRequest.SynchronousRows" /> rows through
    ///     <see cref="AssetGalleryOrderIndex.Order" /> instead, off the UI thread, which returns this same order.
    /// </summary>
    /// <typeparam name="T">The row type.</typeparam>
    /// <param name="items">The rows in source order.</param>
    /// <param name="values">Reads one row's values; called once per row.</param>
    /// <returns>A new array in sorted order.</returns>
    internal T[] Order<T>(IReadOnlyList<T> items, Func<T, AssetGalleryRowValues> values)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(values);
        var source = new T[items.Count];
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = items[index];
        }

        if (Column is null || source.Length < 2)
        {
            return source;
        }

        // A Type sort reads each row's extension once here: read inside a comparison it would make a new string per
        // comparison, which a whole game's listing (10^5 to 10^6 rows) cannot afford. Keys are passed by reference.
        var keys = new AssetGalleryRowValues[source.Length];
        var extensions = Column == AssetGalleryColumn.Type ? new string[source.Length] : null;
        var positions = new int[source.Length];
        for (var index = 0; index < source.Length; index++)
        {
            keys[index] = values(source[index]);
            if (extensions is not null)
            {
                extensions[index] = keys[index].Extension;
            }

            positions[index] = index;
        }

        Array.Sort(positions, (left, right) =>
        {
            var comparison = Compare(in keys[left], in keys[right], extensions?[left], extensions?[right]);
            return comparison != 0 ? comparison : left.CompareTo(right);
        });
        var ordered = new T[source.Length];
        for (var index = 0; index < ordered.Length; index++)
        {
            ordered[index] = source[positions[index]];
        }

        return ordered;
    }

    /// <summary>
    ///     Compares two rows under this sort: the column's values in its direction with unknown values last, then the
    ///     name ascending. Zero means the caller keeps the source order.
    /// </summary>
    /// <param name="left">The first row.</param>
    /// <param name="right">The second row.</param>
    /// <returns>A negative value when <paramref name="left" /> comes first.</returns>
    internal int Compare(in AssetGalleryRowValues left, in AssetGalleryRowValues right) =>
        Compare(in left, in right, null, null);

    /// <summary>
    ///     The two-row comparison with the rows' extensions when the caller read them once per row; null reads them
    ///     from the rows. The folder compares naturally with the root's empty text first ascending: it is the root,
    ///     not an unknown value.
    /// </summary>
    /// <param name="left">The first row.</param>
    /// <param name="right">The second row.</param>
    /// <param name="leftExtension">The first row's extension, or null.</param>
    /// <param name="rightExtension">The second row's extension, or null.</param>
    /// <returns>A negative value when <paramref name="left" /> comes first.</returns>
    private int Compare(in AssetGalleryRowValues left, in AssetGalleryRowValues right, string? leftExtension,
        string? rightExtension)
    {
        var comparison = Column switch
        {
            null => 0,
            AssetGalleryColumn.Name => Directed(Natural(left.Name, right.Name)),
            AssetGalleryColumn.Folder => Directed(Natural(left.FolderText, right.FolderText)),
            AssetGalleryColumn.Modified => CompareKnown(left.ModifiedUtc, right.ModifiedUtc),
            AssetGalleryColumn.Type => CompareType(in left, in right, leftExtension, rightExtension),
            AssetGalleryColumn.Format => CompareText(left.FormatText, right.FormatText),
            AssetGalleryColumn.Size => Directed(left.Size.CompareTo(right.Size)),
            AssetGalleryColumn.Dimensions => CompareDimensions(left.Image, right.Image),
            AssetGalleryColumn.Frames => CompareKnown(left.Image?.FrameCount, right.Image?.FrameCount),
            AssetGalleryColumn.Duration => CompareKnown(left.Duration, right.Duration),
            AssetGalleryColumn.Source => CompareText(left.SourceText, right.SourceText),
            _ => throw new InvalidOperationException($"No comparison for the {Column} column.")
        };
        return comparison != 0 ? comparison : Natural(left.Name, right.Name);
    }

    /// <summary>Names and captions in natural order, ignoring case: digit runs compare by value.</summary>
    private static int Natural(string? left, string? right) => NaturalStringComparer.OrdinalIgnoreCase.Compare(left, right);

    /// <summary>Places unknown values: null when both are known, zero when both are unknown, otherwise the unknown one last.</summary>
    /// <param name="leftUnknown">Whether the first value is unknown.</param>
    /// <param name="rightUnknown">Whether the second value is unknown.</param>
    private static int? UnknownLast(bool leftUnknown, bool rightUnknown) => (leftUnknown, rightUnknown) switch
    {
        (false, false) => null,
        (true, true) => 0,
        (true, false) => 1,
        (false, true) => -1
    };

    /// <summary>Applies the direction to a comparison of two known values.</summary>
    private int Directed(int comparison) => Ascending ? comparison : -comparison;

    /// <summary>Compares two optional quantities with unknown values last in both directions.</summary>
    private int CompareKnown<TValue>(TValue? left, TValue? right) where TValue : struct, IComparable<TValue> =>
        UnknownLast(left is null, right is null) ?? Directed(left!.Value.CompareTo(right!.Value));

    /// <summary>Compares two texts naturally with empty text, which no source supplied, last in both directions.</summary>
    private int CompareText(string? left, string? right) =>
        UnknownLast(string.IsNullOrEmpty(left), string.IsNullOrEmpty(right)) ?? Directed(Natural(left, right));

    /// <summary>The type caption, then the extension, both in the sort's direction.</summary>
    /// <param name="left">The first row.</param>
    /// <param name="right">The second row.</param>
    /// <param name="leftExtension">The first row's extension read once per row, or null to read it here.</param>
    /// <param name="rightExtension">The second row's extension read once per row, or null to read it here.</param>
    private int CompareType(in AssetGalleryRowValues left, in AssetGalleryRowValues right, string? leftExtension,
        string? rightExtension)
    {
        var comparison = CompareText(left.TypeText, right.TypeText);
        if (comparison != 0)
        {
            return comparison;
        }

        var leftKey = leftExtension ?? left.Extension;
        var rightKey = rightExtension ?? right.Extension;
        return Directed(Natural(leftKey, rightKey));
    }

    /// <summary>Pixel area, then width, then height, with an unknown size last in both directions.</summary>
    private int CompareDimensions(AssetImageInfo? left, AssetImageInfo? right)
    {
        if (UnknownLast(left is null, right is null) is { } placement)
        {
            return placement;
        }

        var comparison = ((long)left!.Width * left.Height).CompareTo((long)right!.Width * right.Height);
        if (comparison == 0)
        {
            comparison = left.Width.CompareTo(right.Width);
        }

        if (comparison == 0)
        {
            comparison = left.Height.CompareTo(right.Height);
        }

        return Directed(comparison);
    }
}
