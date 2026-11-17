using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>Where a key's single id name was found.</summary>
[Flags]
internal enum OblivionPspNamePlaces
{
    /// <summary>No single name.</summary>
    None = 0,

    /// <summary>In the pack file.</summary>
    Pack = 1,

    /// <summary>In the install's boot file.</summary>
    BootFile = 2
}

/// <summary>What the name search found for one key that at least one stored run hashes to.</summary>
/// <param name="Key">The key.</param>
/// <param name="Name">The single name: non-null exactly when <paramref name="CandidateCount" /> is 1.</param>
/// <param name="Candidates">
///     The distinct names found, at most <see cref="OblivionPspStringNames.CandidateListLimit" /> (the first found, the
///     pack before the boot file), in ordinal order.
/// </param>
/// <param name="CandidateCount">
///     The distinct names found, counted up to <see cref="OblivionPspStringNames.CandidateCountLimit" />, which reads
///     "more than 8".
/// </param>
/// <param name="Places">Where the single name was found; <see cref="OblivionPspNamePlaces.None" /> without one.</param>
internal sealed record OblivionPspKeyName(
    uint Key,
    string? Name,
    IReadOnlyList<string> Candidates,
    int CandidateCount,
    OblivionPspNamePlaces Places);

/// <summary>
///     The id names of a string database's keys, found in the data: every MAXIMAL run of 5 to 64 bytes in
///     <c>[A-Za-z0-9_]</c> of the whole pack file and, for an install, of its boot file is hashed with the read member's
///     key rule (<see cref="OblivionPspKeyHash" />); a key takes a name when exactly ONE distinct run over both places
///     hashes to it.
/// </summary>
/// <remarks>
///     <para>
///         A run is ended by any other byte or by the end of a source; the pack's last run is ended before the boot file
///         starts, so no run joins the two. A run longer than 64 bytes is skipped whole, never cut. Runs shorter than 5
///         are ignored: three-character runs crowd the low keys (several give 000169C7), and the one single four-character
///         hit measured in 2007-4-27 is a chance one whose key the boot file names otherwise.
///     </para>
///     <para>
///         The boot file's bytes are searched for such runs as data: no instruction is decoded, no structure of the file
///         is followed, and the program is not read. A run is a name only because its hash equals a key.
///     </para>
///     <para>
///         Bounds: at most <see cref="CandidateCountLimit" /> distinct names are held a key. The pack is read in chunks of
///         <see cref="ChunkBytes" />, with a cancellation check before each. An empty key set reads neither source.
///     </para>
/// </remarks>
internal sealed class OblivionPspStringNames
{
    /// <summary>The shortest run hashed.</summary>
    public const int MinimumNameLength = 5;

    /// <summary>The longest run hashed; a longer run is skipped whole.</summary>
    public const int MaximumNameLength = 64;

    /// <summary>The most candidates a key lists.</summary>
    public const int CandidateListLimit = 8;

    /// <summary>The most distinct candidates a key holds; this count reads "more than 8".</summary>
    public const int CandidateCountLimit = 9;

    /// <summary>The bytes of the pack read at a time.</summary>
    public const int ChunkBytes = 1024 * 1024;

    private OblivionPspStringNames(OblivionPspKeyRule rule, IReadOnlyDictionary<uint, OblivionPspKeyName> byKey,
        long packBytes, OblivionPspBootFileState bootState, string? bootName, long bootBytes)
    {
        Rule = rule;
        ByKey = byKey;
        PackBytes = packBytes;
        BootState = bootState;
        BootName = bootName;
        BootBytes = bootBytes;
        var named = 0;
        foreach (var name in byKey.Values)
        {
            if (name.CandidateCount == 1)
            {
                named++;
            }
        }

        NamedKeys = named;
    }

    /// <summary>The key rule the runs were hashed with.</summary>
    public OblivionPspKeyRule Rule { get; }

    /// <summary>Every key that at least one run hashes to.</summary>
    public IReadOnlyDictionary<uint, OblivionPspKeyName> ByKey { get; }

    /// <summary>The pack's bytes scanned (0 when the key set was empty).</summary>
    public long PackBytes { get; }

    /// <summary>
    ///     Whether the boot file was read. For an empty key set nothing is read or asked, and the state is
    ///     <see cref="OblivionPspBootFileState.NoInstall" />.
    /// </summary>
    public OblivionPspBootFileState BootState { get; }

