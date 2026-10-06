using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     The companion source of the classic XnGine model readers (cut-1c plan section 5, "Companion resolution"): an
///     <see cref="IAssetSource" /> over one or more classic data roots whose <see cref="ResolveAsync" /> is the
///     <see cref="ModelCompanionResolver" /> a model read uses to find a mesh's textures and palettes by their source-native
///     names: <c>TEXTURE.042</c>, <c>ART_PAL.COL</c>, <c>WALL35.BSI</c> inside <c>BSI.BSA</c>, <c>WORLD.INI</c>, a map
///     palette such as <c>island.COL</c>, and <c>TEXBSI.042</c>; and, since cut-2 slice S1, the mesh records a scene
///     reader places, such as <c>7ARCH.3D</c> inside Battlespire's <c>3D.BSA</c>.
/// </summary>
/// <remarks>
///     <para>
///         Where each name is looked for, under every data root R in order (directory and file names match without regard to
///         case, as the DOS games read them; retail Redguard mixes <c>TEXTURE.302</c> and <c>texture.005</c>):
///     </para>
///     <list type="bullet">
///         <item><c>TEXTURE.nnn</c> and <c>*.COL</c>: R, then <c>R/ARENA2</c>, then <c>R/3dart</c>.</item>
///         <item><c>WORLD.INI</c>: R, then R's parent when R is a <c>3dart</c> folder.</item>
///         <item><c>TEXBSI.nnn</c>: <c>R/fxart</c>, then the parent's <c>fxart</c> when R is a <c>3dart</c> folder, then R.</item>
///         <item><c>*.BSI</c>: an entry of <c>R/BSI.BSA</c>, then of <c>R/GAMEDATA/BSI.BSA</c> (Battlespire keeps its
///             images in that archive, stored LZSS-compressed or not; the entry is served decompressed).</item>
///         <item><c>*.3D</c> (cut-2 slice S1, the Battlespire level scene): an entry of <c>R/3D.BSA</c>, then of
///             <c>R/3D.BS6</c>, then of <c>R/GAMEDATA/3D.BSA</c> and <c>R/GAMEDATA/3D.BS6</c>, then a loose file in R: the
///             legacy <c>BattlespireMeshLibrary</c>'s order (3D.BSA's 2,400 records, 3D.BS6's 2,115, then the 245 loose
///             meshes; no name repeats inside either archive, measured 2026-10-04). Entries are served decompressed. No
///             model reader asked for a <c>.3D</c> before, so no earlier lookup changes.</item>
///         <item>Any other basename: R.</item>
///     </list>
///     <para>
///         The first data root that holds a match answers, and inside it the first location in the order above; every
///         match there is returned (more than one only on a case-sensitive file system), so the caller sees an ambiguity
///         instead of an arbitrary pick. A name with a directory separator resolves to nothing: the readers pass basenames
///         (a WORLD.INI palette path such as <c>3DART\island.COL</c> is looked up by its last segment).
///     </para>
///     <para>
///         Data roots (<see cref="ChooseDataRoots" />): the explicit <c>--data-root</c> list when one is given, else the
///         classic install the input sits in (<see cref="ClassicGameLocator.DetectRootForFile" />) followed by the input's
///         own folder (an archive's folder, or a loose model's). The retail layouts this table serves: Daggerfall keeps
///         TEXTURE.nnn and ART_PAL.COL beside ARCH3D.BSA in ARENA2 (the install root is its parent); Redguard keeps them in
///         <c>3dart</c> beside the ROBs, with WORLD.INI one level up and the Disc 1 <c>fxart</c> beside <c>3dart</c>;
///         Battlespire keeps BSI.BSA beside 3D.BSA in GAMEDATA.
///     </para>
///     <para>
///         Occurrences: an entry's virtual path is <c>{root}/{location}/{file}</c> (for example <c>0/arena2/TEXTURE.042</c>
///         or <c>0/bsi/WALL35.BSI</c>), with the on-disk spelling of the file, and its occurrence id binds the path to the
///         resolution that issued it. Bytes are read only when an occurrence is opened, bounded by
///         <see cref="MaximumCompanionBytes" /> (the model workflow's 64 MiB companion allowance by default; the largest
///         measured companion is a 1,097,216-byte Redguard TEXTURE file, and the most one retail mesh loads is 2,502,121
///         bytes, slice-7 receipt <c>measure_slice7_textures.json</c>). <c>BSI.BSA</c>, <c>3D.BSA</c> and <c>3D.BS6</c> are
///         each opened once, on first use, and released with this source.
///     </para>
///     <para>
///         Ownership: the caller owns this source and keeps it alive until the operation and every returned handle are
///         finished (<see cref="ModelCompanionResolver" />'s contract). Since cut-1c slice 8 the model shell opens it
///         through <see cref="BethesdaModelWorkflow.OpenTextureCompanions(string, IReadOnlyList{string})" /> for every input
///         the classic XnGine readers take, as an <see cref="IModelCompanionSource" />.
///     </para>
/// </remarks>
public sealed class ClassicModelCompanions : IModelCompanionSource
{
    /// <summary>The companion allowance of one model read: the largest companion this source reads by default.</summary>
    public const long CompanionAllowanceBytes = 64L * 1024 * 1024;

