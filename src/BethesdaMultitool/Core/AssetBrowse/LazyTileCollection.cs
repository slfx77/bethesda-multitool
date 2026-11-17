using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The asset gallery's items source: a display order of nodes whose tiles are made on first read, so a listing of
///     hundreds of thousands of files costs one reference per row until the item view realizes a row.
///     <para>
///         <see cref="Count" /> is the number of listed rows. The indexer makes the row's tile on its first read,
///         through the caller's cache, and returns that same instance on every later read. <see cref="Publish" />
///         replaces the whole order with one Reset and does nothing for an unchanged order.
///     </para>
///     <para>
///         The enumerator is complete: it yields every row's tile in display order, making the ones not yet made
///         through the same cache as the indexer (so each is the instance the indexer returns, and none is made
///         twice). ENUMERATING MAKES EVERY TILE. At Shared 36fa3c9f no Shared reader enumerates a list source on a
///         path the Assets gallery reaches: membership is <see cref="IndexOf(TTile)" /> plus one read of the
///         returned row (it enumerates only when that row holds another instance, which this collection never
///         returns); removed rows are reconciled only on Remove or Replace, which this collection never raises; and
///         the column fit reads the source only for a header with a SortProperty, which the Assets header has none
///         of (the gallery also sets MeasuresUnrealizedRows to false). <see cref="Enumerations" /> counts the
///         enumerations, so a look can tell one apart. A publication during an enumeration, or after its last row,
///         makes the next step throw <see cref="InvalidOperationException" />, as List does, so an old order's node
///         is never made into the caller's cache after its scope was released. LINQ's list fast paths bypass the
///         enumerator: ElementAt, and Select followed by ToArray, ToList or Count, read Count and the indexer; a
///         typed ToArray or ToList calls CopyTo, which throws.
///     </para>
///     <para>
///         <see cref="IndexOf(TTile)" /> and <see cref="Contains(TTile)" /> make nothing. A tile the indexer returned
///         under the current order is found at the row it was read for, in constant time; any other tile costs one
///         reference scan of the order (about 2 ms at 1.5 million rows), and the result is -1 unless the order lists
///         the tile's node and the caller's cache holds this very instance for it. The remembered rows (one dictionary
///         entry, about 28 bytes, per tile read) are dropped by every publication. Every mutator, and both CopyTo
///         overloads, throw <see cref="NotSupportedException" />: no reader of the gallery calls one.
///     </para>
///     <para>
///         Thread: the creating (UI) thread only. <see cref="Publish" />, the indexer,
///         <see cref="IndexOf(TTile)" /> and the enumerator throw <see cref="InvalidOperationException" /> on any
///         other thread.
///     </para>
/// </summary>
/// <typeparam name="TTile">The tile type; one tile per node, owned by the caller's cache.</typeparam>
internal sealed class LazyTileCollection<TTile> : IList<TTile>, IList, IReadOnlyList<TTile>,
    INotifyCollectionChanged, INotifyPropertyChanged where TTile : class
{
    private static readonly PropertyChangedEventArgs CountChangedArgs = new(nameof(Count));
    private static readonly PropertyChangedEventArgs IndexerChangedArgs = new("Item[]");
    private static readonly NotifyCollectionChangedEventArgs ResetArgs = new(NotifyCollectionChangedAction.Reset);
    private readonly Func<AssetNode, TTile?> _madeTile;
    private readonly Func<TTile, AssetNode> _nodeOf;
    private readonly int _ownerThreadId = Environment.CurrentManagedThreadId;
    private readonly Dictionary<TTile, int> _readRows = new(ReferenceEqualityComparer.Instance);
    private readonly Func<AssetNode, TTile> _tileFor;
    private AssetNode[] _order = [];
    private int _version;

    /// <summary>Borrows the caller's tile cache through three functions; the collection owns no tile.</summary>
    /// <param name="tileFor">The caller's get-or-make: the node's tile, made and cached on first call.</param>
    /// <param name="madeTile">The caller's cache read: the node's tile if made, else null; never makes one.</param>
    /// <param name="nodeOf">The node a tile shows.</param>
    internal LazyTileCollection(Func<AssetNode, TTile> tileFor, Func<AssetNode, TTile?> madeTile,
        Func<TTile, AssetNode> nodeOf)
    {
        ArgumentNullException.ThrowIfNull(tileFor);
        ArgumentNullException.ThrowIfNull(madeTile);
        ArgumentNullException.ThrowIfNull(nodeOf);
        _tileFor = tileFor;
        _madeTile = madeTile;
        _nodeOf = nodeOf;
    }

    /// <summary>Raised once, as a Reset, for every publication that changes the order.</summary>
    public event NotifyCollectionChangedEventHandler? CollectionChanged;

    /// <summary>Raised for Count (when it changed) and the indexer before each Reset.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>The number of listed rows, made or not.</summary>
    public int Count => _order.Length;

    /// <summary>Always true: the order is published, never edited.</summary>
    public bool IsReadOnly => true;

    /// <summary>How often <see cref="IndexOf(TTile)" /> scanned the order; its constant-time path never does.</summary>
    internal int OrderScans { get; private set; }

    /// <summary>How many enumerations began (calls to GetEnumerator); the made-tile log lines print it.</summary>
    internal int Enumerations { get; private set; }

    bool IList.IsFixedSize => false;
    bool ICollection.IsSynchronized => false;
    object ICollection.SyncRoot => this;

    /// <summary>The row's tile: made through the caller's cache on the first read, the same one afterwards.</summary>
    /// <param name="index">A row of the published order.</param>
    /// <returns>Its tile.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside the order.</exception>
    public TTile this[int index]
    {
        get
        {
            VerifyThread();
            if ((uint)index >= (uint)_order.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "Not a row of the published order.");
            }

            var tile = _tileFor(_order[index]);
            _readRows[tile] = index;
            return tile;
        }
    }

    TTile IList<TTile>.this[int index]
    {
        get => this[index];
        set => throw ReadOnly();
    }

    object? IList.this[int index]
    {
        get => this[index];
        set => throw ReadOnly();
    }

    /// <summary>Replaces the order; one Reset (and Count when it changed), nothing for the same references.</summary>
    /// <param name="order">The new display order; adopted, not copied.</param>
    /// <returns>Whether anything was published.</returns>
    internal bool Publish(AssetNode[] order)
    {
        ArgumentNullException.ThrowIfNull(order);
        VerifyThread();
        if (SameOrder(order))
        {
            return false;
        }

        var countChanged = order.Length != _order.Length;
        _order = order;
        _version++;
        _readRows.Clear();
        if (countChanged)
        {
            PropertyChanged?.Invoke(this, CountChangedArgs);
        }

        PropertyChanged?.Invoke(this, IndexerChangedArgs);
        CollectionChanged?.Invoke(this, ResetArgs);
        return true;
    }

    /// <summary>
    ///     The row of a tile of this order, or -1; makes nothing. The row the indexer last returned the tile for is
    ///     checked first (constant time); otherwise the order is scanned once for the tile's node. Either way the row
    ///     is returned only when the order lists the tile's node there and the caller's cache holds this very
    ///     instance; a tile of an earlier order whose node this order still lists, with the same instance cached, is
    ///     found at its new row.
    /// </summary>
    /// <param name="item">A tile.</param>
    /// <returns>
    ///     Its row, or -1 for a tile whose node this order does not list, a replaced instance, or a tile the caller's
    ///     cache never held.
    /// </returns>
    public int IndexOf(TTile item)
    {
        ArgumentNullException.ThrowIfNull(item);
        VerifyThread();
        var node = _nodeOf(item);
        if (!ReferenceEquals(_madeTile(node), item))
        {
            return -1;
        }

        if (_readRows.TryGetValue(item, out var row) && row < _order.Length && ReferenceEquals(_order[row], node))
        {
            return row;
        }

        OrderScans++;
        row = Array.IndexOf(_order, node);
        if (row >= 0)
        {
            _readRows[item] = row;
        }

        return row;
    }

    int IList.IndexOf(object? value) => value is TTile tile ? IndexOf(tile) : -1;

    /// <summary>Whether a tile is a made tile of this order; <see cref="IndexOf(TTile)" />'s cost.</summary>
    /// <param name="item">A tile.</param>
    /// <returns>True for a tile this order lists with this very instance.</returns>
    public bool Contains(TTile item) => IndexOf(item) >= 0;

    bool IList.Contains(object? value) => value is TTile tile && Contains(tile);

    /// <summary>Every row's tile in display order, made as the enumeration reaches it (see the summary).</summary>
    /// <returns>The tiles.</returns>
    /// <exception cref="InvalidOperationException">
    ///     Another thread, or (on a later step) a publication since the enumeration began.
    /// </exception>
    public IEnumerator<TTile> GetEnumerator()
    {
        VerifyThread();
        Enumerations++;
        return AllTiles(_order, _version);
    }

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    void ICollection<TTile>.Add(TTile item) => throw ReadOnly();

    int IList.Add(object? value) => throw ReadOnly();

    void ICollection<TTile>.Clear() => throw ReadOnly();

    void IList.Clear() => throw ReadOnly();

    void ICollection<TTile>.CopyTo(TTile[] array, int arrayIndex) => throw ReadOnly();

    void ICollection.CopyTo(Array array, int index) => throw ReadOnly();

    void IList<TTile>.Insert(int index, TTile item) => throw ReadOnly();

    void IList.Insert(int index, object? value) => throw ReadOnly();

    bool ICollection<TTile>.Remove(TTile item) => throw ReadOnly();

    void IList.Remove(object? value) => throw ReadOnly();

    void IList<TTile>.RemoveAt(int index) => throw ReadOnly();

    void IList.RemoveAt(int index) => throw ReadOnly();

    /// <summary>The refusal every mutator and both CopyTo overloads throw.</summary>
    /// <returns>The exception to throw.</returns>
    private static NotSupportedException ReadOnly() => new("The gallery's items are published, not edited.");

    /// <summary>Every row's tile of the order published when the enumeration began, made as it advances.</summary>
    /// <param name="order">The published order.</param>
    /// <param name="version">The publication count when the enumeration began.</param>
    /// <returns>The tiles in display order; each row is remembered as the indexer remembers it.</returns>
    private IEnumerator<TTile> AllTiles(AssetNode[] order, int version)
    {
        for (var index = 0; index < order.Length; index++)
        {
            VerifyStep(version);
            var tile = _tileFor(order[index]);
            _readRows[tile] = index;
            yield return tile;
        }

        // The step after the last row (or the first step of an empty order) is checked too, as List's is.
        VerifyStep(version);
    }

    /// <summary>Refuses an enumeration step on another thread or after a publication since it began.</summary>
    /// <param name="version">The publication count when the enumeration began.</param>
    /// <exception cref="InvalidOperationException">Another thread, or the order was published again.</exception>
    private void VerifyStep(int version)
    {
        VerifyThread();
        if (version != _version)
        {
            throw new InvalidOperationException("The gallery's order was published again during the enumeration.");
        }
    }

    /// <summary>Whether an order holds the same node references in the same slots.</summary>
    /// <param name="order">The candidate order.</param>
    /// <returns>True when nothing would change.</returns>
    private bool SameOrder(AssetNode[] order)
    {
        if (order.Length != _order.Length)
        {
            return false;
        }

        for (var index = 0; index < order.Length; index++)
        {
            if (!ReferenceEquals(order[index], _order[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Refuses a call from any thread but the creating one, as the renderers' owner checks do.</summary>
    /// <exception cref="InvalidOperationException">The caller is on another thread.</exception>
    private void VerifyThread()
    {
        if (Environment.CurrentManagedThreadId != _ownerThreadId)
        {
            throw new InvalidOperationException("The gallery's items source belongs to the thread that created it.");
        }
    }
}
