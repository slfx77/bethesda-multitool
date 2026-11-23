using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Archives;
using ArchiveEntry = BethesdaMultitool.Core.Formats.Archives.ArchiveEntry;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     The rule by which a classic game's data root that is ONE FILE is read as the directory it holds: a disc image (the
///     Arena CD as the <c>.chd</c> the corpus stores it as, or as an <c>.iso</c> or a <c>.cue</c>), or any other container
///     <see cref="IArchiveOpener.Open" /> mounts. Its folders are the image's directories, a folder's files are the entries
///     directly in it, and an archive among them (Arena's GLOBAL.BSA) is read out of the image whole, within
///     <see cref="ArchiveAllowanceBytes" />, and opened in memory (<see cref="IArchiveOpener.TryOpenInMemory" />). The Arena
///     library (<c>ArenaLevelLibrary</c>) and the classic model companions (<c>ClassicModelCompanions</c>) both read an
///     image root by this one rule, so the records, the world catalog and the scene documents read from an image are the
///     ones read from the directory it unpacks to.
/// </summary>
/// <remarks>
///     <para>
///         A folder's files are the entries whose path, less its last segment, IS the folder, never a deeper one, just as a
///         directory root is listed top level only: the Arena CD's <c>DEMOS\DELTAV\GLOBAL.BSA</c>, another archive of the
///         same format, is not its root's. Paths compare without regard to case and accept either separator (the engines'
///         DOS convention, and what Windows does for a directory root); an ISO 9660 name arrives with its <c>;1</c> version
///         and trailing dot stripped, spelled as the unpacked build spells it. Where several entries of one folder share a
///         name ignoring case (possible only in a container that keeps case, never in ISO 9660), the first in the listing is
///         the one read.
///     </para>
///     <para>
///         The archive bound is the model workflow's companion allowance, 64 MiB: the retail GLOBAL.BSA is 16,802,136
///         bytes, on the CD and in the Steam install alike. A larger archive is refused with
///         <see cref="InvalidDataException" />, never read past the bound.
///     </para>
/// </remarks>
internal static class ImageDataRoot
{
    /// <summary>The most bytes an archive stored in an image may hold to be opened (64 MiB).</summary>
    public const long ArchiveAllowanceBytes = 64L * 1024 * 1024;

    /// <summary>Uses the typed Arena installer's declared directory; other images retain their physical root.</summary>
    /// <remarks>No descendant search or filename inference is performed. Extraction paths remain unchanged.</remarks>
    internal static string InstallDirectory(ArchiveHandle image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return image.Backend is ArenaInstallerBackend installer ? installer.InstallDirectory : string.Empty;
    }

    /// <summary>The entries directly in one folder of an image, in listing order, each with its file name.</summary>
    /// <param name="entries">The image's entries (<see cref="ArchiveHandle.ListFiles" />).</param>
    /// <param name="folder">The folder, with either separator; the empty string is the image's root.</param>
    /// <returns>The files.</returns>
    public static IReadOnlyList<(string Name, ArchiveEntry Entry)> FilesIn(IEnumerable<ArchiveEntry> entries,
        string folder)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(folder);
        var wanted = VfsPath.Normalize(folder).TrimEnd('\\');
        var files = new List<(string Name, ArchiveEntry Entry)>();
        foreach (var entry in entries)
        {
            var path = VfsPath.Normalize(entry.FullPath);
            var cut = path.LastIndexOf('\\');
            var parent = cut < 0 ? string.Empty : path[..cut];
            if (cut + 1 < path.Length && string.Equals(parent, wanted, StringComparison.OrdinalIgnoreCase))
            {
                files.Add((path[(cut + 1)..], entry));
            }
        }

        return files;
    }

    /// <summary>The first file of one folder of an image whose name is <paramref name="name" /> without regard to case.</summary>
    /// <param name="entries">The image's entries.</param>
    /// <param name="folder">The folder (see <see cref="FilesIn" />).</param>
    /// <param name="name">The file name.</param>
    /// <returns>The entry, or null.</returns>
    public static ArchiveEntry? Find(IEnumerable<ArchiveEntry> entries, string folder, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (var (fileName, entry) in FilesIn(entries, folder))
        {
            if (string.Equals(fileName, name, StringComparison.OrdinalIgnoreCase))
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>
    ///     Opens an archive stored in an image: read out whole within <see cref="ArchiveAllowanceBytes" />, then opened in
    ///     memory (<see cref="IArchiveOpener.TryOpenInMemory" />).
    /// </summary>
    /// <param name="image">The image.</param>
    /// <param name="entry">The archive's entry in the image.</param>
    /// <returns>The archive's reader, which the caller disposes; it holds the archive's bytes, not the image.</returns>
    /// <exception cref="InvalidDataException">
    ///     The archive is larger than the bound, or no family that parses from memory claims its bytes.
    /// </exception>
    public static ArchiveHandle OpenArchive(IArchiveOpener archiveOpener, ArchiveHandle image, ArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(archiveOpener);
        ArgumentNullException.ThrowIfNull(entry);
        var name = VfsPath.Normalize(entry.FullPath);
        var bytes = image.ExtractBounded(entry, ArchiveAllowanceBytes);
        return archiveOpener.TryOpenInMemory(bytes, name) ??
               throw new InvalidDataException("'" + name + "' in the image is no archive that opens from memory " +
                                              "(an Arena or XnGine BSA, whose trailing directory must tile it " +
                                              "exactly).");
    }
}
