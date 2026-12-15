using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Microsoft.Win32.SafeHandles;

namespace BethesdaMultitool.Core.Formats.Archives;

/// <summary>
///     A Fallout: Brotherhood of Steel <c>.CLP</c> clump (<see cref="BosClumpFile" />) behind the backend seam, so
///     <c>archive list/extract/info</c>, the asset browser and <c>mesh info|convert --entry</c> reach its sections (BoS
///     level plan, slice S8). The container is the same on the PS2 and the Xbox discs.
///     <para>
///         <b>Gate:</b> <see cref="TryProbe" /> is <see cref="BosClumpFile.TryOpen" />: the <c>CLMP</c> magic, a zero
///         <c>+4</c>, and a hash table at one page unit (4,096 or 256 bytes) whose CRC-32 reproduces <c>+12</c>, then the
///         unbroken page chain. Only the header, the table and page 0 are read; a section is read when it is extracted.
///         ⚑ Measured 2026-10-12 (scripts/census_entry_names.py): 227 of 227 PS2 clumps and 230 of the 231 Xbox
///         <c>.clp</c> files open; the one refusal is the Xbox <c>movies.clp</c>, an empty file.
///     </para>
///     <para>
///         <b>Names:</b> a section is listed under the asset name its tag hashes from when
///         <see cref="BosKnownAssetNames" /> knows one (backslashes read as slashes and leading slashes dropped, since an
///         archive path is relative: <c>/final_assets/armor/nadiateslaarmorhelmet.vif</c> lists as
///         <c>final_assets/armor/nadiateslaarmorhelmet.vif</c>), else as <c>#</c> and the tag in eight upper-case hex
///         digits (<c>#2DB0C18B</c>). A tag that occurs more than once in one clump (18 PS2 and 17 Xbox pairs, each pair
///         byte-identical) keeps the bare name on its first section in file order, which is the one
///         <see cref="BosClumpFile.TryFind(uint, out BosClumpSection)" /> returns, and <c>~1</c> on the second (the
///         XnGine backend's duplicate rule). Retail: 913 PS2 and 802 Xbox sections carry a known name, the rest the
///         tag. ⚠ In a shell, quote a <c>#</c> name: PowerShell and POSIX shells start a comment at a word's leading
///         <c>#</c>.
///     </para>
///     <para>
///         Nothing is compressed. Immutable after open; every extraction is a positioned
///         <see cref="RandomAccess" /> read on one shared handle, so members are safe for unsynchronised concurrent
///         use. A head is the same read cut short (<see cref="ReadPrefix" />): the asset tree's content sniff tests the
///         first 16,384 bytes of every section for a sound or a movie, and reads no more of it.
///     </para>
/// </summary>
internal sealed class BosClumpBackend : IPrefixArchiveBackend
{
    /// <summary>The prefix of a section listed by its tag.</summary>
    public const string TagPrefix = "#";

    /// <summary>The separator between a repeated name and its occurrence ordinal: <c>#E9075A76~1</c>.</summary>
    public const char DuplicateSeparator = '~';

    private readonly SafeFileHandle _handle;
    private readonly List<ArchiveEntry> _entries;

    private BosClumpBackend(SafeFileHandle handle, BosClumpFile clump)
    {
        _handle = handle;
        Clump = clump;
        _entries = BuildEntries(clump);
    }

    /// <summary>The parsed container.</summary>
    public BosClumpFile Clump { get; }

    /// <inheritdoc />
    public string FormatName => "CLP (Brotherhood of Steel clump)";

    /// <inheritdoc />
    public string PlatformLabel => "PS2 or Xbox";

    /// <inheritdoc />
    public int TotalFiles => _entries.Count;

    /// <summary>
    ///     The name of a section with <paramref name="tag" />: the known asset name (relative, forward-slashed) or
    ///     <c>#XXXXXXXX</c> (see the type remarks), before any duplicate suffix.
    /// </summary>
    public static string EntryName(uint tag)
    {
        if (BosKnownAssetNames.TryGetName(tag, out var known))
        {
            var relative = known.Replace('\\', '/').TrimStart('/');
            if (relative.Length > 0 && !relative.Split('/').Any(static part => part is "" or "." or ".."))
            {
                return relative;
            }
        }

        return TagName(tag);
    }

    /// <summary><c>#</c> and the tag in eight upper-case hex digits.</summary>
    public static string TagName(uint tag)
    {
        return TagPrefix + tag.ToString("X8", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     True when <paramref name="path" /> is a clump by content (see the type remarks). Never throws for an unreadable
    ///     or foreign file.
    /// </summary>
    public static bool TryProbe(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            if (!File.Exists(path))
            {
                return false;
            }

            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return BosClumpFile.TryOpen(stream, Path.GetFileName(path), out _, out _);
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Opens a clump <see cref="TryProbe" /> accepted.</summary>
    /// <exception cref="InvalidDataException">The file is not a clump.</exception>
    public static BosClumpBackend Open(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        BosClumpFile clump;
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            clump = BosClumpFile.Open(stream, Path.GetFileName(path));
        }

        var handle = File.OpenHandle(path);
        try
        {
            return new BosClumpBackend(handle, clump);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<ArchiveEntry> ListFiles()
    {
        return _entries;
    }

    /// <inheritdoc />
    public byte[] Extract(ArchiveEntry entry)
    {
        var section = SectionOf(entry);
        return ReadSection(section, section.Size);
    }

    /// <inheritdoc />
    public byte[] ReadPrefix(ArchiveEntry entry, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var section = SectionOf(entry);
        return ReadSection(section, Math.Min(count, section.Size));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _handle.Dispose();
    }

    private static BosClumpSection SectionOf(ArchiveEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Record is not BosClumpSection section)
        {
            throw new InvalidOperationException("ArchiveReader entry has an unrecognized record type.");
        }

        return section;
    }

    /// <summary>The first <paramref name="length" /> bytes of <paramref name="section" />, by positioned reads.</summary>
    private byte[] ReadSection(BosClumpSection section, int length)
    {
        var payload = new byte[length];
        var done = 0;
        while (done < payload.Length)
        {
            var read = RandomAccess.Read(_handle, payload.AsSpan(done), section.Offset + (long)done);
            if (read <= 0)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"The clump ended {payload.Length - done} bytes into section {TagName(section.Tag)} ({section.Size} bytes at {section.Offset})."));
            }

            done += read;
        }

        return payload;
    }

    /// <summary>One entry per section, in file order, named by <see cref="EntryName" /> with the duplicate rule.</summary>
    private static List<ArchiveEntry> BuildEntries(BosClumpFile clump)
    {
        var entries = new List<ArchiveEntry>(clump.Sections.Count);
        var seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var section in clump.Sections)
        {
            var name = EntryName(section.Tag);
            if (seen.TryGetValue(name, out var occurrences))
            {
                seen[name] = occurrences + 1;
                name = string.Create(CultureInfo.InvariantCulture, $"{name}{DuplicateSeparator}{occurrences}");
            }
            else
            {
                seen.Add(name, 1);
            }

            var slash = name.LastIndexOf('/');
            var folder = slash < 0 ? string.Empty : name[..slash];
            var file = slash < 0 ? name : name[(slash + 1)..];
            var extension = file.StartsWith(TagPrefix, StringComparison.Ordinal)
                ? string.Empty
                : Path.GetExtension(file).ToLowerInvariant();
            entries.Add(new ArchiveEntry(name, folder, file, extension, section.Size, section.Offset, false, section));
        }

        return entries;
    }
}
