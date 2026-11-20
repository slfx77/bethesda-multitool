using System.Collections.Concurrent;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The placement counts of the <c>BLOCKS.BSA</c> beside an ARCH3D archive, counted once per archive and kept for
///     the process (<see cref="DaggerfallModelPlacements.Count(string, CancellationToken)" />: a 96 KB buffer on the
///     retail archive; a Python reader of the same rules takes 1.5 s, the C# pass is not measured). The key is the
///     archive's full path, length and last write time, so a changed file is counted again; at most
///     <see cref="CacheLimit" /> archives are kept. The first caller for an archive waits for its count; every later
///     one reads it.
///     <para>
///         ⚠ Call it off the window's thread and never from a tile's draw: the first call reads the whole archive.
///     </para>
///     <para>
///         No claim without the archive: no <c>BLOCKS.BSA</c> in the directory, one that does not read, or a count with
///         a block that failed (<see cref="DaggerfallModelPlacements.IsComplete" />) answers null, so a caller states
///         nothing rather than "never placed". The 1.0 CD keeps BLOCKS.BSA loose beside PACKED.DAT (its bytes are the
///         Steam install's, md5 55256fca...), so it answers as an installed game does.
///     </para>
/// </summary>
internal static class DaggerfallModelPlacementIndex
{
    /// <summary>How many archives the cache keeps before it starts again.</summary>
    internal const int CacheLimit = 4;

    private static readonly ConcurrentDictionary<string, Lazy<DaggerfallModelPlacements?>> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Where the blocks in <paramref name="archiveDirectory" /> place <paramref name="modelId" />, or null.
    /// </summary>
    /// <param name="archiveDirectory">The directory holding ARCH3D.BSA (ARENA2).</param>
    /// <param name="modelId">The ARCH3D object id.</param>
    /// <returns>The model's counts, or null when the directory's BLOCKS.BSA cannot be counted completely.</returns>
    internal static DaggerfallModelPlacement? TryDescribe(string archiveDirectory, uint modelId)
    {
        ArgumentNullException.ThrowIfNull(archiveDirectory);
        return TryCount(Path.Combine(archiveDirectory, DaggerfallBlocksFile.FileName)) is { IsComplete: true } counted
            ? counted.For(modelId)
            : null;
    }

    /// <summary>
    ///     The counts of the archive at <paramref name="blocksPath" />, or null when it is absent or unreadable. A null
    ///     is not kept: the next call reads the archive again (a file locked for a moment may read later). A count with
    ///     a block that failed to parse is kept: the same bytes fail the same way, and a changed file is a new key.
    /// </summary>
    /// <param name="blocksPath">A BLOCKS.BSA path.</param>
    /// <returns>The counts, or null.</returns>
    internal static DaggerfallModelPlacements? TryCount(string blocksPath)
    {
        ArgumentNullException.ThrowIfNull(blocksPath);
        if (KeyOf(blocksPath) is not { } found)
        {
            return null;
        }

        var (path, key) = found;

        if (Cache.Count >= CacheLimit && !Cache.ContainsKey(key))
        {
            Cache.Clear();
        }

        var entry = Cache.GetOrAdd(key, _ => new Lazy<DaggerfallModelPlacements?>(() => CountOrNull(path),
            LazyThreadSafetyMode.ExecutionAndPublication));
        var counted = entry.Value;
        if (counted is null)
        {
            Cache.TryRemove(new KeyValuePair<string, Lazy<DaggerfallModelPlacements?>>(key, entry));
        }

        return counted;
    }

    /// <summary>
    ///     Whether a count of the archive at <paramref name="blocksPath" />, as it is now, is kept (tests).
    /// </summary>
    /// <param name="blocksPath">A BLOCKS.BSA path.</param>
    /// <returns>True when the cache holds that file's count.</returns>
    internal static bool Holds(string blocksPath)
    {
        ArgumentNullException.ThrowIfNull(blocksPath);
        return KeyOf(blocksPath) is { } found && Cache.ContainsKey(found.Key);
    }

    /// <summary>Forgets every count (tests).</summary>
    internal static void Clear()
    {
        Cache.Clear();
    }

    /// <summary>
    ///     The failures reading or parsing a malformed or unreadable block archive raises, which make "no claim" rather
    ///     than a failed preview: the form of <c>AssetVideoPosterSource.IsDecodeFailure</c> and
    ///     <c>NifModelFamilyAnimationResolver.IsExpectedMalformedNifFailure</c>, plus the file system's own failures.
    ///     <see cref="IndexOutOfRangeException" /> is among them because <see cref="DaggerfallRmbBlock.Parse" /> raises
    ///     it for a block that declares more sub-blocks than its 32-entry size table holds;
    ///     <see cref="InvalidOperationException" /> because a <see cref="Lazy{T}" /> raises it, and the preview's own
    ///     catch would otherwise drop the model's scene for it.
    /// </summary>
    /// <param name="failure">The exception.</param>
    /// <returns>True for a read or parse failure.</returns>
    internal static bool IsArchiveReadFailure(Exception failure) =>
        failure is InvalidDataException or IOException or UnauthorizedAccessException or NotSupportedException
            or ArgumentException or InvalidOperationException or OverflowException or IndexOutOfRangeException;

    private static (string Path, string Key)? KeyOf(string blocksPath)
    {
        try
        {
            var info = new FileInfo(Path.GetFullPath(blocksPath));
            return info.Exists
                ? (info.FullName, string.Join('|', info.FullName, info.Length, info.LastWriteTimeUtc.Ticks))
                : null;
        }
        catch (Exception e) when (IsArchiveReadFailure(e))
        {
            return null;
        }
    }

    private static DaggerfallModelPlacements? CountOrNull(string path)
    {
        try
        {
            return DaggerfallModelPlacements.Count(path);
        }
        catch (Exception e) when (IsArchiveReadFailure(e))
        {
            return null;
        }
    }
}
