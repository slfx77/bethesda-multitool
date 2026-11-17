using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.DiscImage;
using Slfx77.Multitool.Media.Discs;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     A FAT12 floppy image (<c>.ima</c>) behind the backend seam, read by Shared's <see cref="Fat12Image" />. The
///     backend OWNS the image: it holds the one read handle the reader opened and closes it in <see cref="Dispose" />.
///     The image is listed once, at open; every entry is a file under its DOS short name, joined with <c>/</c> as the
///     reader joins its directories and as every other backend presents its folders (<c>SUB/FILE.TXT</c>, the case the
///     disk stores), with the extension in lower case beside it, so <c>archive list</c>, <c>archive find</c> and
///     Explore treat a floppy like any other archive. The reader skips deleted, volume-label and long-name records and
///     lists files only (a directory is a path segment, an empty directory lists nothing).
///     <para>
///         Immutable after open and safe for unsynchronised concurrent use (the <c>Core/Vfs</c> contract): the
///         reader's catalog is read-only once open, and each <see cref="Extract" /> reads through its own entry stream
///         (positioned reads on the shared handle) that is closed before it returns, so no entry stream outlives the
///         image. <see cref="IArchiveBackend.OpenRead" /> keeps the interface's default, a memory stream over
///         <see cref="Extract" />: a floppy entry is at most the image's 2,949,120 bytes.
///     </para>
///     <para>
///         <see cref="TryOpen" /> is the probe step: Disk 1 of the Arena v1.04 floppies opens as the installer its
///         images hold (<see cref="ArenaFloppySet" />, an <see cref="ArenaInstallerBackend" />); any other floppy, and
///         a Disk 1 whose set is incomplete, lists its own files here.
///     </para>
/// </summary>
internal sealed class FatImageBackend : IArchiveBackend
{
    private readonly ReadOnlyCollection<ArchiveEntry> _entries;
    private readonly Fat12Image _image;

    /// <summary>Takes ownership of an open image and lists its catalog once.</summary>
    /// <param name="image">The open image; disposed with this backend.</param>
    /// <param name="arenaSetNotFound">See <see cref="ArenaSetNotFound" />.</param>
    /// <param name="arenaSetUnreadable">See <see cref="ArenaSetUnreadable" />.</param>
    private FatImageBackend(Fat12Image image, IReadOnlyList<string> arenaSetNotFound, bool arenaSetUnreadable)
    {
        _image = image;
        ArenaSetNotFound = arenaSetNotFound;
        ArenaSetUnreadable = arenaSetUnreadable;
        var entries = new List<ArchiveEntry>(image.Entries.Count);
        foreach (var file in image.Entries)
        {
            var extension = Path.GetExtension(file.Name);
            entries.Add(new ArchiveEntry(
                file.FullName,
                file.Directory,
                file.Name,
                string.IsNullOrEmpty(extension) ? string.Empty : extension.ToLowerInvariant(),
                file.Length,
                0,
                false,
                file));
        }

        _entries = entries.AsReadOnly();
    }

    public string FormatName => "FAT12 floppy image";

    public string PlatformLabel => "DOS";

    public int TotalFiles => _entries.Count;

    /// <summary>
    ///     When this image's root holds <c>ARENA.H1</c> or <c>ARENA.1</c> (it anchors the Arena v1.04 floppy set) but
    ///     the set did not open as the installer, and what no image beside it holds is established: those names (a
    ///     volume's, or <c>ARENA.TDS</c>), for the one sentence Explore shows. Empty otherwise.
    /// </summary>
    internal IReadOnlyList<string> ArenaSetNotFound { get; }

    /// <summary>
    ///     True when this image anchors the Arena v1.04 floppy set but the set did not open as the installer for any
    ///     reason other than what <see cref="ArenaSetNotFound" /> names (a set that does not parse, an image beside
    ///     it that could not be opened or read). <see cref="ArenaSetNotFound" /> is then empty.
    /// </summary>
    internal bool ArenaSetUnreadable { get; }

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
    ///     The entry's bytes, exactly its declared length, read to the end through an entry stream that is closed
    ///     before this returns. The interface offers no cancellation here, so none is observed.
    /// </summary>
    public byte[] Extract(ArchiveEntry entry)
    {
        return FloppyImage.ReadEntry(_image, RecordOf(entry), CancellationToken.None);
    }

    public void Dispose()
    {
        _image.Dispose();
    }

    /// <summary>
    ///     The probe step for a floppy image: null when the file is no FAT12 floppy
    ///     (<see cref="FloppyImage.TryOpen" />: not a <c>.ima</c> of a standard floppy length, or no FAT12 volume in
    ///     it), so the next step decides. Otherwise
    ///     Disk 1 of the Arena v1.04 set opens as the installer (the image is closed before the installer backend is
    ///     returned: that backend holds only arrays), and any other floppy as this backend, which owns the image.
    ///     Ownership on every path: the local <c>image</c> holds the image until the floppy backend's constructor has
    ///     returned, and is set to null there (the backend owns it from then on); the finally block disposes whatever
    ///     the local still holds: the image on the installer path and on any exception before the hand-over, nothing
    ///     on the floppy path and nothing when no image was opened.
    /// </summary>
    /// <param name="path">The file the probe chain was given.</param>
    /// <returns>The backend, or null.</returns>
    internal static IArchiveBackend? TryOpen(string path)
    {
        var image = FloppyImage.TryOpen(path, CancellationToken.None);
        try
        {
            if (image is null)
            {
                return null;
            }

            var release = ArenaFloppySet.TryRead(path, image, out var notFound, out var unreadable);
            if (release is not null)
            {
                return new ArenaInstallerBackend(release);
            }

            var floppy = new FatImageBackend(image, notFound, unreadable);
            image = null;
            return floppy;
        }
        finally
        {
            image?.Dispose();
        }
    }

    private static Fat12Entry RecordOf(ArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Record as Fat12Entry ??
               throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
    }
}
