using System.Collections.ObjectModel;
using System.Globalization;
using BethesdaMultitool.Core.Formats.InstallShield;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     An InstallShield 6 or 9 set (<c>data1.hdr</c> + <c>dataN.cab</c>: the Morrowind, Tribunal and Bloodmoon CDs,
///     the Oblivion, Shivering Isles and Fallout 3 DVDs) behind the backend seam. Immutable after open: every read
///     is a positioned read through the set's shared volume handles, so members are safe for unsynchronised
///     concurrent use (the <c>Core/Vfs</c> contract).
///     <para>
///         Every valid file lists at its INSTALL path (the file group's target, then the cabinet directory and the
///         name; setup files under <c>_InstallShield/&lt;TOKEN&gt;</c>), so <c>archive extract</c> writes the tree
///         the installer would write. Extraction to disk streams chunk by chunk and checks each file's MD5; a file
///         that cannot be read is refused before its target is created.
///     </para>
///     <para>
///         A shared install path (two descriptors that list at one path, case ignored: the corpus has them among
///         the setup files, Fallout 3's two different <c>license.rtf</c> among them) extracts deterministically by
///         OUR rule, not a measured installer rule: the entry LAST in descriptor order provides the bytes, which is
///         what copying in descriptor order would leave. Every entry stays listed; an earlier entry of a shared path
///         returns false from <see cref="ExtractToDiskAsync" /> without touching the disk, so only one call ever
///         writes that path, whatever the worker order. <see cref="Bsa.Index.ArchiveHandle.FindEntry" /> resolves
///         such a path to the same last entry.
///     </para>
/// </summary>
internal sealed class InstallShieldSetBackend : IBoundedArchiveBackend
{
    private readonly ReadOnlyCollection<ArchiveEntry> _entries;
    private readonly InstallShieldSet _set;

    /// <summary>The descriptor indices of the entries a later entry of the same install path supersedes.</summary>
    private readonly HashSet<int> _superseded;

    public InstallShieldSetBackend(InstallShieldSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        _set = set;
        _superseded = SupersededEntries(set.Files);
        var entries = new List<ArchiveEntry>(set.Files.Count);
        foreach (var file in set.Files)
        {
            if (!file.IsValid)
            {
                continue;
            }

            var fullPath = file.InstallPath.Replace('\\', '/');
            var slash = fullPath.LastIndexOf('/');
            var extension = Path.GetExtension(file.Name);
            entries.Add(new ArchiveEntry(
                fullPath,
                slash < 0 ? string.Empty : fullPath[..slash],
                file.Name,
                string.IsNullOrEmpty(extension) ? string.Empty : extension.ToLowerInvariant(),
                file.ExpandedSize,
                file.DataOffset,
                file.IsCompressed,
                file));
        }

        _entries = entries.AsReadOnly();
    }

    public string FormatName => "InstallShield " + _set.MajorVersion.ToString(CultureInfo.InvariantCulture) + " CAB";

    public string PlatformLabel => "PC";

    public int TotalFiles => _entries.Count;

    /// <summary>The header plus every volume present beside it.</summary>
    public long? ContainerSizeBytes => _set.ContainerSizeBytes;

    public IReadOnlyList<ArchiveEntry> ListFiles()
    {
        return _entries;
    }

    public IEnumerable<string> EnumerateFilePaths()
    {
        foreach (var entry in _entries)
        {
            yield return entry.FullPath;
        }
    }

    /// <summary>
    ///     The whole entry in one array, checked against its MD5. An entry larger than one array holds is refused
    ///     with <see cref="IOException" /> (the disc image rule); <see cref="ExtractToDiskAsync" /> streams it.
    /// </summary>
    public byte[] Extract(ArchiveEntry entry)
    {
        var file = RecordOf(entry);
        if (file.ExpandedSize > Array.MaxLength)
        {
            throw new IOException(
                $"InstallShield entry '{entry.FullPath}' is {file.ExpandedSize} bytes, more than one array holds; " +
                "extract it to disk.");
        }

        return _set.Extract(file, Array.MaxLength);
    }

    /// <inheritdoc />
    public byte[] ExtractBounded(ArchiveEntry entry, int maximumBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        return _set.Extract(RecordOf(entry), maximumBytes);
    }

    /// <summary>A seekable stream that inflates only the chunk a read needs.</summary>
    public Stream OpenRead(ArchiveEntry entry)
    {
        return _set.OpenRead(RecordOf(entry));
    }

    /// <summary>Lists the last valid descriptor for each case-insensitive install path in descriptor order.</summary>
    internal IEnumerable<ArchiveEntry> WinningEntries =>
        _entries.Where(entry => !_superseded.Contains(RecordOf(entry).Index));

    /// <summary>Indexes chunk positions once for repeated, independent reads of a nested TES3 archive.</summary>
    internal InstallShieldRandomAccessFile OpenRandomAccessFile(ArchiveEntry entry) =>
        new(_set.OpenStored(RecordOf(entry)));

    /// <summary>
    ///     Streams an entry to disk with bounded memory, checking its MD5. Every decline (a missing volume, an
    ///     obfuscated or stored split entry) is raised before the target or its folder is created. The target is
    ///     opened BEFORE the cleanup scope (created new unless <paramref name="overwrite" />), so a failed open
    ///     deletes nothing, and only a file this call opened is deleted when its decode fails. An entry that a later
    ///     entry of the same install path supersedes returns false and writes nothing (the type remarks).
    /// </summary>
    public async Task<bool> ExtractToDiskAsync(ArchiveEntry entry, string outputDir, bool overwrite)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(outputDir);
        var file = RecordOf(entry);
        var relative = entry.FullPath.Replace('/', '\\').TrimStart('\\');
        if (relative.Length == 0 || Path.IsPathRooted(relative) ||
            relative.Split('\\').Any(static part => part == ".."))
        {
            throw new InvalidOperationException($"Archive entry path is not extractable: '{entry.FullPath}'.");
        }

        if (_superseded.Contains(file.Index))
        {
            return false;
        }

        var target = HostPath.Combine(outputDir, relative);
        if (!overwrite && File.Exists(target))
        {
            return false;
        }

        _set.EnsureReadable(file);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var opened = false;
        var complete = false;
        try
        {
            await using (var output = new FileStream(target, overwrite ? FileMode.Create : FileMode.CreateNew,
                             FileAccess.Write, FileShare.None, 1 << 16, true))
            {
                opened = true;
                await Task.Run(() => _set.CopyTo(file, output)).ConfigureAwait(false);
                await output.FlushAsync().ConfigureAwait(false);
            }

            complete = true;
        }
        catch (IOException) when (!opened && !overwrite && File.Exists(target))
        {
            // Created by someone else since the check above: theirs, kept as it is. A failed open deletes nothing.
            return false;
        }
        finally
        {
            // The stream is closed by the time this runs; only a file this call opened is ever deleted.
            if (opened && !complete)
            {
                DeletePartial(target);
            }
        }

        return true;
    }

    public void Dispose()
    {
        _set.Dispose();
    }

    /// <summary>
    ///     Every valid file that a LATER valid file of the same install path (compared ignoring case, as the
    ///     archive's own path index compares) supersedes: our rule, the last entry in descriptor order wins.
    /// </summary>
    internal static HashSet<int> SupersededEntries(IReadOnlyList<InstallShieldSetFile> files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var last = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var superseded = new HashSet<int>();
        foreach (var file in files)
        {
            if (!file.IsValid)
            {
                continue;
            }

            if (last.TryGetValue(file.InstallPath, out var earlier))
            {
                superseded.Add(earlier);
            }

            last[file.InstallPath] = file.Index;
        }

        return superseded;
    }

    private static InstallShieldSetFile RecordOf(ArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Record as InstallShieldSetFile ??
               throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
    }

    /// <summary>Removes a target an extraction left incomplete; a failed removal never hides the first error.</summary>
    private static void DeletePartial(string target)
    {
        try
        {
            File.Delete(target);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The extraction's own exception is the one to report.
        }
    }
}
