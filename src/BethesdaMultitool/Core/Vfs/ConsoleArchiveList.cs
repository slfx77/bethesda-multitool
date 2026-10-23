using System.Text;

namespace BethesdaMultitool.Core.Vfs;

/// <summary>
///     The archive list an Xbox 360 Oblivion build names in its own <c>Oblivion.ini</c>, for a Data folder whose top
///     level holds no archive. The retail disc (2006-2-13) keeps all ten of its BSAs one folder below its two Data
///     folders (<c>data\Meshes\Oblivion - Meshes.bsa</c> through
///     <c>Data2\Voices Dialogue\Oblivion - Voices Dialogue.bsa</c>) and none at the root, in <c>data</c> or in
///     <c>Data2</c>, so every route that enumerates <c>*.bsa</c> one level deep found nothing. The ini's
///     <c>[Archive] sArchiveList</c> names six of them by absolute disc path (Read:
///     Oblivion.ini line 540, <c>D:\data\Meshes\Oblivion - Meshes.bsa, D:\data\Textures\Oblivion - Textures.bsa,
///     D:\data\Sounds\Oblivion - Sounds.bsa, D:\data2\Voices Dialogue\Oblivion - Voices Dialogue.bsa,
///     D:\data\Voices NonDialogue\Oblivion - Voices Nondialogue.bsa, D:\data\Misc\Oblivion - Misc.bsa</c>).
///     <para>
///         <c>D:\</c>, the Xbox 360 DVD drive, maps to the directory that holds the ini, and the rest of an entry
///         resolves segment by segment ignoring case, as the console's file system does (<c>D:\data2</c> names
///         <c>Data2</c>), to the spelling on disk. The list is kept as stored: <see cref="Entries" /> holds every
///         entry's text in order with the archive it resolved to and why it is not mounted (empty, not a <c>D:\</c>
///         path, naming no file, or naming an archive an earlier entry named); <see cref="Archives" /> holds the
///         mounted archives in list order, each once.
///     </para>
///     <para>
///         Inferred: the game mounts exactly what the list names (nothing else on the disc names an archive, the list
///         names one copy of each, and it leaves out the four Data2 archives that are byte-identical twins of data's;
///         the xex's own reader is not read). Assumed: the first <c>sArchiveList</c> of the first <c>[Archive]</c>
///         section counts (GetPrivateProfileString's rule; the retail ini holds one), and an earlier entry shadows a
///         later one, as alphabetical order does for a PC Data folder (<see cref="GameFileSystem.OpenDataFolder" />).
///         On the retail build that order changes no byte a reader sees: the six archives (118,641 entries, 111,947
///         distinct paths) overlap only in 6,694 voice paths (3,347 .lip and 3,347 .xma that Voices Dialogue and Voices
///         NonDialogue both carry), byte-identical on all 6,694, so it decides only which archive is named as the
///         source. Assumed: <c>bUseArchives</c> (line 539, 1 on the retail disc) is not read; the list is mounted
///         whatever it says.
///     </para>
///     <para>
///         <see cref="AlternateDataFolders" /> holds the folders the same ini pairs with the Data folder: its
///         <c>[General]</c> cache lists name files as <c>Data\x|Data2\x</c> (Read: lines 5-6,
///         <c>Data\Oblivion.esm|Data2\Oblivion.esm</c> and four archives the same way). Inferred: the game reads loose
///         files from <c>Data2</c> too, since <c>[General]</c> names two movies only <c>Data2\Video</c> holds
///         (lines 59 and 62, <c>CreditsMenu.bik</c> and <c>OblivionIntro.bik</c>; <c>data\Video</c> holds the six
///         others it names). Assumed: the Data folder's own loose files come first, as the pairs list it first. On
///         the retail build that order changes no byte: the 29 loose paths both folders hold (the master and 28 music
///         tracks) are byte-identical, and Data2 alone adds four movies (<c>Video\CreditsMenu.bik</c>,
///         <c>obatr.bik</c>, <c>OblivionIntro.bik</c>, <c>OblivionOutro.bik</c>).
///     </para>
/// </summary>
internal sealed class ConsoleArchiveList
{
    /// <summary>The ini the Xbox 360 build reads at the disc root.</summary>
    internal const string IniFileName = "Oblivion.ini";

