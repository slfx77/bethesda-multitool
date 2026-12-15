using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;

namespace BethesdaMultitool.Core.Formats.Bsa.Naming;

/// <summary>
///     Display names for the entries of a nameless Morrowind Xbox archive (<see cref="BsaHeader.IsNameless" />), which
///     stores only each path's TES3 hash (<see cref="Tes3BsaHash" />): a candidate path names the entry whose stored
///     hash it reproduces, and every name keeps where it came from (<see cref="Tes3NameOrigin" />).
///     <list type="number">
///         <item>
///             Tier 1, the build's own strings: every run of printable ASCII ending in <c>.nif</c>, <c>.kf</c>,
///             <c>.tga</c>, <c>.dds</c> or <c>.bmp</c> (<see cref="ScanPathStrings" />) in each subrecord of the
///             masters beside the archive (cut after its last <c>"</c> and <c>=</c>, for a book's
///             <c>IMG SRC="..."</c>), in the archive's own NIFs, and in the executables and <c>Morrowind.ini</c> one
///             folder up (cut after their last <c>%s</c>: <c>%s\Raindrop.nif</c> gives <c>\Raindrop.nif</c>). Each is
///             folded (<c>/</c> to <c>\</c>, trimmed, lower case, no leading <c>\</c>), tried bare and under
///             <c>meshes\</c>, <c>textures\</c>, <c>icons\</c> and <c>bookart\</c>, and a <c>.tga</c> or <c>.bmp</c>
///             also as <c>.dds</c>: the engine's request roots and the Xbox's texture extension.
///         </item>
///         <item>
///             Tier 2, rules over tier 1: for every tier-1 path that hits an entry, its <c>x</c>, <c>.kf</c> and
///             <c>.1st</c> twins (<c>&lt;dir&gt;\X&lt;name&gt;</c>: the X-model builder, Read in PC Morrowind.exe at
///             VA 0x47D870 and in the 2002 Morrowind.xbe at VA 0xD76E0) and an <c>icons\s\</c> icon's <c>b_</c> twin,
///             repeated up to four rounds over what the last round hit, the first round also over the X files of a
///             model whose plain file is not stored (<see cref="XFiles" />); and names built from format strings and
///             constants of the 2002 Morrowind.xbe (Read; file offsets, then VAs, the <c>.rdata</c> VA being the file
///             offset plus 0x1600): <c>%s\magicitem\CAUST%02d.TGA</c> (0x34EABC, VA 0x3500BC) over 00 to 99; the
///             moon textures <c>Textures\tx_masser</c> (0x3511E4, VA 0x3527E4) and <c>Textures\tx_secunda</c>
///             (0x351060, VA 0x352660) with the eight phase formats <c>%s_full.tga</c> to <c>%s_new.tga</c>
///             (0x350DF8 to 0x350F60, VAs 0x3523F8 to 0x352560); the <c>tx_mooncircle_</c> phases with no suffix,
///             <c>_m</c> and <c>_s</c> (Inferred: the executable holds only the full phase,
///             <c>%s\tx_mooncircle_full_%c.tga</c> at 0x350DB8, VA 0x3523B8, and <c>%s\tx_mooncircle_full_M.tga</c>
///             at 0x3501CC, VA 0x3517CC); and <c>%s\levelup\%s</c> (0x372060, VA 0x373660) over the class pictures
///             (<c>acrobat.bmp</c>) the executables list. The CAUST, moon and circle names are constants, candidates
///             whatever build is beside the archive, so they reach its entries even with no executable there; the
///             level-up names need the executables' class pictures.
///         </item>
///         <item>
///             Tier 3, optional: the names a reference archive (a PC install's Morrowind, Tribunal and Bloodmoon
///             archives) stores, only for hashes no tier-1 or tier-2 candidate reached.
///         </item>
///     </list>
///     A hash two different candidates reach stays unnamed and is reported (<see cref="Tes3ArchiveNames.Conflicts" />)
///     rather than guessed; a candidate with an empty, <c>.</c> or <c>..</c> segment or a character Windows forbids in
///     a file name is never offered.
///     <para>
///         Measured (re-console-builds-20261022/morrowind-xbox, verified; reproduced by this package's mirror): tiers
///         1 and 2 name 10,256 of the 2002 archive's 10,954 entries (9,847 + 409) and 12,676 of Game of the Year's
///         13,553 (12,148 + 528), with no conflict and no name that disagrees with the PC archives' stored name for the
///         same hash (10,239 and 12,657 agree; 17 and 19 have no PC name, mostly the Xbox's own controller-button and
///         menu-pointer art). Of these, the X files of models with no plain file are 190 and 300. The PC names as
///         tier 3 add 686 and 862 and leave 12 and 15 unnamed. The path filter
///         changes no name (it drops 135 and 145 tier-1 strings that hit nothing). Near miss: taking every identifier
///         token in the executables as a candidate names 219 and 329 more but names Game of the Year's
///         <c>meshes\snow.nif</c> as <c>meshes\xvaw.nif</c>, which shares its hash.
///     </para>
///     <para>
///         Cost: the master is read record by record into one reusable body buffer and the archive's NIF and KF
///         payloads in data order into another, so the largest record body and the largest payload bound the buffers
///         (measured in the package's first-listing receipt), never the whole master or a copy per payload; the
///         executables and the ini (a few megabytes) are read whole. The candidate sets hold every expanded string
///         until the names are resolved.
///     </para>
/// </summary>
internal static class Tes3ArchiveNamer
{
    private const string StringRule = "string";
    private const string TwinRule = "twin";
    private const string XFilesRule = "x files";
    private const string FormatRule = "format string";
    private const string ReferenceRule = "reference archive";
    private const int MaximumPrefix = 200;
    private const int TwinRounds = 4;
    private const int MaximumCachedArchives = 4;
    private const int RecordHeaderLength = 16;
    private const int SubrecordHeaderLength = 8;

