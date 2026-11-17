using System.Collections;
using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the Assets gallery's lazy items source (ASSET-LAZY): a tile is made on the first index read of its row and
///     only then, Count is the listed rows, one publication raises one Reset, the enumerator yields only made tiles,
///     IndexOf and Contains make nothing and answer by instance in constant time for a tile the indexer returned, and
///     the collection refuses edits and other threads. Each test names the wrong implementation it catches.
///     <para>
///         The enumeration is read by a plain foreach (<see cref="Enumerated" />), never through LINQ or a collection
///         assertion: LINQ's list fast paths (ElementAt, and Select followed by ToArray, ToList or Count) read Count
///         and the indexer, a typed ToArray or ToList calls CopyTo, and xUnit's collection assertions may use Count;
///         any of them would test something other than the enumerator.
///     </para>
/// </summary>
public sealed class LazyTileCollectionTests
{
    /// <summary>The notifications of a first publication of three rows: Count, the indexer, then one Reset.</summary>
    private static readonly string[] FirstPublication = ["Count", "Item[]", "Reset"];

    /// <summary>The notifications of a reorder: the count is unchanged, so only the indexer and one Reset.</summary>
    private static readonly string[] Reorder = ["Item[]", "Reset"];

    /// <summary>The rows the enumerator yields after rows 5 and 2 were read: display order, not read order.</summary>
    private static readonly int[] MadeRowsInDisplayOrder = [2, 5];

    /// <summary>
    ///     Reading two rows of 10,000 makes two tiles, and reading one again makes none. Near miss: an eager list
    ///     (10,000 made at publication) or an indexer that skips the cache (a third tile on the second read).
    /// </summary>
    [Fact]
    public void MakesOnlyTheTilesItIsAskedFor_OnceEach()
    {
        var harness = new Harness();
        harness.Collection.Publish(Nodes(10_000));
        Assert.Equal(0, harness.MadeCount);

        var first = harness.Collection[0];
        var last = harness.Collection[9_999];

        Assert.Equal(2, harness.MadeCount);
        Assert.Equal(10_000, harness.Collection.Count);
        Assert.Same(first, harness.Collection[0]);
        Assert.Same(last, harness.Collection[9_999]);
        Assert.Equal(2, harness.MadeCount);
    }

    /// <summary>
    ///     A new order raises Count (when it changed), the indexer and ONE Reset, in that order; the same references in
    ///     the same slots raise nothing; a reorder of the same set raises the indexer and a Reset; an empty order is
    ///     published like any other. Near miss: Clear then one Add per item (a Reset and 3 Adds), or a publication
    ///     compared by count only (the reorder would raise nothing).
    /// </summary>
    [Fact]
    public void PublishRaisesOneResetPerChangedOrder()
    {
        var harness = new Harness();
        var events = new List<string>();
        harness.Collection.PropertyChanged += (_, args) => events.Add(args.PropertyName ?? "?");
        harness.Collection.CollectionChanged += (_, args) => events.Add(args.Action.ToString());
        var nodes = Nodes(3);

        Assert.True(harness.Collection.Publish(nodes));
        Assert.Equal(FirstPublication, events);

        events.Clear();
        Assert.False(harness.Collection.Publish([nodes[0], nodes[1], nodes[2]]));
        Assert.Empty(events);

        Assert.True(harness.Collection.Publish([nodes[2], nodes[0], nodes[1]]));
        Assert.Equal(Reorder, events);

        events.Clear();
        Assert.True(harness.Collection.Publish([]));
        Assert.Equal(FirstPublication, events);
        Assert.Empty(Enumerated(harness.Collection));
        var rows = harness.Collection.Count;
        Assert.Equal(0, rows);

        events.Clear();
        Assert.False(harness.Collection.Publish([]));
        Assert.Empty(events);
        Assert.Equal(0, harness.MadeCount);
    }

