using System.Buffers;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     The order of a cell's placement list: by spatial bucket, then by model path.
///     <para>
///         The bucket half lets <see cref="ReferencePlacementSpatialIndex" /> describe each bucket as a range over the
///         list instead of copying every placement into a per-bucket array. The model path half is the older reason:
///         adjacent references of one model (road segments, fence posts, lamp poles) collapse into a single texture
///         bind, and identical paths still land together within a bucket.
///     </para>
///     <para>
///         Two placements of one model in one bucket are equal in this order, and the sort is not a stable one: past
///         16 entries it leaves equal entries in an order that depends on every entry of the list. That order shows.
///         Oblivion's grass is drawn blended, blade over blade in list order, so another order among the blades of
///         one bucket changes pixels. <see cref="Sort" /> therefore leaves equal entries exactly where the bake's
///         earlier sort of the list itself left them: it runs the same sort over the positions of the entries, with
///         the same answers to every comparison, and so makes the same moves. It only reads each bucket once and
///         copies each placement once, where the earlier sort worked out the buckets of both sides for every
///         comparison and moved whole placements.
///     </para>
/// </summary>
internal static class ReferencePlacementOrder
{
    /// <summary>Returns the placements in list order. The source is left as it is.</summary>
    /// <param name="placements">The bake's placements, in the order it made them.</param>
    /// <returns>A new array; empty for no placements.</returns>
    internal static RenderableReference[] Sort(ReadOnlySpan<RenderableReference> placements)
    {
        var count = placements.Length;
        if (count == 0)
        {
            return [];
        }

        var sorted = new RenderableReference[count];
        if (count == 1)
        {
            sorted[0] = placements[0];
            return sorted;
        }

        // The sort moves 4-byte positions and compares stored keys; each placement (about 150 bytes) is copied once.
        var keys = ArrayPool<long>.Shared.Rent(count);
        var paths = ArrayPool<string?>.Shared.Rent(count);
        var order = ArrayPool<int>.Shared.Rent(count);
        try
        {
            for (var i = 0; i < count; i++)
            {
                keys[i] = BucketOrderKey(in placements[i]);
                paths[i] = placements[i].ModelPath;
                order[i] = i;
            }

            MemoryExtensions.Sort(order.AsSpan(0, count), new BucketThenModel(keys, paths));
            for (var i = 0; i < count; i++)
            {
                sorted[i] = placements[order[i]];
            }
        }
        finally
        {
            ArrayPool<long>.Shared.Return(keys);
            ArrayPool<string?>.Shared.Return(paths, true);
            ArrayPool<int>.Shared.Return(order);
        }

        return sorted;
    }

    /// <summary>The bucket as one number in bucket order: X above Y, each in its signed order.</summary>
    /// <param name="placement">The placement.</param>
    /// <returns>The key.</returns>
    private static long BucketOrderKey(in RenderableReference placement)
    {
        var (bx, by) = ReferencePlacementSpatialIndex.BucketKeyOf(in placement);
        // The low half holds Y with its sign bit turned over, which puts negative values below positive ones.
        return ((long)bx << 32) | ((uint)by ^ 0x8000_0000u);
    }

    /// <summary>
    ///     Compares two positions of the bake by bucket, then model path. Equal entries compare as equal: a
    ///     tie-break here would change the moves of the sort, and with them the order the earlier sort gave.
    /// </summary>
    private readonly struct BucketThenModel(long[] keys, string?[] paths) : IComparer<int>
    {
        public int Compare(int x, int y)
        {
            var byBucket = keys[x].CompareTo(keys[y]);
            return byBucket != 0 ? byBucket : string.CompareOrdinal(paths[x], paths[y]);
        }
    }
}
