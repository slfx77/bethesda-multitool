using System.Globalization;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>What became of one string database member of a pack.</summary>
internal enum OblivionPspStringMemberState
{
    /// <summary>The member read: its keys are the records.</summary>
    Read,

    /// <summary>Byte for byte the member read.</summary>
    IdenticalToRead,

    /// <summary>Parsed and compared with the member read; it differs, and is not turned into records.</summary>
    Differs,

    /// <summary>Refused by the reader, or not compared beyond <see cref="OblivionPspStringDatabases.MaximumMembersCompared" />.</summary>
    Refused,

    /// <summary>A <c>String.db</c> in a pack that holds <c>.sdb</c> databases: the later form is read.</summary>
    NotRead
}

/// <summary>One string database member of a pack and what became of it.</summary>
/// <param name="Entry">The pack entry.</param>
/// <param name="State">What became of it.</param>
/// <param name="Status">The sentence that says so (numbers in the invariant culture, no group separator).</param>
/// <param name="Database">The parsed database: non-null for the member read only.</param>
internal sealed record OblivionPspStringMember(
    OblivionPspArchiveEntry Entry,
    OblivionPspStringMemberState State,
    string Status,
    OblivionPspStringDatabase? Database);

/// <summary>
///     The string databases of one Oblivion PSP pack: which member is read, what the others are, and the names of the
///     read member's keys (<see cref="OblivionPspStringNames" />).
/// </summary>
/// <remarks>
///     <para>
///         The members are the entries named <c>*.sdb</c> (the five later builds, six languages) and <c>String.db</c> (the
///         June 2006 build). When any <c>.sdb</c> exists, the member read is <see cref="PreferredMember" /> when present
///         and it parses, else the first <c>.sdb</c> in table order that parses; every other <c>.sdb</c>, up to
///         <see cref="MaximumMembersCompared" /> in all, is read, parsed, compared with the member read and dropped; a
///         <c>String.db</c> beside them is not read. Else a <c>String.db</c> is read alone. Measured: within each later
///         build the six <c>.sdb</c> files are byte-identical; which file the game opens is not read.
///     </para>
///     <para>
///         A refused member never stops the pack: its refusal is its status. An IO error propagates,
///         and so does an image's refusal to hand over its boot file.
///     </para>
/// </remarks>
internal sealed class OblivionPspStringDatabases
{
    /// <summary>The member read when it is present and parses.</summary>
    public const string PreferredMember = "English__United_States_.sdb";

    /// <summary>The most members read and compared; a later one is not compared.</summary>
    public const int MaximumMembersCompared = 64;

    private OblivionPspStringDatabases(IReadOnlyList<OblivionPspStringMember> members, OblivionPspStringDatabase? read,
        OblivionPspStringNames? names)
    {
        Members = members;
        Read = read;
        Names = names;
    }

    /// <summary>Every string database member, in table order.</summary>
    public IReadOnlyList<OblivionPspStringMember> Members { get; }

    /// <summary>The database read, or null when the pack holds none that parses.</summary>
    public OblivionPspStringDatabase? Read { get; }

    /// <summary>The names of the read database's keys; null when <see cref="Read" /> is null.</summary>
    public OblivionPspStringNames? Names { get; }

    /// <summary>Whether a pack entry is a string database: a <c>.sdb</c> or <c>String.db</c>, ignoring case.</summary>
    /// <param name="entryName">The entry's name.</param>
    /// <returns>True for a string database member.</returns>
    public static bool IsStringMemberName(string entryName)
    {
        return OblivionPspKeyHash.RuleFor(entryName) is not null;
    }

    /// <summary>Loads the pack's string databases and the names of the read one's keys, through the process's cache.</summary>
    /// <param name="pack">The pack.</param>
    /// <param name="cancellationToken">Checked before every member and every chunk of the name search.</param>
    /// <returns>The databases.</returns>
    public static OblivionPspStringDatabases Load(OblivionPspPackSource pack, CancellationToken cancellationToken)
    {
        return Load(pack, OblivionPspStringNameCache.Shared, OblivionPspStringDatabase.MaximumMemberBytes,
            cancellationToken);
    }

