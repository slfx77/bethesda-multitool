using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     One Oblivion PSP install's <c>GR.ARC</c> pack (<see cref="OblivionPspArchive" />) and where its bytes are read: the
///     pack's file in an extracted UMD tree, or the pack's file inside a UMD image (a <c>.iso</c>, or the <c>.chd</c> the
///     corpus stores) read where it lies, through the image's window over the file's sectors
///     (<c>DiscImageBackend.OpenRead</c>). Both read the same bytes (an ISO 9660 file is one extent of whole sectors), so
///     an image yields the records and the worlds of the tree extracted from it, and nothing is extracted: a retail pack
///     reaches 216,336,504 bytes, and its readers need its tables, then a few bytes of each entry or one entry at a time.
/// </summary>
/// <remarks>
///     <para>
///         A file is read through a short-lived handle per read, as the readers read it before images. An image is
///         mounted once (<see cref="ArchiveHandle" />) and held, with one stream over the pack whose reads are serialised,
///         until <see cref="Dispose" />. An image whose backend has no window (a raw-sector CD image, which a UMD never
///         is) hands the pack over whole, in memory, by the archive seam's default.
///     </para>
///     <para>
///         The pack itself is never mounted as an archive here: <c>OblivionPspArchiveBackend</c> maps a host file, and
///         the readers need only the tables and the entries they read.
///     </para>
///     <para>
///         An install opened by <see cref="OpenInstall" /> also serves its boot file (<see cref="ReadBootFile()" />) as
///         bytes, for the string databases' name search: nothing here decodes them, and the program is not read.
///     </para>
/// </remarks>
internal sealed class OblivionPspPackSource : IDisposable
{
    /// <summary>The pack's path in a UMD tree and in its image, as the install markers name it.</summary>
    public const string InstallPath = "PSP_GAME/USRDIR/GR.ARC";

    /// <summary>The boot file's path in a UMD tree and in its image; the 2007-1-11 build ships the second name.</summary>
    public const string BootPath = "PSP_GAME/SYSDIR/EBOOT.BIN";

    /// <summary>The boot file's path when there is no <see cref="BootPath" /> (the 2007-1-11 build).</summary>
    public const string AlternateBootPath = "PSP_GAME/SYSDIR/BOOT.BIN";

    /// <summary>The largest retail boot file is 4,672,212 bytes (2007-4-27); the reader stops at 16 MiB.</summary>
    public const int MaximumBootFileBytes = 16 * 1024 * 1024;

    private const string PackEnginePath = @"PSP_GAME\USRDIR\GR.ARC";
    private const string BootEnginePath = @"PSP_GAME\SYSDIR\EBOOT.BIN";
    private const string AlternateBootEnginePath = @"PSP_GAME\SYSDIR\BOOT.BIN";

    private readonly ArchiveHandle? _image;
    private readonly Lock _imageLock = new();
    private readonly Stream? _imageStream;
    private readonly string? _installRoot;
    private bool _disposed;

    private OblivionPspPackSource(OblivionPspArchive archive, string packPath, ArchiveHandle? image,
        Stream? imageStream, string hostFilePath, string? installRoot)
    {
        Archive = archive;
        PackPath = packPath;
        _image = image;
        _imageStream = imageStream;
        HostFilePath = hostFilePath;
        _installRoot = installRoot;
    }

    /// <summary>The parsed pack.</summary>
    public OblivionPspArchive Archive { get; }

    /// <summary>
    ///     The pack's path: its file's full path, or the image's full path followed by the pack's path inside the image
    ///     (<c>...\iND-TESTO310107.chd\PSP_GAME\USRDIR\GR.ARC</c>), the way a browsed archive entry is named, which names
    ///     no host file.
    /// </summary>
    public string PackPath { get; }

    /// <summary>The host file the pack's bytes are read from: the pack's own file, or the image's file.</summary>
    public string HostFilePath { get; }