    /// <summary>The boot file's name when one was found, else null.</summary>
    public string? BootName { get; }

    /// <summary>The boot file's length in bytes when one was found (read or too large), else 0.</summary>
    public long BootBytes { get; }

    /// <summary>The keys with exactly one name.</summary>
    public int NamedKeys { get; }

    /// <summary>What was found for <paramref name="key" />, or null when no run hashes to it.</summary>
    /// <param name="key">The key.</param>
    /// <returns>The key's names, or null.</returns>
    public OblivionPspKeyName? For(uint key)
    {
        return ByKey.TryGetValue(key, out var name) ? name : null;
    }

    /// <summary>
    ///     Scans the whole pack and, when the install has one, its boot file (<see cref="OblivionPspPackSource.ReadBootFile()" />).
    /// </summary>
    /// <param name="pack">The pack.</param>
    /// <param name="rule">The read member's key rule.</param>
    /// <param name="keys">The read member's keys.</param>
    /// <param name="cancellationToken">Checked before every chunk.</param>
    /// <returns>The names.</returns>
    public static OblivionPspStringNames Scan(OblivionPspPackSource pack, OblivionPspKeyRule rule,
        IReadOnlyCollection<uint> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
        {
            return Empty(rule);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return Scan(pack, pack.ReadBootFile(), rule, keys, cancellationToken);
    }

    /// <summary>Scans the whole pack, then the boot file already read (so a caller reads it once).</summary>
    /// <param name="pack">The pack.</param>
    /// <param name="bootFile">The pack's boot file, as <see cref="OblivionPspPackSource.ReadBootFile()" /> gave it.</param>
    /// <param name="rule">The read member's key rule.</param>
    /// <param name="keys">The read member's keys.</param>
    /// <param name="cancellationToken">Checked before every chunk.</param>
    /// <returns>The names.</returns>
    internal static OblivionPspStringNames Scan(OblivionPspPackSource pack, OblivionPspBootFile bootFile,
        OblivionPspKeyRule rule, IReadOnlyCollection<uint> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(bootFile);
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
        {
            return Empty(rule);
        }

        var accumulator = new Accumulator(rule, keys);
        var length = pack.Length;
        var buffer = new byte[(int)Math.Min(ChunkBytes, Math.Max(length, 1))];
        for (long offset = 0; offset < length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = (int)Math.Min(buffer.Length, length - offset);
            var chunk = buffer.AsSpan(0, count);
            pack.ReadAt(offset, chunk);
            accumulator.Feed(chunk, OblivionPspNamePlaces.Pack);
            offset += count;
        }

        accumulator.EndOfSource();
        if (bootFile is { State: OblivionPspBootFileState.Read, Bytes: { } boot })
        {
            for (var offset = 0; offset < boot.Length;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = Math.Min(ChunkBytes, boot.Length - offset);
                accumulator.Feed(boot.AsSpan(offset, count), OblivionPspNamePlaces.BootFile);
                offset += count;
            }

            accumulator.EndOfSource();
        }

        return accumulator.Result(length, bootFile.State, bootFile.Name, bootFile.Length);
    }

    /// <summary>
    ///     The scan over bytes in memory, through the same accumulator <see cref="Scan(OblivionPspPackSource, OblivionPspKeyRule, IReadOnlyCollection{uint}, CancellationToken)" />
    ///     feeds, each source cut into chunks of <paramref name="chunkBytes" /> (tests).
    /// </summary>
    /// <param name="pack">The pack's bytes.</param>
    /// <param name="bootFile">The boot file's bytes; fed only when <paramref name="bootState" /> is Read.</param>
    /// <param name="bootState">The boot file's state.</param>
    /// <param name="bootName">The boot file's name.</param>
    /// <param name="rule">The key rule.</param>
    /// <param name="keys">The keys.</param>
    /// <param name="chunkBytes">The chunk length, at least 1.</param>
    /// <returns>The names.</returns>
    internal static OblivionPspStringNames ScanBytes(ReadOnlySpan<byte> pack, ReadOnlySpan<byte> bootFile,
        OblivionPspBootFileState bootState, string? bootName, OblivionPspKeyRule rule, IReadOnlyCollection<uint> keys,
        int chunkBytes)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentOutOfRangeException.ThrowIfLessThan(chunkBytes, 1);
        if (keys.Count == 0)
        {
            return Empty(rule);
        }

        var accumulator = new Accumulator(rule, keys);
        FeedChunks(accumulator, pack, chunkBytes, OblivionPspNamePlaces.Pack);
        if (bootState == OblivionPspBootFileState.Read)
        {
            FeedChunks(accumulator, bootFile, chunkBytes, OblivionPspNamePlaces.BootFile);
        }

        return accumulator.Result(pack.Length, bootState, bootName, bootFile.Length);
    }