    /// <summary><see cref="Load(OblivionPspPackSource, CancellationToken)" /> with its cache and size bound given.</summary>
    /// <param name="pack">The pack.</param>
    /// <param name="cache">The name cache.</param>
    /// <param name="maximumMemberBytes">The size bound, checked on each entry's size before its read.</param>
    /// <param name="cancellationToken">Checked before every member and every chunk of the name search.</param>
    /// <returns>The databases.</returns>
    internal static OblivionPspStringDatabases Load(OblivionPspPackSource pack, OblivionPspStringNameCache cache,
        long maximumMemberBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pack);
        ArgumentNullException.ThrowIfNull(cache);
        var stringEntries = pack.Archive.Entries.Where(static entry => IsStringMemberName(entry.Name)).ToList();
        var later = stringEntries
            .Where(static entry => OblivionPspKeyHash.RuleFor(entry.Name) == OblivionPspKeyRule.AddFold31).ToList();
        var results = new Dictionary<int, OblivionPspStringMember>();
        var group = later.Count > 0 ? later : stringEntries;
        if (later.Count > 0)
        {
            foreach (var entry in stringEntries)
            {
                if (OblivionPspKeyHash.RuleFor(entry.Name) == OblivionPspKeyRule.AddFold31)
                {
                    continue;
                }

                results[entry.Index] = new OblivionPspStringMember(entry, OblivionPspStringMemberState.NotRead,
                    "not read: this pack holds .sdb databases", null);
            }
        }

        var preferred = later.Count > 0
            ? group.FirstOrDefault(static entry =>
                string.Equals(entry.Name, PreferredMember, StringComparison.OrdinalIgnoreCase))
            : null;
        var order = new List<OblivionPspArchiveEntry>(group.Count);
        if (preferred is not null)
        {
            order.Add(preferred);
        }

        order.AddRange(group.Where(entry => !ReferenceEquals(entry, preferred)));

        (OblivionPspArchiveEntry Entry, byte[] Bytes, OblivionPspStringDatabase Database)? chosen = null;
        for (var i = 0; i < order.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = order[i];
            if (i >= MaximumMembersCompared)
            {
                results[entry.Index] = new OblivionPspStringMember(entry, OblivionPspStringMemberState.Refused,
                    "not compared: the pack holds more than 64 string databases", null);
                continue;
            }

            byte[] bytes;
            OblivionPspStringDatabase database;
            try
            {
                bytes = ReadMember(pack, entry, maximumMemberBytes);
                database = OblivionPspStringDatabase.Parse(bytes, entry.Name);
            }
            catch (InvalidDataException refusal)
            {
                results[entry.Index] = new OblivionPspStringMember(entry, OblivionPspStringMemberState.Refused,
                    "refused: " + ReasonOf(entry.Name, refusal.Message), null);
                continue;
            }

            if (chosen is not { } read)
            {
                chosen = (entry, bytes, database);
                continue;
            }

            results[entry.Index] = bytes.AsSpan().SequenceEqual(read.Bytes.AsSpan())
                ? new OblivionPspStringMember(entry, OblivionPspStringMemberState.IdenticalToRead,
                    "identical to " + read.Entry.Name, null)
                : new OblivionPspStringMember(entry, OblivionPspStringMemberState.Differs,
                    Difference(read.Entry.Name, read.Database, database), null);
        }

        OblivionPspStringNames? names = null;
        OblivionPspStringDatabase? readDatabase = null;
        if (chosen is { } member)
        {
            readDatabase = member.Database;
            names = SearchNames(pack, cache, member.Bytes, member.Database, cancellationToken);
            results[member.Entry.Index] = new OblivionPspStringMember(member.Entry, OblivionPspStringMemberState.Read,
                ReadStatus(member.Database, names), member.Database);
        }

