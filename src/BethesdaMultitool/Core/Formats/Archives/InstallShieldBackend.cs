using BethesdaMultitool.Core.Formats.InstallShield;
using Microsoft.Win32.SafeHandles;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     InstallShield 5 cabinets (<c>DATA1.CAB</c>) behind the backend seam — the container Redguard's
///     Disc 1 keeps the whole install in. Immutable after open: the tables are parsed once by
///     <see cref="InstallShieldCabinet.Parse" /> and every extraction uses positioned reads through
///     one shared handle with its own per-call state, so members are safe for unsynchronised
///     concurrent use (the <c>Core/Vfs</c> contract).
///     <para>
///         Only live entries are surfaced: unshield's <c>unshield_file_is_valid</c> excludes the
///         placeholders that carry the invalid flag or no name/data, and so does this listing.
///         Paths are the cabinet's directory plus the file name, forward-slashed.
///     </para>
/// </summary>
internal sealed class InstallShieldBackend : IArchiveBackend
{
    private readonly InstallShieldCabinet _cabinet;
    private readonly List<InstallShieldFileDescriptor> _files;
    private readonly List<string> _folders;
    private readonly SafeFileHandle _handle;

    public InstallShieldBackend(InstallShieldCabinet cabinet, bool mountTacticsCore = false)
    {
        ArgumentNullException.ThrowIfNull(cabinet);
        _cabinet = cabinet;
        _folders = cabinet.Directories
            .Select(static d => d.Replace('\\', '/').Trim('/'))
            .ToList();
        _files = mountTacticsCore
            ? cabinet.Files.Where(file => file.IsValid && IsTacticsCoreLooseFile(file, _folders[file.DirectoryIndex])).ToList()
            : cabinet.Files.Where(static file => file.IsValid).ToList();

        if (mountTacticsCore)
        {
            for (var index = 0; index < _folders.Count; index++)
            {
                var folder = _folders[index];
                if (folder.Equals("core", StringComparison.OrdinalIgnoreCase))
                {
                    _folders[index] = string.Empty;
                }
                else if (folder.StartsWith("core/", StringComparison.OrdinalIgnoreCase))
                {
                    _folders[index] = folder["core/".Length..];
                }
            }
        }
        _handle = File.OpenHandle(cabinet.FilePath);
    }

    public string FormatName => "InstallShield CAB";

    public string PlatformLabel => "PC";

    public int TotalFiles => _files.Count;

    public IReadOnlyList<ArchiveEntry> ListFiles()
    {
        var list = new List<ArchiveEntry>(_files.Count);
        foreach (var file in _files)
        {
            var folder = _folders[file.DirectoryIndex];
            var extension = Path.GetExtension(file.Name);
            list.Add(new ArchiveEntry(
                FullPathOf(folder, file.Name),
                folder,
                file.Name,
                string.IsNullOrEmpty(extension) ? string.Empty : extension.ToLowerInvariant(),
                file.ExpandedSize,
                file.DataOffset,
                file.IsCompressed,
                file));
        }

        return list;
    }

    public IEnumerable<string> EnumerateFilePaths()
    {
        foreach (var file in _files)
        {
            yield return FullPathOf(_folders[file.DirectoryIndex], file.Name);
        }
    }

    public byte[] Extract(ArchiveEntry entry) => _cabinet.Extract(_handle, RecordOf(entry));

    internal InstallShieldRandomAccessFile OpenTacticsMember(ArchiveEntry entry) =>
        _cabinet.OpenTacticsMember(_handle, RecordOf(entry));

    private static InstallShieldFileDescriptor RecordOf(ArchiveEntry entry)
    {
        return entry.Record as InstallShieldFileDescriptor ??
               throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
    }

    public void Dispose()
    {
        _handle.Dispose();
    }

    private static bool IsTacticsCoreLooseFile(InstallShieldFileDescriptor file, string folder)
    {
        if (folder.Equals("core", StringComparison.OrdinalIgnoreCase))
        {
            return !file.Name.EndsWith(".bos", StringComparison.OrdinalIgnoreCase);
        }

        return folder.StartsWith("core/", StringComparison.OrdinalIgnoreCase);
    }

    private static string FullPathOf(string folder, string name)
    {
        return folder.Length == 0 ? name : folder + "/" + name;
    }
}
