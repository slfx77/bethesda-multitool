using BethesdaMultitool.Core.Formats.Bsa.Index;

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
/// </remarks>
internal sealed class OblivionPspPackSource : IDisposable
{
    /// <summary>The pack's path in a UMD tree and in its image, as the install markers name it.</summary>
    public const string InstallPath = "PSP_GAME/USRDIR/GR.ARC";

    private readonly ArchiveHandle? _image;
    private readonly Lock _imageLock = new();
    private readonly Stream? _imageStream;
    private bool _disposed;

    private OblivionPspPackSource(OblivionPspArchive archive, string packPath, ArchiveHandle? image,
        Stream? imageStream)
    {
        Archive = archive;
        PackPath = packPath;
        _image = image;
        _imageStream = imageStream;
    }

    /// <summary>The parsed pack.</summary>
    public OblivionPspArchive Archive { get; }

    /// <summary>
    ///     The pack's path: its file's full path, or the image's full path followed by the pack's path inside the image
    ///     (<c>...\iND-TESTO310107.chd\PSP_GAME\USRDIR\GR.ARC</c>), the way a browsed archive entry is named, which names
    ///     no host file.
    /// </summary>
    public string PackPath { get; }

    /// <summary>Opens the pack's file and parses its tables.</summary>
    /// <param name="path">The pack's file.</param>
    /// <returns>The pack, which the caller disposes.</returns>
    /// <exception cref="InvalidDataException">The file is not a pack.</exception>
    public static OblivionPspPackSource OpenFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var full = Path.GetFullPath(path);
        return new OblivionPspPackSource(OblivionPspArchive.Parse(full), full, null, null);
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
                return new OblivionPspPackSource(OblivionPspArchive.Parse(stream, packPath), packPath, image, stream);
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
}