    /// <summary>
    ///     A tile the indexer returned is found at its row without scanning the order and without making a tile. Near
    ///     miss: an IndexOf that scans 10^5 to 10^6 rows on the common path (Shared's membership check per click), or
    ///     one that goes through the indexer (a tile made per row it passes).
    /// </summary>
    [Fact]
    public void IndexOfAReadTile_IsConstantTimeAndMakesNothing()
    {
        var harness = new Harness();
        harness.Collection.Publish(Nodes(10_000));
        var tile = harness.Collection[7_777];

        Assert.Equal(7_777, harness.Collection.IndexOf(tile));
        Assert.True(harness.Collection.Contains(tile));
        Assert.Equal(7_777, ((IList)harness.Collection).IndexOf(tile));
        Assert.True(((IList)harness.Collection).Contains(tile));
        Assert.Equal(0, harness.Collection.OrderScans);
        Assert.Equal(1, harness.MadeCount);
    }

    /// <summary>
    ///     A tile made outside the indexer (the gallery's retained focus) is found by one scan, and remembered: a
    ///     second IndexOf does not scan again. Near miss: an IndexOf that finds only rows the indexer read (-1 for
    ///     the focus, which the native selection would then drop).
    /// </summary>
    [Fact]
    public void IndexOfATileMadeOutsideTheIndexer_ScansOnceThenRemembers()
    {
        var harness = new Harness();
        var nodes = Nodes(1_000);
        harness.Collection.Publish(nodes);
        var focus = harness.Make(nodes[640]);

        Assert.Equal(640, harness.Collection.IndexOf(focus));
        Assert.Equal(1, harness.Collection.OrderScans);
        Assert.Equal(640, harness.Collection.IndexOf(focus));
        Assert.Equal(1, harness.Collection.OrderScans);
    }

    /// <summary>
    ///     An object that is not a tile, a tile whose node this order does not list, and a tile instance the cache
    ///     never held (its node listed) are all -1 and make no tile; only the cached tile of an unlisted node costs
    ///     a scan.
    ///     Near miss: an IndexOf by node alone (the uncached instance would get its node's row, 3).
    /// </summary>
    [Fact]
    public void IndexOfAnythingElse_IsMinusOneAndMakesNothing()
    {
        var harness = new Harness();
        var nodes = Nodes(10);
        harness.Collection.Publish(nodes);
        var unlisted = harness.Make(new AssetNode("other.bin", "other.bin", AssetNodeKind.Raw, 0));
        var stranger = new Tile(nodes[3]);
        var made = harness.MadeCount;

        Assert.Equal(-1, ((IList)harness.Collection).IndexOf("item-000003.bin"));
        Assert.Equal(-1, ((IList)harness.Collection).IndexOf(null));
        Assert.False(((IList)harness.Collection).Contains(nodes[3]));
        Assert.Equal(-1, harness.Collection.IndexOf(unlisted));
        Assert.Equal(-1, harness.Collection.IndexOf(stranger));
        Assert.False(harness.Collection.Contains(stranger));
        Assert.Equal(made, harness.MadeCount);
        Assert.Equal(1, harness.Collection.OrderScans);
    }

    /// <summary>
    ///     A tile of an earlier publication is -1 while its node is not listed, and is found at its NEW row when a
    ///     later order lists its node again with the same instance cached. Near miss: a remembered row kept across a
    ///     publication (the old row 3 instead of 0), or one that is never re-checked.
    /// </summary>
    [Fact]
    public void IndexOfATileOfAnEarlierPublication_FollowsTheCurrentOrder()
    {
        var harness = new Harness();
        var nodes = Nodes(5);
        harness.Collection.Publish(nodes);
        var tile = harness.Collection[3];

        harness.Collection.Publish([nodes[0], nodes[1], nodes[2], nodes[4]]);
        Assert.Equal(-1, harness.Collection.IndexOf(tile));

        harness.Collection.Publish([nodes[3], nodes[0], nodes[1], nodes[2], nodes[4]]);
        Assert.Equal(0, harness.Collection.IndexOf(tile));
        Assert.Same(tile, harness.Collection[0]);
        Assert.Equal(1, harness.MadeCount);
    }