    private static void FeedChunks(Accumulator accumulator, ReadOnlySpan<byte> source, int chunkBytes,
        OblivionPspNamePlaces place)
    {
        for (var offset = 0; offset < source.Length;)
        {
            var count = Math.Min(chunkBytes, source.Length - offset);
            accumulator.Feed(source.Slice(offset, count), place);
            offset += count;
        }

        accumulator.EndOfSource();
    }

    private static OblivionPspStringNames Empty(OblivionPspKeyRule rule)
    {
        return new OblivionPspStringNames(rule, new Dictionary<uint, OblivionPspKeyName>(), 0,
            OblivionPspBootFileState.NoInstall, null, 0);
    }

    private static bool IsNameByte(byte value)
    {
        return value is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or >= (byte)'0' and <= (byte)'9'
            or (byte)'_';
    }

    /// <summary>The run state and the candidates, fed source by source.</summary>
    private sealed class Accumulator
    {
        private readonly Dictionary<uint, Found> _found = new();
        private readonly HashSet<uint> _keys;
        private readonly OblivionPspKeyRule _rule;
        private readonly byte[] _run = new byte[MaximumNameLength];
        private bool _overLong;
        private OblivionPspNamePlaces _place = OblivionPspNamePlaces.Pack;
        private int _runLength;

        public Accumulator(OblivionPspKeyRule rule, IReadOnlyCollection<uint> keys)
        {
            _rule = rule;
            _keys = new HashSet<uint>(keys);
        }

        public void Feed(ReadOnlySpan<byte> chunk, OblivionPspNamePlaces place)
        {
            _place = place;
            foreach (var value in chunk)
            {
                if (!IsNameByte(value))
                {
                    EndRun();
                    continue;
                }

                if (_overLong)
                {
                    continue;
                }

                if (_runLength == MaximumNameLength)
                {
                    _overLong = true;
                    continue;
                }

                _run[_runLength++] = value;
            }
        }

        public void EndOfSource()
        {
            EndRun();
        }

        public OblivionPspStringNames Result(long packBytes, OblivionPspBootFileState bootState, string? bootName,
            long bootBytes)
        {
            var byKey = new Dictionary<uint, OblivionPspKeyName>(_found.Count);
            foreach (var (key, found) in _found)
            {
                var count = found.Names.Count;
                var listed = found.Names.Take(CandidateListLimit).Order(StringComparer.Ordinal).ToArray();
                byKey[key] = count == 1
                    ? new OblivionPspKeyName(key, found.Names[0], listed, 1, found.Places[0])
                    : new OblivionPspKeyName(key, null, listed, count, OblivionPspNamePlaces.None);
            }

            return new OblivionPspStringNames(_rule, byKey, packBytes, bootState, bootName, bootBytes);
        }

        private void EndRun()
        {
            if (!_overLong && _runLength >= MinimumNameLength)
            {
                var run = _run.AsSpan(0, _runLength);
                var key = OblivionPspKeyHash.KeyOf(_rule, run);
                if (_keys.Contains(key))
                {
                    if (!_found.TryGetValue(key, out var found))
                    {
                        found = new Found();
                        _found.Add(key, found);
                    }

                    found.Add(Encoding.ASCII.GetString(run), _place);
                }
            }

            _runLength = 0;
            _overLong = false;
        }
    }

    /// <summary>The distinct names one key has, in the order found, with where each was found.</summary>
    private sealed class Found
    {
        public List<string> Names { get; } = new(CandidateCountLimit);

        public List<OblivionPspNamePlaces> Places { get; } = new(CandidateCountLimit);

        public void Add(string name, OblivionPspNamePlaces place)
        {
            var index = Names.IndexOf(name);
            if (index >= 0)
            {
                Places[index] |= place;
                return;
            }

            if (Names.Count < CandidateCountLimit)
            {
                Names.Add(name);
                Places.Add(place);
            }
        }
    }
}