    /// <summary>The pack's length in bytes: its name table ends the pack.</summary>
    public long Length => Archive.NameTableOffset + Archive.NameTableSize;

    /// <summary>Opens the pack's file and parses its tables.</summary>
    /// <param name="path">The pack's file.</param>
    /// <returns>The pack, which the caller disposes.</returns>
    /// <exception cref="InvalidDataException">The file is not a pack.</exception>
    public static OblivionPspPackSource OpenFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var full = Path.GetFullPath(path);
        return new OblivionPspPackSource(OblivionPspArchive.Parse(full), full, null, null, full, null);
    }

    /// <summary>
    ///     Opens the pack inside a disc image: mounts the image, finds its file at <see cref="InstallPath" /> (matching
    ///     names without regard to case, either separator) and parses the pack's tables through the image.
    /// </summary>
    /// <param name="imagePath">The image (the caller has established that it is one).</param>
    /// <returns>The pack, which the caller disposes; or null, the image closed again, when it holds no such file.</returns>
    /// <exception cref="InvalidDataException">The pack's file is not a pack (or the image does not mount).</exception>
    public static OblivionPspPackSource? TryOpenInImage(IArchiveOpener archiveOpener, string imagePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(imagePath);
        ArgumentNullException.ThrowIfNull(archiveOpener);
        var full = Path.GetFullPath(imagePath);
        var image = archiveOpener.Open(full);
        Stream? stream = null;
        try
        {
            if (image.FindEntry(InstallPath) is { } entry)
            {
                stream = image.Backend.OpenRead(entry);
                var packPath = full + Path.DirectorySeparatorChar +
                               entry.FullPath.Replace('/', Path.DirectorySeparatorChar);
                return new OblivionPspPackSource(OblivionPspArchive.Parse(stream, packPath), packPath, image, stream,
                    full, null);
            }
        }
        catch
        {
            stream?.Dispose();
            image.Dispose();
            throw;
        }

        image.Dispose();
        return null;
    }

    /// <summary>
    ///     Opens the pack of an install, in the world install's order: a directory's <c>PSP_GAME\USRDIR\GR.ARC</c> (names
    ///     matched without regard to case, <see cref="HostPath" />), keeping the directory so that
    ///     <see cref="ReadBootFile()" /> reads the install's boot file; a file that is a pack itself, opened by
    ///     <see cref="OpenFile" /> and tried FIRST (the archive opener claims a pack file too, and no
    ///     <see cref="InstallPath" /> lies inside it), with no install around it; any other file as a disc image
    ///     (<see cref="TryOpenInImage" />).
    /// </summary>
    /// <param name="archiveOpener">The opener an image is mounted with.</param>
    /// <param name="installRoot">The install: a tree's directory, a <c>GR.ARC</c> file or a UMD image.</param>
    /// <returns>The pack, which the caller disposes; or null when the root does not exist or holds no pack.</returns>
    /// <exception cref="InvalidDataException">The pack's file is not a pack (or the image does not mount).</exception>
    public static OblivionPspPackSource? OpenInstall(IArchiveOpener archiveOpener, string installRoot)
    {
        ArgumentNullException.ThrowIfNull(archiveOpener);
        ArgumentException.ThrowIfNullOrWhiteSpace(installRoot);
        if (Directory.Exists(installRoot))
        {
            var pack = HostPath.TryResolveExisting(installRoot, PackEnginePath);
            if (pack is null || !File.Exists(pack))
            {
                return null;
            }

            var full = Path.GetFullPath(pack);
            return new OblivionPspPackSource(OblivionPspArchive.Parse(full), full, null, null, full,
                Path.GetFullPath(installRoot));
        }

        if (!File.Exists(installRoot))
        {
            return null;
        }

        return OblivionPspArchive.TryProbe(installRoot)
            ? OpenFile(installRoot)
            : TryOpenInImage(archiveOpener, installRoot);
    }

    /// <summary>
    ///     The install's boot file as bytes: <see cref="BootPath" />, else <see cref="AlternateBootPath" />, exact paths
    ///     (never a search by file name: every build also holds <c>PSP_GAME/SYSDIR/UPDATE/EBOOT.BIN</c>, the firmware
    ///     updater); or why it was not read: the pack was opened by itself (<see cref="OpenFile" />), the install holds
    ///     neither file, or the file is larger than <see cref="MaximumBootFileBytes" />. The bytes are data: nothing here
    ///     decodes them.
    /// </summary>
    /// <returns>The boot file.</returns>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="InvalidDataException">An image refuses its boot entry (its extent runs past the image).</exception>
    /// <exception cref="ObjectDisposedException">The source is disposed.</exception>
    public OblivionPspBootFile ReadBootFile()
    {
        return ReadBootFile(MaximumBootFileBytes);
    }

    /// <summary><see cref="ReadBootFile()" /> with the size bound given (tests).</summary>
    /// <param name="maximumBytes">The size bound.</param>
    /// <returns>The boot file.</returns>
    internal OblivionPspBootFile ReadBootFile(long maximumBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maximumBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumBytes, (long)int.MaxValue);
        if (_image is not null)
        {
            lock (_imageLock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                var entry = _image.FindEntry(BootPath) ?? _image.FindEntry(AlternateBootPath);
                if (entry is null)
                {
                    return new OblivionPspBootFile(OblivionPspBootFileState.Absent, null, 0, null);
                }

                if (entry.Size > maximumBytes)
                {
                    return new OblivionPspBootFile(OblivionPspBootFileState.TooLarge, entry.Name, entry.Size, null);
                }

                var bytes = _image.ExtractBounded(entry, maximumBytes);
                return new OblivionPspBootFile(OblivionPspBootFileState.Read, entry.Name, bytes.LongLength, bytes);
            }
        }

        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_installRoot is null)
        {
            return new OblivionPspBootFile(OblivionPspBootFileState.NoInstall, null, 0, null);
        }

        var path = ExistingFile(_installRoot, BootEnginePath) ?? ExistingFile(_installRoot, AlternateBootEnginePath);
        if (path is null)
        {
            return new OblivionPspBootFile(OblivionPspBootFileState.Absent, null, 0, null);
        }

        var name = Path.GetFileName(path);
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length > maximumBytes)
        {
            return new OblivionPspBootFile(OblivionPspBootFileState.TooLarge, name, file.Length, null);
        }

        var content = new byte[file.Length];
        file.ReadExactly(content);
        return new OblivionPspBootFile(OblivionPspBootFileState.Read, name, content.LongLength, content);
    }

    /// <summary>
    ///     Reads exactly <paramref name="destination" />'s length of the pack's bytes from <paramref name="offset" />.
    /// </summary>
    /// <param name="offset">The pack offset of the first byte.</param>
    /// <param name="destination">Where the bytes go.</param>
    /// <exception cref="EndOfStreamException">The range runs past the pack's end.</exception>
    /// <exception cref="ObjectDisposedException">The source is disposed.</exception>
    public void ReadAt(long offset, Span<byte> destination)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (_imageStream is null)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            using var file = new FileStream(PackPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            file.Position = offset;
            file.ReadExactly(destination);
            return;
        }

        lock (_imageLock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _imageStream.Position = offset;
            _imageStream.ReadExactly(destination);
        }
    }

    /// <summary>Closes the image, when the pack is read inside one; a pack's file holds no handle between reads.</summary>
    public void Dispose()
    {
        lock (_imageLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _imageStream?.Dispose();
            _image?.Dispose();
        }
    }

    /// <summary>The host path of the FILE an engine path names under <paramref name="root" />, or null.</summary>
    private static string? ExistingFile(string root, string enginePath)
    {
        return HostPath.TryResolveExisting(root, enginePath) is { } path && File.Exists(path) ? path : null;
    }
}