    private const string ArchiveSection = "Archive";
    private const string ArchiveListKey = "sArchiveList";
    private const string GeneralSection = "General";
    private const string DiscDrive = @"D:\";

    private static readonly string[] CacheListKeys = ["sEssentialFileCacheList", "sUnessentialFileCacheList"];

    private ConsoleArchiveList(
        string iniPath,
        IReadOnlyList<ConsoleArchiveListEntry> entries,
        IReadOnlyList<string> alternateDataFolders,
        IReadOnlyList<string> alternateDiagnostics)
    {
        IniPath = iniPath;
        DiscRoot = Path.GetDirectoryName(iniPath)!;
        Entries = entries;
        Archives = entries.Where(static entry => entry.Problem is null).Select(static entry => entry.Path!).ToArray();
        AlternateDataFolders = alternateDataFolders;
        NamesDiscPaths = entries.Any(static entry => IsDiscPath(entry.Stored));
        Diagnostics = entries
            .Select(static (entry, index) => (Entry: entry, Number: index + 1))
            .Where(static pair => pair.Entry.Problem is not null)
            .Select(static pair =>
                $"sArchiveList entry {pair.Number} '{pair.Entry.Stored}' {pair.Entry.Problem}; skipped")
            .Concat(alternateDiagnostics)
            .ToArray();
    }

    /// <summary>The ini the list was read from.</summary>
    internal string IniPath { get; }

    /// <summary>The directory <c>D:\</c> maps to: the one that holds the ini.</summary>
    internal string DiscRoot { get; }

    /// <summary>Every stored entry, in list order.</summary>
    internal IReadOnlyList<ConsoleArchiveListEntry> Entries { get; }

    /// <summary>The archives to mount, in list order, each once (the entries with no problem).</summary>
    internal IReadOnlyList<string> Archives { get; }

    /// <summary>
    ///     The folders beside the Data folder whose loose files the build reads after the Data folder's own, as spelled
    ///     on disk, in the order the ini first pairs them (<c>Data2</c> on the retail disc); empty when the ini sits in
    ///     the Data folder itself or pairs nothing with it.
    /// </summary>
    internal IReadOnlyList<string> AlternateDataFolders { get; }

    /// <summary>
    ///     True when at least one stored entry is a <c>D:\</c> path, as an Xbox 360 list's are. A PC ini's relative
    ///     entries (<c>Data\Oblivion - Meshes.bsa</c>) name none, so a caller logs their skips quietly.
    /// </summary>
    internal bool NamesDiscPaths { get; }

    /// <summary>
    ///     One line per skipped entry, naming its position, its stored text and the reason, then one per alternate
    ///     folder the ini pairs with the Data folder that names no folder on disk.
    /// </summary>
    internal IReadOnlyList<string> Diagnostics { get; }

    /// <summary>
    ///     Reads the list for <paramref name="dataDirectory" />: the first <c>Oblivion.ini</c> (matched ignoring case)
    ///     in the directory itself or else in its parent, which is where the retail disc keeps it beside <c>data</c>
    ///     and <c>Data2</c>. Null when neither holds one, when it cannot be read, or when it has no
    ///     <c>sArchiveList</c>. Each call lists the two directories again; it runs only for a folder whose top level
    ///     mounted no archive.
    /// </summary>
    internal static ConsoleArchiveList? TryRead(string dataDirectory)
    {
        ArgumentNullException.ThrowIfNull(dataDirectory);
        var directory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        string?[] candidates = [directory, Path.GetDirectoryName(directory)];
        for (var index = 0; index < candidates.Length; index++)
        {
            var candidate = candidates[index];
            if (candidate is null || FindChild(candidate, IniFileName) is not { } ini || !File.Exists(ini))
            {
                continue;
            }

            string text;
            try
            {
                text = File.ReadAllText(ini, Encoding.Latin1);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return null;
            }

            if (ReadArchiveList(text) is not { } stored)
            {
                return null;
            }

            // The cache lists pair folders of the disc root, so they name alternates only for a Data folder beside
            // the ini, never for the disc root itself.
            IReadOnlyList<string> alternates = index == 1 ? ReadAlternates(text, Path.GetFileName(directory)) : [];
            return Resolve(ini, directory, stored, alternates);
        }

        return null;
    }

