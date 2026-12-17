using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Modeling.Scene;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One Oblivion PSP UMD, an extracted tree or the image itself, as the world adapter reads it: its one data pack,
///     <c>PSP_GAME\USRDIR\GR.ARC</c> (<see cref="OblivionPspArchive" />), whose zone entries are the worlds. The pack's
///     header, record table and name table are read once; entries are read one at a time, through
///     <see cref="OblivionPspPackSource" />: in a tree each by its own short-lived file handle, in an image through the
///     image's window over the pack's sectors, so an image reads the bytes the tree extracted from it holds.
/// </summary>
/// <remarks>
///     <para>
///         In a tree the pack is looked for, matching names without regard to case, at <c>PSP_GAME\USRDIR\GR.ARC</c> under
///         the install root the classic locator detects (the tree's root, which holds <c>PSP_GAME\PARAM.SFO</c>), then at
///         <c>USRDIR\GR.ARC</c> and <c>GR.ARC</c>, so a caller may also hand it the <c>PSP_GAME</c> or <c>USRDIR</c>
///         directory. An image (<c>.iso</c>, or the <c>.chd</c> the corpus stores; the root the disc probe names for a
///         UMD image that is the install) holds it at <c>PSP_GAME/USRDIR/GR.ARC</c>, the path its install markers name.
///         Since psp-zone-export the root may also be the pack's own file (<c>GR.ARC</c>, recognized by
///         <see cref="OblivionPspArchive.TryProbe" />, its content, never its name), which the scene reader's zone source
///         opens; its <see cref="PackPath" /> is then that file's full path, as in the tree, so a zone's document names its
///         source alike. Explore and <c>render classic-world</c> open only detected install roots, a tree or an image.
///     </para>
///     <para>
///         An install over an image holds the image open until it is disposed; one over a tree or a pack file holds
///         nothing open.
///     </para>
/// </remarks>
internal sealed class OblivionPspWorldInstall : IDisposable
{
    /// <summary>The pack's file name.</summary>
    public const string PackFileName = "GR.ARC";

    /// <summary>The extension of the June 2006 build's loose texture dictionaries (<c>1_1_Prison.txd</c>).</summary>
    public const string DictionaryExtension = ".txd";

    private static readonly string[][] PackLocations =
    [
        ["PSP_GAME", "USRDIR", PackFileName],
        ["USRDIR", PackFileName],
        [PackFileName]
    ];

    private readonly OblivionPspPackSource _pack;

    private OblivionPspWorldInstall(string root, OblivionPspPackSource pack)
    {
        Root = root;
        _pack = pack;
    }

    /// <summary>The install root: the tree's directory or the image's file.</summary>
    public string Root { get; }

    /// <summary>
    ///     The pack's path: its file's full path in a tree; in an image, the image's full path followed by the pack's path
    ///     inside it (<see cref="OblivionPspPackSource.PackPath" />). The documents name their source by it.
    /// </summary>
    public string PackPath => _pack.PackPath;

    /// <summary>The file on disk that holds the pack: <c>GR.ARC</c> itself, or the UMD image it lies in.</summary>
    public string HostFilePath => _pack.HostFilePath;

    /// <summary>The parsed pack.</summary>
    public OblivionPspArchive Archive => _pack.Archive;

    /// <summary>
    ///     The build's label: the install's own name, the tree's directory name (the corpus names it by its date and
    ///     platform) or the image's file name.
    /// </summary>
    public string BuildLabel => Path.GetFileName(Path.TrimEndingDirectorySeparator(Root)) is { Length: > 0 } name
        ? name
        : Root;

