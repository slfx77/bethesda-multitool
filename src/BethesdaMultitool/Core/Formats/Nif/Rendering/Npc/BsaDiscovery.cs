using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Bsa.Models;
using BethesdaMultitool.Core.Formats.Bsa.Parsing;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     Auto-detects BSA files (meshes + textures) in an ESM file's directory. Classifies each archive
///     by its <see cref="BsaFileFlags" /> content bits — the same mechanism the engine uses — rather
///     than by filename, so a mod that packs everything into one <c>&lt;Mod&gt; - Main.bsa</c> (which
///     matches neither <c>*Meshes*.bsa</c> nor <c>*Texture*.bsa</c>) is still found and contributes to
///     both the mesh set and the texture set. Both sets are in search order (<see cref="ArchiveNameOrder" />): by
///     name, but a plugin's patch archives before its others, because readers take the first copy they find.
///     <para>
///         A directory with no archive at its top level and no <c>Data</c> child below it falls back to
///         the list its build's <c>Oblivion.ini</c> names (<see cref="ConsoleArchiveList" />), in list order:
///         the Xbox 360 Oblivion disc keeps its archives one folder below <c>data</c> and <c>Data2</c>.
///         <see cref="BsaDiscoveryResult.DataDirectory" /> names the folder discovery settled on, which a
///         caller mounting loose files uses as the loose root, and
///         <see cref="BsaDiscoveryResult.AlternateDataDirectories" /> the folders that ini pairs with it
///         (<c>Data2</c>, Inferred), whose loose files come next. An archive opened by itself one folder below
///         such a folder, in a folder that holds no texture archive, takes that folder's discovery
///         (<see cref="DiscoverInDirectoryWithKnownArchive" />).
///     </para>
/// </summary>
internal static class BsaDiscovery
{
    private const int MaximumCachedDirectories = 32;

    private static readonly StringComparer DirectoryComparer =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    private static readonly ConcurrentDictionary<string, DiscoveryCacheSlot> DirectoryCache =
        new(DirectoryComparer);

    private static readonly object CacheMaintenanceGate = new();

