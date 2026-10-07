using BethesdaMultitool.Core.Formats.Esm.Models;

namespace BethesdaMultitool.Core.Semantic.LoadOrder;

/// <summary>
///     One top-level record list of <see cref="RecordCollection" />, read and filtered through typed delegates.
///     <para>
///         It replaces the reflection the load-order views used over the collection's <c>List&lt;T&gt;</c>
///         properties and their records' <c>FormId</c> property, which the trimmer could not follow. Built only by
///         <see cref="Create{T}" />; the generated <see cref="RecordCollectionRecordLists.All" /> holds one
///         accessor per list, in declaration order. A list that is null is skipped, as the reflection loops skipped
///         it.
///     </para>
/// </summary>
internal sealed class RecordListAccessor
{
    private readonly Func<RecordCollection, object?> _list;
    private readonly Func<RecordCollection, Func<uint, bool>, int> _removeWhere;
    private readonly Action<RecordCollection, Action<uint>> _forEachFormId;

    private RecordListAccessor(string name, Func<RecordCollection, object?> list,
        Func<RecordCollection, Func<uint, bool>, int> removeWhere, Action<RecordCollection, Action<uint>> forEachFormId)
    {
        Name = name;
        _list = list;
        _removeWhere = removeWhere;
        _forEachFormId = forEachFormId;
    }

    /// <summary>The name of the <see cref="RecordCollection" /> property this accessor reads.</summary>
    internal string Name { get; }

    /// <summary>Reads the list from <paramref name="records" />.</summary>
    /// <param name="records">The collection to read.</param>
    /// <returns>The list instance the property holds, or null when it holds none.</returns>
    internal object? List(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return _list(records);
    }

    /// <summary>
    ///     Removes, in place, every record whose FormID satisfies <paramref name="predicate" />; the survivors keep
    ///     their order. A null list is skipped.
    /// </summary>
    /// <param name="records">The collection whose list is filtered.</param>
    /// <param name="predicate">Called once per record with its FormID; true removes the record.</param>
    /// <returns>The number of records removed, 0 for a null list.</returns>
    internal int RemoveWhere(RecordCollection records, Func<uint, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(predicate);
        return _removeWhere(records, predicate);
    }

    /// <summary>
    ///     Calls <paramref name="visit" /> with the FormID of every record, in list order. A null list is skipped.
    /// </summary>
    /// <param name="records">The collection to read.</param>
    /// <param name="visit">Receives each FormID.</param>
    internal void ForEachFormId(RecordCollection records, Action<uint> visit)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(visit);
        _forEachFormId(records, visit);
    }

    /// <summary>Creates the accessor of one record list.</summary>
    /// <typeparam name="T">The record type the list holds.</typeparam>
    /// <param name="name">The property name, written as <c>nameof(RecordCollection.Property)</c>.</param>
    /// <param name="list">Reads the property; it may return null.</param>
    /// <param name="formId">Reads a record's FormID.</param>
    /// <returns>The accessor.</returns>
    internal static RecordListAccessor Create<T>(string name, Func<RecordCollection, List<T>?> list,
        Func<T, uint> formId)
        where T : class
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(formId);
        return new RecordListAccessor(
            name,
            records => list(records),
            (records, predicate) => list(records)?.RemoveAll(item => predicate(formId(item))) ?? 0,
            (records, visit) =>
            {
                if (list(records) is not { } items)
                {
                    return;
                }

                foreach (var item in items)
                {
                    visit(formId(item));
                }
            });
    }
}