    /// <summary>
    ///     When the cache replaces a listed node's tile (a scope released and shown again), the old instance is -1 at
    ///     the row it was read for, the indexer returns the new instance every time, and the new one is found there.
    ///     Near miss: an IndexOf that returns the row of an equal node whose tile is another instance (2 for the old
    ///     tile), which would let Shared act on a disposed tile.
    /// </summary>
    [Fact]
    public void IndexOfAReplacedInstance_IsMinusOne()
    {
        var harness = new Harness();
        var nodes = Nodes(4);
        harness.Collection.Publish(nodes);
        var old = harness.Collection[2];

        harness.Forget(nodes[2]);
        var replacement = harness.Collection[2];

        Assert.NotSame(old, replacement);
        Assert.Same(replacement, harness.Collection[2]);
        Assert.Equal(-1, harness.Collection.IndexOf(old));
        Assert.False(harness.Collection.Contains(old));
        Assert.Equal(2, harness.Collection.IndexOf(replacement));
        Assert.Equal(0, harness.Collection.OrderScans);
    }

    /// <summary>
    ///     The enumerator yields the made tiles in display order (rows 2 then 5, though 5 was read first) and nothing
    ///     else, and after the cache is cleared and another order published it yields none. This pins the documented
    ///     contract that Count and enumeration differ. Near miss: an enumerator that makes tiles (10 made), or one that
    ///     yields in the order the rows were read.
    /// </summary>
    [Fact]
    public void EnumeratesMadeTilesInDisplayOrder()
    {
        var harness = new Harness();
        var nodes = Nodes(10);
        harness.Collection.Publish(nodes);
        _ = harness.Collection[5];
        _ = harness.Collection[2];

        var rows = Enumerated(harness.Collection).Select(tile => Array.IndexOf(nodes, tile.Node)).ToArray();
        var untyped = 0;
        foreach (var item in (IEnumerable)harness.Collection)
        {
            Assert.IsType<Tile>(item);
            untyped++;
        }

        Assert.Equal(MadeRowsInDisplayOrder, rows);
        Assert.Equal(2, untyped);
        Assert.Equal(2, harness.MadeCount);

        harness.ForgetAll();
        harness.Collection.Publish(Nodes(10));
        Assert.Empty(Enumerated(harness.Collection));
        Assert.Equal(10, harness.Collection.Count);
    }

    /// <summary>
    ///     Count, IndexOf, Contains and the enumerator make no tile, on a large order where a look could never tell
    ///     (the made-tile log line would). Near miss: any of them going through the indexer.
    /// </summary>
    [Fact]
    public void CountIndexOfAndEnumerationMakeNoTile()
    {
        var harness = new Harness();
        harness.Collection.Publish(Nodes(50_000));
        var stranger = new Tile(new AssetNode("x.bin", "x.bin", AssetNodeKind.Raw, 0));

        Assert.Equal(50_000, harness.Collection.Count);
        Assert.Equal(-1, harness.Collection.IndexOf(stranger));
        Assert.False(harness.Collection.Contains(stranger));
        Assert.Empty(Enumerated(harness.Collection));
        Assert.Equal(0, harness.MadeCount);
    }

    /// <summary>
    ///     A factory that throws leaves the collection as it was: the read fails with the factory's own exception,
    ///     nothing is made, and the other rows still read, are found and are enumerated. Near miss: an indexer that
    ///     swallows the failure (returns null or a placeholder, so no exception reaches the caller and a placeholder
    ///     can be enumerated), or one that leaves the collection unusable after a failed read.
    /// </summary>
    [Fact]
    public void AThrowingFactory_LeavesTheCollectionConsistent()
    {
        var harness = new Harness();
        var nodes = Nodes(6);
        harness.Collection.Publish(nodes);
        harness.FailFor = nodes[4];

        Assert.Throws<InvalidOperationException>(() => harness.Collection[4]);

        Assert.Equal(6, harness.Collection.Count);
        Assert.Equal(0, harness.MadeCount);
        Assert.Empty(Enumerated(harness.Collection));
        var tile = harness.Collection[3];
        Assert.Equal(3, harness.Collection.IndexOf(tile));
        Assert.Same(tile, Assert.Single(Enumerated(harness.Collection)));
    }

