using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Assets;

/// <summary>Candidate-preserving reads over shared archive handles. Caller drains readers before disposal.</summary>
/// <remarks>
///     <para>
///     Reads, <see cref="IsCurrent" /> and <see cref="AssetProbeFreshness.Current" /> probes stat the declared mounts
///     during the call. <see cref="AssetProbeFreshness.Recent" /> probes, for admission keys rebuilt on every
///     render-thread lookup, share a revalidation epoch instead: a window of at most
///     <see cref="RevalidationEpochLength" /> in which each archive stat and each loose directory is checked once and
///     a repeated probe of one path is answered without a stat. Each folder under a loose directory is also checked
///     once in the epoch, and a missing folder answers for every file under it without a stat of its own: a game's
///     data folder seldom holds loose meshes, and a stat per missing file per epoch cost the render thread tens of
///     milliseconds whenever thousands of mesh keys were rebuilt. A finished read of a path drops that path's recent
///     probe and records the folders of any loose file it found, and a failed check of a mount the epoch believed
///     valid ends the epoch.
///     </para>
///     <para>
///     A new epoch does not ask the archives about a path again. An archive that passes its check has the plan's
///     declared stat, so its entries for a path are the ones it gave before; asking all of them again cost the render
///     thread about 30 microseconds and 4 KB for each visible model in each epoch over Fallout 4's 79 archives
///     (measured December 22, 2026). The last probe of a path is kept (<see cref="CarriedRecentProbes" />), and a
///     later epoch returns it once every archive has passed that epoch's check and every other mount, asked as
///     before, gives the candidates the kept probe lists. Anything else takes the probe afresh.
///     </para>
///     <para>
///     A <see cref="AssetMountKind.MountedContainer" /> mount is read through the file system its container mounts
///     (<see cref="GameFileSystem.OpenArchive" />), opened by its layer on first use and owned by it. That mount's
///     winner for a path is the mount's one candidate, named by the winning layer's own label (an installer set's
///     <c>data1.hdr!Data Files\Morrowind.bsa</c>) and carrying the container file's declared stat, which is checked
///     as an archive's is.
///     </para>
/// </remarks>
internal sealed class AssetSelectionSession : IDisposable
{
    internal const long MaximumPayloadBytes = 512L * 1024 * 1024;
    private const int MaximumReceipts = 4096;

    /// <summary>
    ///     The longest a <see cref="AssetProbeFreshness.Recent" /> probe may rely on an earlier observation. Current
    ///     probes, <see cref="IsCurrent" /> and reads never rely on one.
    /// </summary>
    internal static readonly TimeSpan RevalidationEpochLength = TimeSpan.FromMilliseconds(250);

    private readonly Layer[] _layers;
    private readonly object _receiptGate = new();
    private readonly Queue<AssetSelectionReceipt> _receipts = new();
    private readonly Dictionary<string, AssetSelectionReceipt> _last = new(StringComparer.OrdinalIgnoreCase);
    private readonly Revalidation _revalidation;
    // A recent probe is immutable and reused inside its existing revalidation epoch. Weak keys
    // retain neither expired probes nor their digests after the epoch/read invalidation releases them.
    private readonly ConditionalWeakTable<AssetSelectionReceipt, string> _statIdentities = new();
    private readonly CarriedRecentProbes _carried = new();
    // What the mounts other than archives answer while a kept probe is confirmed; one per thread, cleared per use.
    [ThreadStatic]
    private static ImmutableArray<AssetCandidate>.Builder? t_liveCandidates;
    private long _sequence;
    private bool _disposed;
    private readonly ReaderWriterLockSlim _admission = new(LockRecursionPolicy.SupportsRecursion);
    private readonly AsyncLocal<AssetReadScope?> _scope = new();

    internal AssetReadScope CaptureReads() => new(this, _scope.Value);
    internal void ObserveCached(IEnumerable<AssetSelectionReceipt> receipts)
    {
        foreach (var receipt in receipts) _scope.Value?.Add(receipt);
    }

    internal AssetSelectionSession(AssetSourcePlan plan, CancellationToken cancellationToken = default)
        : this(plan, TimeProvider.System, cancellationToken)
    {
    }

