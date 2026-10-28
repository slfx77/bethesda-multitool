using BethesdaMultitool.Core.Diagnostics;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     Reuses exact companion bytes across nested mesh reads within one caller-owned model read scope.
///     It retains no more than the classic byte allowance and 256 files, including empty files.
/// </summary>
/// <remarks>
///     Resolution and each mesh's allowance still run before reuse. Source instances and complete occurrence identities
///     remain distinct. Full caches simply stop retaining new files; they never refuse a read that would otherwise fit.
///     Already-resolved companion bytes are a snapshot within this one caller-owned read only; a fresh read scope
///     resolves and reads its own bytes. This is not a cache across separate reads or changing source generations.
///     Disposal drops borrowed source references and bytes without disposing a source or a model's image payload.
/// </remarks>
internal sealed class XnGineCompanionReadCache : IDisposable
{
    private readonly Dictionary<IAssetSource, Dictionary<AssetReference, XnGineCompanionFile>> _files =
        new(ReferenceEqualityComparer.Instance);
    private readonly object _gate = new();
    private readonly long _maximumBytes;
    private readonly int _maximumFiles;
    private readonly ResourceRegistry _registry;
    private readonly RetainedStats _stats = new();
    private ResourceRegistration? _registration;
    private long _bytes;
    private int _count;
    private bool _disposed;

    /// <summary>Creates one bounded cache owned by the existing model-read scope.</summary>
    /// <param name="maximumBytes">Maximum retained raw bytes, independent of each nested read's allowance.</param>
    /// <param name="maximumFiles">Maximum retained occurrences, bounding metadata even for empty files.</param>
    /// <param name="registry">The owning application registry, or an isolated registry for a test.</param>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not positive.</exception>
    public XnGineCompanionReadCache(long maximumBytes = ClassicModelCompanions.CompanionAllowanceBytes,
        int maximumFiles = 256, ResourceRegistry? registry = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumFiles);
        _maximumBytes = maximumBytes;
        _maximumFiles = maximumFiles;
        _registry = registry ?? ResourceRegistry.Instance;
    }

    /// <summary>Finds previously read bytes for this source instance, exact occurrence and declared length.</summary>
    /// <param name="item">The occurrence independently resolved for the current nested read.</param>
    /// <returns>The retained bytes and digest, or null.</returns>
    /// <exception cref="ObjectDisposedException">The owning read scope has ended.</exception>
    public XnGineCompanionFile? Find(ModelSourceItem item)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _files.TryGetValue(item.Source, out var source) &&
                   source.TryGetValue(item.Reference, out var file) && file.Item.Length == item.Length
                ? file
                : null;
        }
    }

    /// <summary>Retains a successfully read file if both bounds permit, without replacing earlier occurrence bytes.</summary>
    /// <param name="file">The immutable-to-readers raw buffer and digest already produced by the nested read.</param>
    /// <exception cref="ObjectDisposedException">The owning read scope has ended.</exception>
    public void Remember(XnGineCompanionFile file)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_count >= _maximumFiles || file.Bytes.LongLength > _maximumBytes - _bytes)
            {
                return;
            }

            if (!_files.TryGetValue(file.Item.Source, out var source))
            {
                source = [];
                _files.Add(file.Item.Source, source);
            }

            if (source.TryAdd(file.Item.Reference, file))
            {
                _bytes += file.Bytes.LongLength;
                _count++;
                _stats.Update(_bytes, _count);
                _registration ??= _registry.Register(_stats);
            }
        }
    }

    /// <summary>Drops retained buffers and borrowed source references, then retires the diagnostics registration.</summary>
    public void Dispose()
    {
        ResourceRegistration? registration;
        lock (_gate)
        {
            _disposed = true;
            _files.Clear();
            _bytes = 0;
            _count = 0;
            _stats.Update(0, 0);
            registration = _registration;
            _registration = null;
        }

        registration?.Dispose();
    }

    /// <summary>
    ///     Counters registered lazily at first retention. This view has no owner, source or buffer reference, so a
    ///     forgotten read-scope disposal leaves a diagnostic registration without making its payloads a registry root.
    /// </summary>
    private sealed class RetainedStats : ITrackableResource
    {
        private long _bytes;
        private int _entries;

        /// <inheritdoc />
        public string ResourceName => nameof(XnGineCompanionReadCache);

        /// <inheritdoc />
        public ResourceCategory Category => ResourceCategory.CpuCache;

        /// <summary>Updates gauges under the cache's existing lock; snapshots never take that lock.</summary>
        /// <param name="bytes">Unique retained raw bytes.</param>
        /// <param name="entries">Retained occurrence count, including empty buffers.</param>
        public void Update(long bytes, int entries)
        {
            Interlocked.Exchange(ref _bytes, bytes);
            Volatile.Write(ref _entries, entries);
        }

        /// <inheritdoc />
        public ResourceStats GetStats()
        {
            return new ResourceStats
            {
                EstimatedBytes = Interlocked.Read(ref _bytes),
                EntryCount = Volatile.Read(ref _entries)
            };
        }
    }
}