    /// <summary>A row outside the order is refused with the IList contract's exception, and nothing is made.</summary>
    [Fact]
    public void ARowOutsideTheOrder_IsRefused()
    {
        var harness = new Harness();
        harness.Collection.Publish(Nodes(3));

        Assert.Throws<ArgumentOutOfRangeException>(() => harness.Collection[3]);
        Assert.Throws<ArgumentOutOfRangeException>(() => harness.Collection[-1]);
        Assert.Equal(0, harness.MadeCount);
    }

    /// <summary>Every mutator, both indexer setters and both CopyTo overloads refuse; nothing is made.</summary>
    [Fact]
    public void IsReadOnly()
    {
        var harness = new Harness();
        var nodes = Nodes(2);
        harness.Collection.Publish(nodes);
        var tile = new Tile(nodes[0]);
        var collection = harness.Collection;

        Assert.True(collection.IsReadOnly);
        Assert.True(((IList)collection).IsReadOnly);
        Assert.False(((IList)collection).IsFixedSize);
        Assert.Throws<NotSupportedException>(() => ((IList<Tile>)collection).Add(tile));
        Assert.Throws<NotSupportedException>(() => ((IList<Tile>)collection).Insert(0, tile));
        Assert.Throws<NotSupportedException>(() => ((IList<Tile>)collection).Remove(tile));
        Assert.Throws<NotSupportedException>(() => ((IList<Tile>)collection).RemoveAt(0));
        Assert.Throws<NotSupportedException>(() => ((IList<Tile>)collection).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<Tile>)collection)[0] = tile);
        Assert.Throws<NotSupportedException>(() => ((IList<Tile>)collection).CopyTo(new Tile[2], 0));
        Assert.Throws<NotSupportedException>(() => ((IList)collection).Add(tile));
        Assert.Throws<NotSupportedException>(() => ((IList)collection).Insert(0, tile));
        Assert.Throws<NotSupportedException>(() => ((IList)collection).Remove(tile));
        Assert.Throws<NotSupportedException>(() => ((IList)collection).RemoveAt(0));
        Assert.Throws<NotSupportedException>(() => ((IList)collection).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList)collection)[0] = tile);
        Assert.Throws<NotSupportedException>(() => ((IList)collection).CopyTo(new Tile[2], 0));
        Assert.Equal(2, collection.Count);
        Assert.Equal(0, harness.MadeCount);
    }

    /// <summary>
    ///     Another thread is refused for a publication, a read, IndexOf and an enumeration: the cache behind the
    ///     collection is the UI thread's. A dedicated thread is used (a pool thread may be the test's own). Near miss:
    ///     no check, or a check on Publish and the indexer only (IndexOf and the enumerator read the cache too).
    /// </summary>
    [Fact]
    public void AnotherThread_IsRefused()
    {
        var harness = new Harness();
        var nodes = Nodes(2);
        harness.Collection.Publish(nodes);
        var tile = harness.Collection[1];
        Exception? publish = null;
        Exception? read = null;
        Exception? indexOf = null;
        Exception? enumeration = null;
        var thread = new Thread(() =>
        {
            publish = Record.Exception(() => harness.Collection.Publish([]));
            read = Record.Exception(() => harness.Collection[0]);
            indexOf = Record.Exception(() => harness.Collection.IndexOf(tile));
            enumeration = Record.Exception(() => MoveFirst(harness.Collection));
        });

        thread.Start();
        thread.Join();

        Assert.IsType<InvalidOperationException>(publish);
        Assert.IsType<InvalidOperationException>(read);
        Assert.IsType<InvalidOperationException>(indexOf);
        Assert.IsType<InvalidOperationException>(enumeration);
        Assert.Equal(2, harness.Collection.Count);
        Assert.Equal(1, harness.MadeCount);
        Assert.Equal(1, harness.Collection.IndexOf(tile));
    }

    /// <summary>
    ///     A CollectionChanged handler (the item view) that reads the collection during Publish sees the NEW order:
    ///     its Count and its rows. Near miss: raising the notifications before the order is replaced (the handler would
    ///     read the old count 3 and the old row 0).
    /// </summary>
    [Fact]
    public void AHandlerReadingDuringPublish_SeesTheNewOrder()
    {
        var harness = new Harness();
        var first = Nodes(3);
        var second = Nodes(5);
        harness.Collection.Publish(first);
        var seenCount = -1;
        AssetNode? seenRow = null;
        harness.Collection.CollectionChanged += (_, _) =>
        {
            seenCount = harness.Collection.Count;
            seenRow = harness.Collection[0].Node;
        };

        harness.Collection.Publish(second);

        Assert.Equal(5, seenCount);
        Assert.Same(second[0], seenRow);
    }

    /// <summary>
    ///     An enumeration begun before a Publish keeps yielding the made tiles of the order it began on, and does not
    ///     throw. Near miss: an enumerator that reads the current order as it advances (it would yield nothing more
    ///     after the switch), or one with a version check (it would throw, as List's does).
    /// </summary>
    [Fact]
    public void AnEnumerationBegunBeforeAPublish_KeepsItsOrder()
    {
        var harness = new Harness();
        var nodes = Nodes(5);
        harness.Collection.Publish(nodes);
        var one = harness.Collection[1];
        var three = harness.Collection[3];

        using var enumerator = harness.Collection.GetEnumerator();
        Assert.True(enumerator.MoveNext());
        Assert.Same(one, enumerator.Current);
        harness.Collection.Publish(Nodes(4));
        Assert.True(enumerator.MoveNext());
        Assert.Same(three, enumerator.Current);
        Assert.False(enumerator.MoveNext());
    }

    /// <summary>Begins an enumeration and takes its first step, disposing the enumerator.</summary>
    /// <param name="collection">The collection.</param>
    /// <returns>Whether there was a first made tile.</returns>
    private static bool MoveFirst(LazyTileCollection<Tile> collection)
    {
        using var enumerator = collection.GetEnumerator();
        return enumerator.MoveNext();
    }

    /// <summary>What the enumerator yields, read by a plain foreach (see the class summary).</summary>
    /// <param name="collection">The collection.</param>
    /// <returns>The tiles in the order the enumerator yielded them.</returns>
    private static List<Tile> Enumerated(LazyTileCollection<Tile> collection)
    {
        var tiles = new List<Tile>();
        foreach (var tile in collection)
        {
            tiles.Add(tile);
        }

        return tiles;
    }

    /// <summary>Distinct zero-byte nodes named as the probe folder's files.</summary>
    /// <param name="count">How many.</param>
    /// <returns>The nodes.</returns>
    private static AssetNode[] Nodes(int count)
    {
        var nodes = new AssetNode[count];
        for (var index = 0; index < count; index++)
        {
            var name = "item-" + index.ToString("D6", CultureInfo.InvariantCulture) + ".bin";
            nodes[index] = new AssetNode(name, name, AssetNodeKind.Raw, 0);
        }

        return nodes;
    }

    /// <summary>A tile of the test: the node it shows.</summary>
    /// <param name="node">The node.</param>
    private sealed class Tile(AssetNode node)
    {
        internal AssetNode Node { get; } = node;
    }

    /// <summary>The caller's side: a reference cache with a made counter, as the Assets pane's tile cache is.</summary>
    private sealed class Harness
    {
        private readonly Dictionary<AssetNode, Tile> _cache = new(ReferenceEqualityComparer.Instance);

        internal Harness()
        {
            Collection = new LazyTileCollection<Tile>(Make, Made, static tile => tile.Node);
        }

        internal LazyTileCollection<Tile> Collection { get; }

        internal int MadeCount { get; private set; }

        internal AssetNode? FailFor { get; set; }

        /// <summary>The get-or-make the collection borrows.</summary>
        internal Tile Make(AssetNode node)
        {
            if (ReferenceEquals(node, FailFor))
            {
                throw new InvalidOperationException("The test's factory refused this node.");
            }

            if (!_cache.TryGetValue(node, out var tile))
            {
                tile = new Tile(node);
                _cache.Add(node, tile);
                MadeCount++;
            }

            return tile;
        }

        /// <summary>Drops one node's tile, as a released scope does.</summary>
        internal void Forget(AssetNode node) => _cache.Remove(node);

        /// <summary>Drops every tile, as a released scope does.</summary>
        internal void ForgetAll() => _cache.Clear();

        private Tile? Made(AssetNode node) => _cache.TryGetValue(node, out var tile) ? tile : null;
    }
}