    /// <summary>Opens the plan's mounts, timing the revalidation epoch with <paramref name="clock" />.</summary>
    /// <param name="plan">The declared mounts in priority order.</param>
    /// <param name="clock">Times <see cref="RevalidationEpochLength" />; tests pass a manual clock.</param>
    /// <param name="cancellationToken">Cancels opening the mounts.</param>
    internal AssetSelectionSession(AssetSourcePlan plan, TimeProvider clock, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(clock);
        Plan = plan;
        _revalidation = new Revalidation(clock, plan.Mounts.Length);
        var layers = new List<Layer>();
        try
        {
            foreach (var mount in plan.Mounts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                layers.Add(new Layer(mount, _revalidation));
            }
            _layers = layers.ToArray();
        }
        catch { foreach (var layer in layers) layer.Dispose(); throw; }
    }

    internal AssetSourcePlan Plan { get; }
    internal long Sequence { get { lock (_receiptGate) return _sequence; } }
    internal bool ReceiptsTruncated { get; private set; }
    internal AssetSelectionReceipt? LastReceipt(string path)
    {
        return LastReceiptForNormalizedPath(Normalize(path));
    }
    /// <summary>Checks the live read history for a path already normalized by this session's probe.</summary>
    internal AssetSelectionReceipt? LastReceipt(AssetSelectionReceipt probe) =>
        LastReceiptForNormalizedPath(probe.RequestedPath);

    private AssetSelectionReceipt? LastReceiptForNormalizedPath(string path)
    {
        lock (_receiptGate) return _last.GetValueOrDefault(path);
    }
    /// <summary>Rechecks stat identities, including new higher-priority loose candidates. Not a content-hash check.</summary>
    internal bool IsCurrent(AssetSelectionReceipt receipt) =>
        receipt.Status == AssetSelectionStatus.Selected && receipt.Attempts.All(a => a.Status == "read") &&
        receipt.PlanIdentity == Plan.Identity && Probe(receipt.RequestedPath).Candidates.SequenceEqual(receipt.Candidates);

    /// <summary>
    ///     Hashes what a probe of <paramref name="path" /> saw. <paramref name="freshness" /> is how recent that probe
    ///     must be; the hash of equal observations is equal either way.
    /// </summary>
    internal string StatIdentity(string path, AssetProbeFreshness freshness = AssetProbeFreshness.Current)
    {
        // Always probe first: expiry, finished reads and mount failures keep their existing semantics.
        var probe = Probe(path, freshness);
        return freshness == AssetProbeFreshness.Recent
            ? RecentStatIdentity(probe)
            : ComputeStatIdentity(probe);
    }

    /// <summary>Uses the exact recent probe that the caller already revalidated.</summary>
    internal string RecentStatIdentity(AssetSelectionReceipt probe) => _statIdentities.GetValue(probe, ComputeStatIdentity);

    /// <summary>Hashes the immutable observation using the established cache-key representation.</summary>
    /// <param name="probe">The observation returned by this session's required freshness probe.</param>
    /// <returns>The lowercase SHA-256 digest of its plan, status, candidates and attempts.</returns>
    private static string ComputeStatIdentity(AssetSelectionReceipt probe)
    {
        var text = probe.PlanIdentity + "|" + probe.Status + "|" + string.Join(";", probe.Candidates) +
            "|" + string.Join(";", probe.Attempts);
        return Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    }
    internal ImmutableArray<AssetSelectionReceipt> Receipts(long afterSequence = 0)
    {
        lock (_receiptGate) return _receipts.Where(r => r.Sequence > afterSequence).ToImmutableArray();
    }

    internal AssetSelectionReceipt Probe(string path, CancellationToken cancellationToken = default) =>
        Probe(path, AssetProbeFreshness.Current, cancellationToken);

    /// <summary>
    ///     Probes <paramref name="path" /> without reading it. <see cref="AssetProbeFreshness.Current" /> stats every
    ///     mount during the call. <see cref="AssetProbeFreshness.Recent" /> may return the probe of the same spelling
    ///     taken earlier in the live revalidation epoch, and otherwise reuses the epoch's mount checks.
    /// </summary>
    internal AssetSelectionReceipt Probe(string path, AssetProbeFreshness freshness,
        CancellationToken cancellationToken = default)
    {
        _admission.EnterReadLock();
        try
        {
            if (freshness == AssetProbeFreshness.Recent)
            {
                return ProbeRecent(path, cancellationToken);
            }

            var (normalized, candidates, attempts) = Find(path, null, cancellationToken);
            return CreateProbe(normalized, candidates, attempts);
        }
        finally { _admission.ExitReadLock(); }
    }