    private const string MeshesRoot = @"meshes\";

    private static readonly string[] Roots = [string.Empty, MeshesRoot, @"textures\", @"icons\", @"bookart\"];
    private static readonly string[] PathExtensions = ["nif", "kf", "tga", "dds", "bmp"];
    private static readonly string[] TwinExtensions = [".nif", ".kf", ".1st.nif"];

    /// <summary>
    ///     The phase suffixes of the moon-texture format strings (Read: 2002 Morrowind.xbe, file offsets 0x350DF8 to
    ///     0x350F60, VAs 0x3523F8 to 0x352560).
    /// </summary>
    private static readonly string[] MoonPhases =
        ["full", "one_wan", "half_wan", "three_wan", "three_wax", "half_wax", "one_wax", "new"];

    private static readonly SearchValues<char> ForbiddenInName = SearchValues.Create("<>:\"|?*");

    private static readonly ConcurrentDictionary<string, CachedNames> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Names the archive <paramref name="extractor" /> holds from the build around it
    ///     (<see cref="SourcesBeside" />), caching the result per archive path for as long as the archive and its
    ///     sources keep their length and write time. An archive that is not a file on disk (opened from a stream or
    ///     from inside another container) names nothing; with no build beside it, the archive's own NIF strings and
    ///     the executable's constants (tier 2) still name what they reach. A build that cannot be read, or any other
    ///     failure but running out of memory or a cancellation, leaves every entry unnamed (logged), never fails the
    ///     listing. With <paramref name="references" /> nothing is cached.
    ///     <para>
    ///         Open: the naming cannot be canceled. It takes no token and runs inside the first listing
    ///         (<c>BsaBackend</c>), which <c>IArchiveBackend.ListFiles</c> and <c>EnumerateFilePaths</c> give none,
    ///         so an Explore opening superseded during the first listing of a Morrowind Xbox archive (about 4 to 5 s
    ///         in the package's CPython mirror; .NET not measured) runs it to the end before it can observe its token.
    ///     </para>
    /// </summary>
    internal static Tes3ArchiveNames NameFromInstall(
        BsaExtractor extractor, IReadOnlyList<Tes3ReferenceArchive>? references = null)
    {
        ArgumentNullException.ThrowIfNull(extractor);
        var archive = extractor.Archive;
        var path = archive.FilePath;
        try
        {
            if (Identity(path) is not { } identity)
            {
                return Tes3ArchiveNames.None(archive.TotalFiles);
            }

            if (references is null && Cache.TryGetValue(path, out var cached) && cached.Key == identity)
            {
                return cached.Names;
            }

            var started = Stopwatch.GetTimestamp();
            Tes3ArchiveNames names;
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16,
                       FileOptions.SequentialScan))
            {
                names = Name(archive, stream, SourcesBeside(path), references);
            }

            Log(path, names, Stopwatch.GetElapsedTime(started));
            if (references is null)
            {
                Remember(path, new CachedNames(identity, names));
            }

            return names;
        }
        catch (Exception e) when (e is not (OutOfMemoryException or OperationCanceledException))
        {
            Logger.Instance.Warn(
                "Bsa: {0}: could not name its entries from the build around it ({1}: {2}); they list by hash.", path,
                e.GetType().Name, e.Message);
            return Tes3ArchiveNames.None(archive.TotalFiles);
        }
    }

    /// <summary>
    ///     Names <paramref name="archive" />'s entries from <paramref name="sources" />, the archive's own NIF and KF
    ///     payloads (read from <paramref name="archiveStream" />, which holds the archive's bytes at their stored
    ///     offsets) and, as tier 3, <paramref name="references" />.
    /// </summary>
    internal static Tes3ArchiveNames Name(
        BsaArchive archive,
        Stream archiveStream,
        IReadOnlyList<Tes3NamingSource> sources,
        IReadOnlyList<Tes3ReferenceArchive>? references = null)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(archiveStream);
        ArgumentNullException.ThrowIfNull(sources);
        var records = archive.AllFiles.ToArray();
        var targets = new Dictionary<ulong, int>(records.Length);
        for (var i = 0; i < records.Length; i++)
        {
            targets.TryAdd(records[i].NameHash, i);
        }

        var first = new OrderedDictionary<string, Tes3NameOrigin>(StringComparer.Ordinal);
        var executableStrings = new List<(string Text, string Source)>();
        foreach (var source in sources.Where(static source => source.Kind == Tes3NamingSourceKind.Master))
        {
            HarvestMaster(source, first);
        }

        HarvestNifs(records, archiveStream, first);
        foreach (var source in sources.Where(static source => source.Kind != Tes3NamingSourceKind.Master))
        {
            HarvestExecutable(source, first, executableStrings);
        }

        var second = new OrderedDictionary<string, Tes3NameOrigin>(StringComparer.Ordinal);
        AddFormatNames(second, executableStrings);
        AddTwins(first, second, targets);

        var byHash = new Dictionary<ulong, List<Tes3EntryName>>();
        Collect(first, targets, byHash, null);
        Collect(second, targets, byHash, first);
        AddReferences(references, targets, byHash);
        return Resolve(records.Length, targets, byHash);
    }

    /// <summary>
    ///     The build files around an archive at <paramref name="archivePath" />: every <c>*.esm</c> beside it (on the
    ///     disc, <c>Data Files</c>), then every <c>*.xbe</c> and <c>Morrowind.ini</c> in the folder above it (the disc
    ///     root, where both Xbox builds keep <c>Morrowind.xbe</c> and <c>Default.xbe</c>), each group in file-name
    ///     order. Nothing is read here; the namer reads each file when it gets to it.
    /// </summary>
    internal static IReadOnlyList<Tes3NamingSource> SourcesBeside(string archivePath)
    {
        return InputsBeside(archivePath)
            .Select(static input => new Tes3NamingSource(Path.GetFileName(input.Path), input.Kind, input.Path))
            .ToArray();
    }

    /// <summary>The stored names of a named archive, as tier-3 candidates.</summary>
    internal static Tes3ReferenceArchive ReferenceFrom(BsaArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        return new Tes3ReferenceArchive(Path.GetFileName(archive.FilePath), archive.AllFiles
            .Where(static file => file.Name is not null)
            .Select(static file => file.FullPath)
            .ToArray());
    }

    /// <summary>
    ///     Every path string in <paramref name="data" /> from <paramref name="offset" /> for <paramref name="length" />
    ///     bytes, with its absolute start: a run of printable ASCII (0x20 to 0x7E) ending in <c>.nif</c>, <c>.kf</c>,
    ///     <c>.tga</c>, <c>.dds</c> or <c>.bmp</c> (any case) that no ASCII letter or digit follows, starting at most
    ///     200 characters before its <c>.</c>, where the previous one ended or later, and holding at least one
    ///     character before it. These are the strings the investigation's regular expression
    ///     <c>[\x20-\x7e]{1,200}?\.(?:nif|kf|tga|dds|bmp)(?![A-Za-z0-9])</c> finds left to right (measured equal on the
    ///     2002 master, both executables and the ini: 12,727, 240, 2 and 14 strings). The arguments are checked when
    ///     this is called, the bytes as the result is enumerated.
    /// </summary>
    internal static IEnumerable<(int Start, string Text)> ScanPathStrings(byte[] data, int offset, int length)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, data.Length - offset);
        return EnumeratePathStrings(data, offset, length);
    }

    private static IEnumerable<(int Start, string Text)> EnumeratePathStrings(byte[] data, int offset, int length)
    {
        var end = offset + length;
        var last = offset;
        var dot = IndexOfDot(data, offset, end);
        while (dot >= 0)
        {
            var stop = ExtensionEnd(data, dot, end);
            if (stop > 0)
            {
                var start = PrintableStart(data, Math.Max(last, dot - MaximumPrefix), dot);
                if (start <= dot - 1)
                {
                    yield return (start, Encoding.Latin1.GetString(data, start, stop - start));
                    last = stop;
                    dot = IndexOfDot(data, stop, end);
                    continue;
                }
            }

            dot = IndexOfDot(data, dot + 1, end);
        }
    }

    private static int IndexOfDot(byte[] data, int from, int end)
    {
        return from >= end ? -1 : Array.IndexOf(data, (byte)'.', from, end - from);
    }

    /// <summary>
    ///     Where the path extension at <paramref name="dot" /> ends, or -1 when none of the five is there.
    /// </summary>
    private static int ExtensionEnd(byte[] data, int dot, int end)
    {
        foreach (var extension in PathExtensions)
        {
            var stop = dot + 1 + extension.Length;
            if (stop > end)
            {
                continue;
            }

            var matches = true;
            for (var k = 0; k < extension.Length && matches; k++)
            {
                matches = (data[dot + 1 + k] | 0x20) == extension[k];
            }

            if (matches && (stop == end || !IsAsciiLetterOrDigit(data[stop])))
            {
                return stop;
            }
        }

        return -1;
    }

    /// <summary>
    ///     The first index from <paramref name="floor" /> such that every byte up to <paramref name="dot" /> is
    ///     printable.
    /// </summary>
    private static int PrintableStart(byte[] data, int floor, int dot)
    {
        for (var k = dot - 1; k >= floor; k--)
        {
            if (data[k] is < 0x20 or > 0x7E)
            {
                return k + 1;
            }
        }

        return floor;
    }

    private static bool IsAsciiLetterOrDigit(byte value)
    {
        return value is >= (byte)'0' and <= (byte)'9' or >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z';
    }

    /// <summary>
    ///     A TES3 master's path strings, subrecord by subrecord, read one record at a time into a reusable buffer: a
    ///     record is a 4-character tag, a u32 body size and 8 more header bytes (a body is cut at the end of the file);
    ///     its body is subrecords of a tag, a u32 size and that many bytes (a subrecord is cut at the end of its
    ///     record's body). Each string's position is its absolute file offset.
    /// </summary>
    private static void HarvestMaster(Tes3NamingSource source, OrderedDictionary<string, Tes3NameOrigin> set)
    {
        using var stream = new FileStream(source.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16,
            FileOptions.SequentialScan);
        var length = stream.Length;
        var header = new byte[RecordHeaderLength];
        var body = Array.Empty<byte>();
        long position = 0;
        while (position + RecordHeaderLength <= length)
        {
            stream.Position = position;
            stream.ReadExactly(header);
            var recordTag = Encoding.Latin1.GetString(header, 0, 4);
            var bodyLength = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4)),
                length - position - RecordHeaderLength);
            if (body.Length < bodyLength)
            {
                body = new byte[bodyLength];
            }

            stream.ReadExactly(body, 0, bodyLength);
            HarvestRecord(source.FileName, recordTag, body, bodyLength, position + RecordHeaderLength, set);
            position += RecordHeaderLength + bodyLength;
        }
    }

    private static void HarvestRecord(
        string fileName,
        string recordTag,
        byte[] body,
        int bodyLength,
        long bodyStart,
        OrderedDictionary<string, Tes3NameOrigin> set)
    {
        var subrecord = 0;
        while (subrecord + SubrecordHeaderLength <= bodyLength)
        {
            var subrecordTag = Encoding.Latin1.GetString(body, subrecord, 4);
            var start = subrecord + SubrecordHeaderLength;
            var length = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(body.AsSpan(subrecord + 4)),
                (uint)(bodyLength - start));
            foreach (var (offset, text) in ScanPathStrings(body, start, length))
            {
                var origin = new Tes3NameOrigin(1, StringRule, string.Create(CultureInfo.InvariantCulture,
                    $"{fileName} {recordTag} {subrecordTag} at 0x{bodyStart + offset:X8}"));
                AddExpanded(set, AfterLast(AfterLast(text, "\""), "="), origin);
            }

            subrecord = start + length;
        }
    }

    /// <summary>
    ///     The path strings of every NIF and KF payload (by <see cref="BsaFileRecord.PayloadExtension" />), read in
    ///     data order into one reusable buffer as large as the largest of them.
    /// </summary>
    private static void HarvestNifs(
        BsaFileRecord[] records, Stream archiveStream, OrderedDictionary<string, Tes3NameOrigin> set)
    {
        var buffer = Array.Empty<byte>();
        foreach (var record in records.Where(static record => record.PayloadExtension is ".nif" or ".kf")
                     .OrderBy(static record => record.Offset))
        {
            var size = (int)record.Size;
            if (buffer.Length < size)
            {
                buffer = new byte[size];
            }

            archiveStream.Position = record.Offset;
            archiveStream.ReadExactly(buffer, 0, size);
            foreach (var (offset, text) in ScanPathStrings(buffer, 0, size))
            {
                AddExpanded(set, text, new Tes3NameOrigin(1, StringRule, string.Create(CultureInfo.InvariantCulture,
                    $"NIF entry {record.NameHash:X16} at 0x{offset:X}")));
            }
        }
    }

    private static void HarvestExecutable(
        Tes3NamingSource source,
        OrderedDictionary<string, Tes3NameOrigin> set,
        List<(string Text, string Source)> strings)
    {
        var bytes = File.ReadAllBytes(source.Path);
        foreach (var (offset, found) in ScanPathStrings(bytes, 0, bytes.Length))
        {
            var text = AfterLast(found, "%s");
            var where = string.Create(CultureInfo.InvariantCulture, $"{source.FileName} at 0x{offset:X8}");
            strings.Add((text, where));
            AddExpanded(set, text, new Tes3NameOrigin(1, StringRule, where));
        }
    }

    /// <summary>
    ///     The names built from the 2002 Morrowind.xbe's format strings and constants (see the type remarks), which
    ///     are candidates for every archive, and the level-up pictures over the class pictures the executables list.
    /// </summary>
    private static void AddFormatNames(
        OrderedDictionary<string, Tes3NameOrigin> set, List<(string Text, string Source)> executableStrings)
    {
        var caustic = new Tes3NameOrigin(2, FormatRule,
            @"%s\magicitem\CAUST%02d.TGA over 00 to 99, a constant of the 2002 Morrowind.xbe (file offset 0x34EABC)");
        for (var i = 0; i < 100; i++)
        {
            set.TryAdd(string.Create(CultureInfo.InvariantCulture, $@"textures\magicitem\caust{i:00}.dds"), caustic);
        }

        var moon = new Tes3NameOrigin(2, FormatRule,
            "tx_masser and tx_secunda with each phase suffix, constants of the 2002 Morrowind.xbe (file offsets " +
            "0x3511E4, 0x351060, 0x350DF8 to 0x350F60)");
        foreach (var name in new[] { "tx_masser", "tx_secunda" })
        {
            foreach (var phase in MoonPhases)
            {
                set.TryAdd($@"textures\{name}_{phase}.dds", moon);
            }
        }

        var circle = new Tes3NameOrigin(2, FormatRule,
            "tx_mooncircle_<phase>, _m and _s over every phase, Inferred from the 2002 Morrowind.xbe's " +
            "tx_mooncircle_full_%c (file offset 0x350DB8)");
        foreach (var phase in MoonPhases)
        {
            foreach (var suffix in new[] { string.Empty, "_m", "_s" })
            {
                set.TryAdd($@"textures\tx_mooncircle_{phase}{suffix}.dds", circle);
            }
        }

        foreach (var (text, source) in executableStrings)
        {
            var normalized = Normalize(text);
            if (normalized.EndsWith(".bmp", StringComparison.Ordinal) && !normalized.Contains('\\'))
            {
                set.TryAdd($@"textures\levelup\{normalized[..^4]}.dds",
                    new Tes3NameOrigin(2, FormatRule, @"%s\levelup\%s with " + source));
            }
        }
    }

    /// <summary>
    ///     The twin rounds: the tier-1 paths that hit an entry and the X files of the models that do not
    ///     (<see cref="XFiles" />), then up to <see cref="TwinRounds" /> rounds over the twins the previous round hit,
    ///     each new twin kept once with the path it came from.
    /// </summary>
    private static void AddTwins(
        OrderedDictionary<string, Tes3NameOrigin> first,
        OrderedDictionary<string, Tes3NameOrigin> second,
        Dictionary<ulong, int> targets)
    {
        var frontier = first.Keys.Where(path => targets.ContainsKey(Tes3BsaHash.Compute(path))).ToList();
        var seen = new HashSet<string>(frontier, StringComparer.Ordinal);
        foreach (var model in first.Keys)
        {
            foreach (var file in XFiles(model, targets))
            {
                if (seen.Add(file))
                {
                    frontier.Add(file);
                    second.TryAdd(file, new Tes3NameOrigin(2, XFilesRule, "of " + model));
                }
            }
        }

        for (var round = 0; round < TwinRounds && frontier.Count > 0; round++)
        {
            var next = new List<string>();
            foreach (var parent in frontier)
            {
                foreach (var twin in Twins(parent))
                {
                    if (seen.Add(twin))
                    {
                        next.Add(twin);
                        second.TryAdd(twin, new Tes3NameOrigin(2, TwinRule, "of " + parent));
                    }
                }
            }

            frontier = next.Where(path => targets.ContainsKey(Tes3BsaHash.Compute(path))).ToList();
        }
    }

    /// <summary>
    ///     The two files the game loads for a model whose plain file the archive does not hold:
    ///     <c>X&lt;name&gt;.NIF</c>, which it takes only with <c>X&lt;name&gt;.KF</c> there (Read in PC Morrowind.exe
    ///     at VA 0x4F0790 for actors). The Xbox archives store no plain file for most animated creatures. Both must be
    ///     entries: one alone, whose hash another file's name may share, names nothing.
    /// </summary>
    private static string[] XFiles(string model, Dictionary<ulong, int> targets)
    {
        if (!model.StartsWith(MeshesRoot, StringComparison.Ordinal) || ExtensionOf(model) != ".nif" ||
            targets.ContainsKey(Tes3BsaHash.Compute(model)))
        {
            return [];
        }

        var name = model.LastIndexOf('\\') + 1;
        var stem = model[..name] + "x" + StemOf(model[name..]);
        string[] files = [stem + ".nif", stem + ".kf"];
        return Array.TrueForAll(files, file => targets.ContainsKey(Tes3BsaHash.Compute(file))) ? files : [];
    }

    private static IEnumerable<string> Twins(string path)
    {
        var separator = path.LastIndexOf('\\');
        var prefix = path[..(separator + 1)];
        var file = path[(separator + 1)..];
        if (ExtensionOf(path) == ".nif")
        {
            var stem = StemOf(file);
            var core = stem.EndsWith(".1st", StringComparison.Ordinal) ? stem[..^4] : stem;
            foreach (var name in new[] { core, "x" + core })
            {
                foreach (var extension in TwinExtensions)
                {
                    yield return prefix + name + extension;
                }
            }
        }

        if (path.StartsWith(@"icons\s\", StringComparison.Ordinal) && !file.StartsWith("b_", StringComparison.Ordinal))
        {
            yield return prefix + "b_" + file;
        }
    }

    /// <summary>
    ///     Adds each candidate of <paramref name="set" /> whose hash is an entry's (a tier-2 candidate only when tier 1
    ///     does not hold the same string: <paramref name="skip" />), in set order.
    /// </summary>
    private static void Collect(
        OrderedDictionary<string, Tes3NameOrigin> set,
        Dictionary<ulong, int> targets,
        Dictionary<ulong, List<Tes3EntryName>> byHash,
        OrderedDictionary<string, Tes3NameOrigin>? skip)
    {
        foreach (var (path, origin) in set)
        {
            if (skip?.ContainsKey(path) == true)
            {
                continue;
            }

            var hash = Tes3BsaHash.Compute(path);
            if (!targets.ContainsKey(hash))
            {
                continue;
            }

            if (!byHash.TryGetValue(hash, out var candidates))
            {
                candidates = [];
                byHash.Add(hash, candidates);
            }

            candidates.Add(new Tes3EntryName(path, origin));
        }
    }

    /// <summary>Tier 3: a reference name for each hash no tier-1 or tier-2 candidate reached.</summary>
    private static void AddReferences(
        IReadOnlyList<Tes3ReferenceArchive>? references,
        Dictionary<ulong, int> targets,
        Dictionary<ulong, List<Tes3EntryName>> byHash)
    {
        foreach (var reference in references ?? [])
        {
            foreach (var path in reference.Paths)
            {
                var hash = Tes3BsaHash.Compute(path);
                if (!targets.ContainsKey(hash))
                {
                    continue;
                }

                if (!byHash.TryGetValue(hash, out var candidates))
                {
                    candidates = [];
                    byHash.Add(hash, candidates);
                }

                if (candidates.TrueForAll(candidate => candidate.Origin.Tier == 3 &&
                        !candidate.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
                {
                    candidates.Add(new Tes3EntryName(path, new Tes3NameOrigin(3, ReferenceRule, reference.Name)));
                }
            }
        }
    }

    private static Tes3ArchiveNames Resolve(
        int count, Dictionary<ulong, int> targets, Dictionary<ulong, List<Tes3EntryName>> byHash)
    {
        var entries = new Tes3EntryName?[count];
        var conflicts = new List<Tes3NameConflict>();
        foreach (var (hash, candidates) in byHash)
        {
            var distinct = candidates.DistinctBy(static candidate => candidate.Path, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            if (distinct.Length == 1)
            {
                entries[targets[hash]] = candidates[0];
            }
            else if (distinct.Length > 1)
            {
                conflicts.Add(new Tes3NameConflict(hash, targets[hash], distinct));
            }
        }

        return new Tes3ArchiveNames(entries, conflicts.OrderBy(static conflict => conflict.EntryIndex).ToArray());
    }

    private static void AddExpanded(OrderedDictionary<string, Tes3NameOrigin> set, string text, Tes3NameOrigin origin)
    {
        foreach (var candidate in Expand(text))
        {
            set.TryAdd(candidate, origin);
        }
    }

    /// <summary>
    ///     The candidates a path string offers: folded (<see cref="Normalize" />), then bare and under each request
    ///     root (a path already under that root stays as it is), each also as <c>.dds</c> when it ends in <c>.tga</c>
    ///     or <c>.bmp</c>; no candidate twice, none the path filter refuses.
    /// </summary>
    private static List<string> Expand(string text)
    {
        var candidates = new List<string>();
        foreach (var form in FormsOf(Normalize(text)))
        {
            foreach (var root in Roots)
            {
                var candidate = root.Length > 0 && form.StartsWith(root, StringComparison.Ordinal) ? form : root + form;
                if (!candidates.Contains(candidate) && IsAcceptablePath(candidate))
                {
                    candidates.Add(candidate);
                }
            }
        }

        return candidates;
    }

    /// <summary>
    ///     A folded path, then its <c>.dds</c> form when it ends in another texture extension; none when empty.
    /// </summary>
    private static List<string> FormsOf(string folded)
    {
        var forms = new List<string>();
        if (folded.Length == 0)
        {
            return forms;
        }

        forms.Add(folded);
        var extensionStart = ExtensionStart(folded);
        if (extensionStart >= 0 && folded[extensionStart..] is ".tga" or ".bmp")
        {
            forms.Add(folded[..extensionStart] + ".dds");
        }

        return forms;
    }

    /// <summary><c>/</c> to <c>\</c>, spaces trimmed, ASCII lower case, leading <c>\</c> removed.</summary>
    private static string Normalize(string text)
    {
        return text.Replace('/', '\\').Trim(' ').ToLowerInvariant().TrimStart('\\');
    }

    /// <summary>
    ///     Every segment non-empty, not <c>.</c> or <c>..</c>, and free of the characters Windows forbids.
    /// </summary>
    private static bool IsAcceptablePath(string path)
    {
        foreach (var segment in path.Split('\\'))
        {
            if (segment.Length == 0 || segment is "." or ".." || segment.AsSpan().ContainsAny(ForbiddenInName))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Where the extension starts: the last <c>.</c> after the last <c>\</c>, provided the file name holds a
    ///     character other than <c>.</c> before it; -1 otherwise.
    /// </summary>
    private static int ExtensionStart(string path)
    {
        var dot = path.LastIndexOf('.');
        var separator = path.LastIndexOf('\\');
        if (dot <= separator)
        {
            return -1;
        }

        for (var i = separator + 1; i < dot; i++)
        {
            if (path[i] != '.')
            {
                return dot;
            }
        }

        return -1;
    }

    private static string ExtensionOf(string path)
    {
        var start = ExtensionStart(path);
        return start >= 0 ? path[start..] : string.Empty;
    }

    private static string StemOf(string name)
    {
        var start = ExtensionStart(name);
        return start >= 0 ? name[..start] : name;
    }

    private static string AfterLast(string text, string token)
    {
        var index = text.LastIndexOf(token, StringComparison.Ordinal);
        return index < 0 ? text : text[(index + token.Length)..];
    }

    private static List<(string Path, Tes3NamingSourceKind Kind)> InputsBeside(string archivePath)
    {
        var inputs = new List<(string Path, Tes3NamingSourceKind Kind)>();
        var dataFiles = Path.GetDirectoryName(Path.GetFullPath(archivePath));
        if (dataFiles is null || !Directory.Exists(dataFiles))
        {
            return inputs;
        }

        inputs.AddRange(FilesIn(dataFiles)
            .Where(static path => Path.GetExtension(path).Equals(".esm", StringComparison.OrdinalIgnoreCase))
            .Select(static path => (path, Tes3NamingSourceKind.Master)));
        var root = Path.GetDirectoryName(dataFiles);
        if (root is null)
        {
            return inputs;
        }

        foreach (var path in FilesIn(root))
        {
            var name = Path.GetFileName(path);
            if (Path.GetExtension(name).Equals(".xbe", StringComparison.OrdinalIgnoreCase))
            {
                inputs.Add((path, Tes3NamingSourceKind.Executable));
            }
            else if (name.Equals("Morrowind.ini", StringComparison.OrdinalIgnoreCase))
            {
                inputs.Add((path, Tes3NamingSourceKind.Settings));
            }
        }

        return inputs;
    }

    private static IEnumerable<string> FilesIn(string directory)
    {
        return Directory.EnumerateFiles(directory)
            .OrderBy(static path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The cache key's value: the archive's and every source's full path, length and write time; null when the
    ///     archive is not a file on disk (opened from a stream or from inside another container), for which
    ///     <see cref="NameFromInstall" /> names nothing.
    /// </summary>
    private static string? Identity(string archivePath)
    {
        if (string.IsNullOrEmpty(archivePath) || !File.Exists(archivePath))
        {
            return null;
        }

        var builder = new StringBuilder();
        foreach (var path in InputsBeside(archivePath).Select(static input => input.Path).Prepend(archivePath))
        {
            var info = new FileInfo(path);
            builder.Append(string.Create(CultureInfo.InvariantCulture,
                $"{info.FullName}|{info.Length}|{info.LastWriteTimeUtc.Ticks};"));
        }

        return builder.ToString();
    }

    private static void Remember(string archivePath, CachedNames names)
    {
        if (!Cache.ContainsKey(archivePath) && Cache.Count >= MaximumCachedArchives)
        {
            var others = Cache.Keys.Where(key => !key.Equals(archivePath, StringComparison.OrdinalIgnoreCase));
            foreach (var other in others)
            {
                if (Cache.TryRemove(other, out _))
                {
                    break;
                }
            }
        }

        Cache[archivePath] = names;
    }

    private static void Log(string archivePath, Tes3ArchiveNames names, TimeSpan elapsed)
    {
        Logger.Instance.Info(
            "Bsa: {0}: named {1} of {2} entries from the build around it ({3} by its own strings, {4} by twin and " +
            "format rules, {5} by reference archives) in {6:F0} ms; {7} hashes two candidates reached stay unnamed.",
            archivePath, names.Named, names.Entries.Count, names.NamedByTier(1), names.NamedByTier(2),
            names.NamedByTier(3), elapsed.TotalMilliseconds, names.Conflicts.Count);
        foreach (var conflict in names.Conflicts)
        {
            Logger.Instance.Warn("Bsa: {0}: entry {1} (hash {2}) stays unnamed: {3}", archivePath, conflict.EntryIndex,
                conflict.Hash.ToString("X16", CultureInfo.InvariantCulture),
                string.Join(", ", conflict.Candidates.Select(static candidate =>
                    candidate.Path + " (" + candidate.Origin.Source + ")")));
        }
    }

    private sealed record CachedNames(string Key, Tes3ArchiveNames Names);
}