    /// <summary>The Battlespire image archive the <c>*.BSI</c> names resolve inside.</summary>
    public const string BsiArchiveName = "BSI.BSA";

    /// <summary>Battlespire's first mesh archive, the first place a <c>*.3D</c> name resolves.</summary>
    public const string MeshArchiveName = "3D.BSA";

    /// <summary>Battlespire's second mesh archive (a BSA despite the extension), the second place a <c>*.3D</c> name resolves.</summary>
    public const string SecondMeshArchiveName = "3D.BS6";

    private const string RootLocation = "root";
    private const string Arena2Location = "arena2";
    private const string ArtLocation = "3dart";
    private const string FxArtLocation = "fxart";
    private const string ParentLocation = "parent";
    private const string ParentFxArtLocation = "parent-fxart";
    private const string BsiLocation = "bsi";
    private const string GameDataBsiLocation = "gamedata-bsi";
    private const string MeshArchiveLocation = "3d-bsa";
    private const string SecondMeshArchiveLocation = "3d-bs6";
    private const string GameDataMeshArchiveLocation = "gamedata-3d-bsa";
    private const string GameDataSecondMeshArchiveLocation = "gamedata-3d-bs6";

    private static readonly string[] TextureLocations = [RootLocation, Arena2Location, ArtLocation];
    private static readonly string[] WorldIniLocations = [RootLocation, ParentLocation];
    private static readonly string[] TexBsiLocations = [FxArtLocation, ParentFxArtLocation, RootLocation];
    private static readonly string[] BsiLocations = [BsiLocation, GameDataBsiLocation];

    private static readonly string[] MeshLocations =
    [
        MeshArchiveLocation, SecondMeshArchiveLocation, GameDataMeshArchiveLocation, GameDataSecondMeshArchiveLocation,
        RootLocation
    ];

    private static readonly string[] OtherLocations = [RootLocation];

    private static readonly string[] AllLocations =
    [
        RootLocation, Arena2Location, ArtLocation, FxArtLocation, ParentLocation, ParentFxArtLocation, BsiLocation,
        GameDataBsiLocation, MeshArchiveLocation, SecondMeshArchiveLocation, GameDataMeshArchiveLocation,
        GameDataSecondMeshArchiveLocation
    ];

    private readonly ConcurrentDictionary<string, Lazy<ArchiveIndex>> _archives = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _issued = new(StringComparer.Ordinal);
    private long _nextOccurrence;

    private ClassicModelCompanions(IReadOnlyList<string> dataRoots, long maximumCompanionBytes)
    {
        DataRoots = dataRoots;
        MaximumCompanionBytes = maximumCompanionBytes;
        DisplayName = string.Join(" > ", dataRoots);
        Id = "bmt-classic-companions-" + Guid.NewGuid().ToString("N");
    }

    /// <summary>The data roots, in precedence order.</summary>
    public IReadOnlyList<string> DataRoots { get; }

    /// <summary>The largest companion an open reads; a larger one is refused with <see cref="IOException" />.</summary>
    public long MaximumCompanionBytes { get; }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string DisplayName { get; }

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>Opens the source over existing data roots, earlier roots first.</summary>
    /// <param name="dataRoots">One or more existing directories.</param>
    /// <param name="maximumCompanionBytes">The largest companion an open reads (default: the 64 MiB allowance).</param>
    /// <exception cref="ArgumentException">No data root is given.</exception>
    /// <exception cref="DirectoryNotFoundException">A data root does not exist.</exception>
    public static ClassicModelCompanions OpenDataRoots(IReadOnlyList<string> dataRoots,
        long maximumCompanionBytes = CompanionAllowanceBytes)
    {
        ArgumentNullException.ThrowIfNull(dataRoots);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumCompanionBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumCompanionBytes, int.MaxValue);
        if (dataRoots.Count == 0)
        {
            throw new ArgumentException("At least one data root is required.", nameof(dataRoots));
        }