    /// <summary>
    ///     The stored entries of the first <c>sArchiveList</c> key (ignoring case) in the first <c>[Archive]</c>
    ///     section, split on commas and trimmed, or null when that section has no such key. Blank lines and lines
    ///     opening with <c>;</c> or <c>#</c> are skipped.
    /// </summary>
    internal static IReadOnlyList<string>? ReadArchiveList(string iniText)
    {
        ArgumentNullException.ThrowIfNull(iniText);
        return ReadValue(iniText, ArchiveSection, ArchiveListKey) is { } value
            ? value.Split(',').Select(static entry => entry.Trim()).ToArray()
            : null;
    }

    /// <summary>
    ///     The folders the first <c>[General]</c> section's <c>sEssentialFileCacheList</c> and
    ///     <c>sUnessentialFileCacheList</c> pair with <paramref name="folderName" />: for every comma-separated item
    ///     whose <c>|</c> alternatives include a path under that folder (ignoring case), the first folder of each other
    ///     alternative, in order of first appearance, each once. An alternative with no folder (a bare file name) or a
    ///     folder of <c>.</c> or <c>..</c> pairs nothing; a leading <c>D:\</c> is dropped first.
    /// </summary>
    internal static IReadOnlyList<string> ReadAlternates(string iniText, string folderName)
    {
        ArgumentNullException.ThrowIfNull(iniText);
        ArgumentNullException.ThrowIfNull(folderName);
        var alternates = new List<string>();
        foreach (var key in CacheListKeys)
        {
            foreach (var item in (ReadValue(iniText, GeneralSection, key) ?? string.Empty).Split(','))
            {
                AddPairedFolders(alternates, item, folderName);
            }
        }

        return alternates;
    }

