using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     A measurement, never a gate (PSP-CLUMP package P0, PSP-CENSUS): the census of the Oblivion PSP GR.ARC members
///     that the lane's design (TestOutput/mobile-20261111/PSP-CLUMP/design/MEASURE-REQUESTS.md, M1 to M12) needs before
///     its packages are staged. Per build it reads the pack twice with today's readers, one entry's bytes at a time (pass
///     A: the raster-name index, sizes, the strict and the flat reads; pass B: every CLUMP and RWS resource as a model,
///     its texture names against the chain the design's section 6 builds, the content probes), and prints the lines the
///     requests specify. It asserts nothing about the counts: a reader that refuses or throws on a member is counted and
///     printed, never thrown. Every line goes to the test output and to one text file per build in a new folder under the
///     system temp path, whose full name is the last line printed. Explicit, and needs <c>RUN_BUCKET_B=1</c>.
///     Since the member model reader, M9 probes each model as the member source serves it (OblivionPspMemberSource's
///     media type): bmt.oblivionpsp.clump claims every model and no other reader any; M9B probes the bare bytes (no
///     media type, the pass M9 was before that reader), where no reader claims one. A served claim of the new reader is
///     counted, not sampled; each M9S row names its pass (served or bare) after the build.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Trait("Category", TestCategories.Tool)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class OblivionPspMemberCensusTool(ITestOutputHelper output)
{
    /// <summary>A member larger than this is not read (none in retail: the largest is a zone of 6,363,052 bytes).</summary>
    private const long MemberBound = 64L * 1024 * 1024;

    /// <summary>The Assets probe cap M7 counts members against.</summary>
    private const long ProbeCapBytes = 4L * 1024 * 1024;

    /// <summary>The frame extension type of RenderWare's HAnim plugin.</summary>
    private const uint HAnimPlugin = 0x11E;

    /// <summary>The source id of the probe candidates' addresses.</summary>
    private const string SourceId = "psp-census";

    private const int M2SampleBound = 20;
    private const int M2OtherEntriesBound = 4;
    private const int M4SampleBound = 30;
    private const int M9SampleBound = 10;
    private const int M10SampleBound = 20;
    private const int M11SampleBound = 20;
    private const int M11ErrorCharacters = 160;
    private const int M11PairBound = 200;
    private const int M12PairSampleBound = 40;

    /// <summary>M12P: the decoded RGBA budget of one compared raster (the sampled raster chunks are at most 16,592 bytes).</summary>
    private const long M12DecodeBudgetBytes = 4L * 1024 * 1024;
    private const int M10KindBound = 500;

    private const string FamilyZone = "zone";
    private const string FamilyPersistent = "persistent";
    private const string FamilyClass = "class";
    private const string FamilyNoRegistry = "noregistry";
    private const string FamilyOther = "other";
    private const string PlacementDrawn = "drawn";
    private const string PlacementData = "data";
    private const string PlacementUnattached = "unattached";
    private const string PlacementNone = "-";

    /// <summary>The six retail prototype builds, by date.</summary>
    private static readonly string[] Builds = ["2006-6-9", "2006-11-21", "2007-1-11", "2007-1-31", "2007-2-1", "2007-4-27"];

    /// <summary>The real file extensions of M10's name rule, compared with ASCII a..z folded.</summary>
    private static readonly string[] RealExtensions = ["jpg", "jpeg", "png", "xml", "sdb", "log", "db", "txd"];

    private static readonly char[] Slashes = ['/', '\\'];

    private static readonly char[] InvalidFileChars = Path.GetInvalidFileNameChars();

    /// <summary>One new folder per process run, shared by every case of the class.</summary>
    private static readonly Lazy<string> OutputFolder =
        new(() => Directory.CreateTempSubdirectory("bmt-psp-member-census-").FullName);

    /// <summary>Prints M1 to M12 for one build (see the type summary).</summary>
    /// <param name="date">The build's date, as the corpus names it.</param>
    [Theory(Explicit = true)]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void Census(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        var token = TestContext.Current.CancellationToken;
        var lines = new List<string>();
        using (var install = OblivionPspWorldInstall.Open(root!))
        {
            var census = new BuildCensus(date, install, token);
            census.Run();
            census.Print(lines);
        }

        Publish(lines, "census-" + date + ".txt");
    }

    /// <summary>
    ///     M5X: payload sharing across the six builds, recomputed here one pack at a time (the order of the theory's cases
    ///     is not guaranteed), so it needs all six builds.
    /// </summary>
    [Fact(Explicit = true)]
    public void AcrossBuilds()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var roots = new List<string>(Builds.Length);
        foreach (var date in Builds)
        {
            var root = RealAssetPaths.Travels.OblivionPspBuild(date);
            Assert.SkipWhen(root is null,
                RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date + " (M5X needs all six builds)"));
            roots.Add(root!);
        }

        var buildsByPayload = new Dictionary<string, int>(StringComparer.Ordinal);
        // Bound: the six builds, one pack open at a time.
        foreach (var root in roots)
        {
            var hashes = new HashSet<string>(StringComparer.Ordinal);
            using var install = OblivionPspWorldInstall.Open(root);
            CollectPayloadHashes(install, hashes, token);
            foreach (var hash in hashes)
            {
                buildsByPayload[hash] = buildsByPayload.GetValueOrDefault(hash) + 1;
            }
        }

        List<string> lines =
        [
            Row("M5X", Kv("distinctPayloadsAllBuilds", buildsByPayload.Count),
                Kv("inTwoOrMoreBuilds", buildsByPayload.Values.Count(static count => count >= 2)),
                Kv("inAllSixBuilds", buildsByPayload.Values.Count(static count => count == Builds.Length)))
        ];
        Publish(lines, "census-across-builds.txt");
    }

    /// <summary>Writes the lines to the test output and to one file, then the folder's full name as the last line.</summary>
    private void Publish(List<string> lines, string fileName)
    {
        var folder = OutputFolder.Value;
        File.WriteAllLines(Path.Combine(folder, fileName), lines);
        foreach (var line in lines)
        {
            output.WriteLine(line);
        }

        output.WriteLine(folder);
    }

    /// <summary>The SHA-256 of every model's CLUMP chunk in a pack (M5X).</summary>
    private static void CollectPayloadHashes(OblivionPspWorldInstall install, HashSet<string> hashes,
        CancellationToken token)
    {
        // Bound: the pack's own entries (at most 138 per retail pack), one entry's bytes held at a time.
        foreach (var entry in install.Archive.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.Size > MemberBound)
            {
                continue;
            }

            var bytes = install.Read(entry);
            if (FirstChunk(bytes) == RwChunk.TextureDictionary)
            {
                continue;
            }

            var content = TryStrict(bytes, out _);
            if (content is null)
            {
                continue;
            }

            // Bound: the entry's resources.
            foreach (var resource in content.Resources)
            {
                if (!IsClump(resource) && !IsRws(resource))
                {
                    continue;
                }

                var slice = Slice(bytes, resource);
                if (slice.Kind is SliceKind.Clump or SliceKind.RwsClump)
                {
                    hashes.Add(Convert.ToHexString(SHA256.HashData(bytes.AsSpan(slice.Offset, slice.Length))));
                }
            }
        }
    }

    private static uint? FirstChunk(byte[] bytes)
    {
        return bytes.Length >= sizeof(uint) ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : null;
    }

    private static bool IsClump(OblivionPspResourceWrapper resource)
    {
        return string.Equals(resource.TypeName, OblivionPspResourceWrapper.ClumpType, StringComparison.Ordinal);
    }

    private static bool IsRws(OblivionPspResourceWrapper resource)
    {
        return string.Equals(resource.TypeName, OblivionPspPlacementRules.RwsType, StringComparison.Ordinal);
    }

    private static bool IsDictionary(OblivionPspResourceWrapper resource)
    {
        return string.Equals(resource.TypeName, OblivionPspResourceWrapper.TextureDictionaryType,
            StringComparison.Ordinal);
    }

    /// <summary>The strict entry read; an exception is a refusal with its type and message.</summary>
    private static OblivionPspEntryContent? TryStrict(byte[] bytes, out string? error)
    {
        try
        {
            return OblivionPspEntryContent.TryRead(bytes, out error);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            error = exception.GetType().Name + ": " + exception.Message;
            return null;
        }
    }

    /// <summary>The flat (lenient) wrapper count; 0 when the walk throws.</summary>
    private static int FlatCount(byte[] bytes)
    {
        try
        {
            return OblivionPspResourceReader.ReadResources(bytes).Count;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return 0;
        }
    }

    /// <summary>The model bytes of a CLUMP or RWS resource: the CLUMP payload, or the RWS stream's first CLUMP chunk.</summary>
    private static ModelSlice Slice(byte[] bytes, OblivionPspResourceWrapper resource)
    {
        if (IsClump(resource))
        {
            return new ModelSlice(SliceKind.Clump, resource.PayloadOffset, resource.PayloadLength, null);
        }

        OblivionPspRwsStream? stream;
        try
        {
            stream = OblivionPspRwsStream.TryRead(bytes.AsSpan(resource.PayloadOffset, resource.PayloadLength), out _);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            stream = null;
        }

        if (stream is null)
        {
            return new ModelSlice(SliceKind.RwsUnread, 0, 0, null);
        }

        if (stream.FirstClump is not { } chunk)
        {
            return new ModelSlice(SliceKind.RwsNoClump, 0, 0, stream);
        }

        return new ModelSlice(SliceKind.RwsClump, resource.PayloadOffset + chunk.HeaderOffset, chunk.Length, stream);
    }

    /// <summary>The strict clump read the zone path uses; a refusal or an exception is null.</summary>
    private static RwClump? TryClump(ReadOnlySpan<byte> model)
    {
        try
        {
            return RwClumpReader.TryRead(model, RwClumpNormalPolicy.AllowNonfinite, out _);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>A raster's decoded picture under the M12P budget; a refusal or an exception is null.</summary>
    private static RwPspTexture? TryPicture(RwPspTextureDictionaryRaster raster)
    {
        try
        {
            return raster.TryDecode(M12DecodeBudgetBytes, out _);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    private static string Row(params string[] fields)
    {
        return string.Join('|', fields);
    }

    private static string N(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Kv(string key, long value)
    {
        return key + "=" + N(value);
    }

    /// <summary>A text field: '|' and control characters become spaces.</summary>
    private static string Clean(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var characters = text.ToCharArray();
        for (var index = 0; index < characters.Length; index++)
        {
            if (characters[index] == '|' || char.IsControl(characters[index]))
            {
                characters[index] = ' ';
            }
        }

        return new string(characters);
    }

    /// <summary>A text field, "-" when empty.</summary>
    private static string Dash(string? text)
    {
        return string.IsNullOrEmpty(text) ? "-" : Clean(text);
    }

    /// <summary>The authoring path's last segment (split on both slashes) without its extension.</summary>
    private static string Stem(string path)
    {
        var leaf = path[(path.LastIndexOfAny(Slashes) + 1)..];
        var dot = leaf.LastIndexOf('.');
        return dot > 0 ? leaf[..dot] : leaf;
    }

    /// <summary>M10's name class: "ext" for one of the real extensions, else "rw".</summary>
    private static string NameClass(string name)
    {
        var dot = name.LastIndexOf('.');
        return dot >= 0 && RealExtensions.Contains(name[(dot + 1)..], OblivionPspTextureNameComparer.Instance)
            ? "ext"
            : "rw";
    }

    /// <summary>M10's payload class by the first chunk.</summary>
    private static string PayloadClass(uint? first)
    {
        return first switch
        {
            OblivionPspResourceReader.ClassRegistryChunk or OblivionPspResourceReader.NamedResourceChunk => "entry",
            RwChunk.TextureDictionary => "txd",
            _ => "other"
        };
    }

    private static long[] Counter(SortedDictionary<string, long[]> table, string key, int width)
    {
        if (!table.TryGetValue(key, out var counts))
        {
            counts = new long[width];
            table.Add(key, counts);
        }

        return counts;
    }

    private static void Tally(Dictionary<string, int> counts, string? value)
    {
        if (!string.IsNullOrEmpty(value))
        {
            counts[value] = counts.GetValueOrDefault(value) + 1;
        }
    }

    /// <summary>A probe address: the design's <c>member/NNNN.clump|rws</c>, or the entry index when the name is no path.</summary>
    private static AssetReference Address(OblivionPspArchiveEntry entry, int ordinal, bool rws)
    {
        var leaf = ordinal.ToString("D4", CultureInfo.InvariantCulture) + (rws ? ".rws" : ".clump");
        try
        {
            return new AssetReference(SourceId, entry.Name + "/" + leaf);
        }
        catch (ArgumentException)
        {
            return new AssetReference(SourceId,
                "entry" + entry.Index.ToString("D4", CultureInfo.InvariantCulture) + "/" + leaf);
        }
    }

    private enum SliceKind
    {
        Clump,
        RwsClump,
        RwsNoClump,
        RwsUnread
    }

    /// <summary>Where a model's CLUMP chunk sits in the entry's bytes.</summary>
    private readonly record struct ModelSlice(SliceKind Kind, int Offset, int Length, OblivionPspRwsStream? Stream);

    /// <summary>One texture dictionary resource of a member: its resource ordinal (-1 for a loose entry) and names.</summary>
    private sealed record DictionaryRecord(int ResourceOrdinal, HashSet<string> Names);

    /// <summary>What pass A keeps of one member.</summary>
    private sealed class MemberRecord(OblivionPspArchiveEntry entry)
    {
        public OblivionPspArchiveEntry Entry { get; } = entry;

        public bool Skipped { get; set; }

        public uint? FirstChunk { get; set; }

        public bool IsZone { get; set; }

        public bool StrictAttempted { get; set; }

        public bool StrictRead { get; set; }

        public bool HasRegistry { get; set; }

        public string? StrictError { get; set; }

        public int FlatWrappers { get; set; }

        public int StrictWrappers { get; set; }

        public string Family { get; set; } = FamilyOther;

        /// <summary>The texture dictionaries in stored order: index i is the chain's own dictionary i.</summary>
        public List<DictionaryRecord> Dictionaries { get; } = [];

        /// <summary>CLUMP resources and RWS resources with a CLUMP (pass B).</summary>
        public int Models { get; set; }
    }

    /// <summary>The census of one build (see the type summary).</summary>
    private sealed class BuildCensus
    {
        private readonly string _build;
        private readonly OblivionPspWorldInstall _install;
        private readonly CancellationToken _token;
        private readonly OblivionPspPersistentStreamList? _row;
        private readonly OblivionPspPersistentDictionaries _persistent;
        private readonly IReadOnlyList<ModelSourceRegistration> _readers;
        private readonly List<MemberRecord> _members = [];
        private readonly Dictionary<string, SortedSet<string>> _rasterIndex = new(OblivionPspTextureNameComparer.Instance);
        private readonly List<string> _over = [];

        private readonly SortedDictionary<string, long[]> _m1 = new(StringComparer.Ordinal);
        private long _modelsTotal;

        private readonly SortedDictionary<string, long[]> _m2 = new(StringComparer.Ordinal);
        private readonly List<string> _m2Samples = [];
        private long _m2More;

        private readonly SortedDictionary<string, long> _types = new(StringComparer.Ordinal);

        private long _named;
        private long _withPath;
        private long _withStem;
        private long _withEntity;
        private long _dupName;
        private long _dupStem;
        private long _dupEntity;
        private readonly List<string> _m4Samples = [];
        private long _m4More;

        private readonly Dictionary<Guid, HashSet<int>> _guids = new();
        private readonly Dictionary<string, HashSet<int>> _payloads = new(StringComparer.Ordinal);

        private readonly SortedDictionary<string, long[]> _m6 = new(StringComparer.Ordinal);
        private readonly SortedDictionary<uint, long> _attachmentTypes = new();
        private long _rws;
        private long _rwsNoClump;
        private long _rwsUnread;
        private long _rws1B;
        private long _rws2B;
        private long _rws23;
        private long _rwsMultiClump;

        /// <summary>M2: the members whose chain M2 has already counted (one count per chain).</summary>
        private readonly HashSet<int> _m2Chains = [];

        /// <summary>M4L: members in which the outcome A label, resp. the outcome B label, repeats.</summary>
        private long _tierADup;
        private long _tierBDup;

        private long _maxTriangles;
        private long _maxVertices;
        private long _maxMaterials;
        private long _maxNames;
        private long _maxAdmission;
        private long _maxModelBytes;

        private readonly long[] _claims;
        private long _probeThrew;
        private readonly long[] _bareClaims;
        private long _bareProbeThrew;
        private readonly List<string> _m9Samples = [];
        private long _m9More;

        /// <summary>
        ///     M12 per persistent stream entry index, thirteen counts: 0 before, 1 only after, 2 elsewhere, 3 unbound, 4 only
        ///     by later streams, 5 first bound by a later stream; then M12P for the names of count 5: 6 the same chunk
        ///     bytes, 7 different chunk bytes, 8 no candidate under the load-time rule, 9 the same decoded pixels, 10
        ///     different pixels at the same size, 11 a different size, 12 not decoded.
        /// </summary>
        private readonly Dictionary<int, long[]> _m12 = new();

        /// <summary>M12P: the names whose two rasters differ, at most <see cref="M12PairSampleBound" /> lines.</summary>
        private readonly List<string> _m12pSamples = [];
        private long _m12pMore;

        public BuildCensus(string build, OblivionPspWorldInstall install, CancellationToken token)
        {
            _build = build;
            _install = install;
            _token = token;
            _row = OblivionPspPersistentStreamTable.Retail.Match(install.Archive);
            _persistent = OblivionPspPersistentDictionaries.Read(install, OblivionPspPersistentStreamTable.Retail, token);
            _readers = BethesdaModelRegistration.CreateReaders().Registrations;
            _claims = new long[_readers.Count + 1];
            _bareClaims = new long[_readers.Count + 1];
        }

        public void Run()
        {
            PassA();
            PassB();
        }

        /// <summary>Pass A: sizes, first chunks, the strict and flat reads, the dictionaries and the raster-name index.</summary>
        private void PassA()
        {
            // Bound: the pack's own entries (at most 138 per retail pack), one entry's bytes held at a time.
            foreach (var entry in _install.Archive.Entries)
            {
                _token.ThrowIfCancellationRequested();
                var member = new MemberRecord(entry);
                _members.Add(member);
                if (entry.Size > MemberBound)
                {
                    member.Skipped = true;
                    _over.Add(Row("M7", _build, Clean(entry.Name) + ":" + N(entry.Size), "over"));
                    continue;
                }

                var bytes = _install.Read(entry);
                member.FirstChunk = FirstChunk(bytes);
                member.FlatWrappers = FlatCount(bytes);
                member.IsZone = OblivionPspWorldCatalogBuilder.DeclaresZone(bytes, out _);
                if (member.FirstChunk == RwChunk.TextureDictionary)
                {
                    IndexDictionary(member, -1, ReadLoose(entry, bytes, out _));
                }
                else
                {
                    ReadStrict(member, bytes);
                }

                member.Family = FamilyOf(member);
            }
        }

        private void ReadStrict(MemberRecord member, byte[] bytes)
        {
            member.StrictAttempted = true;
            var content = TryStrict(bytes, out var error);
            if (content is null)
            {
                member.StrictError = error ?? "no reason given";
                return;
            }

            member.StrictRead = true;
            member.HasRegistry = content.Registry is not null;
            member.StrictWrappers = content.Resources.Count;
            // Bound: the entry's resources.
            for (var ordinal = 0; ordinal < content.Resources.Count; ordinal++)
            {
                var resource = content.Resources[ordinal];
                var type = resource.TypeName.Length == 0 ? "-" : Clean(resource.TypeName);
                _types[type] = _types.GetValueOrDefault(type) + 1;
                if (IsDictionary(resource))
                {
                    IndexDictionary(member, ordinal, ReadOwn(member.Entry, bytes, resource, out _));
                }
            }
        }

        private string FamilyOf(MemberRecord member)
        {
            var name = member.Entry.Name;
            if (member.IsZone)
            {
                return FamilyZone;
            }

            if (_row is not null && _row.LoadOrder.Contains(name, StringComparer.OrdinalIgnoreCase))
            {
                return FamilyPersistent;
            }

            if (name.StartsWith('C') && name.Contains("Behaviour", StringComparison.Ordinal) && name.Contains('.'))
            {
                return FamilyClass;
            }

            return member.StrictRead && !member.HasRegistry ? FamilyNoRegistry : FamilyOther;
        }

        private RwPspTextureDictionary? ReadOwn(OblivionPspArchiveEntry entry, byte[] bytes,
            OblivionPspResourceWrapper resource, out string? error)
        {
            try
            {
                return OblivionPspWorldTextures.ReadDictionary(_install, entry, bytes, resource, out error);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                error = exception.GetType().Name + ": " + exception.Message;
                return null;
            }
        }

        private RwPspTextureDictionary? ReadLoose(OblivionPspArchiveEntry entry, byte[] bytes, out string? error)
        {
            try
            {
                return OblivionPspWorldTextures.ReadLooseDictionary(_install, entry, bytes, out error);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                error = exception.GetType().Name + ": " + exception.Message;
                return null;
            }
        }

        private void IndexDictionary(MemberRecord member, int resourceOrdinal, RwPspTextureDictionary? dictionary)
        {
            var names = new HashSet<string>(OblivionPspTextureNameComparer.Instance);
            if (dictionary is not null)
            {
                // Bound: the dictionary's rasters (19,801 retail rasters over six builds).
                foreach (var raster in dictionary.Rasters)
                {
                    if (raster.ExactName is not { } name)
                    {
                        continue;
                    }

                    names.Add(name);
                    if (!_rasterIndex.TryGetValue(name, out var holders))
                    {
                        holders = new SortedSet<string>(StringComparer.Ordinal);
                        _rasterIndex.Add(name, holders);
                    }

                    holders.Add(member.Entry.Name);
                }
            }

            member.Dictionaries.Add(new DictionaryRecord(resourceOrdinal, names));
        }

        /// <summary>Pass B: every CLUMP and RWS resource of the strictly read members, the pack read again.</summary>
        private void PassB()
        {
            // Bound: the pack's own entries, one entry's bytes held at a time.
            foreach (var member in _members)
            {
                _token.ThrowIfCancellationRequested();
                if (!member.StrictRead)
                {
                    continue;
                }

                var bytes = _install.Read(member.Entry);
                var content = TryStrict(bytes, out _);
                if (content is null)
                {
                    continue;
                }

                ReadModels(member, bytes, content);
            }
        }

        private void ReadModels(MemberRecord member, byte[] bytes, OblivionPspEntryContent content)
        {
            var ordinals = new Dictionary<int, int>();
            for (var index = 0; index < content.Resources.Count; index++)
            {
                ordinals[content.Resources[index].BodyOffset] = index;
            }

            var placements = member.Family == FamilyZone ? Placements(content, ordinals) : null;
            var entityNames = FirstEntityNames(content, ordinals);
            var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var stems = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var entities = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var labelsA = new Dictionary<string, int>(StringComparer.Ordinal);
            var labelsB = new Dictionary<string, int>(StringComparer.Ordinal);
            OblivionPspTextureChain? chain = null;
            // Bound: the entry's resources.
            for (var ordinal = 0; ordinal < content.Resources.Count; ordinal++)
            {
                _token.ThrowIfCancellationRequested();
                var resource = content.Resources[ordinal];
                var rws = IsRws(resource);
                if (!IsClump(resource) && !rws)
                {
                    continue;
                }

                var placement = placements is null
                    ? PlacementNone
                    : placements.GetValueOrDefault(ordinal, PlacementUnattached);
                var m1 = Counter(_m1, member.Family + "|" + placement, 4);
                m1[rws ? 1 : 0]++;
                var slice = Slice(bytes, resource);
                if (rws)
                {
                    CountRws(slice);
                    if (slice.Kind is SliceKind.RwsNoClump or SliceKind.RwsUnread)
                    {
                        m1[2]++;
                        continue;
                    }
                }

                member.Models++;
                _modelsTotal++;
                ReadOnlySpan<byte> model = bytes.AsSpan(slice.Offset, slice.Length);
                var entityName = entityNames.GetValueOrDefault(ordinal);
                RecordIdentity(member, ordinal, resource, entityName);
                Tally(names, resource.Name);
                Tally(stems, Stem(resource.AuthoringPath));
                Tally(entities, entityName);
                Tally(labelsA, LabelA(resource, ordinal, rws, entityName));
                Tally(labelsB, LabelB(resource, ordinal, rws, entityName));
                _guids.TryAdd(resource.Guid, []);
                _guids[resource.Guid].Add(member.Entry.Index);
                var hash = Convert.ToHexString(SHA256.HashData(model));
                _payloads.TryAdd(hash, []);
                _payloads[hash].Add(member.Entry.Index);
                _maxModelBytes = Math.Max(_maxModelBytes, model.Length);
                ProbeModel(member.Entry, ordinal, rws, model);
                var clump = TryClump(model);
                if (clump is null)
                {
                    m1[3]++;
                    continue;
                }

                chain ??= BuildChain(member, bytes, content);
                Measure(member, ordinal, placement, clump, chain);
            }

            _dupName += names.Values.Any(static count => count > 1) ? 1 : 0;
            _dupStem += stems.Values.Any(static count => count > 1) ? 1 : 0;
            _dupEntity += entities.Values.Any(static count => count > 1) ? 1 : 0;
            _tierADup += labelsA.Values.Any(static count => count > 1) ? 1 : 0;
            _tierBDup += labelsB.Values.Any(static count => count > 1) ? 1 : 0;
        }

        /// <summary>
        ///     M4L, outcome A (DESIGN.md sections 4.1 and 5): the wrapper Name, else the authoring stem, else the first
        ///     attaching entity's name, else the role and ordinal ("clump 39"). Reading taken: the role of a model is
        ///     "clump" or "rws", the ordinal printed without padding, labels compared ordinally before any
        ///     " (resource N)" suffix.
        /// </summary>
        private static string LabelA(OblivionPspResourceWrapper resource, int ordinal, bool rws, string? entityName)
        {
            var stem = Stem(resource.AuthoringPath);
            if (resource.Name.Length > 0)
            {
                return resource.Name;
            }

            if (stem.Length > 0)
            {
                return stem;
            }

            return string.IsNullOrEmpty(entityName) ? RoleLabel(ordinal, rws) : entityName;
        }

        /// <summary>M4L, outcome B (DESIGN.md section 5): the entity name, else Name, else stem, else role and ordinal.</summary>
        private static string LabelB(OblivionPspResourceWrapper resource, int ordinal, bool rws, string? entityName)
        {
            if (!string.IsNullOrEmpty(entityName))
            {
                return entityName;
            }

            if (resource.Name.Length > 0)
            {
                return resource.Name;
            }

            var stem = Stem(resource.AuthoringPath);
            return stem.Length > 0 ? stem : RoleLabel(ordinal, rws);
        }

        private static string RoleLabel(int ordinal, bool rws)
        {
            return (rws ? "rws " : "clump ") + N(ordinal);
        }

        /// <summary>For a zone: a model chosen by a Drawn or SkyDome entity is drawn, by any other entity data.</summary>
        private static Dictionary<int, string> Placements(OblivionPspEntryContent content, Dictionary<int, int> ordinals)
        {
            var result = new Dictionary<int, string>();
            // Bound: the entry's entities.
            foreach (var entity in content.Entities)
            {
                var choice = OblivionPspPlacementRules.ChooseModel(entity, content.FindResource);
                if (choice is null || !ordinals.TryGetValue(choice.Resource.BodyOffset, out var ordinal))
                {
                    continue;
                }

                var role = OblivionPspPlacementRules.RoleOf(entity.ClassName);
                if (role is OblivionPspPlacementRole.Drawn or OblivionPspPlacementRole.SkyDome)
                {
                    result[ordinal] = PlacementDrawn;
                }
                else
                {
                    result.TryAdd(ordinal, PlacementData);
                }
            }

            return result;
        }

        /// <summary>Per resource ordinal, the CBaseBehaviour name of the first entity attaching it ("" for none).</summary>
        private static Dictionary<int, string> FirstEntityNames(OblivionPspEntryContent content,
            Dictionary<int, int> ordinals)
        {
            var result = new Dictionary<int, string>();
            // Bound: the entry's entities and each one's attachments.
            foreach (var entity in content.Entities)
            {
                foreach (var guid in entity.Attachments)
                {
                    if (content.FindResource(guid) is { } resource &&
                        ordinals.TryGetValue(resource.BodyOffset, out var ordinal))
                    {
                        result.TryAdd(ordinal, entity.Name ?? string.Empty);
                    }
                }
            }

            return result;
        }

        private void CountRws(ModelSlice slice)
        {
            _rws++;
            if (slice.Kind is SliceKind.RwsNoClump or SliceKind.RwsUnread)
            {
                _rwsNoClump++;
            }

            if (slice.Kind == SliceKind.RwsUnread)
            {
                _rwsUnread++;
            }

            if (slice.Stream is not { } stream)
            {
                return;
            }

            _rws1B += stream.Chunks.Any(static chunk => chunk.Type == OblivionPspRwsStream.AnimationChunk) ? 1 : 0;
            _rws2B += stream.Chunks.Any(static chunk => chunk.Type == OblivionPspRwsStream.UvAnimationDictionaryChunk)
                ? 1
                : 0;
            _rws23 += stream.Chunks.Any(static chunk => chunk.Type == OblivionPspRwsStream.PiTextureDictionaryChunk)
                ? 1
                : 0;
            // Bound: the stream's top-level chunks.
            _rwsMultiClump += stream.Chunks.Count(static chunk => chunk.Type == OblivionPspRwsStream.ClumpChunk) > 1
                ? 1
                : 0;
        }

        private void RecordIdentity(MemberRecord member, int ordinal, OblivionPspResourceWrapper resource,
            string? entityName)
        {
            var stem = Stem(resource.AuthoringPath);
            _named += resource.Name.Length > 0 ? 1 : 0;
            _withPath += resource.AuthoringPath.Length > 0 ? 1 : 0;
            _withStem += stem.Length > 0 ? 1 : 0;
            _withEntity += string.IsNullOrEmpty(entityName) ? 0 : 1;
            if (_m4Samples.Count < M4SampleBound)
            {
                _m4Samples.Add(Row("M4S", _build, Clean(member.Entry.Name), N(ordinal), Clean(resource.TypeName),
                    Dash(resource.Name), Dash(stem), Dash(entityName)));
            }
            else
            {
                _m4More++;
            }
        }

        /// <summary>
        ///     M9 and M9B: every mesh reader's probe and the zone probe on each model twice: as the member source serves it
        ///     (the media type <see cref="OblivionPspMemberSource.ClumpMediaType" />, M9) and as bare bytes with no media
        ///     type (M9B, the pass M9 was before that reader).
        /// </summary>
        private void ProbeModel(OblivionPspArchiveEntry entry, int ordinal, bool rws, ReadOnlySpan<byte> model)
        {
            var address = Address(entry, ordinal, rws);
            var prefix = model[..Math.Min(model.Length, ModelSourceCandidate.MaximumProbeBytes)];
            _probeThrew += ProbePass(new ModelSourceCandidate(
                    new AssetEntry(address, model.Length, OblivionPspMemberSource.ClumpMediaType), prefix), _claims,
                entry, ordinal, "served");
            _bareProbeThrew += ProbePass(new ModelSourceCandidate(new AssetEntry(address, model.Length), prefix),
                _bareClaims, entry, ordinal, "bare");
        }

        /// <summary>One probe pass of M9 or M9B over a candidate; returns how many probes threw.</summary>
        private int ProbePass(ModelSourceCandidate candidate, long[] claims, OblivionPspArchiveEntry entry, int ordinal,
            string pass)
        {
            var threw = 0;
            // Bound: the nine registered mesh readers and the zone probe.
            for (var index = 0; index <= _readers.Count; index++)
            {
                var zone = index == _readers.Count;
                var formatId = zone ? OblivionPspZoneSceneFormat.FormatId : _readers[index].FormatId;
                ModelProbeResult result;
                try
                {
                    result = zone
                        ? OblivionPspZoneSceneModelProbe.Probe(candidate)
                        : _readers[index].Reader.Probe(candidate);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    threw++;
                    continue;
                }

                if (result.Kind == ModelProbeKind.NotAModel)
                {
                    continue;
                }

                claims[index]++;
                // The served pass's expected claim, the member model reader's, is counted, not sampled.
                if (string.Equals(pass, "served", StringComparison.Ordinal) &&
                    string.Equals(formatId, OblivionPspMemberModel.FormatId, StringComparison.Ordinal))
                {
                    continue;
                }

                if (_m9Samples.Count < M9SampleBound)
                {
                    _m9Samples.Add(Row("M9S", _build, pass, Clean(entry.Name), N(ordinal), formatId,
                        result.Kind.ToString(), result.Confidence.ToString()));
                }
                else
                {
                    _m9More++;
                }
            }

            return threw;
        }

        /// <summary>The chain of DESIGN.md section 6 for a member, from today's types.</summary>
        private OblivionPspTextureChain BuildChain(MemberRecord member, byte[] bytes, OblivionPspEntryContent content)
        {
            var own = new List<OblivionPspLiveDictionary>();
            if (member.Family != FamilyPersistent)
            {
                var index = 0;
                // Bound: the entry's resources.
                foreach (var resource in content.Resources)
                {
                    if (!IsDictionary(resource))
                    {
                        continue;
                    }

                    var dictionary = ReadOwn(member.Entry, bytes, resource, out var error);
                    own.Add(OblivionPspLiveDictionary.Own(member.Entry.Name, index, resource, dictionary, error));
                    index++;
                }
            }

            OblivionPspLiveDictionary? loose = null;
            if (member.Family == FamilyZone && _install.LooseDictionary(member.Entry.Name) is { } looseEntry &&
                looseEntry.Size <= MemberBound)
            {
                var looseBytes = _install.Read(looseEntry);
                var dictionary = ReadLoose(looseEntry, looseBytes, out var error);
                loose = OblivionPspLiveDictionary.Loose(looseEntry.Name, dictionary, error);
            }

            return OblivionPspTextureChain.For(member.Entry.Name, own, _persistent, loose);
        }

        /// <summary>M6, M8, M2 and M12 for a model that reads.</summary>
        private void Measure(MemberRecord member, int ordinal, string placement, RwClump clump,
            OblivionPspTextureChain chain)
        {
            var lit = false;
            var skinned = false;
            var dual = false;
            var uvAnimated = false;
            var emitterOnly = clump.Atomics.Count > 0;
            var anyTriangle = false;
            long triangles = 0;
            long vertices = 0;
            long materials = 0;
            var textureNames = new List<string>();
            var seen = new HashSet<string>(OblivionPspTextureNameComparer.Instance);
            // Bound: the clump's atomics, as the placed-object path walks them.
            foreach (var atomic in clump.Atomics)
            {
                var atomicPlugins = OblivionPspClumpPlugins.Atomic(atomic);
                if (atomicPlugins.EmitterIndex is not >= 0)
                {
                    emitterOnly = false;
                }

                if (atomic.GeometryIndex < 0 || atomic.GeometryIndex >= clump.Geometries.Count)
                {
                    continue;
                }

                var geometry = clump.Geometries[atomic.GeometryIndex];
                var geometryPlugins = OblivionPspClumpPlugins.Geometry(geometry);
                lit |= (geometry.Geometry.Flags & RwWorldFlags.Light) != 0;
                skinned |= geometryPlugins.Skin;
                triangles += geometry.Geometry.Triangles.Length;
                vertices += geometry.Geometry.Positions.Length;
                materials += geometry.Materials.Count;
                anyTriangle |= geometry.Geometry.Triangles.Length > 0;
                // Bound: the geometry's materials.
                foreach (var material in geometry.Materials)
                {
                    var plugins = OblivionPspClumpPlugins.Material(material);
                    dual |= plugins.MatFx?.Dual is not null;
                    uvAnimated |= plugins.HasUvAnimation;
                    if (material.Texture is { } texture && seen.Add(texture.Name))
                    {
                        textureNames.Add(texture.Name);
                    }
                }
            }

            var hanim = false;
            // Bound: the clump's frames and each one's extensions.
            foreach (var frame in clump.Frames)
            {
                foreach (var extension in frame.Extensions)
                {
                    hanim |= extension.Type == HAnimPlugin;
                }
            }

            foreach (var attachment in clump.Attachments)
            {
                _attachmentTypes[attachment.Chunk.Type] = _attachmentTypes.GetValueOrDefault(attachment.Chunk.Type) + 1;
            }

            var m6 = Counter(_m6, member.Family, 9);
            m6[0]++;
            m6[1] += lit ? 1 : 0;
            m6[2] += skinned ? 1 : 0;
            m6[3] += hanim ? 1 : 0;
            m6[4] += clump.Attachments.Count > 0 ? 1 : 0;
            m6[5] += dual ? 1 : 0;
            m6[6] += uvAnimated ? 1 : 0;
            m6[7] += emitterOnly ? 1 : 0;
            m6[8] += anyTriangle ? 0 : 1;

            long admission = 0;
            foreach (var name in textureNames)
            {
                var candidates = chain.Candidates(name);
                if (candidates.Count > 0)
                {
                    admission += (long)candidates[0].Raster.Structure.Payload.Length * 8;
                }
            }

            _maxTriangles = Math.Max(_maxTriangles, triangles);
            _maxVertices = Math.Max(_maxVertices, vertices);
            _maxMaterials = Math.Max(_maxMaterials, materials);
            _maxNames = Math.Max(_maxNames, textureNames.Count);
            _maxAdmission = Math.Max(_maxAdmission, admission);
            if (!string.Equals(placement, PlacementDrawn, StringComparison.Ordinal))
            {
                Classify(member, ordinal, textureNames, chain);
            }

            if (string.Equals(member.Family, FamilyPersistent, StringComparison.Ordinal))
            {
                Streams(member, ordinal, textureNames, chain);
            }
        }

        /// <summary>M2: where each name of a model that is not drawn binds.</summary>
        private void Classify(MemberRecord member, int ordinal, List<string> textureNames,
            OblivionPspTextureChain chain)
        {
            var counts = Counter(_m2, member.Family, 8);
            if (_m2Chains.Add(member.Entry.Index))
            {
                // The two causes of an incomplete chain M2 tells apart (OblivionPspTextureChain.Index, lines 590-599): an
                // own (Zone-role) dictionary whose resource GUID a persistent dictionary also has, and any unread part.
                var persistentGuids = new HashSet<Guid>();
                foreach (var live in chain.Persistent.LoadOrder)
                {
                    if (live.ResourceGuid != Guid.Empty)
                    {
                        persistentGuids.Add(live.ResourceGuid);
                    }
                }

                counts[6] += chain.IsComplete ? 0 : 1;
                counts[7] += chain.NewestFirst.Any(live =>
                    live.Role == OblivionPspDictionaryRole.Zone && persistentGuids.Contains(live.ResourceGuid))
                    ? 1
                    : 0;
            }

            foreach (var name in textureNames)
            {
                var candidates = chain.Candidates(name);
                if (candidates.Count > 0)
                {
                    var first = candidates[0].Dictionary;
                    if (first.Role == OblivionPspDictionaryRole.Zone)
                    {
                        counts[0]++;
                        counts[1] += OwnResourceOrdinal(member, first.DictionaryOrdinal) > ordinal ? 1 : 0;
                    }
                    else if (first.Role == OblivionPspDictionaryRole.Persistent)
                    {
                        counts[2]++;
                    }
                    else
                    {
                        counts[3]++;
                    }

                    continue;
                }

                List<string> others = [];
                if (_rasterIndex.TryGetValue(name, out var holders))
                {
                    others.AddRange(holders.Where(holder =>
                        !string.Equals(holder, member.Entry.Name, StringComparison.Ordinal)));
                }

                counts[others.Count > 0 ? 4 : 5]++;
                if (_m2Samples.Count < M2SampleBound)
                {
                    _m2Samples.Add(Row("M2S", _build, Clean(member.Entry.Name), N(ordinal), Clean(name),
                        string.Join(',', others.Take(M2OtherEntriesBound).Select(Clean))));
                }
                else
                {
                    _m2More++;
                }
            }
        }

        private static int OwnResourceOrdinal(MemberRecord member, int dictionaryOrdinal)
        {
            return dictionaryOrdinal >= 0 && dictionaryOrdinal < member.Dictionaries.Count
                ? member.Dictionaries[dictionaryOrdinal].ResourceOrdinal
                : -1;
        }

        /// <summary>
        ///     M12P: for a name whose first candidate in the chain's order is a later stream's raster, whether that raster
        ///     and the one the load-time rule takes (the stream's own dictionary stored before the model, else the first
        ///     candidate of a stream loaded before it, in the chain's order) are the same bytes (the whole native raster
        ///     chunk, its name field included), and whether level 0 of the two, decoded, has the same size and the same
        ///     RGBA bytes.
        /// </summary>
        private void CompareWithRuledCandidate(MemberRecord member, int ordinal, string name, int k,
            IReadOnlyList<OblivionPspTextureCandidate> candidates, long[] counts)
        {
            OblivionPspTextureCandidate? ruled = null;
            // Bound: the chain's candidates for one name (twice).
            foreach (var candidate in candidates)
            {
                if (candidate.Dictionary.Role != OblivionPspDictionaryRole.Persistent ||
                    candidate.Dictionary.StreamOrdinal != k)
                {
                    continue;
                }

                var resourceOrdinal = OwnResourceOrdinal(member, candidate.Dictionary.DictionaryOrdinal);
                if (resourceOrdinal >= 0 && resourceOrdinal < ordinal)
                {
                    ruled = candidate;
                    break;
                }
            }

            if (ruled is null)
            {
                foreach (var candidate in candidates)
                {
                    if (candidate.Dictionary.Role == OblivionPspDictionaryRole.Persistent &&
                        candidate.Dictionary.StreamOrdinal >= 0 && candidate.Dictionary.StreamOrdinal < k)
                    {
                        ruled = candidate;
                        break;
                    }
                }
            }

            if (ruled is null)
            {
                counts[8]++;
                return;
            }

            var same = candidates[0].Raster.Chunk.Bytes.Span.SequenceEqual(ruled.Raster.Chunk.Bytes.Span);
            counts[same ? 6 : 7]++;

            // The pictures themselves: level 0 of both rasters decoded, compared by size and by RGBA bytes. A chunk can
            // differ in bytes that are not pixels, so the byte comparison alone does not say the pictures differ.
            var laterPicture = TryPicture(candidates[0].Raster);
            var ruledPicture = TryPicture(ruled.Raster);
            if (laterPicture is null || ruledPicture is null)
            {
                counts[12]++;
            }
            else if (laterPicture.Width != ruledPicture.Width || laterPicture.Height != ruledPicture.Height)
            {
                counts[11]++;
            }
            else if (laterPicture.Rgba.AsSpan().SequenceEqual(ruledPicture.Rgba))
            {
                counts[9]++;
            }
            else
            {
                counts[10]++;
            }

            if (same)
            {
                return;
            }

            if (_m12pSamples.Count < M12PairSampleBound)
            {
                _m12pSamples.Add(Row("M12PS", _build, Clean(member.Entry.Name), N(ordinal), Clean(name),
                    "later=" + Clean(candidates[0].Dictionary.EntryName),
                    Kv("laterBytes", candidates[0].Raster.Chunk.Bytes.Length),
                    "ruled=" + Clean(ruled.Dictionary.EntryName),
                    Kv("ruledBytes", ruled.Raster.Chunk.Bytes.Length)));
            }
            else
            {
                _m12pMore++;
            }
        }

        /// <summary>M12: a persistent stream's model names against the stream's own dictionaries and the chain.</summary>
        private void Streams(MemberRecord member, int ordinal, List<string> textureNames, OblivionPspTextureChain chain)
        {
            if (!_m12.TryGetValue(member.Entry.Index, out var counts))
            {
                counts = new long[13];
                _m12.Add(member.Entry.Index, counts);
            }

            // The member's load index k: streams with a greater StreamOrdinal load after it (review F1).
            var k = -1;
            for (var index = 0; _row is not null && index < _row.LoadOrder.Count; index++)
            {
                if (string.Equals(_row.LoadOrder[index], member.Entry.Name, StringComparison.OrdinalIgnoreCase))
                {
                    k = index;
                    break;
                }
            }

            // Bound: the model's distinct texture names, and per name the chain's candidates.
            foreach (var name in textureNames)
            {
                var candidates = chain.Candidates(name);
                var heldBefore = member.Dictionaries.Exists(d => d.ResourceOrdinal < ordinal && d.Names.Contains(name));
                var earlier = false;
                var later = false;
                foreach (var candidate in candidates)
                {
                    if (candidate.Dictionary.Role != OblivionPspDictionaryRole.Persistent)
                    {
                        continue;
                    }

                    earlier |= candidate.Dictionary.StreamOrdinal < k;
                    later |= candidate.Dictionary.StreamOrdinal > k;
                }

                counts[4] += !heldBefore && later && !earlier ? 1 : 0;
                var firstIsLater = candidates.Count > 0 &&
                                   candidates[0].Dictionary.Role == OblivionPspDictionaryRole.Persistent &&
                                   candidates[0].Dictionary.StreamOrdinal > k;
                counts[5] += firstIsLater ? 1 : 0;
                if (firstIsLater)
                {
                    CompareWithRuledCandidate(member, ordinal, name, k, candidates, counts);
                }

                if (heldBefore)
                {
                    counts[0]++;
                }
                else if (member.Dictionaries.Exists(d => d.ResourceOrdinal > ordinal && d.Names.Contains(name)))
                {
                    counts[1]++;
                }
                else if (candidates.Count > 0)
                {
                    counts[2]++;
                }
                else
                {
                    counts[3]++;
                }
            }
        }

        public void Print(List<string> lines)
        {
            PrintM1(lines);
            PrintM2(lines);
            PrintM3(lines);
            PrintM4(lines);
            lines.Add(Row("M5", _build, Kv("models", _modelsTotal),
                Kv("guidsInTwoOrMoreEntries", _guids.Values.Count(static set => set.Count > 1)),
                Kv("payloadsInTwoOrMoreEntries", _payloads.Values.Count(static set => set.Count > 1)),
                Kv("distinctPayloads", _payloads.Count)));
            PrintM6(lines);
            PrintM7(lines);
            // M8: triangles, vertices and materials summed per drawn atomic (each atomic's geometry counted once per
            // atomic, as the placed-object path walks them; every atomic is counted, emitter atomics that draw no mesh
            // included, so this is an upper bound), the maximum over models.
            lines.Add(Row("M8", _build, Kv("maxTriangles", _maxTriangles), Kv("maxVertices", _maxVertices),
                Kv("maxMaterials", _maxMaterials), Kv("maxTextureNames", _maxNames),
                Kv("maxTextureAdmissionBytes", _maxAdmission), Kv("maxModelBytes", _maxModelBytes)));
            PrintM9(lines);
            PrintM10(lines);
            PrintM10K(lines);
            PrintM11(lines);
            PrintM12(lines);
        }

        private void PrintM1(List<string> lines)
        {
            foreach (var (key, counts) in _m1)
            {
                lines.Add(Row("M1", _build, key, Kv("clump", counts[0]), Kv("rws", counts[1]),
                    Kv("rwsNoClump", counts[2]), Kv("clumpUnread", counts[3])));
            }

            lines.Add(Row("M1T", _build, Kv("members", _members.Count),
                Kv("zones", _members.Count(static member => member.IsZone)),
                Kv("modelMembers", _members.Count(static member => member.Models > 0)),
                Kv("modelsTotal", _modelsTotal)));
        }

        private void PrintM2(List<string> lines)
        {
            foreach (var (family, counts) in _m2)
            {
                lines.Add(Row("M2", _build, family, Kv("own", counts[0]), Kv("ownAfter", counts[1]),
                    Kv("persistent", counts[2]), Kv("loose", counts[3]), Kv("otherEntryOnly", counts[4]),
                    Kv("nowhere", counts[5]), Kv("chainsIncomplete", counts[6]),
                    Kv("ownSharesPersistentGuid", counts[7])));
            }

            lines.AddRange(_m2Samples);
            if (_m2More > 0)
            {
                lines.Add(Row("M2S", _build, "...", Kv("more", _m2More)));
            }

            lines.Add(Row("M2I", _build, Kv("rasterNames", _rasterIndex.Count),
                Kv("entriesWithDictionaries", _members.Count(static member => member.Dictionaries.Count > 0))));
        }

        private void PrintM3(List<string> lines)
        {
            long maxResources = 0;
            long maxModels = 0;
            long maxDictionaries = 0;
            long multiModel = 0;
            long multiDictionary = 0;
            long both = 0;
            foreach (var member in _members)
            {
                if (!member.StrictRead)
                {
                    continue;
                }

                maxResources = Math.Max(maxResources, member.StrictWrappers);
                maxModels = Math.Max(maxModels, member.Models);
                maxDictionaries = Math.Max(maxDictionaries, member.Dictionaries.Count);
                var manyModels = member.Models > 1;
                var manyDictionaries = member.Dictionaries.Count > 1;
                multiModel += manyModels ? 1 : 0;
                multiDictionary += manyDictionaries ? 1 : 0;
                both += manyModels && manyDictionaries ? 1 : 0;
            }

            lines.Add(Row("M3", _build, Kv("maxResources", maxResources), Kv("maxOrdinal", maxResources - 1),
                Kv("maxModels", maxModels), Kv("maxDictionaries", maxDictionaries),
                Kv("membersMultiModel", multiModel), Kv("membersMultiDictionary", multiDictionary),
                Kv("membersBoth", both)));
            foreach (var (type, count) in _types)
            {
                lines.Add(Row("M3T", _build, type, N(count)));
            }
        }

        private void PrintM4(List<string> lines)
        {
            lines.Add(Row("M4", _build, Kv("models", _modelsTotal), Kv("named", _named), Kv("withPath", _withPath),
                Kv("withStem", _withStem), Kv("withEntityName", _withEntity), Kv("membersDupName", _dupName),
                Kv("membersDupStem", _dupStem), Kv("membersDupEntity", _dupEntity)));
            var folding = _members.GroupBy(static member => member.Entry.Name, StringComparer.OrdinalIgnoreCase)
                .Where(static group => group.Count() > 1)
                .Sum(static group => group.Count());
            lines.Add(Row("M4A", _build,
                Kv("namesWithSlash", _members.Count(static member => member.Entry.Name.IndexOfAny(Slashes) >= 0)),
                Kv("namesFoldingEqual", folding),
                Kv("namesWithInvalidFileChars",
                    _members.Count(static member => member.Entry.Name.IndexOfAny(InvalidFileChars) >= 0))));
            lines.Add(Row("M4L", _build, Kv("tierA_dupLabels", _tierADup), Kv("tierB_dupLabels", _tierBDup)));
            lines.AddRange(_m4Samples);
            if (_m4More > 0)
            {
                lines.Add(Row("M4S", _build, "...", Kv("more", _m4More)));
            }
        }

        private void PrintM6(List<string> lines)
        {
            foreach (var (family, counts) in _m6)
            {
                lines.Add(Row("M6", _build, family, Kv("read", counts[0]), Kv("lit", counts[1]),
                    Kv("skinned", counts[2]), Kv("hanimFrames", counts[3]), Kv("attachments", counts[4]),
                    Kv("matfxDual", counts[5]), Kv("uvAnimated", counts[6]), Kv("emitterOnly", counts[7]),
                    Kv("noTriangles", counts[8])));
            }

            foreach (var (type, count) in _attachmentTypes)
            {
                lines.Add(Row("M6A", _build, "0x" + type.ToString("X", CultureInfo.InvariantCulture), N(count)));
            }

            lines.Add(Row("M6R", _build, Kv("rws", _rws), Kv("noClump", _rwsNoClump), Kv("with0x1B", _rws1B),
                Kv("with0x2B", _rws2B), Kv("with0x23", _rws23), Kv("rwsMultiClump", _rwsMultiClump)));
            lines.Add(Row("M6RU", _build, Kv("rwsUnread", _rwsUnread)));
        }

        private void PrintM7(List<string> lines)
        {
            lines.AddRange(_over);
            MemberRecord? largestZone = null;
            MemberRecord? largestOther = null;
            foreach (var member in _members)
            {
                if (member.IsZone)
                {
                    if (largestZone is null || member.Entry.Size > largestZone.Entry.Size)
                    {
                        largestZone = member;
                    }
                }
                else if (largestOther is null || member.Entry.Size > largestOther.Entry.Size)
                {
                    largestOther = member;
                }
            }

            long persistentBytes = 0;
            if (_row is not null)
            {
                foreach (var name in _row.LoadOrder)
                {
                    persistentBytes += _install.Archive.Find(name)?.Size ?? 0;
                }
            }

            lines.Add(Row("M7", _build, Kv("members", _members.Count),
                Kv("over4MiB", _members.Count(static member => member.Entry.Size > ProbeCapBytes)),
                Kv("over64MiB", _members.Count(static member => member.Skipped)),
                "largestNonZone=" + Largest(largestOther), "largestZone=" + Largest(largestZone),
                Kv("persistentStreamBytes", persistentBytes)));
        }

        private static string Largest(MemberRecord? member)
        {
            return member is null ? "-:0" : Clean(member.Entry.Name) + ":" + N(member.Entry.Size);
        }

        private void PrintM9(List<string> lines)
        {
            List<string> fields = ["M9", _build, Kv("models", _modelsTotal)];
            for (var index = 0; index < _readers.Count; index++)
            {
                fields.Add(Kv(_readers[index].FormatId, _claims[index]));
            }

            fields.Add(Kv(OblivionPspZoneSceneFormat.FormatId, _claims[_readers.Count]));
            fields.Add(Kv("threw", _probeThrew));
            lines.Add(string.Join('|', fields));
            List<string> bare = ["M9B", _build, Kv("models", _modelsTotal)];
            for (var index = 0; index < _readers.Count; index++)
            {
                bare.Add(Kv(_readers[index].FormatId, _bareClaims[index]));
            }

            bare.Add(Kv(OblivionPspZoneSceneFormat.FormatId, _bareClaims[_readers.Count]));
            bare.Add(Kv("threw", _bareProbeThrew));
            lines.Add(string.Join('|', bare));
            lines.AddRange(_m9Samples);
            if (_m9More > 0)
            {
                lines.Add(Row("M9S", _build, "...", Kv("more", _m9More)));
            }
        }

        private void PrintM10(List<string> lines)
        {
            var pairs = new SortedDictionary<string, long>(StringComparer.Ordinal);
            var samples = new List<string>();
            long more = 0;
            long rwMembers = 0;
            long withModel = 0;
            long dictionariesOnly = 0;
            long neither = 0;
            foreach (var member in _members)
            {
                var nameClass = NameClass(member.Entry.Name);
                var payloadClass = PayloadClass(member.FirstChunk);
                var key = nameClass + "|" + payloadClass;
                pairs[key] = pairs.GetValueOrDefault(key) + 1;
                if (string.Equals(nameClass, "rw", StringComparison.Ordinal))
                {
                    rwMembers++;
                    if (member.Models > 0)
                    {
                        withModel++;
                    }
                    else if (member.Dictionaries.Count > 0)
                    {
                        dictionariesOnly++;
                    }
                    else
                    {
                        neither++;
                    }
                }

                var disagree =
                    (nameClass == "rw" && payloadClass == "other") ||
                    (nameClass == "ext" && payloadClass == "entry") ||
                    (payloadClass == "txd" && !member.Entry.Name.EndsWith(".txd", StringComparison.OrdinalIgnoreCase));
                if (!disagree)
                {
                    continue;
                }

                if (samples.Count < M10SampleBound)
                {
                    samples.Add(Row("M10S", _build, Clean(member.Entry.Name), nameClass, payloadClass));
                }
                else
                {
                    more++;
                }
            }

            foreach (var (key, count) in pairs)
            {
                lines.Add(Row("M10", _build, key, N(count)));
            }

            lines.Add(Row("M10R", _build, Kv("rwMembers", rwMembers), Kv("withModel", withModel),
                Kv("dictionariesOnly", dictionariesOnly), Kv("neither", neither)));
            lines.AddRange(samples);
            if (more > 0)
            {
                lines.Add(Row("M10S", _build, "...", Kv("more", more)));
            }
        }

        /// <summary>
        ///     M10K: the Assets tree's kind today of every member name M10 classes as RenderWare that is not Raw. The tree
        ///     is AssetTreeBuilder.Build over an in-memory layer labeled with the pack's own path (a GR.ARC layer, as
        ///     AssetTreeBuilderContentSniffTests.OnlyNamelessBsaEntriesAreRead builds one) holding every member name with
        ///     empty bytes: in a GR.ARC layer the kind comes from the name alone (AssetTreeBuilder.ClassifyNameless reads
        ///     only under a .snd or .bsa layer), so the bytes do not change it.
        /// </summary>
        private void PrintM10K(List<string> lines)
        {
            Dictionary<string, AssetNodeKind> kinds;
            try
            {
                var files = new List<(string Path, byte[] Bytes)>(_members.Count);
                foreach (var member in _members)
                {
                    files.Add((member.Entry.Name, Array.Empty<byte>()));
                }

                using var fileSystem = new MemoryGameFileSystem(_install.PackPath, files.ToArray());
                var root = AssetTreeBuilder.Build(fileSystem, "pack", AssetTreeBuilder.HeadReader(fileSystem), _token);
                kinds = new Dictionary<string, AssetNodeKind>(VfsPath.Comparer);
                var pending = new Stack<AssetNode>();
                pending.Push(root);
                // Bound: the tree's nodes, one leaf per member name plus the folders the names imply.
                while (pending.Count > 0)
                {
                    var node = pending.Pop();
                    foreach (var child in node.Children)
                    {
                        pending.Push(child);
                    }

                    if (node.Kind != AssetNodeKind.Folder)
                    {
                        kinds[node.VirtualPath] = node.Kind;
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                lines.Add(Row("M10K", _build,
                    "NOT COMPUTED: the tree did not build: " + Clean(exception.GetType().Name + ": " + exception.Message)));
                return;
            }

            long rwNames = 0;
            long notRaw = 0;
            // Bound: the pack's entries; M10KindBound lines, then the count line.
            foreach (var member in _members)
            {
                if (!string.Equals(NameClass(member.Entry.Name), "rw", StringComparison.Ordinal))
                {
                    continue;
                }

                rwNames++;
                var kind = kinds.TryGetValue(VfsPath.Normalize(member.Entry.Name), out var found)
                    ? found.ToString()
                    : "missing";
                if (string.Equals(kind, nameof(AssetNodeKind.Raw), StringComparison.Ordinal))
                {
                    continue;
                }

                notRaw++;
                if (notRaw <= M10KindBound)
                {
                    lines.Add(Row("M10K", _build, Clean(member.Entry.Name), kind));
                }
            }

            lines.Add(Row("M10K", _build, Kv("rwNamesNotRaw", notRaw), Kv("of", rwNames)));
        }

        private void PrintM11(List<string> lines)
        {
            var refused = _members.Where(static member => member.StrictAttempted && !member.StrictRead).ToList();
            lines.Add(Row("M11", _build, Kv("strictRefused", refused.Count),
                Kv("flatWrappers", _members.Sum(static member => (long)member.FlatWrappers)),
                Kv("strictWrappers", _members.Sum(static member => (long)member.StrictWrappers))));
            foreach (var member in refused.Take(M11SampleBound))
            {
                var error = Clean(member.StrictError);
                lines.Add(Row("M11S", _build, Clean(member.Entry.Name),
                    error.Length > M11ErrorCharacters ? error[..M11ErrorCharacters] : error));
            }

            if (refused.Count > M11SampleBound)
            {
                lines.Add(Row("M11S", _build, "...", Kv("more", refused.Count - M11SampleBound)));
            }

            // M11P: strictly read members whose flat and strict wrapper counts differ (review F10, F4's ordinal
            // equivalence). Bound: M11PairBound lines, then a count.
            var differing = _members
                .Where(static member => member.StrictRead && member.FlatWrappers != member.StrictWrappers)
                .ToList();
            foreach (var member in differing.Take(M11PairBound))
            {
                lines.Add(Row("M11P", _build, Clean(member.Entry.Name), Kv("flat", member.FlatWrappers),
                    Kv("strict", member.StrictWrappers)));
            }

            if (differing.Count > M11PairBound)
            {
                lines.Add(Row("M11P", _build, Kv("more", differing.Count - M11PairBound)));
            }
        }

        private void PrintM12(List<string> lines)
        {
            if (_row is null)
            {
                lines.Add("M12 " + _build + ": NOT COMPUTED: the pack's directory SHA-256 names no row of " +
                          "OblivionPspPersistentStreamTable.Retail, so its persistent streams are not known");
                return;
            }

            for (var loadIndex = 0; loadIndex < _row.LoadOrder.Count; loadIndex++)
            {
                var stream = _row.LoadOrder[loadIndex];
                var member = _members.Find(candidate =>
                    string.Equals(candidate.Entry.Name, stream, StringComparison.OrdinalIgnoreCase));
                if (member is null)
                {
                    lines.Add(Row("M12", _build, Clean(stream), N(loadIndex), "missing"));
                    continue;
                }

                var counts = _m12.GetValueOrDefault(member.Entry.Index) ?? new long[13];
                lines.Add(Row("M12", _build, Clean(stream), N(loadIndex), Kv("models", member.Models),
                    Kv("dictionaries", member.Dictionaries.Count), Kv("namesBoundBeforeModel", counts[0]),
                    Kv("namesBoundOnlyAfterModel", counts[1]), Kv("namesBoundElsewhere", counts[2]),
                    Kv("namesBoundOnlyByLaterStreams", counts[4]), Kv("namesFirstBoundByLaterStream", counts[5]),
                    Kv("namesUnbound", counts[3])));
                if (counts[5] > 0)
                {
                    // M12P: of the names a later stream binds first, how many take the same raster bytes and the same
                    // decoded level 0 picture under the load-time rule.
                    lines.Add(Row("M12P", _build, Clean(stream), N(loadIndex), Kv("sameBytes", counts[6]),
                        Kv("differentBytes", counts[7]), Kv("noRuledCandidate", counts[8]),
                        Kv("samePixels", counts[9]), Kv("differentPixelsSameSize", counts[10]),
                        Kv("differentSize", counts[11]), Kv("notDecoded", counts[12])));
                }
            }

            lines.AddRange(_m12pSamples);
            if (_m12pMore > 0)
            {
                lines.Add(Row("M12PS", _build, "...", Kv("more", _m12pMore)));
            }
        }
    }
}
