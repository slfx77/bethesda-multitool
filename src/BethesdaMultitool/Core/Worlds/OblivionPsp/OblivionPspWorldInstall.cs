using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One extracted Oblivion PSP UMD tree as the world adapter reads it: its one data pack, <c>PSP_GAME\USRDIR\GR.ARC</c>
///     (<see cref="OblivionPspArchive" />), whose zone entries are the worlds. The pack's header, record table and name
///     table are read once; entries are read one at a time, each by its own short-lived file handle.
/// </summary>
/// <remarks>
///     The pack is looked for, matching names without regard to case, at <c>PSP_GAME\USRDIR\GR.ARC</c> under the install
///     root the classic locator detects (the tree's root, which holds <c>PSP_GAME\PARAM.SFO</c>), then at <c>USRDIR\GR.ARC</c>
///     and <c>GR.ARC</c>, so a caller may also hand it the <c>PSP_GAME</c> or <c>USRDIR</c> directory.
/// </remarks>
internal sealed class OblivionPspWorldInstall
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

    private OblivionPspWorldInstall(string root, string packPath, OblivionPspArchive archive)
    {
        Root = root;
        PackPath = packPath;
        Archive = archive;
    }

    /// <summary>The install root.</summary>
    public string Root { get; }

    /// <summary>The pack's full path.</summary>
    public string PackPath { get; }

    /// <summary>The parsed pack.</summary>
    public OblivionPspArchive Archive { get; }

    /// <summary>The build's label: the install directory's name (the corpus names it by its date and platform).</summary>
    public string BuildLabel => Path.GetFileName(Path.TrimEndingDirectorySeparator(Root)) is { Length: > 0 } name
        ? name
        : Root;

    /// <summary>Finds the pack under an install root (see the type remarks).</summary>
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

    /// <summary>Opens the install: finds and parses the pack.</summary>
    /// <param name="root">The install root.</param>
    /// <returns>The install.</returns>
    /// <exception cref="DirectoryNotFoundException">The root does not exist.</exception>
    /// <exception cref="FileNotFoundException">The root holds no pack.</exception>
    /// <exception cref="InvalidDataException">The pack does not parse.</exception>
    public static OblivionPspWorldInstall Open(string root)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException("The Oblivion PSP install root does not exist: " + root);
        }

        var pack = FindPack(root) ?? throw new FileNotFoundException(
            "The Oblivion PSP install holds no " + Path.Combine("PSP_GAME", "USRDIR", PackFileName) + ": " + root);
        return new OblivionPspWorldInstall(root, pack, OblivionPspArchive.Parse(pack));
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
        using var stream = new FileStream(PackPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        stream.Position = entry.Offset;
        stream.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>The loose texture dictionary entry named for a zone entry (<c>NAME.txd</c>), or null.</summary>
    /// <param name="entryName">The zone entry's name.</param>
    /// <returns>The entry, or null.</returns>
    public OblivionPspArchiveEntry? LooseDictionary(string entryName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryName);
        return Archive.Find(entryName + DictionaryExtension);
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