    /// <summary>
    ///     Adds to <paramref name="alternates" /> the folders of one cache-list item's <c>|</c> alternatives other than
    ///     <paramref name="folderName" />, when at least two alternatives name a folder and one of them is it.
    /// </summary>
    private static void AddPairedFolders(List<string> alternates, string item, string folderName)
    {
        var folders = item.Split('|').Select(FirstFolder).OfType<string>().ToArray();
        if (folders.Length < 2 || !folders.Contains(folderName, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        foreach (var folder in folders)
        {
            if (!folder.Equals(folderName, StringComparison.OrdinalIgnoreCase) &&
                !alternates.Contains(folder, StringComparer.OrdinalIgnoreCase))
            {
                alternates.Add(folder);
            }
        }
    }

    private static string? FirstFolder(string alternative)
    {
        var path = alternative.Trim().Replace('/', '\\');
        if (IsDiscPath(path))
        {
            path = path[DiscDrive.Length..];
        }

        var separator = path.IndexOf('\\');
        var folder = separator > 0 ? path[..separator].Trim() : null;
        return folder is null or "" or "." or ".." ? null : folder;
    }

    private static bool IsDiscPath(string stored)
    {
        return stored.Replace('/', '\\').StartsWith(DiscDrive, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The value of the first <paramref name="key" /> (ignoring case) in the first <paramref name="section" />
    ///     (ignoring case), or null when that section has no such key.
    /// </summary>
    private static string? ReadValue(string iniText, string section, string key)
    {
        var inSection = false;
        foreach (var rawLine in iniText.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] is ';' or '#')
            {
                continue;
            }

            if (line[0] == '[' && line[^1] == ']')
            {
                if (inSection)
                {
                    return null;
                }

                inSection = line[1..^1].Trim().Equals(section, StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (inSection && TryReadValue(line, key) is { } value)
            {
                return value;
            }
        }

        return null;
    }

    private static string? TryReadValue(string line, string key)
    {
        var equals = line.IndexOf('=');
        return equals > 0 && line[..equals].Trim().Equals(key, StringComparison.OrdinalIgnoreCase)
            ? line[(equals + 1)..]
            : null;
    }

    private static ConsoleArchiveList Resolve(
        string iniPath, string dataDirectory, IReadOnlyList<string> stored, IReadOnlyList<string> alternateNames)
    {
        var root = Path.GetDirectoryName(iniPath)!;
        var mounted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<ConsoleArchiveListEntry>(stored.Count);
        foreach (var text in stored)
        {
            entries.Add(ResolveEntry(root, text, mounted));
        }

        var folders = new List<string>();
        var diagnostics = new List<string>();
        var dataFolderName = Path.GetFileName(dataDirectory);
        foreach (var name in alternateNames)
        {
            if (FindChild(root, name) is not { } folder || !Directory.Exists(folder))
            {
                diagnostics.Add($"cache-list folder '{name}' paired with '{dataFolderName}' names no folder under " +
                                $"{root}; skipped");
                continue;
            }

            if (!string.Equals(folder, dataDirectory, StringComparison.OrdinalIgnoreCase) &&
                !folders.Contains(folder, StringComparer.OrdinalIgnoreCase))
            {
                folders.Add(folder);
            }
        }

        return new ConsoleArchiveList(iniPath, entries, folders, diagnostics);
    }

    private static ConsoleArchiveListEntry ResolveEntry(string root, string stored, HashSet<string> mounted)
    {
        if (stored.Length == 0)
        {
            return new ConsoleArchiveListEntry(stored, null, "is empty");
        }

        if (!IsDiscPath(stored))
        {
            return new ConsoleArchiveListEntry(stored, null, @"is not a D:\ path (the Xbox 360 disc drive)");
        }

        var normalized = stored.Replace('/', '\\');
        if (TryResolveOnDisk(root, normalized[DiscDrive.Length..]) is not { } path)
        {
            return new ConsoleArchiveListEntry(stored, null, "names no file under " + root);
        }

        return mounted.Add(path)
            ? new ConsoleArchiveListEntry(stored, path, null)
            : new ConsoleArchiveListEntry(stored, path, "names an archive an earlier entry named");
    }

    /// <summary>
    ///     The file a backslash path names under <paramref name="root" />, matched segment by segment ignoring case and
    ///     returned as spelled on disk; null when a segment is missing or is <c>.</c> or <c>..</c> (a disc path never
    ///     climbs out of the disc), or when the last one is not a file.
    /// </summary>
    private static string? TryResolveOnDisk(string root, string relative)
    {
        string? current = root;
        foreach (var segment in relative.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment is "." or "..")
            {
                return null;
            }

            current = FindChild(current, segment);
            if (current is null)
            {
                return null;
            }
        }

        return File.Exists(current) ? current : null;
    }

    /// <summary>
    ///     The entry of <paramref name="directory" /> named <paramref name="name" />: the exact spelling when one
    ///     exists, else the first in ordinal order that equals it ignoring case (a case-sensitive host can hold both
    ///     <c>Data2</c> and <c>data2</c>; the console cannot); null when none matches or the directory cannot be
    ///     listed.
    /// </summary>
    private static string? FindChild(string directory, string name)
    {
        string? folded = null;
        try
        {
            foreach (var candidate in Directory.EnumerateFileSystemEntries(directory))
            {
                var candidateName = Path.GetFileName(candidate);
                if (string.Equals(candidateName, name, StringComparison.Ordinal))
                {
                    return candidate;
                }

                if (string.Equals(candidateName, name, StringComparison.OrdinalIgnoreCase) &&
                    (folded is null || string.CompareOrdinal(candidateName, Path.GetFileName(folded)) < 0))
                {
                    folded = candidate;
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return folded;
    }
}

/// <summary>
///     One <c>sArchiveList</c> entry: its text as stored, the archive it resolved to on disk (null when it names none),
///     and why it is not mounted (null when it is).
/// </summary>
internal sealed record ConsoleArchiveListEntry(string Stored, string? Path, string? Problem);