        var roots = new List<string>(dataRoots.Count);
        foreach (var root in dataRoots)
        {
            var full = Path.GetFullPath(root);
            if (!Directory.Exists(full))
            {
                throw new DirectoryNotFoundException("The data root does not exist: " + root);
            }

            if (!roots.Contains(full, StringComparer.Ordinal))
            {
                roots.Add(full);
            }
        }

        return new ClassicModelCompanions(roots.AsReadOnly(), maximumCompanionBytes);
    }

    /// <summary>
    ///     The data roots for a model input (plan section 5): the explicit list when it has an entry, else the classic
    ///     install the input sits in, when one is detected, followed by the input's own folder.
    /// </summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="explicitRoots">The <c>--data-root</c> list, or null or empty to infer.</param>
    /// <returns>The roots in precedence order (full paths, without repeats).</returns>
    public static IReadOnlyList<string> ChooseDataRoots(string input, IReadOnlyList<string>? explicitRoots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        if (explicitRoots is { Count: > 0 })
        {
            return explicitRoots.Select(Path.GetFullPath).Distinct(StringComparer.Ordinal).ToArray();
        }

        var full = Path.GetFullPath(input);
        var roots = new List<string>(2);
        if (ClassicGameLocator.DetectRootForFile(full) is { } install)
        {
            roots.Add(Path.GetFullPath(install.Root));
        }

        if (Path.GetDirectoryName(full) is { Length: > 0 } folder && !roots.Contains(folder, StringComparer.Ordinal))
        {
            roots.Add(folder);
        }

        return roots.AsReadOnly();
    }

    /// <summary>
    ///     Resolves a companion by its source-native basename (the <see cref="ModelCompanionResolver" /> contract; see the
    ///     type remarks for where each name is looked for). Empty means missing; more than one entry is an ambiguity.
    /// </summary>
    public ValueTask<IReadOnlyList<ModelSourceItem>> ResolveAsync(ModelSourceItem owner, string name,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(owner);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(name) || name.IndexOfAny(['/', '\\']) >= 0)
        {
            return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        }

        for (var root = 0; root < DataRoots.Count; root++)
        {
            foreach (var location in LocationsFor(name))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var found = Find(root, location, name);
                if (found.Count == 0)
                {
                    continue;
                }

                var items = new ModelSourceItem[found.Count];
                for (var i = 0; i < found.Count; i++)
                {
                    var path = string.Create(CultureInfo.InvariantCulture, $"{root}/{location}/{found[i].Name}");
                    var occurrence = _byPath.GetOrAdd(path,
                        _ => Interlocked.Increment(ref _nextOccurrence).ToString(CultureInfo.InvariantCulture));
                    _issued.TryAdd(occurrence, path);
                    var entry = new AssetEntry(new AssetReference(Id, path, occurrence), found[i].Length,
                        Provenance: found[i].Provenance);
                    items[i] = new ModelSourceItem(this, entry);
                }

                return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>(items);
            }
        }

        return ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
    }

    /// <inheritdoc />
    /// <remarks>
    ///     Every file each location holds, and every entry of each <c>BSI.BSA</c>, <c>3D.BSA</c> and <c>3D.BS6</c>, under the
    ///     virtual paths resolution issues.
    /// </remarks>
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        var normalized = prefix is null ? null : AssetPath.Normalize(prefix);
        for (var root = 0; root < DataRoots.Count; root++)
        {
            foreach (var location in AllLocations)
            {
                foreach (var file in List(root, location).Select(WithLength))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var path = string.Create(CultureInfo.InvariantCulture, $"{root}/{location}/{file.Name}");
                    if (normalized is null || AssetPath.IsWithin(path, normalized, PathComparer))
                    {
                        yield return new AssetEntry(new AssetReference(Id, path), file.Length, Provenance: file.Provenance);
                    }
                }
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The reference belongs to another source, or names an occurrence this source did not issue.</exception>
    /// <exception cref="FileNotFoundException">The path names no companion.</exception>
    /// <exception cref="IOException">The companion is larger than <see cref="MaximumCompanionBytes" />.</exception>
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal))
        {
            throw new ArgumentException("The asset belongs to a different source.", nameof(reference));
        }

        if (reference.OccurrenceId is { } occurrence &&
            (!_issued.TryGetValue(occurrence, out var issued) || !PathComparer.Equals(issued, reference.Path)))
        {
            throw new ArgumentException("The occurrence was not issued by this source.", nameof(reference));
        }

        var segments = reference.Path.Split('/');
        if (segments.Length != 3 || !int.TryParse(segments[0], NumberStyles.None, CultureInfo.InvariantCulture, out var root) ||
            root >= DataRoots.Count || !AllLocations.Contains(segments[1], StringComparer.Ordinal))
        {
            throw new FileNotFoundException("The path names no classic companion.", reference.Path);
        }

        var found = Find(root, segments[1], segments[2]).Where(file =>
            string.Equals(file.Name, segments[2], StringComparison.Ordinal)).ToList();
        if (found.Count != 1)
        {
            throw new FileNotFoundException("The path names no classic companion.", reference.Path);
        }

        var bytes = Read(found[0]);
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<Stream>(new MemoryStream(bytes, false));
    }

    /// <summary>Releases every archive this source opened and forgets the issued occurrences.</summary>
    public ValueTask DisposeAsync()
    {
        foreach (var archive in _archives.Values)
        {
            if (archive.IsValueCreated)
            {
                archive.Value.Reader?.Dispose();
            }
        }

        _archives.Clear();
        _issued.Clear();
        _byPath.Clear();
        return ValueTask.CompletedTask;
    }

    /// <summary>The locations a name is looked for, in order (see the type remarks).</summary>
    private static string[] LocationsFor(string name)
    {
        var upper = name.ToUpperInvariant();
        if (IsNumbered(upper, "TEXTURE.") || upper.EndsWith(".COL", StringComparison.Ordinal))
        {
            return TextureLocations;
        }

        if (upper == "WORLD.INI")
        {
            return WorldIniLocations;
        }

        if (IsNumbered(upper, "TEXBSI."))
        {
            return TexBsiLocations;
        }

        if (upper.EndsWith(".3D", StringComparison.Ordinal))
        {
            return MeshLocations;
        }

        return upper.EndsWith(".BSI", StringComparison.Ordinal) ? BsiLocations : OtherLocations;
    }

    /// <summary>Whether an upper-case name is <paramref name="prefix" /> followed by three digits.</summary>
    private static bool IsNumbered(string upper, string prefix)
    {
        return upper.Length == prefix.Length + 3 && upper.StartsWith(prefix, StringComparison.Ordinal) &&
               upper[prefix.Length..].All(char.IsAsciiDigit);
    }

    /// <summary>The companions named <paramref name="name" /> at one location of one root, each with its length.</summary>
    private List<Companion> Find(int root, string location, string name)
    {
        return List(root, location).Where(file => string.Equals(file.Name, name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(static file => file.Name, StringComparer.Ordinal).Select(WithLength).ToList();
    }

    /// <summary>A loose companion with its file length (an archive entry keeps what its directory states).</summary>
    private static Companion WithLength(Companion companion)
    {
        return companion.Entry is null ? companion with { Length = new FileInfo(companion.Container).Length } : companion;
    }

    /// <summary>Every companion one location of one root holds: a folder's files, or an archive's entries.</summary>
    private IEnumerable<Companion> List(int root, string location)
    {
        var directory = DataRoots[root];
        switch (location)
        {
            case BsiLocation:
                return ArchiveEntries(directory, BsiArchiveName);
            case GameDataBsiLocation:
                return Child(directory, "GAMEDATA") is { } gameData ? ArchiveEntries(gameData, BsiArchiveName) : [];
            case MeshArchiveLocation:
                return ArchiveEntries(directory, MeshArchiveName);
            case SecondMeshArchiveLocation:
                return ArchiveEntries(directory, SecondMeshArchiveName);
            case GameDataMeshArchiveLocation:
                return Child(directory, "GAMEDATA") is { } meshData ? ArchiveEntries(meshData, MeshArchiveName) : [];
            case GameDataSecondMeshArchiveLocation:
                return Child(directory, "GAMEDATA") is { } secondMeshData
                    ? ArchiveEntries(secondMeshData, SecondMeshArchiveName)
                    : [];
            default:
                return Folder(location, directory) is { } folder ? Files(folder) : [];
        }
    }

    /// <summary>The folder a loose location names under a root, or null when it does not exist.</summary>
    private static string? Folder(string location, string root)
    {
        var isArt = string.Equals(Path.GetFileName(root), "3dart", StringComparison.OrdinalIgnoreCase);
        var parent = Path.GetDirectoryName(root);
        return location switch
        {
            RootLocation => root,
            Arena2Location => Child(root, "ARENA2"),
            ArtLocation => Child(root, "3dart"),
            FxArtLocation => Child(root, "fxart"),
            ParentLocation => isArt ? parent : null,
            ParentFxArtLocation => isArt && parent is not null ? Child(parent, "fxart") : null,
            _ => null
        };
    }

    /// <summary>A child directory by name without regard to case (an exact match first), or null.</summary>
    private static string? Child(string directory, string name)
    {
        var direct = Path.Combine(directory, name);
        if (Directory.Exists(direct))
        {
            return direct;
        }

        return Directory.Exists(directory)
            ? Directory.EnumerateDirectories(directory).FirstOrDefault(candidate =>
                string.Equals(Path.GetFileName(candidate), name, StringComparison.OrdinalIgnoreCase))
            : null;
    }

    /// <summary>A folder's files as companions; a length is read only when a caller asks for it.</summary>
    private static IEnumerable<Companion> Files(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        return Directory.EnumerateFiles(folder).Select(static path =>
            new Companion(Path.GetFileName(path), null, path, path, null));
    }

    /// <summary>
    ///     The entries of the archive <paramref name="archiveName" /> in <paramref name="directory" /> (matched without
    ///     regard to case, an exact match first) as companions; an absent or unreadable archive holds none.
    /// </summary>
    private IEnumerable<Companion> ArchiveEntries(string directory, string archiveName)
    {
        var archivePath = Path.Combine(directory, archiveName);
        var direct = File.Exists(archivePath)
            ? archivePath
            : Directory.Exists(directory)
                ? Directory.EnumerateFiles(directory).FirstOrDefault(candidate =>
                    string.Equals(Path.GetFileName(candidate), archiveName, StringComparison.OrdinalIgnoreCase))
                : null;
        if (direct is null)
        {
            return [];
        }

        var index = _archives.GetOrAdd(direct, static path => new Lazy<ArchiveIndex>(() => ArchiveIndex.Open(path),
            LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        return index.Entries.Select(entry => new Companion(entry.Name, entry.Compressed ? null : entry.Size,
            direct + "|" + entry.Name, direct, entry));
    }

    /// <summary>Reads one companion within <see cref="MaximumCompanionBytes" />.</summary>
    private byte[] Read(Companion companion)
    {
        if (companion.Entry is { } entry)
        {
            var index = _archives[companion.Container].Value;
            if (!entry.Compressed && entry.Size > MaximumCompanionBytes)
            {
                throw TooLarge(companion, entry.Size);
            }

            var bytes = index.Extract(entry, MaximumCompanionBytes);
            return bytes.LongLength > MaximumCompanionBytes ? throw TooLarge(companion, bytes.LongLength) : bytes;
        }

        var length = new FileInfo(companion.Container).Length;
        return length > MaximumCompanionBytes ? throw TooLarge(companion, length) : File.ReadAllBytes(companion.Container);
    }

    private IOException TooLarge(Companion companion, long length)
    {
        return new IOException(string.Create(CultureInfo.InvariantCulture,
            $"The companion {companion.Provenance} holds {length} bytes, more than the {MaximumCompanionBytes}-byte allowance."));
    }

    /// <summary>One companion a location holds.</summary>
    /// <param name="Name">The on-disk (or in-archive) file name.</param>
    /// <param name="Length">The byte length when known (null for an LZSS entry until extraction).</param>
    /// <param name="Provenance">The full path, or the archive path and entry name.</param>
    /// <param name="Container">The file itself, or the archive that holds the entry.</param>
    /// <param name="Entry">The archive entry, or null for a loose file.</param>
    private sealed record Companion(string Name, long? Length, string Provenance, string Container, ArchiveEntry? Entry);

    /// <summary>An opened archive and its entries (an archive that does not open holds none).</summary>
    private sealed class ArchiveIndex
    {
        private readonly object _gate = new();

        private ArchiveIndex(ArchiveReader? reader, IReadOnlyList<ArchiveEntry> entries)
        {
            Reader = reader;
            Entries = entries;
        }

        public ArchiveReader? Reader { get; }

        public IReadOnlyList<ArchiveEntry> Entries { get; }

        public static ArchiveIndex Open(string path)
        {
            try
            {
                var reader = ArchiveReader.Open(path);
                return new ArchiveIndex(reader, reader.ListFiles());
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or IOException)
            {
                return new ArchiveIndex(null, []);
            }
        }

        public byte[] Extract(ArchiveEntry entry, long maximumBytes)
        {
            lock (_gate)
            {
                return Reader!.ExtractBounded(entry, maximumBytes);
            }
        }
    }
}