    /// <summary>Finds the pack under a tree's install root (see the type remarks).</summary>
    /// <param name="root">The install root.</param>
    /// <returns>The pack's full path, or null.</returns>
    public static string? FindPack(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        foreach (var location in PackLocations)
        {
            var directory = root;
            string? found = null;
            for (var depth = 0; depth < location.Length; depth++)
            {
                var last = depth == location.Length - 1;
                found = Child(directory, location[depth], last);
                if (found is null)
                {
                    break;
                }

                directory = found;
            }

            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>Opens the install: finds and parses the pack, in a tree, as the pack's own file or inside an image.</summary>
    /// <param name="root">The install root: a tree's directory, a <c>GR.ARC</c> pack file or a disc image.</param>
    /// <returns>The install, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The root is neither a directory nor a file.</exception>
    /// <exception cref="FileNotFoundException">The root holds no pack.</exception>
    /// <exception cref="InvalidDataException">
    ///     The root is a file that is neither a pack nor a disc image the scene reader opens, or the pack does not parse.
    /// </exception>
    public static OblivionPspWorldInstall Open(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (Directory.Exists(root))
        {
            var pack = FindPack(root) ?? throw new FileNotFoundException(
                "The Oblivion PSP install holds no " + Path.Combine("PSP_GAME", "USRDIR", PackFileName) + ": " + root);
            return new OblivionPspWorldInstall(root, OblivionPspPackSource.OpenFile(pack));
        }

        if (!File.Exists(root))
        {
            throw new DirectoryNotFoundException("The Oblivion PSP install root does not exist: " + root);
        }

        if (OblivionPspArchive.TryProbe(root))
        {
            return new OblivionPspWorldInstall(Path.GetFullPath(root), OblivionPspPackSource.OpenFile(root));
        }

        if (!SceneDiscImage.IsDiscImage(root))
        {
            throw new InvalidDataException("The Oblivion PSP install " + root + " is neither a directory nor " +
                                           SceneDiscImage.Kinds + " nor a " + PackFileName + " pack.");
        }

        var image = OblivionPspPackSource.TryOpenInImage(ArchiveReader.Opener, root) ?? throw new FileNotFoundException(
            "The Oblivion PSP disc image holds no " + OblivionPspPackSource.InstallPath + ": " + root);
        return new OblivionPspWorldInstall(root, image);
    }

    /// <summary>
    ///     Opens the install when the root holds a pack, else answers null: a directory whose <see cref="FindPack" /> finds
    ///     a file <see cref="OblivionPspArchive.TryProbe" /> accepts, a file that probe accepts, or a disc image holding
    ///     <see cref="OblivionPspPackSource.InstallPath" /> that parses. An image that does not mount, or whose pack does
    ///     not parse, answers null too (review R-22): the scene shell's other containers then report it as before.
    /// </summary>
    /// <param name="root">The candidate root.</param>
    /// <returns>The install, which the caller disposes, or null.</returns>
    /// <exception cref="InvalidDataException">A tree's or a file's pack passed the probe and then does not parse.</exception>
    public static OblivionPspWorldInstall? TryOpen(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (Directory.Exists(root))
        {
            var pack = FindPack(root);
            return pack is not null && OblivionPspArchive.TryProbe(pack)
                ? new OblivionPspWorldInstall(root, OblivionPspPackSource.OpenFile(pack))
                : null;
        }

        if (!File.Exists(root))
        {
            return null;
        }

        if (OblivionPspArchive.TryProbe(root))
        {
            return new OblivionPspWorldInstall(Path.GetFullPath(root), OblivionPspPackSource.OpenFile(root));
        }

        if (!SceneDiscImage.IsDiscImage(root))
        {
            return null;
        }

        try
        {
            return OblivionPspPackSource.TryOpenInImage(ArchiveReader.Opener, root) is { } image
                ? new OblivionPspWorldInstall(root, image)
                : null;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or NotSupportedException or
                                          UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Reads an entry's bytes.</summary>
    /// <param name="entry">An entry of <see cref="Archive" />.</param>
    /// <returns>The bytes.</returns>
    public byte[] Read(OblivionPspArchiveEntry entry)
    {
        return ReadHead(entry, entry.Size);
    }

    /// <summary>Reads at most the first <paramref name="count" /> bytes of an entry.</summary>
    /// <param name="entry">An entry of <see cref="Archive" />.</param>
    /// <param name="count">The most bytes to read.</param>
    /// <returns>The bytes.</returns>
    public byte[] ReadHead(OblivionPspArchiveEntry entry, long count)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var length = (int)Math.Min(Math.Min(count, entry.Size), Array.MaxLength);
        var bytes = new byte[length];
        _pack.ReadAt(entry.Offset, bytes);
        return bytes;
    }

    /// <summary>Fills a buffer with an entry's bytes from <paramref name="offset" /> on.</summary>
    /// <param name="entry">An entry of <see cref="Archive" />.</param>
    /// <param name="offset">Where in the entry the bytes begin.</param>
    /// <param name="destination">The buffer, which must not reach past the entry.</param>
    public void ReadAt(OblivionPspArchiveEntry entry, long offset, Span<byte> destination)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(offset, entry.Size - destination.Length);
        _pack.ReadAt(entry.Offset + offset, destination);
    }

    /// <summary>The loose texture dictionary entry named for a zone entry (<c>NAME.txd</c>), or null.</summary>
    /// <param name="entryName">The zone entry's name.</param>
    /// <returns>The entry, or null.</returns>
    public OblivionPspArchiveEntry? LooseDictionary(string entryName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);
        return Archive.Find(entryName + DictionaryExtension);
    }

    /// <summary>Closes the image when the install is one; a tree's install holds nothing open.</summary>
    public void Dispose()
    {
        _pack.Dispose();
    }

    /// <summary>A child of a directory by name, ignoring case: a file when <paramref name="file" />, else a directory.</summary>
    private static string? Child(string directory, string name, bool file)
    {
        if (!Directory.Exists(directory))
        {
            return null;
        }

        var exact = Path.Combine(directory, name);
        if (file ? File.Exists(exact) : Directory.Exists(exact))
        {
            return exact;
        }

        var candidates = file ? Directory.EnumerateFiles(directory) : Directory.EnumerateDirectories(directory);
        return candidates.Order(StringComparer.Ordinal).FirstOrDefault(candidate =>
            string.Equals(Path.GetFileName(candidate), name, StringComparison.OrdinalIgnoreCase));
    }
}
