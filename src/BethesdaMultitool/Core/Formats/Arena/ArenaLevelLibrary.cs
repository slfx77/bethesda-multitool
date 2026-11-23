using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Vfs;
using ArchiveEntry = BethesdaMultitool.Core.Formats.Archives.ArchiveEntry;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     Everything an Arena level needs from its install to become a textured scene: the
///     <c>.INF</c> its <c>INFO</c> chunk names, the wall/floor art that .INF lists, and
///     <c>PAL.COL</c> to colour it — each read loose from the data directory first and from
///     <c>GLOBAL.BSA</c> second, which is the precedence the game applies (three of the five loose
///     .INF files differ from their archived namesakes).
///     <para>
///         ⚠ A level without an <c>INFO</c> chunk — every one of the 455 retail city-block and
///         whole-city levels — is textured by the game through a city .INF chosen from the
///         location's climate and the weather (<c>TCN.INF</c> = temperate, city, clear; the
///         reference's <c>ArenaCityUtils</c>). Nothing in the .MIF says which, so this library
///         defaults to <see cref="DefaultCityInf" /> and the wilderness to
///         <see cref="DefaultWildernessInf" />, and a caller may override either. That is a
///         presentation default, stated as such.
///     </para>
///     <para>
///         The data root may also be ONE FILE, a disc image whose root holds the data (the Arena v1.07 CD as the
///         <c>.chd</c> the corpus stores, or any image <see cref="IArchiveOpener.Open" /> mounts), read as the directory it
///         holds (<see cref="ImageDataRoot" />): the loose files are the entries at the image's root, and GLOBAL.BSA is the
///         one at the root, read out of the image and opened in memory. This library is the one way every Arena reader
///         reads an install (the record synthesizer, the world adapter, the generator's tables), so each reads an image
///         exactly as it reads the directory the image unpacks to. Which image a command takes as the Arena install is
///         the disc probe's to say (<c>ClassicSourceProbe.TryDetectDiscInstall</c>): its gate admits the <c>.chd</c> and
///         a 2,048-byte-sector <c>.iso</c>, never a <c>.cue</c> or a raw <c>.bin</c>, which reach this library only when a
///         caller opens one directly (<c>render classic-world --profile arena</c>).
///     </para>
/// </summary>
internal sealed class ArenaLevelLibrary : IDisposable
{
    /// <summary>The archive the game keeps most of its data in.</summary>
    public const string GlobalArchiveName = "GLOBAL.BSA";

    /// <summary>The game-world palette.</summary>
    public const string PaletteName = "PAL.COL";

    /// <summary>City .INF used when a level names none: temperate climate, clear weather.</summary>
    public const string DefaultCityInf = "TCN.INF";

    /// <summary>Wilderness .INF used for .RMD chunks: temperate climate, clear weather.</summary>
    public const string DefaultWildernessInf = "TWN.INF";

    /// <summary>The synthetic black roof's presentation identity, not an original texture filename.</summary>
    public const string UndefinedRoofPresentation = "arena.presentation.undefined-roof.solid-black/1";

    private readonly ArchiveHandle? _archive;
    private readonly Dictionary<string, string> _archiveEntries;
    private readonly ArchiveHandle? _image;
    private readonly string _imageRoot;
    private readonly Dictionary<string, ArchiveEntry> _imageFiles;
    private readonly Dictionary<string, XnGineTexturePng?> _textureCache = new(StringComparer.OrdinalIgnoreCase);
    private Palette? _palette;
    private bool _paletteResolved;

    private ArenaLevelLibrary(string dataRoot, ArchiveHandle? image, Dictionary<string, ArchiveEntry> imageFiles,
        ArchiveHandle? archive)
    {
        DataRoot = dataRoot;
        _image = image;
        _imageRoot = image is null ? string.Empty : ImageDataRoot.InstallDirectory(image);
        _imageFiles = imageFiles;
        _archive = archive;
        _archiveEntries = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (archive is not null)
        {
            foreach (var entry in archive.ListFiles())
            {
                _archiveEntries.TryAdd(entry.Name, entry.FullPath);
            }
        }
    }

    /// <summary>
    ///     The ARENA data directory, or the disc image whose root holds the data (see the type remarks), as given to
    ///     <see cref="Open" />.
    /// </summary>
    public string DataRoot { get; }

