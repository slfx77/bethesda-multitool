using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Large vertex arrays that decoded models use one after another. A new array of this size goes on the large object
///     heap, which only a full collection empties, and WinUI stops the window for the whole length of one. Streaming
///     central Boston made 1.25 GB of them in 25 seconds.
///     <para>
///         <c>ArrayPool.Shared</c> is not used because it keeps arrays per thread and per core without a limit on their
///         bytes. This pool keeps at most a fixed number of bytes and drops the arrays that waited longest.
///     </para>
/// </summary>
internal sealed class DecodedVertexPool12 : ITrackableResource
{
    /// <summary>Bytes of unused arrays the world cache keeps: about one second of streaming a dense city.</summary>
    internal const long DefaultMaximumRetainedBytes = 64L * 1024 * 1024;

    /// <summary>The runtime puts an object of this many bytes or more on the large object heap.</summary>
    private const int LargeObjectBytes = 85_000;

    /// <summary>The shortest array worth lending. A shorter one is cheap to make and to collect.</summary>
    internal static readonly int SmallestLentLength = LargeObjectBytes / GpuMeshUploader.GpuVertexSize;

    private readonly List<GpuMeshUploader.GpuVertex[]> _free = [];
    private readonly object _gate = new();
    private readonly long _maximumRetainedBytes;
    private long _hits;
    private long _misses;
    private long _retainedBytes;

    /// <summary>Creates an empty pool.</summary>
    /// <param name="maximumRetainedBytes">Bytes of unused arrays to keep at most.</param>
    internal DecodedVertexPool12(long maximumRetainedBytes = DefaultMaximumRetainedBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumRetainedBytes);
        _maximumRetainedBytes = maximumRetainedBytes;
    }

    /// <inheritdoc />
    public string ResourceName => "DecodedVertexPool12";

    /// <inheritdoc />
    public ResourceCategory Category => ResourceCategory.CpuCache;

    /// <summary>Reports the unused arrays only. A lent array is charged to the decoded model that holds it.</summary>
    public ResourceStats GetStats() => new()
    {
        EstimatedBytes = Volatile.Read(ref _retainedBytes),
        EntryCount = _free.Count,
        Hits = Volatile.Read(ref _hits),
        Misses = Volatile.Read(ref _misses)
    };

    /// <summary>
    ///     Rounds a length up to one of four steps per doubling, so models of similar size share arrays and a lent array
    ///     is less than a quarter longer than its model needs.
    /// </summary>
    /// <param name="count">Vertices needed, at least one.</param>
    internal static int RoundUp(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        var step = 1 << Math.Max(0, BitOperations.Log2((uint)count) - 2);
        return checked(count + step - 1) & -step;
    }

    /// <summary>Takes an unused array of the rounded length, or makes one.</summary>
    /// <param name="count">Vertices needed.</param>
    /// <returns>An array whose contents are undefined.</returns>
    internal GpuMeshUploader.GpuVertex[] Rent(int count)
    {
        var length = RoundUp(count);
        lock (_gate)
        {
            // The newest first: its memory is the most likely to be in the processor's caches.
            for (var i = _free.Count - 1; i >= 0; i--)
            {
                if (_free[i].Length != length)
                {
                    continue;
                }

                var array = _free[i];
                _free.RemoveAt(i);
                _retainedBytes -= ByteSize(array);
                _hits++;
                return array;
            }

            _misses++;
        }

        return GC.AllocateUninitializedArray<GpuMeshUploader.GpuVertex>(length);
    }

    /// <summary>Keeps an array for a later model, and drops the longest-waiting ones above the limit.</summary>
    /// <param name="array">An array from <see cref="Rent" /> that nothing reads any more.</param>
    internal void Return(GpuMeshUploader.GpuVertex[] array)
    {
        ArgumentNullException.ThrowIfNull(array);
        var bytes = ByteSize(array);
        if (bytes > _maximumRetainedBytes)
        {
            return;
        }

        lock (_gate)
        {
            var dropped = 0;
            while (_retainedBytes + bytes > _maximumRetainedBytes)
            {
                _retainedBytes -= ByteSize(_free[dropped++]);
            }

            _free.RemoveRange(0, dropped);
            _free.Add(array);
            _retainedBytes += bytes;
        }
    }

    private static long ByteSize(GpuMeshUploader.GpuVertex[] array) =>
        (long)array.Length * GpuMeshUploader.GpuVertexSize;
}
