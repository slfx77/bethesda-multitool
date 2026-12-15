using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Naming;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bsa;

/// <summary>
///     A miniature Morrowind Xbox disc: <c>Data Files\Morrowind.bsa</c> (nameless, its entries known only by their TES3
///     hash), a master beside it whose STAT, MGEF and BOOK subrecords name paths, an executable and an ini one folder
///     up. The lookups go by hash, as the game's do, and need no name; the listing names come from the build, each with
///     its provenance, and a hash two candidates reach stays unnamed and is reported. Each test names the reading it
///     rules out.
/// </summary>
public sealed class Tes3ArchiveNamerTests : IDisposable
{
    private const string Chair = @"meshes\a\chair.nif";
    private const string Wood = @"textures\tx_wood.dds";
    private const string XChair = @"meshes\a\xchair.nif";
    private const string XChairKeyframes = @"meshes\a\xchair.kf";
    private const string FireIcon = @"icons\s\tx_fire.dds";
    private const string BigFireIcon = @"icons\s\b_tx_fire.dds";
    private const string Caustic = @"textures\magicitem\caust07.dds";
    private const string LevelUp = @"textures\levelup\acrobat.dds";
    private const string Snow = @"meshes\snow.nif";
    private const string Never = @"textures\never.dds";
    private const string Map = @"bookart\map.dds";
    private const string Raindrop = @"meshes\raindrop.nif";
    private const ulong SnowHash = 0x682F16085ED0B384UL;

    /// <summary>The payload stored under each path: NIFs carry a texture string where a real one would.</summary>
    private static readonly (string Path, byte[] Payload)[] Entries =
    [
        (Chair, MorrowindBsaParserTests.NetImmerse("NiNode", NifString("Tx_Wood.tga"))),
        (Wood, Dds()),
        (XChair, MorrowindBsaParserTests.NetImmerse("NiNode")),
        (XChairKeyframes, MorrowindBsaParserTests.NetImmerse("NiSequenceStreamHelper")),
        (FireIcon, Dds()),
        (BigFireIcon, Dds()),
        (Caustic, Dds()),
        (LevelUp, Dds()),
        (Snow, MorrowindBsaParserTests.NetImmerse("NiNode")),
        (Never, Dds()),
        (Map, Dds()),
        (Raindrop, MorrowindBsaParserTests.NetImmerse("NiNode"))
    ];

    private readonly string _root;