    /// <summary>True when GLOBAL.BSA was found beside the data (in the directory, or at the image's root).</summary>
    public bool HasArchive => _archive is not null;

    /// <summary>True when <see cref="DataRoot" /> is a disc image read as the directory it holds.</summary>
    public bool IsImage => _image is not null;

    /// <summary>
    ///     Finds the data directory a path belongs to: the directory itself or the nearest
    ///     ancestor holding <c>GLOBAL.BSA</c> or <c>PAL.COL</c>, or null.
    /// </summary>
    public static string? FindDataRoot(string path)
    {
        ArgumentNullException.ThrowIfNull(path);

        string? current;
        try
        {
            var full = Path.GetFullPath(path);
            current = Directory.Exists(full) ? full : Path.GetDirectoryName(full);
        }
        catch (Exception e) when (e is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return null;
        }

        for (var depth = 0; current is not null && depth < 4; depth++)
        {
            if (File.Exists(Path.Combine(current, GlobalArchiveName)) || File.Exists(Path.Combine(current, PaletteName)))
            {
                return current;
            }

            current = Path.GetDirectoryName(current);
        }

        return null;
    }

    /// <summary>
    ///     <see cref="FindDataRoot" /> for a directory handed over by the asset browser, which is the
    ///     PARENT of the opened source: a folder session on the ARENA directory itself arrives as
    ///     its parent, so the immediate children are probed too, after the directory and its
    ///     ancestors.
    /// </summary>
    public static string? FindDataRootNear(string directory)
    {
        ArgumentNullException.ThrowIfNull(directory);

        if (FindDataRoot(directory) is { } root)
        {
            return root;
        }

        if (!Directory.Exists(directory))
        {
            return null;
        }

        try
        {
            return Directory.EnumerateDirectories(directory)
                .FirstOrDefault(child => File.Exists(Path.Combine(child, GlobalArchiveName)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Opens the library on a data directory (GLOBAL.BSA optional, but expected), or on an existing file, which is a disc
    ///     image read as the directory it holds (see the type remarks): mounted once here, its GLOBAL.BSA read out whole and
    ///     opened in memory.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     The data root is a file no archive reader opens, or its root's GLOBAL.BSA is no Arena BSA (or is larger than
    ///     <see cref="ImageDataRoot.ArchiveAllowanceBytes" />); an unreadable GLOBAL.BSA in a directory fails as it always has.
    /// </exception>
    public static ArenaLevelLibrary Open(IArchiveOpener archiveOpener, string dataRoot)
    {
        ArgumentNullException.ThrowIfNull(dataRoot);
        ArgumentNullException.ThrowIfNull(archiveOpener);
        if (File.Exists(dataRoot))
        {
            return OpenImage(archiveOpener, dataRoot);
        }

        var archivePath = Path.Combine(dataRoot, GlobalArchiveName);
        ArchiveHandle? archive = null;
        if (File.Exists(archivePath))
        {
            archive = archiveOpener.Open(archivePath);
        }

        return new ArenaLevelLibrary(dataRoot, null, new Dictionary<string, ArchiveEntry>(), archive);
    }

    /// <summary>Reads a data file by name — loose first, then the archive. Null when neither has it.</summary>
    public byte[]? ReadFile(string name, out bool fromArchive)
    {
        ArgumentNullException.ThrowIfNull(name);
        fromArchive = false;

        if (ReadLooseFile(name) is { } loose)
        {
            return loose;
        }

        if (_archive is not null && _archiveEntries.TryGetValue(name, out var fullPath))
        {
            fromArchive = true;
            return _archive.ReadFile(fullPath);
        }

        return null;
    }

    /// <summary>
    ///     Reads a file the data root holds loose, in the directory or at the image's root (a name with a folder in it, in
    ///     that folder), without consulting GLOBAL.BSA: what the game opens only loose, such as TEMPLATE.DAT, the CITYDATA
    ///     copies and the executables. Null when there is no such file.
    /// </summary>
    /// <param name="name">The file name, as the game spells it.</param>
    /// <returns>The bytes, or null.</returns>
    public byte[]? ReadLooseFile(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (_image is not null)
        {
            return FindImageFile(name) is { } entry ? _image.Extract(entry) : null;
        }

        var loosePath = Path.Combine(DataRoot, name);
        return File.Exists(loosePath) ? File.ReadAllBytes(loosePath) : null;
    }

    /// <summary>
    ///     Every data file with an extension the library can read, each once: the loose files in <see cref="DataRoot" />
    ///     (its top level, or the image's root) and the archive's entries, a loose file shadowing the archive entry of the
    ///     same name exactly as <see cref="ReadFile" /> does (the game's precedence). Names compare without regard to case; a
    ///     shadowing loose file keeps its on-disk spelling, which is the one <see cref="ReadFile" /> opens on a case-sensitive
    ///     file system.
    /// </summary>
    /// <param name="extension">The extension, with its dot (<c>.MIF</c>), compared without regard to case.</param>
    /// <returns>The files, in ordinal order of their upper-case names.</returns>
    public IReadOnlyList<ArenaDataFile> ListFiles(string extension)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(extension);

        var files = new Dictionary<string, ArenaDataFile>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in LooseNames())
        {
            if (name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                files.TryAdd(name, new ArenaDataFile(name, ArenaDataFileResidency.Loose));
            }
        }

        foreach (var name in _archiveEntries.Keys)
        {
            if (!name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            files[name] = files.TryGetValue(name, out var loose)
                ? loose with { Residency = ArenaDataFileResidency.LooseShadowingArchive }
                : new ArenaDataFile(name, ArenaDataFileResidency.Archive);
        }

        return [.. files.Values.OrderBy(static file => file.Name.ToUpperInvariant(), StringComparer.Ordinal)];
    }

    /// <summary>
    ///     Mounts a disc image as the data root (see the type remarks): its root's entries are the loose files, the first of
    ///     each name ignoring case (<see cref="ImageDataRoot.FilesIn" />), and its root's GLOBAL.BSA, when it has one, is the
    ///     archive. The image stays mounted until the library is disposed.
    /// </summary>
    private static ArenaLevelLibrary OpenImage(IArchiveOpener archiveOpener, string imagePath)
    {
        var image = archiveOpener.Open(imagePath);
        ArchiveHandle? archive = null;
        try
        {
            var files = new Dictionary<string, ArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, entry) in ImageDataRoot.FilesIn(image.ListFiles(), ImageDataRoot.InstallDirectory(image)))
            {
                files.TryAdd(name, entry);
            }

            if (files.TryGetValue(GlobalArchiveName, out var global))
            {
                archive = ImageDataRoot.OpenArchive(archiveOpener, image, global);
            }

            return new ArenaLevelLibrary(imagePath, image, files, archive);
        }
        catch
        {
            archive?.Dispose();
            image.Dispose();
            throw;
        }
    }

    /// <summary>The names of the loose files: the image's root entries, or the directory's top-level files.</summary>
    private IEnumerable<string> LooseNames()
    {
        if (_image is not null)
        {
            return _imageFiles.Keys;
        }

        return Directory.Exists(DataRoot)
            ? Directory.EnumerateFiles(DataRoot).Select(static path => Path.GetFileName(path))
            : [];
    }

    /// <summary>
    ///     The image entry a loose name reads: a root file by name, or, for a name with a folder in it, the file of that name
    ///     in that folder (<see cref="ImageDataRoot.Find" />); null when the image has none.
    /// </summary>
    private ArchiveEntry? FindImageFile(string name)
    {
        var path = VfsPath.Normalize(name);
        var cut = path.LastIndexOf('\\');
        if (cut < 0)
        {
            return _imageFiles.TryGetValue(path, out var root) ? root : null;
        }

        var folder = _imageRoot.Length == 0 ? path[..cut] : _imageRoot + "\\" + path[..cut];
        return ImageDataRoot.Find(_image!.ListFiles(), folder, path[(cut + 1)..]);
    }

    /// <summary>
    ///     Reads and parses an .INF, decrypting it when it came from the archive — residency, not
    ///     content, decides that. Null when the install has no such file.
    /// </summary>
    public ArenaInfFile? ResolveInf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var fileName = name.EndsWith(".INF", StringComparison.OrdinalIgnoreCase) ? name : name + ".INF";
        var bytes = ReadFile(fileName, out var fromArchive);
        return bytes is null ? null : ArenaInfFile.Parse(bytes, fileName.ToUpperInvariant(), fromArchive);
    }

