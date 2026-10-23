using BethesdaMultitool.Core.Formats.Bsa.Models;

namespace BethesdaMultitool.Core.Formats.Bsa.Naming;

/// <summary>
///     The names <see cref="Tes3ArchiveNamer" /> derived for a nameless Morrowind Xbox archive, kept apart from the
///     parsed records, which stay as stored (no name, the hash). <see cref="Entries" /> runs in archive order; an entry
///     no candidate reached, or two different candidates reached (<see cref="Conflicts" />), has none and lists under
///     its stored identity (<see cref="BsaFileRecord.FullPath" />, <c>unknown_</c>, hash and payload extension).
/// </summary>
internal sealed class Tes3ArchiveNames
{
    internal Tes3ArchiveNames(IReadOnlyList<Tes3EntryName?> entries, IReadOnlyList<Tes3NameConflict> conflicts)
    {
        Entries = entries;
        Conflicts = conflicts;
        Named = entries.Count(static entry => entry is not null);
    }

    /// <summary>One name or null per entry, in archive order.</summary>
    internal IReadOnlyList<Tes3EntryName?> Entries { get; }

    /// <summary>The hashes two different candidates reached, each left unnamed, in archive order.</summary>
    internal IReadOnlyList<Tes3NameConflict> Conflicts { get; }

    /// <summary>How many entries have a name.</summary>
    internal int Named { get; }

    /// <summary>How many entries a candidate of <paramref name="tier" /> named.</summary>
    internal int NamedByTier(int tier)
    {
        return Entries.Count(entry => entry?.Origin.Tier == tier);
    }

    /// <summary>
    ///     The path entry <paramref name="index" /> lists under: its name, else the record's stored identity.
    /// </summary>
    internal string PathOf(int index, BsaFileRecord record)
    {
        return Entries[index]?.Path ?? record.FullPath;
    }

    /// <summary>
    ///     The result for an archive no name reaches: one that is not a file on disk, or one whose build could not be
    ///     read.
    /// </summary>
    internal static Tes3ArchiveNames None(int count)
    {
        return new Tes3ArchiveNames(new Tes3EntryName?[count], []);
    }
}

/// <summary>A derived name and where it came from.</summary>
internal sealed record Tes3EntryName(string Path, Tes3NameOrigin Origin);

/// <summary>
///     Where a name came from. <see cref="Tier" /> 1 is a path string the build's own data holds (the master's
///     subrecords, the archive's NIFs, the executables and the ini); 2 a string a rule derives from tier 1 or from the
///     executable's format strings; 3 a name a reference archive (a PC install) stores beside the same hash.
///     <see cref="Rule" /> names the rule, <see cref="Source" /> the file and position or the parent name.
/// </summary>
internal sealed record Tes3NameOrigin(int Tier, string Rule, string Source);

/// <summary>A hash two different candidates reached; the entry stays unnamed and both are kept.</summary>
internal sealed record Tes3NameConflict(ulong Hash, int EntryIndex, IReadOnlyList<Tes3EntryName> Candidates);

/// <summary>
///     A file of the build the namer reads path strings from, by its <see cref="Path" />: a master record by record, an
///     executable or the ini whole, when the namer gets to it.
/// </summary>
internal sealed record Tes3NamingSource(string FileName, Tes3NamingSourceKind Kind, string Path);

/// <summary>How the namer reads a <see cref="Tes3NamingSource" />.</summary>
internal enum Tes3NamingSourceKind
{
    /// <summary>A TES3 master: its subrecords, one at a time.</summary>
    Master,

    /// <summary>An executable: the whole file, each string cut after its last <c>%s</c>.</summary>
    Executable,

    /// <summary>The ini, read as an executable is.</summary>
    Settings
}

/// <summary>The stored names of a named archive (a PC install's), offered as tier-3 candidates.</summary>
internal sealed record Tes3ReferenceArchive(string Name, IReadOnlyList<string> Paths);
