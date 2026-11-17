namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The name searches of the packs a process has read (<see cref="OblivionPspStringNames" />), so that a second load of
///     the same pack, read member and boot file does not read the whole pack again.
/// </summary>
/// <remarks>
///     Rules: the lock covers the table only, never a scan; a scan that throws (cancellation, an IO error) stores nothing;
///     two loads that miss the same key at once may both scan, and the first stored result is returned to both; the least
///     recently used entry goes out beyond <see cref="Capacity" />. The key names the host file with its length and last
///     write time, the pack's path, its directory hash, the read member's hash and rule, and the boot file's state, name
///     and hash, so a loose <c>GR.ARC</c> and the install around it get two entries and a pack rewritten in place gets a
///     new one.
/// </remarks>
internal sealed class OblivionPspStringNameCache
{
    /// <summary>The most searches kept.</summary>
    public const int Capacity = 6;

    private readonly List<(Key Key, OblivionPspStringNames Names)> _entries = new(Capacity + 1);
    private readonly Lock _lock = new();

    /// <summary>The process's cache.</summary>
    public static OblivionPspStringNameCache Shared { get; } = new();

    /// <summary>The stored search of <paramref name="key" />, else the result of <paramref name="scan" />, stored.</summary>
    /// <param name="key">What the search depends on.</param>
    /// <param name="scan">The search, run outside the lock.</param>
    /// <returns>The names.</returns>
    public OblivionPspStringNames GetOrScan(Key key, Func<OblivionPspStringNames> scan)
    {
        ArgumentNullException.ThrowIfNull(scan);
        lock (_lock)
        {
            if (TakeLocked(key) is { } stored)
            {
                return stored;
            }
        }

        var names = scan();
        lock (_lock)
        {
            if (TakeLocked(key) is { } first)
            {
                return first;
            }

            _entries.Insert(0, (key, names));
            if (_entries.Count > Capacity)
            {
                _entries.RemoveAt(_entries.Count - 1);
            }

            return names;
        }
    }

    /// <summary>The stored names of <paramref name="key" />, moved to the front, or null. The caller holds the lock.</summary>
    private OblivionPspStringNames? TakeLocked(Key key)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Key == key)
            {
                var entry = _entries[i];
                _entries.RemoveAt(i);
                _entries.Insert(0, entry);
                return entry.Names;
            }
        }

        return null;
    }

    /// <summary>What a name search depends on.</summary>
    /// <param name="HostFilePath">The host file: the pack's file, or the image's.</param>
    /// <param name="HostFileLength">That file's length.</param>
    /// <param name="HostFileLastWriteUtc">That file's last write time.</param>
    /// <param name="PackPath">The pack's path (<see cref="OblivionPspPackSource.PackPath" />).</param>
    /// <param name="DirectorySha256">The pack's directory hash.</param>
    /// <param name="MemberSha256">The SHA-256 of the read member's bytes.</param>
    /// <param name="Rule">The read member's key rule.</param>
    /// <param name="BootState">The boot file's state.</param>
    /// <param name="BootName">The boot file's name, or null.</param>
    /// <param name="BootSha256">The SHA-256 of the boot file's bytes; empty when they were not read.</param>
    internal readonly record struct Key(
        string HostFilePath,
        long HostFileLength,
        DateTime HostFileLastWriteUtc,
        string PackPath,
        string DirectorySha256,
        string MemberSha256,
        OblivionPspKeyRule Rule,
        OblivionPspBootFileState BootState,
        string? BootName,
        string BootSha256);
}