    /// <summary>A probe that may come from earlier in the live revalidation epoch. Runs under the admission read lock.</summary>
    private AssetSelectionReceipt ProbeRecent(string path, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        var epoch = _revalidation.Current();
        // Every remembered spelling has passed Normalize. The renderer normally supplies that spelling.
        if (epoch.ExactProbe(path) is { } exact) return exact;
        var requested = Normalize(path);
        if (!ReferenceEquals(requested, path) && epoch.ExactProbe(requested) is { } normalizedProbe)
            return normalizedProbe;

        // Taken after the epoch was chosen and before any stat, so RevalidationEpoch.Remember can refuse to store
        // this probe over the mark of a read that finished after this point (see Finish).
        long startSequence;
        lock (_receiptGate)
        {
            startSequence = _sequence;
        }

        if (_carried.Find(requested) is { } kept && StillAnswered(kept, epoch, cancellationToken))
        {
            epoch.Remember(requested, new RecentProbe(kept, startSequence));
            return kept;
        }

        var (normalized, candidates, attempts) = Find(requested, epoch, cancellationToken);
        var probe = CreateProbe(normalized, candidates, attempts);
        // Kept only when every mount answered and no read of the path finished since this probe started.
        if (epoch.Remember(normalized, new RecentProbe(probe, startSequence)) && probe.Attempts.IsEmpty)
        {
            _carried.Keep(probe);
        }

        return probe;
    }