    internal static BsaDiscoveryResult Discover(string esmPath)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(esmPath));
        return dir == null ? BsaDiscoveryResult.Empty : DiscoverInDirectory(dir);
    }

    /// <summary>
    ///     Content-classifies every archive in <paramref name="dir" /> directly. Entry point for
    ///     callers that start from a directory or an archive path rather than an ESM (e.g. the
    ///     NifConverter tab's texture auto-detection).
    /// </summary>
    internal static BsaDiscoveryResult DiscoverInDirectory(string dir)
    {
        return DiscoverInDirectoryCore(dir, null);
    }

    /// <summary>
    ///     Content-classifies a directory while trusting content flags derived from one already-open
    ///     archive. The selected container is not parsed or streamed a second time, but the returned
    ///     result is the same full-directory shape and populates the ordinary directory cache so a
    ///     later selection of another sibling can reuse it.
    ///     <para>
    ///         When <paramref name="dir" />, the archive's own folder, yields no texture archive and an archive list
    ///         is declared for the folder above it (<see cref="ListingDataDirectory" />), that folder is discovered
    ///         instead, as a Data folder is, and its result replaces the own folder's: the archive and its siblings
    ///         count only as the list names them. The Xbox 360 Oblivion disc keeps
    ///         <c>data\Meshes\Oblivion - Meshes.bsa</c> alone in its folder and its textures in
    ///         <c>data\Textures</c>, so a model opened from it had no texture source (read from the code; look 122,
    ///         build 80, saw the will-o'-the-wisp white). A folder that yields a texture archive keeps its own
    ///         discovery and reads no list, as before: every PC Data folder, and an archive the list does not name
    ///         that holds textures itself.
    ///     </para>
    /// </summary>
    internal static BsaDiscoveryResult DiscoverInDirectoryWithKnownArchive(
        string dir,
        string selectedArchivePath,
        bool selectedHasMeshes,
        bool selectedHasTextures)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selectedArchivePath);
        var selected = new KnownArchiveClassification(
            Path.GetFullPath(selectedArchivePath),
            selectedHasMeshes,
            selectedHasTextures);
        var ownFolder = DiscoverInDirectoryCore(dir, selected);
        return ownFolder.TexturesBsaPaths.Length == 0 && ListingDataDirectory(selected.Path) is { } dataDirectory
            ? DiscoverInDirectoryCore(dataDirectory, selected)
            : ownFolder;
    }

    /// <summary>
    ///     The folder that holds <paramref name="archivePath" />'s folder when an <c>Oblivion.ini</c> beside it (in
    ///     the folder above, as the Xbox 360 disc root holds one beside <c>data</c>) declares its archive list: an
    ///     <c>sArchiveList</c> naming at least one archive present on disk by a <c>D:\</c> path
    ///     (<see cref="ConsoleArchiveList.TryRead" />, the list a folder with no archive of its own falls back to).
    ///     Null otherwise: no ini, a list naming no archive on disk (a PC ini's relative paths resolve to none), or
    ///     an ini inside that folder itself, which an archive directly in a folder beside the ini meets
    ///     (<c>Data2\x.bsa</c>, whose grandparent is the disc root). Each call lists the two folders again.
    /// </summary>
    private static string? ListingDataDirectory(string archivePath)
    {
        var dataDirectory = Path.GetDirectoryName(Path.GetDirectoryName(archivePath));
        if (dataDirectory is null || ConsoleArchiveList.TryRead(dataDirectory) is not { Archives.Count: > 0 } listed)
        {
            return null;
        }

        // TryRead also takes an ini inside the folder itself; only one in the folder above is the console's shape.
        return DirectoryComparer.Equals(listed.DiscRoot, Path.GetDirectoryName(dataDirectory)) ? dataDirectory : null;
    }

    private static BsaDiscoveryResult DiscoverInDirectoryCore(
        string dir,
        KnownArchiveClassification? knownArchive)
    {
        if (!Directory.Exists(dir))
        {
            return BsaDiscoveryResult.Empty;
        }

        dir = Path.GetFullPath(dir);
        var listedBsaPaths = Directory.GetFiles(dir, "*.bsa")
            .OrderBy(static path => Path.GetFileName(path), ArchiveNameOrder.Instance)
            .ToArray();
        var listedBa2Paths = Directory.GetFiles(dir, "*.ba2")
            .OrderBy(static path => Path.GetFileName(path), ArchiveNameOrder.Instance)
            .ToArray();
        return DiscoverFromListing(dir, listedBsaPaths, listedBa2Paths, knownArchive);
    }

    /// <summary>
    ///     Discovers <paramref name="dir" /> from the archives a caller already listed at its top level, exactly as
    ///     a directory discovery does after its listing. The seam a test uses to hand discovery a listed name whose
    ///     file no longer exists: the file system cannot lose a file between the listing and the reading of its
    ///     size on a test's request.
    /// </summary>
    internal static BsaDiscoveryResult DiscoverListedArchives(
        string dir,
        IReadOnlyList<string> listedBsaPaths,
        IReadOnlyList<string> listedBa2Paths)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dir);
        ArgumentNullException.ThrowIfNull(listedBsaPaths);
        ArgumentNullException.ThrowIfNull(listedBa2Paths);
        return DiscoverFromListing(Path.GetFullPath(dir), listedBsaPaths, listedBa2Paths, null);
    }

    private static BsaDiscoveryResult DiscoverFromListing(
        string dir,
        IReadOnlyList<string> listedBsaPaths,
        IReadOnlyList<string> listedBa2Paths,
        KnownArchiveClassification? knownArchive)
    {
        // A folder can change while it is opened (a download, an extraction, a game being patched, another
        // program's temporary file): a listed archive that is gone when its size and date are read is treated
        // as not listed, before the emptiness test below (so a folder whose only archives vanished takes the
        // same fallbacks as an empty one), in the identity and in the lists classified alike (so the cached
        // result and its identity agree).
        var identity = new List<ArchiveFileIdentity>(listedBsaPaths.Count + listedBa2Paths.Count);
        var allBsaPaths = KeepPresentArchives(listedBsaPaths, identity);
        var allBa2Paths = KeepPresentArchives(listedBa2Paths, identity);
        IReadOnlyList<string> alternateDataDirectories = [];
        if (allBsaPaths.Length == 0 && allBa2Paths.Length == 0)
        {
            // A game-install ROOT is a natural directory to hand this API (asset-donor dirs get
            // configured that way), and its archives live one level down in Data\. Falling through
            // to that matters more than it looks: a donor root that silently discovers zero
            // archives degrades every render that depended on the donor with no individual image
            // looking obviously wrong — the FO3 and FNV-final corpus donors shipped exactly this
            // way and contributed nothing.
            var dataDir = HostPath.ResolveDirectory(dir, "Data");
            if (Directory.Exists(dataDir))
            {
                return DiscoverInDirectoryCore(dataDir, knownArchive);
            }

            // The Xbox 360 Oblivion disc: data\ holds no archive either, and Oblivion.ini beside it
            // names six (data\Meshes\Oblivion - Meshes.bsa ..), mounted in list order (Inferred: the
            // game mounts what the list names; its xex is not read).
            if (ConsoleArchiveList.TryRead(dir) is not { Archives.Count: > 0 } listed)
            {
                return BsaDiscoveryResult.Empty;
            }

            allBsaPaths = KeepPresentArchives(listed.Archives, identity);
            alternateDataDirectories = listed.AlternateDataFolders;
        }

        return ClassifyListedArchives(
            dir,
            alternateDataDirectories,
            allBsaPaths,
            allBa2Paths,
            identity.ToArray(),
            knownArchive);
    }

    /// <summary>
    ///     Returns the cached result while <paramref name="identity" /> (the present archives' paths, sizes and
    ///     dates) is unchanged for <paramref name="dir" />; otherwise classifies the present archives and caches
    ///     the result with that identity.
    /// </summary>
    private static BsaDiscoveryResult ClassifyListedArchives(
        string dir,
        IReadOnlyList<string> alternateDataDirectories,
        IReadOnlyList<string> bsaPaths,
        IReadOnlyList<string> ba2Paths,
        ArchiveFileIdentity[] identity,
        KnownArchiveClassification? knownArchive)
    {
        var cacheSlot = GetCacheSlot(dir);
        lock (cacheSlot.Gate)
        {
            if (cacheSlot.Identity is { } cachedIdentity &&
                cachedIdentity.AsSpan().SequenceEqual(identity) &&
                cacheSlot.Result is { } cachedResult)
            {
                return cachedResult;
            }

            var result = ClassifyArchives(dir, alternateDataDirectories, bsaPaths, ba2Paths, knownArchive);
            cacheSlot.Identity = identity;
            cacheSlot.Result = result;
            return result;
        }
    }

    /// <summary>
    ///     The listed paths whose file still exists, in list order, each with its identity appended to
    ///     <paramref name="identity" />. The length is read first: it fills the file's attributes once, and the
    ///     date read after it comes from that same snapshot. Only a missing file is left out; any other failure
    ///     (access denied, a path too long) propagates as before.
    /// </summary>
    private static string[] KeepPresentArchives(
        IReadOnlyList<string> listedPaths,
        List<ArchiveFileIdentity> identity)
    {
        var present = new List<string>(listedPaths.Count);
        foreach (var path in listedPaths)
        {
            var file = new FileInfo(path);
            long length;
            try
            {
                length = file.Length;
            }
            catch (FileNotFoundException)
            {
                continue;
            }

            identity.Add(new ArchiveFileIdentity(
                Path.GetFullPath(path),
                length,
                file.LastWriteTimeUtc.Ticks));
            present.Add(path);
        }

        return present.ToArray();
    }

    private static BsaDiscoveryResult ClassifyArchives(
        string dataDirectory,
        IReadOnlyList<string> alternateDataDirectories,
        IReadOnlyList<string> bsaPaths,
        IReadOnlyList<string> ba2Paths,
        KnownArchiveClassification? knownArchive)
    {
        var meshes = new List<string>();
        var textures = new List<string>();
        foreach (var path in bsaPaths)
        {
            var classification = TryGetKnownClassification(path, knownArchive, out var known)
                ? known
                : ClassifyContent(path);
            AddClassification(path, classification, meshes, textures);
        }

        // BA2 (Fallout 4 / Fallout 76). DX10 archives hold textures only; GNRL archives hold
        // meshes/materials/etc. Both the texture path (NifTextureArchiveSourceFactory) and the mesh
        // path (MeshArchiveSet) are now BA2-aware, so classify by content and route accordingly.
        // DX10 → textures by definition. GNRL → scan its name-table paths for meshes\/textures\
        // prefixes (BA2 has no BSA-style content-flag bits).
        foreach (var path in ba2Paths)
        {
            if (TryGetKnownClassification(path, knownArchive, out var known))
            {
                AddClassification(path, known, meshes, textures);
                continue;
            }

            var header = Ba2Parser.TryReadHeader(path);
            if (header is null)
            {
                continue;
            }

            if (header.Type == Ba2HeaderType.Texture)
            {
                textures.Add(path);
                continue;
            }

            var (hasMeshes, hasTextures) = ClassifyBa2GeneralContent(path);
            AddClassification(path, (hasMeshes, hasTextures), meshes, textures);
        }

        if (meshes.Count == 0 && textures.Count == 0)
        {
            return BsaDiscoveryResult.Empty;
        }

        return new BsaDiscoveryResult(meshes.ToArray(), textures.ToArray(), true)
        {
            DataDirectory = dataDirectory,
            AlternateDataDirectories = [.. alternateDataDirectories]
        };
    }

    private static bool TryGetKnownClassification(
        string path,
        KnownArchiveClassification? knownArchive,
        out (bool Meshes, bool Textures) classification)
    {
        if (knownArchive is { } known &&
            DirectoryComparer.Equals(Path.GetFullPath(path), known.Path))
        {
            classification = (known.Meshes, known.Textures);
            return true;
        }

        classification = default;
        return false;
    }

    private static void AddClassification(
        string path,
        (bool Meshes, bool Textures) classification,
        List<string> meshes,
        List<string> textures)
    {
        if (classification.Meshes)
        {
            meshes.Add(path);
        }

        if (classification.Textures)
        {
            textures.Add(path);
        }
    }

    private static DiscoveryCacheSlot GetCacheSlot(string cacheKey)
    {
        if (!DirectoryCache.ContainsKey(cacheKey) && DirectoryCache.Count >= MaximumCachedDirectories)
        {
            // Discovery normally touches only one installed Data directory per open document, but
            // bound the process cache for long-running automation that walks many temporary games.
            lock (CacheMaintenanceGate)
            {
                if (DirectoryCache.Count >= MaximumCachedDirectories)
                {
                    foreach (var existing in DirectoryCache.Keys)
                    {
                        if (!DirectoryComparer.Equals(existing, cacheKey) &&
                            DirectoryCache.TryRemove(existing, out _))
                        {
                            break;
                        }
                    }
                }
            }
        }

        return DirectoryCache.GetOrAdd(cacheKey, static _ => new DiscoveryCacheSlot());
    }

    /// <summary>
    ///     Classifies an archive by its header <see cref="BsaFileFlags" /> (cheap, header-only read).
    ///     Falls back to inspecting top-level folder names only when the flags are unset (some
    ///     hand-built archives ship with <see cref="BsaFileFlags.None" />). A Morrowind archive, whose
    ///     header carries no content flags, is parsed once instead (<see cref="ClassifyMorrowind" />).
    /// </summary>
    private static (bool Meshes, bool Textures) ClassifyContent(string bsaPath)
    {
        if (IsMorrowindArchive(bsaPath))
        {
            return ClassifyMorrowind(bsaPath);
        }

        var header = BsaParser.TryReadHeader(bsaPath);
        if (header is null)
        {
            return (false, false);
        }

        var hasMeshes = header.FileFlags.HasFlag(BsaFileFlags.Meshes);
        var hasTextures = header.FileFlags.HasFlag(BsaFileFlags.Textures);
        if (hasMeshes || hasTextures || header.FileFlags != BsaFileFlags.None)
        {
            return (hasMeshes, hasTextures);
        }

        // FileFlags unset — inspect folder names (requires IncludeDirectoryNames, which every FNV/FO3
        // BSA sets). A full parse is acceptable here because this path is rare.
        try
        {
            return ClassifyByFolderNames(BsaParser.Parse(bsaPath));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            // Unreadable/corrupt archive — leave unclassified.
            return (false, false);
        }
    }

    /// <summary>
    ///     Meshes when a folder name starts with <c>meshes</c>, textures when one starts with <c>textures</c>.
    /// </summary>
    private static (bool Meshes, bool Textures) ClassifyByFolderNames(BsaArchive archive)
    {
        var hasMeshes = false;
        var hasTextures = false;
        foreach (var folder in archive.Folders)
        {
            if (folder.Name is not { } name)
            {
                continue;
            }

            if (name.StartsWith("meshes", StringComparison.OrdinalIgnoreCase))
            {
                hasMeshes = true;
            }
            else if (name.StartsWith("textures", StringComparison.OrdinalIgnoreCase))
            {
                hasTextures = true;
            }

            if (hasMeshes && hasTextures)
            {
                break;
            }
        }

        return (hasMeshes, hasTextures);
    }

    /// <summary>Whether the file opens with the version dword that stands in for a Morrowind archive's magic.</summary>
    private static bool IsMorrowindArchive(string bsaPath)
    {
        try
        {
            using var stream = File.OpenRead(bsaPath);
            Span<byte> first = stackalloc byte[4];
            return stream.ReadAtLeast(first, first.Length, false) == first.Length &&
                   BinaryPrimitives.ReadUInt32LittleEndian(first) == MorrowindBsaParser.MorrowindVersion;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    ///     A Morrowind archive, parsed once (it used to be parsed twice, for the header and then for the folder
    ///     names): a nameless Xbox archive (<see cref="BsaHeader.IsNameless" />), which has no folder names, by the
    ///     extension its payloads imply (<see cref="BsaFileRecord.PayloadExtension" />: <c>.nif</c> or <c>.kf</c>
    ///     meshes, <c>.dds</c> textures); any other by its folder names, as before. Retail: both Xbox archives hold
    ///     both (2002: 5,793 NIF and KF payloads, 5,161 DDS; Game of the Year 7,320 and 6,233).
    /// </summary>
    private static (bool Meshes, bool Textures) ClassifyMorrowind(string bsaPath)
    {
        try
        {
            var archive = MorrowindBsaParser.Parse(bsaPath);
            if (!archive.Header.IsNameless)
            {
                return ClassifyByFolderNames(archive);
            }

            var files = archive.AllFiles.ToArray();
            return (files.Any(static file => file.PayloadExtension is ".nif" or ".kf"),
                files.Any(static file => file.PayloadExtension == ".dds"));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // Unreadable or corrupt archive: leave unclassified.
            return (false, false);
        }
    }

    /// <summary>
    ///     Classifies a GNRL (general) BA2 by scanning its name-table paths for <c>meshes\</c> /
    ///     <c>textures\</c> / <c>materials\</c> prefixes. BA2 has no BSA-style content-flag bits, so this
    ///     is the only signal. A <c>materials\</c> archive (Fallout 4 / 76 ship a <c>… - Materials.ba2</c>
    ///     full of <c>.bgsm</c>/<c>.bgem</c>) counts as a TEXTURE source: a FO4/76 NIF's
    ///     BSLightingShaderProperty Name is a <c>.bgsm</c> path, and the texture resolver follows it
    ///     through the material file to the real textures (<c>NifTextureResolver.LoadFromMaterial</c>), so
    ///     the materials archive must reach the resolver's source set — without it every FO76 shape
    ///     resolves no diffuse and the whole world renders untextured. A GNRL BA2 with no usable name
    ///     table (hash-only paths) classifies as neither — it can't be path-resolved anyway.
    /// </summary>
    private static (bool Meshes, bool Textures) ClassifyBa2GeneralContent(string ba2Path)
    {
        try
        {
            // Classification needs only the trailing path table. Ba2Parser.Parse first materializes
            // every 36-byte GNRL record and every name into a retained object graph; on a current
            // Starfield install, archive discovery would do that for more than 1.6 million entries
            // even though those graphs are thrown away immediately. Seek straight to the name table
            // and stream it instead. This preserves content-based classification for oddly named mod
            // archives while keeping application startup proportional to path bytes, not record
            // allocations.
            using var stream = new FileStream(
                ba2Path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                64 * 1024,
                FileOptions.SequentialScan);
            using var reader = new BinaryReader(stream, Encoding.UTF8, true);
            var header = Ba2Header.Read(reader);
            if (header.Type != Ba2HeaderType.General || !header.HasNameTable)
            {
                return (false, false);
            }

            stream.Seek(checked((long)header.NameTableOffset), SeekOrigin.Begin);
            var hasMeshes = false;
            var hasTextures = false;
            var nameBuffer = ArrayPool<byte>.Shared.Rent(ushort.MaxValue);
            try
            {
                for (uint index = 0; index < header.FileCount; index++)
                {
                    var length = reader.ReadUInt16();
                    var nameBytes = nameBuffer.AsSpan(0, length);
                    stream.ReadExactly(nameBytes);

                    // Prefixes are ASCII even though the rest of a BA2 path is UTF-8. Compare the
                    // raw bytes so a textures-only Starfield archive can scan hundreds of thousands
                    // of names without allocating a byte[] and string for every discarded path.
                    // "geometries\" counts as mesh content: Starfield splits vertex/index buffers
                    // out of its NIFs into hash-named blobs under that root.
                    if (HasBa2Root(nameBytes, "meshes"u8) ||
                        HasBa2Root(nameBytes, "geometries"u8))
                    {
                        hasMeshes = true;
                    }
                    else if (HasBa2Root(nameBytes, "textures"u8) ||
                             HasBa2Root(nameBytes, "materials"u8))
                    {
                        hasTextures = true;
                    }

                    if (hasMeshes && hasTextures)
                    {
                        break;
                    }
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(nameBuffer);
            }

            return (hasMeshes, hasTextures);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or
                                       UnauthorizedAccessException or OverflowException)
        {
            return (false, false);
        }
    }

    private static bool HasBa2Root(ReadOnlySpan<byte> path, ReadOnlySpan<byte> root)
    {
        if (path.Length <= root.Length)
        {
            return false;
        }

        var separator = path[root.Length];
        if (separator != (byte)'/' && separator != (byte)'\\')
        {
            return false;
        }

        for (var index = 0; index < root.Length; index++)
        {
            var value = path[index];
            if (value is >= (byte)'A' and <= (byte)'Z')
            {
                value += 'a' - 'A';
            }

            if (value != root[index])
            {
                return false;
            }
        }

        return true;
    }

    private readonly record struct ArchiveFileIdentity(
        string Path,
        long Length,
        long LastWriteTimeUtcTicks);

    private readonly record struct KnownArchiveClassification(
        string Path,
        bool Meshes,
        bool Textures);

    private sealed class DiscoveryCacheSlot
    {
        internal object Gate { get; } = new();

        internal ArchiveFileIdentity[]? Identity { get; set; }

        internal BsaDiscoveryResult? Result { get; set; }
    }
}