    /// <summary>
    ///     The texture index a level resolves through: the .INF it names, or the world's default
    ///     when it names none (or when <paramref name="overrideInf" /> is given).
    /// </summary>
    /// <returns>Null when no candidate .INF exists in the install.</returns>
    public ArenaInfVoxelTextures? ResolveTextures(string? infoName, ArenaMapKind kind, string? overrideInf, out string resolvedName)
    {
        resolvedName = InfFileName(infoName, kind, overrideInf);
        var inf = ResolveInf(resolvedName);
        return inf is null ? null : ArenaInfVoxelTextures.FromInf(inf);
    }

    /// <summary>
    ///     The .INF file name a level resolves its textures through: <paramref name="overrideInf" />, else the level's own
    ///     INFO name, else the world's default (<see cref="DefaultWildernessInf" /> for the wilderness,
    ///     <see cref="DefaultCityInf" /> otherwise), upper-cased with <c>.INF</c> appended when it lacks it. The one rule
    ///     <see cref="ResolveTextures" /> and the Arena scene readers apply.
    /// </summary>
    /// <param name="infoName">The level's INFO name, or null.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <param name="overrideInf">An .INF the caller names instead, or null.</param>
    /// <returns>The file name.</returns>
    public static string InfFileName(string? infoName, ArenaMapKind kind, string? overrideInf)
    {
        var candidate = overrideInf
                        ?? (string.IsNullOrWhiteSpace(infoName) ? null : infoName)
                        ?? (kind == ArenaMapKind.Wilderness ? DefaultWildernessInf : DefaultCityInf);
        var name = candidate.ToUpperInvariant();
        return name.EndsWith(".INF", StringComparison.Ordinal) ? name : name + ".INF";
    }

