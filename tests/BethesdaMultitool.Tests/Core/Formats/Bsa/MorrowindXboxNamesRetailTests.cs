using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Naming;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bsa;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the hash lookup and the derived names on the two Morrowind Xbox builds,
///     with the PC Steam build's Morrowind, Tribunal and Bloodmoon archives as the oracle (their stored name and hash
///     pairs, read here byte by byte, independently of the parser). Every expected value was computed by the
///     package's step-for-step mirror over the same files (console-morrowind-xbox-names-20261022,
///     receipts/out/tes3_receipts.txt), and agrees with the verified investigation (re-console-builds-20261022,
///     morrowind-xbox REPORT.md section 1).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class MorrowindXboxNamesRetailTests
{
    private const string PcDataFiles =
        @"Builds\The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)\Data Files";
    private const ulong SnowHash = 0x682F16085ED0B384UL;
    private const ulong FernHash = 0x6871102F877EA9BBUL;

    private static readonly string[] PcArchives = ["Morrowind.bsa", "Tribunal.bsa", "Bloodmoon.bsa"];

    /// <summary>A NiSourceTexture block's type string as a NIF stores it: its u32 length (15), then the name.</summary>
    private static readonly byte[] SourceTextureTag = [0x0F, 0, 0, 0, .. "NiSourceTexture"u8.ToArray()];

    private static string Build(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = build == "2002"
            ? RealAssetPaths.Consoles.MorrowindXboxBuild()
            : RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Morrowind Xbox build (" + build + ")"));
        return Path.Combine(root, "Data Files", "Morrowind.bsa");
    }

    private static string PcArchive(string name)
    {
        var path = RealAssetPaths.SampleFile(Path.Combine(PcDataFiles, name));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(Path.Combine(PcDataFiles, name)));
        return path;
    }

    /// <summary>
    ///     The hash reproduces every name and hash pair the three PC archives store: 13,809 of 13,809 (the near misses
    ///     on the same pairs score 0, 0, 0, 6,604 and 3,020; the synthetic Tes3BsaHashTests name them).
    /// </summary>
    [Fact]
    public void TheHashReproducesEveryPairThePcArchivesStore()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var pairs = PcArchives.SelectMany(name => StoredPairs(PcArchive(name))).ToList();

        Assert.Equal(13_809, pairs.Count);
        Assert.All(pairs, static pair => Assert.Equal(pair.Hash, Tes3BsaHash.Compute(pair.Name)));
    }

    /// <summary>
    ///     Every distinct model the master authors (MODL to its first NUL, <c>/</c> as <c>\</c>, trimmed, lower case),
    ///     asked for as the world view asks (<c>meshes\</c> + MODL), resolves by hash: 5,136 of 5,235 and 6,454 of
    ///     6,613, the rest the X-model and missing models the investigation lists. Near miss: by path, none does.
    /// </summary>
    [Theory]
    [InlineData("2002", 5_235, 5_136)]
    [InlineData("GOTY", 6_613, 6_454)]
    public void ModelRequestsResolveByHash(string build, int distinct, int found)
    {
        var archive = Build(build);
        var models = ModelStrings(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(archive)!, "Morrowind.esm")));
        using var reader = ArchiveReader.Open(archive);

        Assert.Equal(distinct, models.Count);
        Assert.Equal(found, models.Count(model => reader.FindEntry(@"meshes\" + model) is not null));
    }

    /// <summary>
    ///     Every texture name the archive's own NIFs hold (NiSourceTexture external file names, lower case), asked for
    ///     as the renderer asks (NifTexturePathUtility.Normalize, then its any-extension <c>.dds</c> retry) through the
    ///     archive's texture index, resolves by hash: 3,515 of 3,556 and 4,369 of 4,412.
    /// </summary>
    [Theory]
    [InlineData("2002", 3_556, 3_515)]
    [InlineData("GOTY", 4_412, 4_369)]
    public void NifTextureRequestsResolveThroughTheTextureIndex(string build, int distinct, int found)
    {
        using var reader = ArchiveReader.Open(Build(build));
        var archive = reader.Bsa;
        Assert.NotNull(archive);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in archive.AllFiles.Where(static record => record.PayloadExtension is ".nif" or ".kf"))
        {
            foreach (var name in NifTextureNames(reader.AsBsaExtractor!.ExtractFile(record)))
            {
                names.Add(name.ToLowerInvariant().Replace('/', '\\'));
            }
        }

        var index = reader.GetBsaFileIndex();
        var resolved = names.Count(name =>
        {
            var normalized = NifTexturePathUtility.Normalize(name);
            return index.ContainsKey(normalized) ||
                   (NifTexturePathUtility.TrySwapToDdsExtension(normalized, out var dds) && index.ContainsKey(dds));
        });

        Assert.Equal(distinct, names.Count);
        Assert.Equal(found, resolved);
    }

    /// <summary>
    ///     The build names its archive: 10,256 of 10,954 (9,847 by its own strings, 409 by twin and format rules) and
    ///     12,676 of 13,553 (12,148 and 528), no hash reached by two candidates, and not one name that disagrees with
    ///     the PC archives' stored name for the same hash (10,239 and 12,657 agree; 17 and 19 have no PC name). Every
    ///     name's extension is its payload's, and the listing carries exactly the names. Of the rule names, 190 and 300
    ///     are the X files of models with no plain file, counted outside the app
    ///     (TestOutput/matrix-plan-20261116/MW-XBOX-NAMES-X/oracle/xnames.py).
    /// </summary>
    [Theory]
    [InlineData("2002", 10_954, 10_256, 9_847, 409, 10_239, 17)]
    [InlineData("GOTY", 13_553, 12_676, 12_148, 528, 12_657, 19)]
    public void TheBuildNamesItsArchive(
        string build, int entries, int named, int ownStrings, int rules, int agree, int withoutPcName)
    {
        var archive = Build(build);
        var pcNames = PcArchives.SelectMany(name => StoredPairs(PcArchive(name)))
            .ToLookup(static pair => pair.Hash, static pair => pair.Name.ToLowerInvariant());
        using var reader = ArchiveReader.Open(archive);
        var records = reader.Bsa!.AllFiles.ToList();

        var names = Assert.IsType<BsaBackend>(reader.Backend).NamelessNames;

        Assert.NotNull(names);
        Assert.Equal(entries, records.Count);
        Assert.Equal(named, names.Named);
        Assert.Equal(ownStrings, names.NamedByTier(1));
        Assert.Equal(rules, names.NamedByTier(2));
        Assert.Empty(names.Conflicts);
        var compared = records.Select((record, index) => (Record: record, Name: names.Entries[index]))
            .Where(static pair => pair.Name is not null).ToList();
        var disagreeing = compared.Where(pair => pcNames.Contains(pair.Record.NameHash) &&
                                                 !pcNames[pair.Record.NameHash].Contains(pair.Name!.Path)).ToList();
        Assert.Empty(disagreeing.Select(static pair => pair.Name!.Path));
        Assert.Equal(agree, compared.Count(pair => pcNames.Contains(pair.Record.NameHash)));
        Assert.Equal(withoutPcName, compared.Count(pair => !pcNames.Contains(pair.Record.NameHash)));
        Assert.All(compared, static pair =>
            Assert.Equal(pair.Record.PayloadExtension, Path.GetExtension(pair.Name!.Path)));
        Assert.Equal(named,
            reader.ListFiles().Count(static entry => !entry.FullPath.StartsWith("unknown_", StringComparison.Ordinal)));
    }

    /// <summary>
    ///     With the PC archives as tier 3 only 12 and 15 entries stay unnamed, listing by hash and payload extension.
    ///     Game of the Year's snow entry, which no string of its build names, takes <c>meshes\snow.nif</c> from
    ///     Bloodmoon.bsa, though a request for <c>meshes\xvaw.nif</c> reaches it too; its fern (0x6871102F877EA9BB)
    ///     stays unnamed and lists as a .nif. (The investigation's report counts 11 and 12; its own breakdown of the
    ///     2002 remainder, 1 NIF and 8 + 3 DDS, is the 12 measured here.)
    /// </summary>
    [Theory]
    [InlineData("2002", 12)]
    [InlineData("GOTY", 15)]
    public void ThePcArchivesAsTierThreeLeaveTheseUnnamed(string build, int unnamed)
    {
        var archive = Build(build);
        var references = PcArchives
            .Select(name => Tes3ArchiveNamer.ReferenceFrom(MorrowindBsaParser.Parse(PcArchive(name))))
            .ToList();
        using var extractor = new BsaExtractor(archive);
        var records = extractor.Archive.AllFiles.ToList();

        var names = Tes3ArchiveNamer.NameFromInstall(extractor, references);

        Assert.Equal(unnamed, names.Entries.Count(static name => name is null));
        Assert.Empty(names.Conflicts);
        if (build != "GOTY")
        {
            Assert.DoesNotContain(records, static record => record.NameHash == SnowHash);
            return;
        }

        var snow = records.FindIndex(static record => record.NameHash == SnowHash);
        Assert.Equal(new Tes3EntryName(@"meshes\snow.nif", new Tes3NameOrigin(3, "reference archive", "Bloodmoon.bsa")),
            names.Entries[snow]);
        Assert.Null(Tes3ArchiveNamer.NameFromInstall(extractor).Entries[snow]);
        var fern = records.FindIndex(static record => record.NameHash == FernHash);
        Assert.Null(names.Entries[fern]);
        Assert.Equal("unknown_6871102F877EA9BB.nif", names.PathOf(fern, records[fern]));
        using var reader = ArchiveReader.Open(archive);
        Assert.Equal(SnowHash, Assert.IsType<BsaFileRecord>(reader.FindEntry(@"meshes\xvaw.nif")!.Record).NameHash);
    }

    /// <summary>
    ///     Discovery finds the nameless archive as both a mesh and a texture archive, by the extensions its payloads
    ///     imply (5,696 NIF, 97 KF and 5,161 DDS payloads; 7,158, 162 and 6,233), and names Data Files as the loose
    ///     root, so the world view and the NPC browser mount it. Near miss: content flags and folder names, the rule
    ///     for every other archive, find neither, and discovery returned nothing.
    /// </summary>
    [Theory]
    [InlineData("2002")]
    [InlineData("GOTY")]
    public void DiscoveryFindsTheArchiveForMeshesAndTextures(string build)
    {
        var archive = Path.GetFullPath(Build(build));
        var dataFiles = Path.GetDirectoryName(archive)!;

        var discovery = BsaDiscovery.DiscoverInDirectory(dataFiles);

        Assert.Equal([archive], discovery.MeshesBsaPaths);
        Assert.Equal([archive], discovery.TexturesBsaPaths);
        Assert.Equal(dataFiles, discovery.DataDirectory);
    }

    /// <summary>
    ///     The virtual file system lists every entry once under its derived name and reads through it: entry 0 is
    ///     <c>meshes\m\probe_journeyman_01.nif</c>, 6,196 bytes opening <c>NetImmerse</c>.
    /// </summary>
    [Theory]
    [InlineData("2002", 10_954)]
    [InlineData("GOTY", 13_553)]
    public void TheFileSystemListsAndReadsTheDerivedNames(string build, int entries)
    {
        using var filesystem = GameFileSystem.OpenArchive(Build(build));

        var paths = filesystem.EnumerateFiles().Select(static entry => entry.Path).ToList();
        var probe = filesystem.TryReadAllBytes(@"meshes\m\probe_journeyman_01.nif");

        Assert.Equal(entries, paths.Count);
        Assert.Contains(@"meshes\m\probe_journeyman_01.nif", paths);
        Assert.NotNull(probe);
        Assert.Equal(6_196, probe.Length);
        Assert.Equal("NetImmerse", Encoding.ASCII.GetString(probe, 0, 10));
    }

    /// <summary>A PC archive's stored (name, hash) pairs, read from its header region alone.</summary>
    private static List<(string Name, ulong Hash)> StoredPairs(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var header = new byte[12];
        stream.ReadExactly(header);
        var hashOffset = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
        var count = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(8));
        var bytes = new byte[12 + hashOffset + 8 * count];
        header.CopyTo(bytes, 0);
        stream.ReadExactly(bytes.AsSpan(12));
        var namesStart = 12 + 12 * count;
        var hashes = 12 + hashOffset;
        var pairs = new List<(string Name, ulong Hash)>(count);
        for (var i = 0; i < count; i++)
        {
            var start = namesStart + BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12 + 8 * count + 4 * i));
            var end = Array.IndexOf(bytes, (byte)0, start);
            ulong high = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(hashes + 8 * i));
            ulong low = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(hashes + 8 * i + 4));
            pairs.Add((Encoding.ASCII.GetString(bytes, start, end - start), (high << 32) | low));
        }

        return pairs;
    }

    /// <summary>
    ///     The distinct MODL strings of a TES3 master (to the first NUL, <c>/</c> as <c>\</c>, trimmed, lower case,
    ///     non-empty), walking records (tag, u32 size, 8 header bytes) and their subrecords (tag, u32 size, data).
    /// </summary>
    private static HashSet<string> ModelStrings(byte[] master)
    {
        var models = new HashSet<string>(StringComparer.Ordinal);
        var position = 0;
        while (position + 16 <= master.Length)
        {
            var bodyEnd = (int)Math.Min(master.Length,
                position + 16L + BinaryPrimitives.ReadUInt32LittleEndian(master.AsSpan(position + 4)));
            var subrecord = position + 16;
            while (subrecord + 8 <= bodyEnd)
            {
                var length = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(master.AsSpan(subrecord + 4)),
                    (uint)(master.Length - subrecord - 8));
                if (master.AsSpan(subrecord, 4).SequenceEqual("MODL"u8))
                {
                    var data = master.AsSpan(subrecord + 8, length);
                    var nul = data.IndexOf((byte)0);
                    var model = Encoding.Latin1.GetString(nul < 0 ? data : data[..nul])
                        .Replace('/', '\\').Trim().ToLowerInvariant();
                    if (model.Length > 0)
                    {
                        models.Add(model);
                    }
                }

                subrecord += 8 + length;
            }

            position = bodyEnd;
        }

        return models;
    }

    /// <summary>
    ///     The external file names of a TES3 NIF's NiSourceTexture blocks, as the investigation's verifier read them:
    ///     after the block type, the u32-prefixed name, two u32 links, then a use-external byte of 1 and the
    ///     u32-prefixed file name (1 to 259 characters).
    /// </summary>
    private static List<string> NifTextureNames(byte[] data)
    {
        var names = new List<string>();
        var from = 0;
        while (from < data.Length)
        {
            var found = data.AsSpan(from).IndexOf(SourceTextureTag);
            if (found < 0)
            {
                break;
            }

            var tag = from + found;
            from = tag + 1;
            var nameLength = tag + SourceTextureTag.Length;
            if (nameLength + 4 > data.Length)
            {
                continue;
            }

            var useExternal = nameLength + 4L + BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(nameLength)) + 8;
            if (useExternal + 5 > data.Length || data[useExternal] != 1)
            {
                continue;
            }

            var length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan((int)useExternal + 1));
            if (length is > 0 and < 260)
            {
                var start = (int)useExternal + 5;
                names.Add(Encoding.Latin1.GetString(data, start, (int)Math.Min(length, data.Length - start)));
            }
        }

        return names;
    }
}