        var members = stringEntries.Select(entry => results[entry.Index]).ToArray();
        return new OblivionPspStringDatabases(members, readDatabase, names);
    }

    /// <summary>
    ///     Where the names come from, as the read member's status and <c>classic text</c>'s header say it:
    ///     <c>names from the pack and EBOOT.BIN</c>, or <c>names from the pack only: </c> and the reason; for a search
    ///     that read nothing (an empty key set, <see cref="OblivionPspStringNames.PackBytes" /> 0), that nothing was
    ///     searched, since its <see cref="OblivionPspStringNames.BootState" /> says nothing about the input.
    /// </summary>
    /// <param name="names">The names.</param>
    /// <returns>The words.</returns>
    public static string ScopeOf(OblivionPspStringNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.PackBytes == 0)
        {
            return "no key to name: neither the pack nor a boot file was searched";
        }

        return names.BootState switch
        {
            OblivionPspBootFileState.Read => "names from the pack and " + names.BootName,
            OblivionPspBootFileState.NoInstall => "names from the pack only: this input has no boot file",
            OblivionPspBootFileState.Absent =>
                "names from the pack only: the install holds no PSP_GAME/SYSDIR/EBOOT.BIN or BOOT.BIN",
            _ => string.Create(CultureInfo.InvariantCulture,
                $"names from the pack only: the boot file is {names.BootBytes} bytes and the reader stops at 16 MiB")
        };
    }

    private static OblivionPspStringNames SearchNames(OblivionPspPackSource pack, OblivionPspStringNameCache cache,
        byte[] memberBytes, OblivionPspStringDatabase database, CancellationToken cancellationToken)
    {
        var keys = database.Entries.Select(static entry => entry.Key).ToArray();
        if (keys.Length == 0)
        {
            return OblivionPspStringNames.Scan(pack, database.Rule, keys, cancellationToken);
        }

        var boot = pack.ReadBootFile();
        cancellationToken.ThrowIfCancellationRequested();
        var host = new FileInfo(pack.HostFilePath);
        var key = new OblivionPspStringNameCache.Key(
            pack.HostFilePath,
            host.Length,
            host.LastWriteTimeUtc,
            pack.PackPath,
            pack.Archive.DirectorySha256,
            Convert.ToHexStringLower(SHA256.HashData(memberBytes)),
            database.Rule,
            boot.State,
            boot.Name,
            boot.Bytes is null ? string.Empty : Convert.ToHexStringLower(SHA256.HashData(boot.Bytes)));
        return cache.GetOrScan(key,
            () => OblivionPspStringNames.Scan(pack, boot, database.Rule, keys, cancellationToken));
    }

    private static byte[] ReadMember(OblivionPspPackSource pack, OblivionPspArchiveEntry entry, long maximumMemberBytes)
    {
        if (entry.Size > maximumMemberBytes)
        {
            throw OblivionPspStringDatabase.SizeRefusal(entry.Name, entry.Size);
        }

        var bytes = new byte[entry.Size];
        pack.ReadAt(entry.Offset, bytes);
        return bytes;
    }

    private static string ReasonOf(string name, string message)
    {
        var prefix = OblivionPspStringDatabase.RefusalPrefix(name);
        return message.StartsWith(prefix, StringComparison.Ordinal) ? message[prefix.Length..] : message;
    }

    private static string ReadStatus(OblivionPspStringDatabase database, OblivionPspStringNames names)
    {
        var order = database.KeyOrder == OblivionPspKeyOrder.Ascending
            ? "ascending"
            : string.Create(CultureInfo.InvariantCulture, $"stored order, {database.KeyDescents} descents");
        var above = database.Rule == OblivionPspKeyRule.AddFold31 && database.KeysAboveMask > 0
            ? string.Create(CultureInfo.InvariantCulture,
                $", {database.KeysAboveMask} keys above 0x7FFFFFFF (no name possible)")
            : string.Empty;
        var scope = ScopeOf(names);
        return string.Create(CultureInfo.InvariantCulture,
            $"read: {database.Entries.Count} keys ({order}){above}, {database.HeapStrings} heap strings, {names.NamedKeys} named ({scope}); the OPST records");
    }

    private static string Difference(string readName, OblivionPspStringDatabase read, OblivionPspStringDatabase other)
    {
        var common = 0;
        var changed = 0;
        foreach (var entry in other.Entries)
        {
            if (read.Find(entry.Key) is not { } mine)
            {
                continue;
            }

            common++;
            if (!string.Equals(mine.Text, entry.Text, StringComparison.Ordinal))
            {
                changed++;
            }
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"differs from {readName}: {other.Entries.Count} keys ({common} in common, {changed} common keys with another text); not shown as records");
    }
}