    /// <summary>The world kind a .MIF level is: interior when it names its own .INF, city otherwise.</summary>
    public static ArenaMapKind KindOf(ArenaMifLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return string.IsNullOrWhiteSpace(level.InfoFile) ? ArenaMapKind.City : ArenaMapKind.Interior;
    }

    /// <summary>
    ///     A texture provider for the GLB exporter, bound to one level's index: maps the
    ///     assembler's (archive, slot) material keys to decoded PNGs.
    /// </summary>
    public Func<int, int, XnGineTexturePng?> TextureProviderFor(ArenaInfVoxelTextures textures)
    {
        ArgumentNullException.ThrowIfNull(textures);
        return (archive, record) =>
        {
            if (archive != ArenaSceneAssembler.TextureArchive)
            {
                return null;
            }

            if (record == ArenaSceneAssembler.UndefinedRoofRecord)
            {
                if (!_textureCache.TryGetValue(UndefinedRoofPresentation, out var roof))
                {
                    roof = UndefinedRoofPng();
                    _textureCache.Add(UndefinedRoofPresentation, roof);
                }

                return roof;
            }

            if (ArenaChasmSurfaces.IsSurfaceRecord(record))
            {
                return ResolveChasmSurfacePng(record);
            }

            var keyed = ArenaSceneAssembler.IsKeyedRecord(record);
            var slotIndex = keyed ? ArenaSceneAssembler.KeyedSlot(record) : record;
            if (slotIndex < 0 || slotIndex >= textures.Slots.Count)
            {
                return null;
            }

            var slot = textures.Slots[slotIndex];
            return ResolveTexture(slot.FileName, slot.SetIndex, keyed);
        };
    }

    /// <summary>
    ///     Owner-approved presentation for undefined wall and MAP2 caps: one opaque black texel, independent of
    ///     PAL.COL or any original texture. Authored platform caps and ceilings do not use this record.
    /// </summary>
    public static DecodedTexture UndefinedRoofTexture()
    {
        return DecodedTexture.FromBaseLevel([0, 0, 0, 255], 1, 1, generateMipChain: false);
    }

    /// <summary>The same declared black presentation for legacy GLB export, with lighting disabled.</summary>
    public static XnGineTexturePng UndefinedRoofPng()
    {
        var texture = UndefinedRoofTexture();
        return new XnGineTexturePng(PngWriter.EncodeRgba(texture.Pixels, 1, 1), 1, 1, UndefinedRoofPresentation)
        {
            Unlit = true
        };
    }