    public Tes3ArchiveNamerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "tes3-names-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "Data Files"));
    }

    private string ArchivePath => Path.Combine(_root, "Data Files", "Morrowind.bsa");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Best-effort cleanup; leaked temp dirs are harmless.
        }
    }

    private static byte[] Dds()
    {
        return "DDS |\0\0\0"u8.ToArray();
    }

    /// <summary>A NIF-style string: its u32 length, then its characters.</summary>
    private static byte[] NifString(string text)
    {
        var bytes = new byte[4 + text.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)text.Length);
        Encoding.ASCII.GetBytes(text).CopyTo(bytes, 4);
        return bytes;
    }

    /// <summary>A TES3 record: tag, body size, eight header bytes, then subrecords of tag, size and data.</summary>
    private static byte[] Record(string tag, params (string Tag, string Text)[] subrecords)
    {
        var body = new List<byte>();
        foreach (var (subTag, text) in subrecords)
        {
            var data = Encoding.Latin1.GetBytes(text);
            body.AddRange(Encoding.ASCII.GetBytes(subTag));
            var size = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(size, (uint)data.Length);
            body.AddRange(size);
            body.AddRange(data);
        }

        var record = new byte[16 + body.Count];
        Encoding.ASCII.GetBytes(tag).CopyTo(record, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), (uint)body.Count);
        body.CopyTo(record, 16);
        return record;
    }

    /// <summary>
    ///     Writes the disc: the archive (entries sorted by hash, as the format requires), and unless
    ///     <paramref name="withBuild" /> is false the master, the executable and the ini.
    /// </summary>
    private void WriteDisc(bool withBuild = true, string? executableText = null, params byte[][] masterRecords)
    {
        WriteArchive(ArchivePath, Entries);
        if (!withBuild)
        {
            return;
        }

        byte[][] master = masterRecords.Length > 0 ? masterRecords : DefaultMaster();
        File.WriteAllBytes(Path.Combine(_root, "Data Files", "Morrowind.esm"),
            master.SelectMany(static record => record).ToArray());
        File.WriteAllBytes(Path.Combine(_root, "Morrowind.xbe"),
            Encoding.Latin1.GetBytes(executableText ?? "\u0001acrobat.bmp\0\u0001xvaw\0\u0001%s\\Raindrop.nif\0"));
        File.WriteAllBytes(Path.Combine(_root, "Morrowind.ini"), "[General]\r\nAlways Run=1\r\n"u8.ToArray());
    }

    /// <summary>
    ///     The master: a chair, a fire icon, a book with a picture, and two statics whose models collide.
    /// </summary>
    private static byte[][] DefaultMaster()
    {
        return
        [
            Record("TES3", ("HEDR", "header")),
            Record("STAT", ("NAME", "chair\0"), ("MODL", "a\\Chair.NIF\0")),
            Record("MGEF", ("INDX", "\u0001\0\0\0"), ("ITEX", "s\\Tx_Fire.tga\0")),
            Record("BOOK", ("NAME", "map\0"),
                ("TEXT", "<DIV ALIGN=\"CENTER\"><IMG SRC=\"bookart\\Map.tga\" WIDTH=\"100\" HEIGHT=\"100\"><BR>")),
            Record("STAT", ("NAME", "snow\0"), ("MODL", "snow.nif\0")),
            Record("STAT", ("NAME", "xvaw\0"), ("MODL", "xvaw.nif\0"))
        ];
    }

    /// <summary>A nameless archive of <paramref name="entries" />, sorted by hash as the format requires.</summary>
    private static void WriteArchive(string path, (string Path, byte[] Payload)[] entries)
    {
        var sorted = entries.OrderBy(static entry => Tes3BsaHash.Compute(entry.Path)).ToArray();
        var records = new (uint Size, uint Offset)[sorted.Length];
        var hashes = new (uint High, uint Low)[sorted.Length];
        var data = new List<byte>();
        for (var i = 0; i < sorted.Length; i++)
        {
            var hash = Tes3BsaHash.Compute(sorted[i].Path);
            records[i] = ((uint)sorted[i].Payload.Length, (uint)data.Count);
            hashes[i] = ((uint)(hash >> 32), (uint)hash);
            data.AddRange(sorted[i].Payload);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, MorrowindBsaParserTests.Nameless(records, hashes, data.ToArray()));
    }

    private static Tes3ArchiveNames NamesOf(ArchiveHandle reader)
    {
        var names = Assert.IsType<BsaBackend>(reader.Backend).NamelessNames;
        Assert.NotNull(names);
        return names;
    }

    private static string PathOf(ArchiveHandle reader, string path)
    {
        var records = reader.Bsa!.AllFiles.ToList();
        var index = records.FindIndex(record => record.NameHash == Tes3BsaHash.Compute(path));
        return NamesOf(reader).PathOf(index, records[index]);
    }

    /// <summary>
    ///     Every request resolves by its hash, spelled as the game might spell it, with no listing built; the listed
    ///     <c>unknown_</c> form resolves too, and so does the extension-less stored identity the listing used before
    ///     (in either case), an absent path does not, and a path that only shares a hash finds the entry that owns it,
    ///     as the game's lookup would. Near misses: a path index alone answers none of these, and hashing the
    ///     extension-less identity as a path misses its entry.
    /// </summary>
    [Fact]
    public void RequestsResolveByTheirHash()
    {
        WriteDisc(withBuild: false);
        using var reader = ArchiveReader.Open(ArchivePath);

        var chair = reader.FindEntry("Meshes/A/CHAIR.nif");
        Assert.NotNull(chair);
        Assert.Equal(Entries[0].Payload, reader.Extract(chair));
        Assert.Equal(@"Meshes\A\CHAIR.nif", chair.FullPath);
        Assert.Equal(Entries[1].Payload, reader.ReadFile("textures/tx_wood.dds"));
        Assert.Null(reader.ReadFile(@"textures\tx_wood.tga"));
        Assert.Null(reader.FindEntry(@"meshes\absent.nif"));
        var unknown = reader.FindEntry($"unknown_{Tes3BsaHash.Compute(Never):X16}.dds");
        Assert.NotNull(unknown);
        Assert.Equal(Tes3BsaHash.Compute(Never), Assert.IsType<BsaFileRecord>(unknown.Record).NameHash);
        var neverHash = Tes3BsaHash.Compute(Never);
        foreach (var legacy in new[] { $"unknown_{neverHash:X16}", $"unknown_{neverHash:x16}" })
        {
            var stored = reader.FindEntry(legacy);
            Assert.NotNull(stored);
            Assert.Equal(neverHash, Assert.IsType<BsaFileRecord>(stored.Record).NameHash);
        }

        var xvaw = reader.FindEntry(@"meshes\xvaw.nif");
        Assert.NotNull(xvaw);
        Assert.Equal(SnowHash, ((BsaFileRecord)xvaw.Record).NameHash);
        Assert.Single(reader.FindPhysicalEntries(@"meshes\a\xchair.kf"));
        Assert.Empty(reader.FindPhysicalEntries(@"meshes\a\absent.kf"));

        var index = reader.GetBsaFileIndex();
        Assert.IsType<Tes3HashLookupIndex>(index);
        Assert.Equal(Entries.Length, index.Count);
        Assert.True(index.ContainsKey(@"icons\s\b_tx_fire.dds"));
        Assert.False(index.ContainsKey(@"icons\s\b_tx_ice.dds"));
    }

    /// <summary>
    ///     The listing names come from the build, each with its provenance: the master's MODL (folded, under meshes\),
    ///     a NIF's texture (under textures\, .tga as .dds), the MGEF icon (under icons\), the book's <c>IMG SRC</c>,
    ///     the executable's <c>%s\Raindrop.nif</c> cut after its <c>%s</c>; the x and .kf twins of the chair and the
    ///     icon's b_ twin; the caustic and level-up format names. Each master string carries its absolute file offset.
    ///     Near misses: without the build only 2 of these 10 are named
    ///     (<see cref="WithoutTheBuildOnlyTheArchiveAndTheConstantsName" />); an offset counted from the record body
    ///     (the streamed reading's buffer) names the wrong byte.
    /// </summary>
    [Fact]
    public void TheBuildNamesTheEntriesWithTheirProvenance()
    {
        WriteDisc();
        using var reader = ArchiveReader.Open(ArchivePath);

        var names = NamesOf(reader);
        Assert.Equal(10, names.Named);
        Assert.Equal(5, names.NamedByTier(1));
        Assert.Equal(5, names.NamedByTier(2));
        Assert.Equal(Chair, PathOf(reader, Chair));
        var byPath = names.Entries.OfType<Tes3EntryName>().ToDictionary(static name => name.Path);
        var master = File.ReadAllBytes(Path.Combine(_root, "Data Files", "Morrowind.esm"));
        var modl = master.AsSpan().IndexOf("a\\Chair.NIF"u8);
        Assert.Equal($"Morrowind.esm STAT MODL at 0x{modl:X8}", byPath[Chair].Origin.Source);
        Assert.StartsWith($"NIF entry {Tes3BsaHash.Compute(Chair):X16} at 0x", byPath[Wood].Origin.Source,
            StringComparison.Ordinal);
        Assert.StartsWith("Morrowind.esm MGEF ITEX", byPath[FireIcon].Origin.Source, StringComparison.Ordinal);
        Assert.StartsWith("Morrowind.esm BOOK TEXT", byPath[Map].Origin.Source, StringComparison.Ordinal);
        Assert.StartsWith("Morrowind.xbe at 0x", byPath[Raindrop].Origin.Source, StringComparison.Ordinal);
        Assert.Equal(new Tes3NameOrigin(2, "twin", "of " + Chair), byPath[XChair].Origin);
        Assert.Equal(new Tes3NameOrigin(2, "twin", "of " + Chair), byPath[XChairKeyframes].Origin);
        Assert.Equal(new Tes3NameOrigin(2, "twin", "of " + FireIcon), byPath[BigFireIcon].Origin);
        Assert.Equal("format string", byPath[Caustic].Origin.Rule);
        Assert.Contains("2002 Morrowind.xbe (file offset 0x34EABC)", byPath[Caustic].Origin.Source,
            StringComparison.Ordinal);
        Assert.StartsWith(@"%s\levelup\%s with Morrowind.xbe at 0x", byPath[LevelUp].Origin.Source,
            StringComparison.Ordinal);
        Assert.All(byPath.Values, static name => Assert.False(string.IsNullOrEmpty(name.Origin.Source)));

        var listed = reader.ListFiles().Select(static entry => entry.FullPath).ToHashSet(StringComparer.Ordinal);
        Assert.Superset(byPath.Keys.ToHashSet(StringComparer.Ordinal), listed);
        Assert.Contains($"unknown_{Tes3BsaHash.Compute(Never):X16}.dds", listed);
    }

    /// <summary>
    ///     The colliding pair stays unnamed and is reported with both candidates: <c>meshes\snow.nif</c> and
    ///     <c>meshes\xvaw.nif</c> hash alike and the master names both. Near miss: taking the first candidate names
    ///     the entry by a string the build may not mean.
    /// </summary>
    [Fact]
    public void AHashTwoCandidatesReachStaysUnnamedAndIsReported()
    {
        WriteDisc();
        using var reader = ArchiveReader.Open(ArchivePath);

        var conflict = Assert.Single(NamesOf(reader).Conflicts);
        Assert.Equal(SnowHash, conflict.Hash);
        Assert.Equal([Snow, @"meshes\xvaw.nif"], conflict.Candidates.Select(static candidate => candidate.Path));
        Assert.Equal($"unknown_{SnowHash:X16}.nif", PathOf(reader, Snow));
        Assert.Contains($"unknown_{SnowHash:X16}.nif", reader.EnumerateFilePaths());
    }

    /// <summary>
    ///     No candidate without provenance: a bare token (<c>snow</c>, <c>xvaw</c>, no extension) in the executable
    ///     offers nothing, so with no master naming them the snow entry stays unnamed and unreported. Near miss, the
    ///     all-token dictionary (every identifier token under each root and extension): with <c>xvaw</c> alone, as on
    ///     the Game of the Year disc, it names the entry <c>meshes\xvaw.nif</c>, which the last two assertions catch;
    ///     with both tokens it offers <c>meshes\snow.nif</c> and <c>meshes\xvaw.nif</c> for the one hash and reports a
    ///     conflict instead, which only <c>Assert.Empty(names.Conflicts)</c> catches.
    /// </summary>
    [Theory]
    [InlineData("\u0001xvaw\0")]
    [InlineData("\u0001snow\0\u0001xvaw\0")]
    public void ABareTokenOffersNoCandidate(string executableText)
    {
        WriteDisc(withBuild: true, executableText, Record("TES3", ("HEDR", "header")));
        using var reader = ArchiveReader.Open(ArchivePath);

        var names = NamesOf(reader);
        Assert.Empty(names.Conflicts);
        Assert.Equal($"unknown_{SnowHash:X16}.nif", PathOf(reader, Snow));
        Assert.DoesNotContain(names.Entries,
            static name => name?.Path.Contains("xvaw", StringComparison.Ordinal) == true);
    }

    /// <summary>
    ///     A creature's model whose plain file the archive does not hold names its two X files, which the game loads in
    ///     its place, and their first-person twin. Near misses: an X model without its .kf stays unnamed, as the game
    ///     would not load it, and the X files of a stored model still come from the twin rule.
    /// </summary>
    [Fact]
    public void AModelWithNoPlainFileNamesItsXFiles()
    {
        const string rat = @"meshes\r\xrat.nif";
        const string ratKeyframes = @"meshes\r\xrat.kf";
        const string ratFirstPerson = @"meshes\r\xrat.1st.nif";
        const string crab = @"meshes\r\xcrab.nif";
        WriteDisc(withBuild: true, null, Record("TES3", ("HEDR", "header")),
            Record("CREA", ("NAME", "rat\0"), ("MODL", "r\\Rat.nif\0")),
            Record("CREA", ("NAME", "crab\0"), ("MODL", "r\\Crab.nif\0")),
            Record("STAT", ("NAME", "chair\0"), ("MODL", "a\\Chair.NIF\0")));
        WriteArchive(ArchivePath,
        [
            .. Entries,
            (rat, MorrowindBsaParserTests.NetImmerse("NiNode")),
            (ratKeyframes, MorrowindBsaParserTests.NetImmerse("NiSequenceStreamHelper")),
            (ratFirstPerson, MorrowindBsaParserTests.NetImmerse("NiNode")),
            (crab, MorrowindBsaParserTests.NetImmerse("NiNode"))
        ]);
        using var reader = ArchiveReader.Open(ArchivePath);

        var names = NamesOf(reader);

        var byPath = names.Entries.OfType<Tes3EntryName>().ToDictionary(static name => name.Path);
        Assert.Equal(new Tes3NameOrigin(2, "x files", @"of meshes\r\rat.nif"), byPath[rat].Origin);
        Assert.Equal(new Tes3NameOrigin(2, "x files", @"of meshes\r\rat.nif"), byPath[ratKeyframes].Origin);
        Assert.Equal(new Tes3NameOrigin(2, "twin", "of " + rat), byPath[ratFirstPerson].Origin);
        Assert.Equal(new Tes3NameOrigin(2, "twin", "of " + Chair), byPath[XChair].Origin);
        Assert.Equal($"unknown_{Tes3BsaHash.Compute(crab):X16}.nif", PathOf(reader, crab));
        Assert.Empty(names.Conflicts);
    }

    /// <summary>
    ///     With no build beside the archive (no master, executable or ini), only what the archive and the constants
    ///     reach is named: the chair NIF's <c>Tx_Wood.tga</c> (tier 1, as <c>textures\tx_wood.dds</c>) and
    ///     <c>caust07.dds</c> from the CAUST constant of the 2002 executable (tier 2); the twins need a tier-1 hit and
    ///     the chair itself is named by no string. Near miss: the first staging's documentation said an archive with
    ///     no build names nothing.
    /// </summary>
    [Fact]
    public void WithoutTheBuildOnlyTheArchiveAndTheConstantsName()
    {
        WriteDisc(withBuild: false);
        using var reader = ArchiveReader.Open(ArchivePath);

        var names = NamesOf(reader);

        Assert.Equal(2, names.Named);
        var byPath = names.Entries.OfType<Tes3EntryName>().ToDictionary(static name => name.Path);
        Assert.Equal([Caustic, Wood], byPath.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(1, byPath[Wood].Origin.Tier);
        Assert.Equal(2, byPath[Caustic].Origin.Tier);
        Assert.Empty(names.Conflicts);
    }

    /// <summary>
    ///     An archive that is not a file on disk (here a parse handed only a stream, so it has no path) names nothing:
    ///     every entry lists by its stored identity. Near miss: the first staging scanned the archive's NIFs and the
    ///     constants anyway and named 2.
    /// </summary>
    [Fact]
    public void AnArchiveThatIsNotAFileNamesNothing()
    {
        WriteDisc();
        using var stream = new FileStream(ArchivePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        BsaArchive archive;
        using (var binary = new BinaryReader(stream, Encoding.ASCII, true))
        {
            archive = MorrowindBsaParser.Parse(binary);
        }

        using var extractor = new BsaExtractor(archive, stream);
        var names = Tes3ArchiveNamer.NameFromInstall(extractor);

        Assert.Equal(string.Empty, archive.FilePath);
        Assert.Equal(Entries.Length, names.Entries.Count);
        Assert.Equal(0, names.Named);
        Assert.Empty(names.Conflicts);
    }

    /// <summary>
    ///     A subrecord whose stored size runs past its record is cut at the end of the record, so a string in the next
    ///     record is credited to that record: the fire icon comes from MGEF ITEX, not from the STAT before it. Near
    ///     miss: cutting at the end of the file (the first staging's reading of the whole master) scans the next record
    ///     from the STAT's NAME and credits the icon to <c>STAT NAME</c>.
    /// </summary>
    [Fact]
    public void ASubrecordIsCutAtTheEndOfItsRecord()
    {
        var overrunning = Record("STAT", ("NAME", "chair\0"));
        BinaryPrimitives.WriteUInt32LittleEndian(overrunning.AsSpan(20), 0xFFFF);
        WriteDisc(withBuild: true, null, Record("TES3", ("HEDR", "header")), overrunning,
            Record("MGEF", ("INDX", "\u0001\0\0\0"), ("ITEX", "s\\Tx_Fire.tga\0")));
        using var reader = ArchiveReader.Open(ArchivePath);

        var byPath = NamesOf(reader).Entries.OfType<Tes3EntryName>().ToDictionary(static name => name.Path);

        Assert.StartsWith("Morrowind.esm MGEF ITEX at 0x", byPath[FireIcon].Origin.Source, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Discovery classifies a nameless archive by the extensions its payloads imply, since it has neither content
    ///     flags nor folder names: this one holds NIFs and DDS textures, so it is both a mesh and a texture archive,
    ///     and an archive of DDS payloads alone is a texture archive only. Near miss: the flags-then-folder-names rule
    ///     classifies both as neither, so discovery found nothing in the folder.
    /// </summary>
    [Fact]
    public void DiscoveryClassifiesANamelessArchiveByItsPayloads()
    {
        WriteDisc(withBuild: false);
        var texturesOnly = Path.Combine(_root, "Textures Only", "Textures.bsa");
        WriteArchive(texturesOnly, [(Wood, Dds()), (Never, Dds())]);

        var disc = BsaDiscovery.DiscoverInDirectory(Path.Combine(_root, "Data Files"));
        var textures = BsaDiscovery.DiscoverInDirectory(Path.GetDirectoryName(texturesOnly)!);

        Assert.Equal([ArchivePath], disc.MeshesBsaPaths);
        Assert.Equal([ArchivePath], disc.TexturesBsaPaths);
        Assert.Equal(Path.Combine(_root, "Data Files"), disc.DataDirectory);
        Assert.Empty(textures.MeshesBsaPaths);
        Assert.Equal([texturesOnly], textures.TexturesBsaPaths);
    }

    /// <summary>
    ///     Tier 3 fills only the hashes the build left without a candidate: a reference name for the never-named
    ///     texture is taken, one for the chair (which the master names) is not, and one for the colliding hash is not.
    /// </summary>
    [Fact]
    public void ReferenceNamesFillOnlyTheHashesTheBuildLeftOpen()
    {
        WriteDisc();
        using var archive = new BsaExtractor(ArchivePath);
        var reference = new Tes3ReferenceArchive("PC.bsa", [Never, @"MESHES\A\CHAIR.NIF", @"meshes\xvaw.nif"]);

        var names = Tes3ArchiveNamer.NameFromInstall(archive, [reference]);

        var byPath = names.Entries.OfType<Tes3EntryName>().ToDictionary(static name => name.Path);
        Assert.Equal(new Tes3NameOrigin(3, "reference archive", "PC.bsa"), byPath[Never].Origin);
        Assert.Equal(1, byPath[Chair].Origin.Tier);
        Assert.False(byPath.ContainsKey(@"MESHES\A\CHAIR.NIF"));
        Assert.Equal(2, Assert.Single(names.Conflicts).Candidates.Count);
        Assert.Equal(11, names.Named);
    }

    /// <summary>
    ///     The virtual file system lists the derived names and reads through them. Near miss: walking the parsed
    ///     records lists only the <c>unknown_</c> forms.
    /// </summary>
    [Fact]
    public void TheFileSystemListsAndReadsTheDerivedNames()
    {
        WriteDisc();
        using var filesystem = GameFileSystem.OpenArchive(ArchivePath);

        var paths = filesystem.EnumerateFiles().Select(static entry => entry.Path).ToList();

        Assert.Equal(Entries.Length, paths.Count);
        Assert.Contains(Chair, paths);
        Assert.Contains(LevelUp, paths);
        Assert.Equal(Entries[0].Payload, filesystem.TryReadAllBytes(Chair));
        Assert.Equal(Entries[2].Payload, filesystem.TryReadAllBytes(@"MESHES/A/XCHAIR.NIF"));
    }

    /// <summary>
    ///     The scanner finds what the investigation's regular expression finds: the earliest start within 200
    ///     characters, a stop at the first extension no letter or digit follows, a restart after each match, and no
    ///     match across a non-printable byte or with nothing before the dot.
    /// </summary>
    [Fact]
    public void TheScannerFindsThePathStringsTheRegularExpressionFinds()
    {
        var text = "\u0001a.nif.kf\u0001x.NIFty a.dds\u0001.nif\u0001b.kf9\u0001" + new string('a', 250) +
                   ".bmp\u0001c.Tga";
        var data = Encoding.Latin1.GetBytes(text);

        var found = Tes3ArchiveNamer.ScanPathStrings(data, 0, data.Length).Select(static match => match.Text).ToList();

        Assert.Equal(["a.nif", "x.NIFty a.dds", new string('a', 200) + ".bmp", "c.Tga"], found);
        Assert.Equal(["a.nif"], Tes3ArchiveNamer.ScanPathStrings(data, 0, 8).Select(static match => match.Text));
    }
}