    /// <summary>
    ///     Whether <see cref="Find" /> in <paramref name="epoch" /> would list the candidates <paramref name="kept" />
    ///     lists. Each archive is checked as Find checks it and its entries stand; every other mount is asked as Find
    ///     asks it. A mount that fails answers false, and the caller's Find then reports the failure.
    /// </summary>
    /// <param name="kept">A probe without attempts, taken by this session.</param>
    /// <param name="epoch">The live epoch.</param>
    /// <param name="token">Cancels between mounts.</param>
    /// <returns>True when the kept probe is what a fresh probe would report.</returns>
    private bool StillAnswered(AssetSelectionReceipt kept, RevalidationEpoch epoch, CancellationToken token)
    {
        var expected = kept.Candidates;
        var next = 0;
        var live = t_liveCandidates ??= ImmutableArray.CreateBuilder<AssetCandidate>();
        for (var i = 0; i < _layers.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var layer = _layers[i];
            live.Clear();
            try
            {
                if (layer.IsArchive)
                {
                    layer.CheckArchive(i, epoch);
                    while (next < expected.Length && expected[next].MountIndex == i)
                    {
                        next++;
                    }

                    continue;
                }

                layer.AppendCandidates(kept.RequestedPath, i, epoch, live);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            {
                return false;
            }

            for (var found = 0; found < live.Count; found++, next++)
            {
                if (next >= expected.Length || !expected[next].Equals(live[found]))
                {
                    return false;
                }
            }

            if (next < expected.Length && expected[next].MountIndex == i)
            {
                return false;
            }
        }

        return next == expected.Length;
    }

    /// <summary>The receipt a probe reports for what <see cref="Find" /> saw. A probe reads nothing, so it has no sequence.</summary>
    private AssetSelectionReceipt CreateProbe(string normalized, ImmutableArray<AssetCandidate> candidates,
        ImmutableArray<AssetReadAttempt>.Builder attempts)
    {
        var first = candidates.FirstOrDefault();
        var ambiguous = first is not null && candidates.Count(c => c.MountIndex == first.MountIndex) > 1;
        AssetSelectionStatus status;
        if (ambiguous)
        {
            status = AssetSelectionStatus.Ambiguous;
        }
        else if (first is not null)
        {
            status = AssetSelectionStatus.Selected;
        }
        else
        {
            status = attempts.Count > 0 ? AssetSelectionStatus.Unavailable : AssetSelectionStatus.Missing;
        }

        return new(Plan.Policy, Plan.Identity, normalized, status, candidates, ambiguous ? null : first,
            attempts.ToImmutable());
    }

    internal SelectedAssetRead<byte[]> Read(string path, long maximumBytes = MaximumPayloadBytes,
        CancellationToken cancellationToken = default) => Read(path, static bytes => bytes, maximumBytes, cancellationToken);

    internal SelectedAssetRead<T> Read<T>(string path, Func<byte[], T?> decode,
        long maximumBytes = MaximumPayloadBytes, CancellationToken cancellationToken = default) where T : class =>
        ReadTexture(path, omission: null, read => decode(read.Bytes), maximumBytes, cancellationToken);

    /// <summary>
    ///     Reads a texture for a caller that can do without its largest mips. Only an archive that stores them apart
    ///     leaves any out; the receipt states how many, and its hash covers the bytes that were read.
    /// </summary>
    /// <param name="path">The texture's data-relative path.</param>
    /// <param name="omission">Answers how many of the largest mips to leave out, or null to read whole files.</param>
    /// <param name="decode">Decodes one candidate's bytes; null passes to the next candidate.</param>
    /// <param name="maximumBytes">The most bytes a candidate may hold.</param>
    /// <param name="cancellationToken">Cancels between candidates.</param>
    internal SelectedAssetRead<T> ReadTexture<T>(string path, TextureMipOmission? omission,
        Func<TextureFileRead, T?> decode, long maximumBytes = MaximumPayloadBytes,
        CancellationToken cancellationToken = default) where T : class
    {
        _admission.EnterReadLock();
        try
        {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumBytes, int.MaxValue);
        var (normalized, candidates, attempts) = Find(path, null, cancellationToken);
        foreach (var group in candidates.GroupBy(c => c.MountIndex))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (group.Count() != 1)
            {
                attempts.Add(new(null, group.Key, "ambiguous-physical-entries")
                    { DeclaredMount = _layers[group.Key].Snapshot });
                return Finish<T>(normalized, AssetSelectionStatus.Ambiguous, candidates, null, attempts, null, null);
            }
            var candidate = group.First();
            try
            {
                var read = _layers[group.Key].Read(candidate, maximumBytes, group.Key, omission);
                cancellationToken.ThrowIfCancellationRequested();
                var value = decode(read);
                cancellationToken.ThrowIfCancellationRequested();
                if (value is null) { attempts.Add(new(candidate, group.Key, "decode-unavailable")); continue; }
                attempts.Add(new(candidate, group.Key, "read"));
                return Finish(normalized, AssetSelectionStatus.Selected, candidates, candidate, attempts,
                    Convert.ToHexStringLower(SHA256.HashData(read.Bytes)), value, read.OmittedMips);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
                NotSupportedException or ArgumentException or OverflowException)
            {
                attempts.Add(new(candidate, group.Key, $"read-failed:{ex.GetType().Name}"));
            }
        }
        return Finish<T>(normalized, candidates.Length == 0 && attempts.Count == 0
            ? AssetSelectionStatus.Missing : AssetSelectionStatus.Unavailable, candidates, null, attempts, null, null);
        }
        finally { _admission.ExitReadLock(); }
    }

    private SelectedAssetRead<T> Finish<T>(string path, AssetSelectionStatus status,
        ImmutableArray<AssetCandidate> candidates, AssetCandidate? selected,
        ImmutableArray<AssetReadAttempt>.Builder attempts, string? hash, T? value, int omittedMips = 0) where T : class
    {
        lock (_receiptGate)
        {
            var receipt = new AssetSelectionReceipt(Plan.Policy, Plan.Identity, path, status, candidates,
                selected, attempts.ToImmutable(), hash, ++_sequence) { OmittedMips = omittedMips };
            if (_receipts.Count == MaximumReceipts)
            {
                var old = _receipts.Dequeue();
                if (_last.GetValueOrDefault(old.RequestedPath)?.Sequence == old.Sequence) _last.Remove(old.RequestedPath);
                ReceiptsTruncated = true;
            }
            _receipts.Enqueue(receipt);
            _last[path] = receipt;
            // The read asked every mount itself: the next recent probe of the path does too.
            _carried.Forget(path);
            // A recent probe of this path taken before this read may predate what the read saw, so drop it. The mark
            // also stops a probe that started before this receipt from being remembered over it later.
            var epoch = _revalidation.Latest;
            if (_revalidation.IsLive(epoch))
            {
                epoch.Probes[path] = new RecentProbe(null, receipt.Sequence);
                // A loose file the read found proves its folders exist, so no recent probe of this path in the epoch
                // can be answered by a missing-folder verdict taken before the read.
                foreach (var candidate in candidates)
                {
                    if (_layers[candidate.MountIndex].Snapshot.Kind == AssetMountKind.LooseDirectory)
                    {
                        epoch.ObserveLooseFolders(candidate.MountIndex, path);
                    }
                }
            }

            _scope.Value?.Add(receipt);
            return new(receipt, value);
        }
    }

    /// <summary>
    ///     Collects every mount's candidates for <paramref name="path" />. With <paramref name="recent" />, a mount check
    ///     already passed in that epoch stands in for the stat; without it, every mount is checked now.
    /// </summary>
    private (string Path, ImmutableArray<AssetCandidate> Candidates, ImmutableArray<AssetReadAttempt>.Builder Attempts)
        Find(string path, RevalidationEpoch? recent, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        token.ThrowIfCancellationRequested();
        var normalized = Normalize(path);
        var candidates = ImmutableArray.CreateBuilder<AssetCandidate>();
        var attempts = ImmutableArray.CreateBuilder<AssetReadAttempt>();
        for (var i = 0; i < _layers.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            try { _layers[i].AppendCandidates(normalized, i, recent, candidates); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
            { attempts.Add(new(null, i, $"source-unavailable:{ex.GetType().Name}")
                { DeclaredMount = _layers[i].Snapshot }); }
        }
        return (normalized, candidates.ToImmutable(), attempts);
    }

    internal static string Normalize(string path)
    {
        var normalized = path.Replace('/', '\\').TrimStart('\\');
        if (normalized.Length == 0 || normalized.Contains(':'))
            throw new ArgumentException("Expected a data-relative asset path.", nameof(path));
        var components = normalized.AsSpan();
        foreach (var range in components.Split('\\'))
        {
            var component = components[range];
            if (component.IsEmpty || component.SequenceEqual(".") || component.SequenceEqual(".."))
                throw new ArgumentException("Expected a data-relative asset path.", nameof(path));
        }
        return normalized;
    }

    public void Dispose()
    {
        _admission.EnterWriteLock();
        try
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var layer in _layers) layer.Dispose();
        }
        finally { _admission.ExitWriteLock(); }
    }

    internal sealed class AssetReadScope : IDisposable
    {
        private readonly AssetSelectionSession _owner;
        private readonly AssetReadScope? _parent;
        private readonly List<AssetSelectionReceipt> _items = [];
        internal AssetReadScope(AssetSelectionSession owner, AssetReadScope? parent)
        { _owner = owner; _parent = parent; owner._scope.Value = this; }
        internal IReadOnlyList<AssetSelectionReceipt> Receipts { get { lock (_items) return _items.Distinct().ToArray(); } }
        internal void Add(AssetSelectionReceipt item) { lock (_items) _items.Add(item); _parent?.Add(item); }
        public void Dispose() => _owner._scope.Value = _parent;
    }

    /// <summary>
    ///     A remembered <see cref="AssetProbeFreshness.Recent" /> probe, or, when <see cref="RecentProbe.Probe" /> is null,
    ///     the mark a finished read leaves.
    /// </summary>
    private sealed class RecentProbe(AssetSelectionReceipt? probe, long sequence)
    {
        /// <summary>The probe, or null for a read's mark.</summary>
        internal AssetSelectionReceipt? Probe { get; } = probe;

        /// <summary>The receipt sequence the probe started at, or the read's own sequence.</summary>
        internal long Sequence { get; } = sequence;
    }

    /// <summary>
    ///     One revalidation window: the recent probes taken in it, the marks of reads that finished in it, and what it
    ///     learned about each mount. Replaced as a whole when it expires or ends, never cleared in place.
    /// </summary>
    private sealed class RevalidationEpoch(long startedAt, int layerCount)
    {
        private const int UnknownLayer = 0;
        private const int ValidLayer = 1;
        private const int InvalidLayer = 2;
        private readonly int[] _layerStates = new int[layerCount];
        // Per loose mount: folder (normalized, no trailing separator) to whether it existed when first checked in the
        // epoch, or true once a read found a file under it.
        private readonly ConcurrentDictionary<string, bool>?[] _looseFolders =
            new ConcurrentDictionary<string, bool>?[layerCount];
        private bool _ended;

        /// <summary>When the epoch started, in its clock's timestamp units.</summary>
        internal long StartedAt { get; } = startedAt;

        /// <summary>Recent probes and read marks, keyed by normalized path.</summary>
        internal ConcurrentDictionary<string, RecentProbe> Probes { get; } = new(StringComparer.OrdinalIgnoreCase);

        internal AssetSelectionReceipt? ExactProbe(string path) =>
            Probes.TryGetValue(path, out var known) && known.Probe is { } probe &&
            string.Equals(probe.RequestedPath, path, StringComparison.Ordinal) ? probe : null;

        /// <summary>Whether an observation contradicted what this epoch believed; an ended epoch is never reused.</summary>
        internal bool HasEnded => Volatile.Read(ref _ended);

        /// <summary>Whether the mount passed a check in this epoch and no check in it has failed.</summary>
        internal bool IsKnownValid(int layer) => Volatile.Read(ref _layerStates[layer]) == ValidLayer;

        /// <summary>Records a passed check; a mount already seen failing in this epoch stays failed.</summary>
        internal void RecordValid(int layer) =>
            _ = Interlocked.CompareExchange(ref _layerStates[layer], ValidLayer, UnknownLayer);

        /// <summary>Records a failed check; failing a mount this epoch believed valid ends the epoch.</summary>
        internal void RecordInvalid(int layer)
        {
            if (Interlocked.Exchange(ref _layerStates[layer], InvalidLayer) == ValidLayer)
            {
                Volatile.Write(ref _ended, true);
            }
        }

        /// <summary>
        ///     Whether every folder of <paramref name="path" /> exists under the loose mount at <paramref name="root" />,
        ///     each folder checked once in this epoch, from the top down. False proves the file missing without a stat.
        /// </summary>
        /// <param name="layer">The loose mount's index.</param>
        /// <param name="root">The loose mount's directory.</param>
        /// <param name="path">The normalized asset path.</param>
        /// <returns>False when a folder of the path is missing.</returns>
        internal bool LooseFoldersExist(int layer, string root, string path)
        {
            var folders = Folders(layer);
            var lookup = folders.GetAlternateLookup<ReadOnlySpan<char>>();
            for (var end = path.IndexOf('\\'); end > 0; end = path.IndexOf('\\', end + 1))
            {
                if (!lookup.TryGetValue(path.AsSpan(0, end), out var exists))
                {
                    var folder = path[..end];
                    exists = Directory.Exists(System.IO.Path.Combine(root,
                        folder.Replace('\\', System.IO.Path.DirectorySeparatorChar)));
                    // A read that found a file under the folder meanwhile wins over this earlier check.
                    exists = folders.GetOrAdd(folder, exists);
                }

                if (!exists)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>Records that a read found a file at <paramref name="path" /> in the loose mount, so its folders exist.</summary>
        /// <param name="layer">The loose mount's index.</param>
        /// <param name="path">The normalized asset path.</param>
        internal void ObserveLooseFolders(int layer, string path)
        {
            var folders = Folders(layer);
            for (var end = path.IndexOf('\\'); end > 0; end = path.IndexOf('\\', end + 1))
            {
                folders[path[..end]] = true;
            }
        }

        private ConcurrentDictionary<string, bool> Folders(int layer) =>
            LazyInitializer.EnsureInitialized(ref _looseFolders[layer],
                static () => new ConcurrentDictionary<string, bool>(StringComparer.Ordinal));

        /// <summary>Remembers <paramref name="probe" /> unless an entry recorded at a later receipt sequence is present.</summary>
        /// <returns>True when <paramref name="probe" /> is now the remembered entry.</returns>
        internal bool Remember(string path, RecentProbe probe) =>
            ReferenceEquals(probe, Probes.AddOrUpdate(path, static (_, added) => added,
                static (_, existing, added) => existing.Sequence > added.Sequence ? existing : added, probe));
    }

    /// <summary>
    ///     The session's revalidation epoch, shared with its layers. A new epoch starts when the published one is
    ///     <see cref="RevalidationEpochLength" /> old or has ended.
    /// </summary>
    private sealed class Revalidation
    {
        private readonly TimeProvider _clock;
        private readonly int _layerCount;
        private RevalidationEpoch _published;

        /// <summary>Publishes the first epoch, starting now.</summary>
        /// <param name="clock">Times <see cref="RevalidationEpochLength" />.</param>
        /// <param name="layerCount">The session's mount count.</param>
        internal Revalidation(TimeProvider clock, int layerCount)
        {
            _clock = clock;
            _layerCount = layerCount;
            _published = new RevalidationEpoch(clock.GetTimestamp(), layerCount);
        }

        /// <summary>The published epoch, live or not; for marks that are harmless on an expired epoch.</summary>
        internal RevalidationEpoch Latest => Volatile.Read(ref _published);

        /// <summary>Whether <paramref name="epoch" /> has neither ended nor outlived <see cref="RevalidationEpochLength" />.</summary>
        internal bool IsLive(RevalidationEpoch epoch) =>
            !epoch.HasEnded && _clock.GetElapsedTime(epoch.StartedAt) < RevalidationEpochLength;

        /// <summary>The live epoch, publishing a new one when the published epoch has expired or ended.</summary>
        internal RevalidationEpoch Current()
        {
            while (true)
            {
                var epoch = Volatile.Read(ref _published);
                if (IsLive(epoch))
                {
                    return epoch;
                }

                var next = new RevalidationEpoch(_clock.GetTimestamp(), _layerCount);
                if (ReferenceEquals(Interlocked.CompareExchange(ref _published, next, epoch), epoch))
                {
                    return next;
                }
            }
        }

        /// <summary>A mount failed its check now, so no epoch may keep relying on an earlier pass.</summary>
        internal void ObserveUnavailable(int layer) => Latest.RecordInvalid(layer);
    }

    private sealed class Layer(AssetMount mount, Revalidation revalidation) : IDisposable
    {
        private readonly object _gate = new();
        private ArchiveLease? _lease;
        // Volatile: its loads acquire and the store in Files releases, as Volatile.Read and Volatile.Write do. A field
        // store, unlike a Volatile.Write call, is also what the dispose analysis reads as this layer taking ownership.
        private volatile IGameFileSystem? _files;
        internal AssetMountSnapshot Snapshot { get; } = new(mount.Path, mount.Kind, mount.Role, mount.Origin,
            mount.SourceLength, mount.SourceWriteTicks);

        /// <summary>Whether the mount is an archive, whose entries for a path stand while it passes its check.</summary>
        internal bool IsArchive => mount.Kind == AssetMountKind.Archive;

        /// <summary>Checks the archive as <see cref="AppendCandidates" /> does before it asks for entries.</summary>
        /// <param name="index">The mount's index.</param>
        /// <param name="recent">The live epoch; a check passed earlier in it stands in for the stat.</param>
        internal void CheckArchive(int index, RevalidationEpoch recent) => _ = Reader(index, recent);

        /// <summary>
        ///     The shared reader, checked against the plan's declared stat once the lease exists, and before a first
        ///     open as well. With <paramref name="recent" />, a check passed earlier in that epoch stands in for the stat.
        /// </summary>
        private ArchiveHandle Reader(int index, RevalidationEpoch? recent)
        {
            var lease = Volatile.Read(ref _lease);
            if (lease is not null)
            {
                if (recent is null || !recent.IsKnownValid(index))
                {
                    Check(index, recent);
                }

                return lease.Reader;
            }

            Check(index, recent);
            lock (_gate)
            {
                lease = _lease;
                if (lease is null)
                {
                    lease = ArchiveHandleRegistry.Shared.Acquire(mount.Path);
                    Volatile.Write(ref _lease, lease);
                }
            }

            // The archive did not change while it was being opened.
            Check(index, recent);
            return lease.Reader;
        }

        /// <summary>
        ///     The container's mount, checked against the plan's declared stat as <see cref="Reader" /> checks an
        ///     archive, before a first open and after it. With <paramref name="recent" />, a check passed earlier in
        ///     that epoch stands in for the stat.
        /// </summary>
        private IGameFileSystem Files(int index, RevalidationEpoch? recent)
        {
            var files = _files;
            if (files is not null)
            {
                if (recent is null || !recent.IsKnownValid(index))
                {
                    Check(index, recent);
                }

                return files;
            }

            Check(index, recent);
            lock (_gate)
            {
                files = _files;
                if (files is null)
                {
                    files = mount.Installer?.OpenAssets() ?? GameFileSystem.OpenArchive(mount.Path, ArchiveHandleRegistry.Shared);
                    _files = files;
                }
            }

            // The container did not change while it was being mounted.
            Check(index, recent);
            return files;
        }

        /// <summary>Stats the archive against the plan; a mismatch is reported so no epoch keeps relying on a pass.</summary>
        private void Check(int index, RevalidationEpoch? recent)
        {
            if (!Matches(mount.Path, mount.SourceLength, mount.SourceWriteTicks))
            {
                revalidation.ObserveUnavailable(index);
                throw new IOException("Asset source changed; create a new source plan.");
            }

            recent?.RecordValid(index);
        }

        /// <summary>Checks the loose directory still exists, unless <paramref name="recent" /> already saw it.</summary>
        private void CheckDirectory(int index, RevalidationEpoch? recent)
        {
            if (recent is not null && recent.IsKnownValid(index))
            {
                return;
            }

            if (!Directory.Exists(mount.Path))
            {
                revalidation.ObserveUnavailable(index);
                throw new IOException("Declared loose asset directory is unavailable.");
            }

            recent?.RecordValid(index);
        }

        /// <summary>Appends in physical order without allocating an iterator for every probed mount.</summary>
        internal void AppendCandidates(string path, int rank, RevalidationEpoch? recent,
            ImmutableArray<AssetCandidate>.Builder candidates)
        {
            if (mount.Kind == AssetMountKind.MountedContainer)
            {
                // The mount resolves its own layers; its winner is this mount's one candidate. A member read in place
                // has no offset of its own in the container, so none is stated.
                if (Files(rank, recent).TryStat(path) is { } entry)
                {
                    candidates.Add(new(rank, entry.Source, path, 0, null, entry.Size, mount.Role,
                        mount.SourceLength.GetValueOrDefault(), mount.SourceWriteTicks.GetValueOrDefault()));
                }
                return;
            }
            if (mount.Kind == AssetMountKind.LooseDirectory)
            {
                CheckDirectory(rank, recent);
                if (recent is not null && !recent.LooseFoldersExist(rank, mount.Path, path))
                {
                    return;
                }

                var file = new FileInfo(System.IO.Path.Combine(mount.Path, path.Replace('\\', System.IO.Path.DirectorySeparatorChar)));
                if (file.Exists)
                {
                    candidates.Add(new(rank, file.FullName, path, 0, null, file.Length,
                        mount.Role, file.Length, file.LastWriteTimeUtc.Ticks));
                }
                return;
            }
            var reader = Reader(rank, recent);
            // The check (now, or earlier in the epoch) proved the archive still has the plan's declared stat, the
            // same length and write time a fresh FileInfo of it would report.
            var sourceLength = mount.SourceLength.GetValueOrDefault();
            var sourceWriteTicks = mount.SourceWriteTicks.GetValueOrDefault();
            var entries = reader.FindPhysicalEntries(path);
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                candidates.Add(new(rank, mount.Path, path, entry.Occurrence, entry.Offset, entry.Size,
                    mount.Role, sourceLength, sourceWriteTicks,
                    entry.Record is BsaFileRecord bsa ? bsa.NameHash :
                        entry.Record is Ba2FileRecord ba2 ? ba2.NameHash : null,
                    entry.Record is BsaFileRecord bsaSize ? bsaSize.RawSize : null));
            }
        }

        internal TextureFileRead Read(AssetCandidate candidate, long maximum, int index, TextureMipOmission? omission)
        {
            if (mount.Kind == AssetMountKind.MountedContainer)
            {
                var files = Files(index, null);
                if (candidate.Size > maximum) throw new InvalidDataException("Asset exceeds the read limit.");
                var read = files.TryReadAllBytesBounded(candidate.VirtualPath, maximum) ??
                           throw new IOException("The mounted container no longer reads the asset.");
                // The bytes must come from the layer the candidate names, not from a fallback behind it.
                if (!string.Equals(read.Entry.Source, candidate.SourcePath, StringComparison.Ordinal))
                    throw new IOException("Asset source changed; create a new source plan.");
                Check(index, null);
                return new TextureFileRead(read.Data);
            }
            if (mount.Kind == AssetMountKind.LooseDirectory)
            {
                Validate(candidate.SourcePath, candidate.SourceLength, candidate.SourceWriteTicks);
                using var stream = new FileStream(candidate.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length > maximum) throw new InvalidDataException("Asset exceeds the read limit.");
                var bytes = new byte[checked((int)stream.Length)];
                stream.ReadExactly(bytes);
                Validate(candidate.SourcePath, candidate.SourceLength, candidate.SourceWriteTicks);
                return new TextureFileRead(bytes);
            }
            // An archive candidate carries the plan's declared stat (Find), so checking the layer checks the candidate.
            var reader = Reader(index, null);
            var physical = reader.FindPhysicalEntries(candidate.VirtualPath)
                .Single(entry => entry.Occurrence == candidate.Occurrence);
            var listed = reader.EntryOf(physical);
            var data = omission is null
                ? new TextureFileRead(reader.ExtractBounded(listed, maximum))
                : reader.ExtractTextureBounded(listed, maximum, omission);
            Check(index, null);
            return data;
        }

        /// <summary>One stat: whether the file exists with exactly the declared length and last write time.</summary>
        private static bool Matches(string path, long? length, long? ticks)
        {
            var file = new FileInfo(path);
            return file.Exists && length is not null && ticks is not null && file.Length == length &&
                   file.LastWriteTimeUtc.Ticks == ticks;
        }

        private static void Validate(string path, long? length, long? ticks)
        {
            if (!Matches(path, length, ticks))
            {
                throw new IOException("Asset source changed; create a new source plan.");
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _lease?.Dispose();
                _lease = null;
                _files?.Dispose();
                _files = null;
            }
        }
    }
}