    /// <summary>
    ///     Decodes one wall/floor image (or one tile of a .SET) to PNG through PAL.COL; null when it cannot be.
    ///     <paramref name="keyed" /> makes palette index 0 transparent and marks the texture for an alpha mask, as ACD.EXE
    ///     draws a transparent wall, an edge plate, a door and a platform side (<see cref="ArenaSceneAssembler.KeyedRecordBase" />).
    /// </summary>
    public XnGineTexturePng? ResolveTexture(string fileName, int? setIndex, bool keyed = false)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        var key = (setIndex is { } tile ? $"{fileName}#{tile}" : fileName) + (keyed ? "#index0" : string.Empty);
        if (_textureCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var png = DecodeTexture(fileName, setIndex, keyed);
        _textureCache[key] = png;
        return png;
    }

    /// <summary>
    ///     Decodes one wall/floor image (or one tile of a .SET) to RGBA through PAL.COL — the form
    ///     the GUI viewer registers as a generated texture. Null when the file or palette is missing
    ///     or the image will not decode.
    /// </summary>
    public DecodedTexture? ResolveDecoded(string fileName, int? setIndex, bool keyed = false)
    {
        ArgumentNullException.ThrowIfNull(fileName);

        var palette = keyed ? ResolvePalette()?.WithTransparentIndex(0) : ResolvePalette();
        var bytes = ReadFile(fileName, out _);
        if (palette is null || bytes is null)
        {
            return null;
        }

        ArenaImgDecodeResult decoded;
        try
        {
            decoded = ArenaImgDecoder.Decode(bytes, fileName);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        var index = setIndex ?? 0;
        if (index < 0 || index >= decoded.Images.Count)
        {
            return null;
        }

        return decoded.Images[index].ToDecodedTexture(decoded.EmbeddedPalette ?? palette);
    }

    /// <summary>
    ///     The texture a chasm surface record draws with in the 3D pane and <c>classic level export</c>, whose samplers only
    ///     repeat: a wet or lava surface's kept rows (<see cref="ArenaChasmSurfaces" />: rows 36 to 72 of frame 0 of
    ///     WATERANI.RCI or LAVAANI.RCI, five raw 8-bit 320 x 100 frames each, loose on the retail Steam install, read through
    ///     PAL.COL) tiled two by two with their mirror images, 640 x 74, so that plain repeat over it shows texel for texel
    ///     what the scene readers' mirrored repeat over the 320 x 37 rows shows; the dry bottom one texel of PAL.COL entry
    ///     0x70. Null for any other record, or when the file or the palette is missing.
    /// </summary>
    /// <param name="record">The assembly record (<see cref="ArenaChasmSurfaces.IsSurfaceRecord" />).</param>
    /// <returns>The texture, or null.</returns>
    public DecodedTexture? ResolveChasmSurface(int record)
    {
        var palette = ResolvePalette();
        if (palette is null)
        {
            return null;
        }

        if (record == ArenaChasmSurfaces.DryBottomRecord)
        {
            return new IndexedBitmap(1, 1, [ArenaChasmSurfaces.DryFillIndex]).ToDecodedTexture(palette);
        }

        var bytes = ArenaChasmSurfaces.SurfaceFile(record) is { } fileName ? ReadFile(fileName, out _) : null;
        if (bytes is null || bytes.Length < ArenaChasmSurfaces.FrameWidth * ArenaChasmSurfaces.FrameHeight)
        {
            return null;
        }

        var rows = bytes.AsSpan(ArenaChasmSurfaces.CropOffset, ArenaChasmSurfaces.CropLength);
        const int width = ArenaChasmSurfaces.FrameWidth;
        const int height = ArenaChasmSurfaces.CropRowCount;
        var tiled = new byte[4 * width * height];
        for (var y = 0; y < 2 * height; y++)
        {
            var sourceY = y < height ? y : 2 * height - 1 - y;
            for (var x = 0; x < 2 * width; x++)
            {
                var sourceX = x < width ? x : 2 * width - 1 - x;
                tiled[y * 2 * width + x] = rows[sourceY * width + sourceX];
            }
        }

        return new IndexedBitmap(2 * width, 2 * height, tiled).ToDecodedTexture(palette);
    }

    /// <summary>The generated-texture path the viewer keys a chasm surface record's image under.</summary>
    /// <param name="record">The assembly record.</param>
    /// <returns>The path.</returns>
    public static string ViewerSurfacePathFor(int record)
    {
        return "arena/chasm/" + (ArenaChasmSurfaces.SurfaceFile(record) ?? "DRY");
    }

    /// <summary>
    ///     The water lines of one level's wet and lava chasms (<see cref="ArenaChasmWaterLines" />), each read from its
    ///     <c>*WETCHASM</c> or <c>*LAVACHASM</c> wall texture's stored indices, as the scene readers read them, so the 3D
    ///     pane and <c>classic level export</c> cut the pit walls at the same depth; full depth for a chasm type the .INF
    ///     names no texture for or whose texture is missing or not a raw wall or a .SET tile.
    /// </summary>
    /// <param name="textures">The level's voxel-texture index.</param>
    /// <returns>The water lines.</returns>
    public ArenaChasmWaterLines WaterLinesFor(ArenaInfVoxelTextures textures)
    {
        ArgumentNullException.ThrowIfNull(textures);
        return new ArenaChasmWaterLines(WaterLine(textures, textures.WetChasmIndex),
            WaterLine(textures, textures.LavaChasmIndex));
    }

    private float WaterLine(ArenaInfVoxelTextures textures, int? slotIndex)
    {
        if (slotIndex is not { } index || index < 0 || index >= textures.Slots.Count)
        {
            return ArenaChasmSurfaces.PitWallDepth;
        }

        var slot = textures.Slots[index];
        var bytes = ReadFile(slot.FileName, out _);
        if (bytes is null)
        {
            return ArenaChasmSurfaces.PitWallDepth;
        }

        try
        {
            var layout = ArenaImgDecoder.ReadLayout(bytes, slot.FileName);
            return ArenaChasmSurfaces.WaterLineDepth(bytes, layout, slot.SetIndex ?? 0) ?? ArenaChasmSurfaces.PitWallDepth;
        }
        catch (InvalidDataException)
        {
            return ArenaChasmSurfaces.PitWallDepth;
        }
    }

    private XnGineTexturePng? ResolveChasmSurfacePng(int record)
    {
        var key = "chasm#" + ViewerSurfacePathFor(record);
        if (_textureCache.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var texture = ResolveChasmSurface(record);
        var png = texture is null
            ? null
            : new XnGineTexturePng(PngWriter.EncodeRgba(texture.Pixels, texture.Width, texture.Height), texture.Width,
                texture.Height);
        _textureCache[key] = png;
        return png;
    }

    /// <summary>
    ///     The generated-texture path the viewer keys one slot's image under; a keyed image (palette index 0 transparent)
    ///     takes its own path.
    /// </summary>
    public static string ViewerTexturePathFor(ArenaVoxelTextureSlot slot, bool keyed = false)
    {
        return $"arena/texture/{slot.FileName.ToUpperInvariant()}/{slot.SetIndex ?? 0}" + (keyed ? "/index0" : string.Empty);
    }

    private XnGineTexturePng? DecodeTexture(string fileName, int? setIndex, bool keyed)
    {
        var texture = ResolveDecoded(fileName, setIndex, keyed);
        if (texture is null)
        {
            return null;
        }

        return new XnGineTexturePng(
            PngWriter.EncodeRgba(texture.Pixels, texture.Width, texture.Height), texture.Width, texture.Height)
        {
            AlphaMask = keyed
        };
    }

    private Palette? ResolvePalette()
    {
        if (_paletteResolved)
        {
            return _palette;
        }

        _paletteResolved = true;
        var bytes = ReadFile(PaletteName, out _);
        if (bytes is not null)
        {
            try
            {
                _palette = Palette.LoadArenaCol(bytes);
            }
            catch (InvalidDataException)
            {
                _palette = null;
            }
        }

        return _palette;
    }

    public void Dispose()
    {
        _archive?.Dispose();
        _image?.Dispose();
    }
}

/// <summary>Where a data file <see cref="ArenaLevelLibrary.ReadFile" /> reads lives.</summary>
internal enum ArenaDataFileResidency
{
    /// <summary>Only loose in the data directory.</summary>
    Loose,

    /// <summary>Only inside GLOBAL.BSA.</summary>
    Archive,

    /// <summary>Loose and archived under the same name; the loose file is the one read, as the game reads it.</summary>
    LooseShadowingArchive
}

/// <summary>One data file the library lists (<see cref="ArenaLevelLibrary.ListFiles" />).</summary>
/// <param name="Name">The name <see cref="ArenaLevelLibrary.ReadFile" /> reads it by (a loose file's on-disk spelling).</param>
/// <param name="Residency">Where it lives.</param>
internal sealed record ArenaDataFile(string Name, ArenaDataFileResidency Residency);
