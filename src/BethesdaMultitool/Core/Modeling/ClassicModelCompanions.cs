using System.Collections.Concurrent;
using System.Globalization;
using System.IO.Enumeration;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     The companion source of the classic XnGine model readers (cut-1c plan section 5, "Companion resolution"): an
///     <see cref="IAssetSource" /> over one or more classic data roots whose <see cref="ResolveAsync" /> is the
///     <see cref="ModelCompanionResolver" /> a model read uses to find a mesh's textures and palettes by their source-native
///     names: <c>TEXTURE.042</c>, <c>ART_PAL.COL</c>, <c>WALL35.BSI</c> inside <c>BSI.BSA</c>, <c>WORLD.INI</c>, a map
///     palette such as <c>island.COL</c>, and <c>TEXBSI.042</c>; and, since cut-2 slice S1, the mesh records a scene
///     reader places, such as <c>7ARCH.3D</c> inside Battlespire's <c>3D.BSA</c>, since slice S3 Daggerfall's ARCH3D
///     records by object id (<c>5090</c>) and its dungeon blocks by name (<c>N0000002.RDB</c>), since slice S4 its exterior
///     blocks by name (<c>RESIAL07.RMB</c>), and since slice S5 an Arena
///     level's <c>.INF</c>, <c>.IMG</c> and <c>.SET</c> files (<c>HALLS1.INF</c>, <c>TBS2.SET</c>) and <c>PAL.COL</c>, and
///     since slice B11 its animated flats' <c>.DFA</c> files (<c>NFOUNT1M.DFA</c>).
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
///             images in that archive, stored LZSS-compressed or not; the entry is served decompressed). A name holding a
///             wildcard is GAME.EXE's own findfirst request, <c>STEM*.BSI</c> (since 2026-10-09, what the XnGine reader asks
///             for a mesh texture): each of those archives answers it with the FIRST entry, in directory order, that
///             <see cref="BattlespireBsiLookup.Matches" /> accepts, so a findfirst is never ambiguous, and no other location
///             answers a wildcard.</item>
///         <item><c>*.3D</c> (cut-2 slice S1, the Battlespire level scene): an entry of <c>R/3D.BSA</c>, then of
///             <c>R/3D.BS6</c>, then of <c>R/GAMEDATA/3D.BSA</c> and <c>R/GAMEDATA/3D.BS6</c>, then a loose file in R: the
///             legacy <c>BattlespireMeshLibrary</c>'s order (3D.BSA's 2,400 records, 3D.BS6's 2,115, then the 245 loose
///             meshes; no name repeats inside either archive, measured 2026-10-04). Entries are served decompressed. No
///             model reader asked for a <c>.3D</c> before, so no earlier lookup changes.</item>
///         <item><c>*.ROB</c> and <c>*.3DC</c> (cut-2 slice S2, the Redguard map scene): <c>R/3dart</c>, then R: a map's
///             own ROB and the loose <c>.3DC</c> an empty ROB segment stands for live beside the TEXTURE files, where the
///             legacy <c>RedguardMeshLibrary</c> looks for both. No reader asked for either name before.</item>
///         <item><c>SHADE.nnn</c> (B6, the Redguard world view's terrain light, 2026-10-10): the same, <c>R/3dart</c> then R,
///             where retail keeps every SHADE table beside the TEXTURE files (<c>3dart/SHADE.000</c>). Before this rule the
///             name took the root-only default and every shaded world view fell back to raw texels. Numbered
///             <c>HAZE.nnn</c> tables use the same locations for the terrain palette light post-pass; a root-only
///             layout, such as Battlespire's GAMEDATA, still resolves the table from R.</item>
///         <item><c>*.WLD</c> (slice S2): <c>R/maps</c>, then R, where WORLD.INI's <c>world_world</c> entries and an
///             unregistered map's same-stem terrain point. No reader asked for a <c>.WLD</c> before.</item>
///         <item>A decimal object id, optionally <c>~k</c> (cut-2 slice S3, the Daggerfall dungeon scenes): an entry of
///             <c>R/ARCH3D.BSA</c>, then of <c>R/ARENA2/ARCH3D.BSA</c>, then a loose record in R (BMT's <c>archive extract</c>
///             writes ARCH3D records named by id). The archive lists its first record of an id under the bare id, the
///             record the game's lookup takes, and a later repeat as <c>id~k</c>. No reader asked for a digits-only name
///             before. An object id also resolves in the ARCH3D.BSA a directory's PACKED.DAT holds when no loose one
///             exists (the 1.0 CD, <see cref="ClassicPackedArchive" />), opened in memory once. The 1995 demos'
///             ARCH3D.BSA is Arena's container, which lists its records by their stored names
///             (<c>55004DOR.3D</c>): when no entry of an ARCH3D.BSA location is named exactly the bare id, that
///             location answers it with the FIRST Arena-form record, in directory order, whose five-digit stem spells
///             the id (<see cref="DaggerfallArch3DFile.ObjectIdOf" />), before a loose record (DF95-RDB-MODELS).
///             Assumed: the demo program's model load is unread, and retail's first-wins comes from the reference's
///             lookup, not FALL.EXE. The November demo stores 99800 twice, byte for byte the same; no demo block names
///             it. On both demos every RDB slot's full name (id and description) is the stored name of the record this
///             rule picks (238 of 238 and 318 of 318), so an exact stored-name lookup would pick the same records. A
///             retail number-record archive holds no Arena-form record, so its lookup is unchanged; an <c>id~k</c> name
///             is never answered from the Arena form.</item>
///         <item><c>*.RDB</c> (slice S3) and <c>*.RMB</c> (slice S4, the RMB exterior scene's location composition): an
///             entry of <c>R/BLOCKS.BSA</c>, then of <c>R/ARENA2/BLOCKS.BSA</c>, then a loose file in R. Before S4 an
///             <c>*.RMB</c> name took the last rule (R alone), which no reader asked for.</item>
///         <item><c>*.INF</c>, <c>*.IMG</c> and <c>*.SET</c> (cut-2 slice S5, the Arena scenes): a loose file in R, then an
///             entry of <c>R/GLOBAL.BSA</c>, the game's own precedence and the order the 3D pane's
///             <c>ArenaLevelLibrary.ReadFile</c> reads them in (three of the five loose retail .INF files differ from their
///             archived namesakes). No reader asked for one of these names before, so a name the root holds resolves exactly
///             as it did. <c>PAL.COL</c> takes the <c>*.COL</c> rule above (it is loose in the Arena data folder).
///             <c>*.DFA</c> joined the rule with slice B11 (the flats' animated sprites, which the game loads by the same
///             precedence); before it a <c>.DFA</c> name took the last rule (R alone), which no reader asked for, and every
///             retail .DFA flat (3,564 placements, all archived) resolved to nothing. <c>*.RCI</c> joined it on 2026-10-09
///             (the chasm surfaces WATERANI.RCI and LAVAANI.RCI, which ACD.EXE opens by the same path; both are loose in
///             the retail data folder and GLOBAL.BSA holds no .RCI, so a retail name resolves exactly as under R alone).</item>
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
///         A data root may also be ONE FILE, a disc image that holds the data at its root (the Arena v1.07 CD as the
///         <c>.chd</c> the corpus stores, or any image <see cref="ArchiveReader.Open" /> mounts, such as an <c>.iso</c> or a
///         <c>.cue</c>), read as the directory it holds by the rule the Arena library follows (<see cref="ImageDataRoot" />):
///         it is mounted when the source opens (a file no archive reader opens is refused there), each loose location is
///         the image's folder of that name (the root itself, <c>ARENA2</c>, <c>3dart</c>, <c>maps</c> or <c>fxart</c>; an
///         image has no parent folder, so the two parent locations hold nothing), and each archive location is the archive
///         of that name in its folder, read out of the image whole and opened in memory. Only the Arena GLOBAL.BSA is
///         admitted that way today (within <see cref="ImageDataRoot.ArchiveAllowanceBytes" />; the XnGine family opens
///         from memory too, but these companions do not admit it inside an image), so an image that holds
///         an archive at any other archive location (BSI.BSA, 3D.BSA, 3D.BS6, ARCH3D.BSA or BLOCKS.BSA, at the root or in
///         <c>GAMEDATA</c> or <c>ARENA2</c>), or a GLOBAL.BSA above that bound, is refused with
///         <see cref="NotSupportedException" /> when the source opens: the directory it unpacks to would serve that
///         archive and the image cannot, so its scenes would lose meshes and textures with no word of why. A GLOBAL.BSA
///         that no family claims holds nothing, as one on disk does. Virtual paths, lengths and resolution order are those
///         of the directory the image unpacks to; an entry's provenance is the image path, then the path inside it.
///     </para>
///     <para>
///         Occurrences: an entry's virtual path is <c>{root}/{location}/{file}</c> (for example <c>0/arena2/TEXTURE.042</c>
///         or <c>0/bsi/WALL35.BSI</c>), with the on-disk spelling of the file, and its occurrence id binds the path to the
///         resolution that issued it. Bytes are read only when an occurrence is opened, bounded by
///         <see cref="MaximumCompanionBytes" /> (the model workflow's 64 MiB companion allowance by default; the largest
///         measured companion is a 1,097,216-byte Redguard TEXTURE file, and the most one retail mesh loads is 2,502,121
///         bytes, slice-7 receipt <c>measure_slice7_textures.json</c>). <c>BSI.BSA</c>, <c>3D.BSA</c> and <c>3D.BS6</c> are
///         each opened once, on first use, and released with this source; so are ARCH3D.BSA and BLOCKS.BSA, and the
///         ARCH3D.BSA a directory's PACKED.DAT holds when no loose one exists (the 1.0 CD), opened in memory once.
///     </para>
///     <para>
///         Container facts (<see cref="IClassicContainerFactsSource" />, since slice S3): an ARCH3D.BSA entry answers its
///         facts (<see cref="ClassicContainerFacts.TryDescribe(IGameFileSystem, string)" /> over the archive), so the XnGine
///         reader learns the record's object id (its name and header row; since DF-PLANE-UV no object id decides a
///         Daggerfall plane's UVs) exactly as it does for <c>mesh info ARCH3D.BSA -e &lt;id&gt;</c>; a 1995
///         Arena-form record answers <see cref="ClassicContainerKind.ArenaFormArch3D" /> with the id its name spells
///         (DF95-RDB-MODELS). Every other companion answers none, as before, so the Battlespire and Redguard readers'
///         documents are unchanged.
///     </para>
///     <para>
///         Ownership: the caller owns this source and keeps it alive until the operation and every returned handle are
///         finished (<see cref="ModelCompanionResolver" />'s contract). Since cut-1c slice 8 the model shell opens it
///         through <see cref="BethesdaModelWorkflow.OpenTextureCompanions(string, IReadOnlyList{string})" /> for every input
///         the classic XnGine readers take, as an <see cref="IModelCompanionSource" />.
///     </para>
/// </remarks>
public sealed class ClassicModelCompanions : IModelCompanionSource, IClassicContainerFactsSource
{
    /// <summary>The companion allowance of one model read: the largest companion this source reads by default.</summary>
    public const long CompanionAllowanceBytes = 64L * 1024 * 1024;

    /// <summary>The Battlespire image archive the <c>*.BSI</c> names resolve inside.</summary>
    public const string BsiArchiveName = "BSI.BSA";

    /// <summary>Battlespire's first mesh archive, the first place a <c>*.3D</c> name resolves.</summary>
    public const string MeshArchiveName = "3D.BSA";

    /// <summary>Battlespire's second mesh archive (a BSA despite the extension), the second place a <c>*.3D</c> name resolves.</summary>
    public const string SecondMeshArchiveName = "3D.BS6";

    /// <summary>Daggerfall's mesh archive, where an object id resolves (cut-2 slice S3).</summary>
    public const string Arch3DArchiveName = "ARCH3D.BSA";

    /// <summary>Daggerfall's block archive, where a <c>*.RDB</c> (cut-2 slice S3) or <c>*.RMB</c> (slice S4) name resolves.</summary>
    public const string BlocksArchiveName = "BLOCKS.BSA";

    /// <summary>Arena's archive, where an <c>*.INF</c>, <c>*.IMG</c> or <c>*.SET</c> name resolves after the root (cut-2 slice S5).</summary>
    public const string ArenaArchiveName = "GLOBAL.BSA";

    private const string RootLocation = "root";
    private const string Arena2Location = "arena2";
    private const string ArtLocation = "3dart";
    private const string MapsLocation = "maps";
    private const string FxArtLocation = "fxart";
    private const string ParentLocation = "parent";
    private const string ParentFxArtLocation = "parent-fxart";
    private const string BsiLocation = "bsi";
    private const string GameDataBsiLocation = "gamedata-bsi";
    private const string MeshArchiveLocation = "3d-bsa";
    private const string SecondMeshArchiveLocation = "3d-bs6";
    private const string GameDataMeshArchiveLocation = "gamedata-3d-bsa";
    private const string GameDataSecondMeshArchiveLocation = "gamedata-3d-bs6";
    private const string Arch3DArchiveLocation = "arch3d-bsa";
    private const string Arena2Arch3DArchiveLocation = "arena2-arch3d-bsa";
    private const string BlocksArchiveLocation = "blocks-bsa";
    private const string Arena2BlocksArchiveLocation = "arena2-blocks-bsa";
    private const string GlobalArchiveLocation = "global-bsa";

    private static readonly string[] TextureLocations = [RootLocation, Arena2Location, ArtLocation];
    private static readonly string[] WorldIniLocations = [RootLocation, ParentLocation];
    private static readonly string[] TexBsiLocations = [FxArtLocation, ParentFxArtLocation, RootLocation];
    private static readonly string[] BsiLocations = [BsiLocation, GameDataBsiLocation];

    private static readonly string[] MeshLocations =
    [
        MeshArchiveLocation, SecondMeshArchiveLocation, GameDataMeshArchiveLocation, GameDataSecondMeshArchiveLocation,
        RootLocation
    ];

    private static readonly string[] Arch3DLocations = [Arch3DArchiveLocation, Arena2Arch3DArchiveLocation, RootLocation];
    private static readonly string[] BlockLocations = [BlocksArchiveLocation, Arena2BlocksArchiveLocation, RootLocation];
    private static readonly string[] ArenaLocations = [RootLocation, GlobalArchiveLocation];
    private static readonly string[] FactLocations = [Arch3DArchiveLocation, Arena2Arch3DArchiveLocation];
    private static readonly string[] OtherLocations = [RootLocation];

    private static readonly string[] ArtLocations = [ArtLocation, RootLocation];

    private static readonly string[] MapsLocations = [MapsLocation, RootLocation];

    private static readonly string[] AllLocations =
    [
        RootLocation, Arena2Location, ArtLocation, FxArtLocation, ParentLocation, ParentFxArtLocation, BsiLocation,
        GameDataBsiLocation, MeshArchiveLocation, SecondMeshArchiveLocation, GameDataMeshArchiveLocation,
        GameDataSecondMeshArchiveLocation, MapsLocation, Arch3DArchiveLocation, Arena2Arch3DArchiveLocation,
        BlocksArchiveLocation, Arena2BlocksArchiveLocation, GlobalArchiveLocation
    ];

    /// <summary>
    ///     Each archive location of an image root (see the type remarks): its folder in the image (the empty string is the
    ///     image's root), the archive's name, and whether the companions open the archive from memory (only the Arena
    ///     GLOBAL.BSA today; the XnGine family opens from memory but is not admitted here). An image that holds an
    ///     archive at a location not admitted is refused when the source opens.
    /// </summary>
    private static readonly (string Location, string Folder, string Archive, bool OpensInMemory)[] ImageArchiveLocations =
    [
        (BsiLocation, string.Empty, BsiArchiveName, false),
        (GameDataBsiLocation, "GAMEDATA", BsiArchiveName, false),
        (MeshArchiveLocation, string.Empty, MeshArchiveName, false),
        (SecondMeshArchiveLocation, string.Empty, SecondMeshArchiveName, false),
        (GameDataMeshArchiveLocation, "GAMEDATA", MeshArchiveName, false),
        (GameDataSecondMeshArchiveLocation, "GAMEDATA", SecondMeshArchiveName, false),
        (Arch3DArchiveLocation, string.Empty, Arch3DArchiveName, false),
        (Arena2Arch3DArchiveLocation, "ARENA2", Arch3DArchiveName, false),
        (BlocksArchiveLocation, string.Empty, BlocksArchiveName, false),
        (Arena2BlocksArchiveLocation, "ARENA2", BlocksArchiveName, false),
        (GlobalArchiveLocation, string.Empty, ArenaArchiveName, true)
    ];

    private readonly ConcurrentDictionary<string, Lazy<ArchiveIndex>> _archives = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Lazy<ArchiveFileSystem?>> _factSystems = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _packedContainers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, string> _issued = new(StringComparer.Ordinal);
    private readonly bool[] _imageRoots;
    private long _nextOccurrence;

    private ClassicModelCompanions(IReadOnlyList<string> dataRoots, Dictionary<string, ArchiveIndex> images,
        long maximumCompanionBytes)
    {
        DataRoots = dataRoots;
        MaximumCompanionBytes = maximumCompanionBytes;
        DisplayName = string.Join(" > ", dataRoots);
        Id = "bmt-classic-companions-" + Guid.NewGuid().ToString("N");
        _imageRoots = [.. dataRoots.Select(images.ContainsKey)];
        foreach (var (path, index) in images)
        {
            // Mounted when the source opened; held with the archives it opens, and released with them.
            var mounted = new Lazy<ArchiveIndex>(() => index, LazyThreadSafetyMode.ExecutionAndPublication);
            _ = mounted.Value;
            _archives[path] = mounted;
        }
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

    /// <summary>
    ///     Opens the source over existing data roots, earlier roots first. A root that is a file is a disc image holding the
    ///     data at its root (see the type remarks), mounted here.
    /// </summary>
    /// <param name="dataRoots">One or more existing directories, or disc images.</param>
    /// <param name="maximumCompanionBytes">The largest companion an open reads (default: the 64 MiB allowance).</param>
    /// <exception cref="ArgumentException">No data root is given.</exception>
    /// <exception cref="DirectoryNotFoundException">Neither a directory nor a file exists at a data root.</exception>
    /// <exception cref="InvalidDataException">A data root is a file no archive reader opens.</exception>
    /// <exception cref="NotSupportedException">
    ///     A data root is an image that holds an archive this source cannot open inside an image (see the type remarks).
    /// </exception>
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
        var images = new Dictionary<string, ArchiveIndex>(StringComparer.Ordinal);
        try
        {
            foreach (var root in dataRoots)
            {
                var full = Path.GetFullPath(root);
                var isDirectory = Directory.Exists(full);
                if (!isDirectory && !File.Exists(full))
                {
                    throw new DirectoryNotFoundException("The data root does not exist: " + root);
                }

                if (roots.Contains(full, StringComparer.Ordinal))
                {
                    continue;
                }

                roots.Add(full);
                if (!isDirectory)
                {
                    var image = ArchiveIndex.Mount(full);
                    images[full] = image;
                    RefuseUnopenableImageArchives(full, image.Entries, image.InstallDirectory);
                }
            }
        }
        catch
        {
            foreach (var image in images.Values)
            {
                image.Reader?.Dispose();
            }

            throw;
        }

        return new ClassicModelCompanions(roots.AsReadOnly(), images, maximumCompanionBytes);
    }

    /// <summary>
    ///     Refuses an image root that holds an archive at an archive location which an image cannot serve (see the type
    ///     remarks): one these companions do not open from inside an image, or a GLOBAL.BSA above
    ///     <see cref="ImageDataRoot.ArchiveAllowanceBytes" />. The directory the image unpacks to would serve either, so
    ///     the image is refused where it is named instead of holding nothing there.
    /// </summary>
    /// <param name="image">The image's full path.</param>
    /// <param name="entries">The image's entries.</param>
    /// <param name="installDirectory">The original typed installer's directory, otherwise the physical image root.</param>
    /// <exception cref="NotSupportedException">The image holds such an archive.</exception>
    internal static void RefuseUnopenableImageArchives(string image, IReadOnlyList<ArchiveEntry> entries,
        string installDirectory = "")
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(entries);
        foreach (var (_, folder, archive, opensInMemory) in ImageArchiveLocations)
        {
            var actualFolder = installDirectory.Length == 0 ? folder : installDirectory + "\\" + folder;
            if (ImageDataRoot.Find(entries, actualFolder, archive) is not { } stored)
            {
                continue;
            }

            var path = VfsPath.Normalize(stored.FullPath);
            if (!opensInMemory)
            {
                throw new NotSupportedException("The data root " + image + " holds " + path + ", an archive these " +
                                                "companions do not open from inside an image (only an Arena " +
                                                "GLOBAL.BSA is); pass the directory the image unpacks to as the data " +
                                                "root.");
            }

            if (stored.Size > ImageDataRoot.ArchiveAllowanceBytes)
            {
                var size = stored.Size.ToString(CultureInfo.InvariantCulture);
                var bound = ImageDataRoot.ArchiveAllowanceBytes.ToString(CultureInfo.InvariantCulture);
                throw new NotSupportedException("The data root " + image + " holds " + path + ", " + size +
                                                " bytes, above the " + bound + "-byte bound an archive inside an " +
                                                "image is read within; pass the directory the image unpacks to as " +
                                                "the data root.");
            }
        }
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
    ///     Every file each location holds, and every entry of each <c>BSI.BSA</c>, <c>3D.BSA</c>, <c>3D.BS6</c>,
    ///     <c>ARCH3D.BSA</c>, <c>BLOCKS.BSA</c> and <c>GLOBAL.BSA</c>, under the virtual paths resolution issues.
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

    /// <inheritdoc />
    /// <remarks>
    ///     Answers only for an entry of ARCH3D.BSA (see the type remarks), through a file system over the archive opened
    ///     once on first use; every other companion, and a path that names no single archive entry, answers null.
    /// </remarks>
    /// <exception cref="ArgumentException">The reference belongs to another source, or names an occurrence this source did not issue.</exception>
    ClassicContainerFacts? IClassicContainerFactsSource.TryGetContainerFacts(AssetReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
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
            root >= DataRoots.Count || !FactLocations.Contains(segments[1], StringComparer.Ordinal))
        {
            return null;
        }

        if (_imageRoots[root])
        {
            // An image root holds no ARCH3D.BSA: an image root does not serve that archive (ImageArchiveLocations), so
            // an image holding one was refused when the source opened (see the type remarks).
            return null;
        }

        var found = Find(root, segments[1], segments[2]).Where(file =>
            string.Equals(file.Name, segments[2], StringComparison.Ordinal)).ToList();
        if (found.Count != 1 || found[0].Entry is not { } entry)
        {
            return null;
        }

        var system = _factSystems.GetOrAdd(found[0].Container, path => new Lazy<ArchiveFileSystem?>(
            () => _packedContainers.ContainsKey(path) ? BorrowFactSystem(path) : OpenFactSystem(path),
            LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        return system is null ? null : ClassicContainerFacts.TryDescribe(system, entry.FullPath);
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

        foreach (var system in _factSystems.Values)
        {
            if (system.IsValueCreated)
            {
                system.Value?.Dispose();
            }
        }

        _factSystems.Clear();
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

        if (upper.EndsWith(".ROB", StringComparison.Ordinal) || upper.EndsWith(".3DC", StringComparison.Ordinal) ||
            IsNumbered(upper, "SHADE.") || IsNumbered(upper, "HAZE."))
        {
            return ArtLocations;
        }

        if (upper.EndsWith(".WLD", StringComparison.Ordinal))
        {
            return MapsLocations;
        }

        if (upper.EndsWith(".RDB", StringComparison.Ordinal) || upper.EndsWith(".RMB", StringComparison.Ordinal))
        {
            return BlockLocations;
        }

        if (IsObjectId(upper))
        {
            return Arch3DLocations;
        }

        if (upper.EndsWith(".INF", StringComparison.Ordinal) || upper.EndsWith(".IMG", StringComparison.Ordinal) ||
            upper.EndsWith(".SET", StringComparison.Ordinal) || upper.EndsWith(".DFA", StringComparison.Ordinal) ||
            upper.EndsWith(".RCI", StringComparison.Ordinal))
        {
            return ArenaLocations;
        }

        return upper.EndsWith(".BSI", StringComparison.Ordinal) ? BsiLocations : OtherLocations;
    }

    /// <summary>
    ///     Whether a name is a decimal ARCH3D object id (1 to 10 digits), optionally followed by <c>~</c> and the 1 to 10
    ///     digit ordinal of a repeated id (the listing's form, <c>XnGineBsaBackend</c>).
    /// </summary>
    private static bool IsObjectId(string name)
    {
        var separator = name.IndexOf('~', StringComparison.Ordinal);
        var id = separator < 0 ? name : name[..separator];
        var repeat = separator < 0 ? "1" : name[(separator + 1)..];
        return id.Length is >= 1 and <= 10 && id.All(char.IsAsciiDigit) && repeat.Length is >= 1 and <= 10 &&
               repeat.All(char.IsAsciiDigit);
    }

    /// <summary>A file system over one ARCH3D.BSA for its container facts, or null when the archive does not open.</summary>
    private static ArchiveFileSystem? OpenFactSystem(string path)
    {
        try
        {
            return new ArchiveFileSystem(path);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException or IOException)
        {
            return null;
        }
    }

    /// <summary>A file system over a packed archive this source already holds in memory (no second decode).</summary>
    private ArchiveFileSystem? BorrowFactSystem(string container)
    {
        return _archives.TryGetValue(container, out var held) && held.Value.Reader is { } reader
            ? ArchiveFileSystem.Borrow(reader, container)
            : null;
    }

    /// <summary>Whether an upper-case name is <paramref name="prefix" /> followed by three digits.</summary>
    private static bool IsNumbered(string upper, string prefix)
    {
        return upper.Length == prefix.Length + 3 && upper.StartsWith(prefix, StringComparison.Ordinal) &&
               upper[prefix.Length..].All(char.IsAsciiDigit);
    }

    /// <summary>
    ///     The companions named <paramref name="name" /> at one location of one root, each with its length. A name holding a
    ///     wildcard is GAME.EXE's findfirst pattern (<see cref="BattlespireBsiLookup" />): only the two BSI.BSA locations
    ///     answer it, with the FIRST entry in directory order that it matches, as the game's findfirst does. A bare
    ///     object id that no entry of an ARCH3D.BSA location is named takes that location's Arena-form answer
    ///     (<see cref="FindArenaFormStem" />, the 1995 demos).
    /// </summary>
    private List<Companion> Find(int root, string location, string name)
    {
        if (BattlespireBsiLookup.IsPattern(name))
        {
            if (location is not (BsiLocation or GameDataBsiLocation))
            {
                return [];
            }

            return List(root, location, candidate => BattlespireBsiLookup.Matches(name, candidate)).Take(1)
                .Select(WithLength).ToList();
        }

        var exact = List(root, location, candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase), name)
            .OrderBy(static file => file.Name, StringComparer.Ordinal).Select(WithLength).ToList();
        return exact.Count == 0 && location is (Arch3DArchiveLocation or Arena2Arch3DArchiveLocation)
            ? FindArenaFormStem(root, location, name)
            : exact;
    }

    /// <summary>
    ///     The 1995 demos' answer to a bare object id at an ARCH3D.BSA location (DF95-RDB-MODELS): the FIRST
    ///     Arena-form record, in directory order, whose stored name spells the id in its five-digit stem
    ///     (<see cref="DaggerfallArch3DFile.ObjectIdOf" />, so <c>70506012.3D</c> is id 70,506, never 70,506,012).
    ///     Assumed, both the stem and the first-in-file choice: the demo program's model load is unread (the
    ///     November FALL.EXE copies models as <c>%s.3d</c>, a whole name), and retail's first-wins comes from the
    ///     reference's lookup, not FALL.EXE. The scene asks by id alone; on both demos the slot's full name equals
    ///     the stored name of the record picked here (238 of 238 and 318 of 318 slots), so the results agree. None
    ///     for a name that is not a bare decimal id (<c>id~k</c> included), and none from a retail number-record
    ///     archive, whose records are never Arena-form. Measured 2026-11-20 on the October and November 1995 demos:
    ///     the exact lookup alone answers 0 of the 241 and 320 numeric RDB slots, this one 238 and 318, and every
    ///     placed model (580 of 580 and 711 of 711); the 5 slot ids the archives lack are named by no placement.
    /// </summary>
    private List<Companion> FindArenaFormStem(int root, string location, string name)
    {
        if (!uint.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            return [];
        }

        return List(root, location, candidate => DaggerfallArch3DFile.ObjectIdOf(candidate) == id)
            .Where(static companion => companion.Entry is { Record: ArenaBsaEntry }).Take(1).Select(WithLength)
            .ToList();
    }

    /// <summary>
    ///     A loose companion with its file length (an archive entry, and a file of an image root, keeps what its listing
    ///     states).
    /// </summary>
    private static Companion WithLength(Companion companion)
    {
        return companion.Entry is null ? companion with { Length = new FileInfo(companion.Container).Length } : companion;
    }

    /// <summary>Lists a location, filtering names before allocating companion records or provenance strings.</summary>
    /// <param name="root">The data-root index.</param>
    /// <param name="location">The location within that root.</param>
    /// <param name="matches">An optional name predicate; null retains the full enumeration.</param>
    /// <param name="exactName">An exact name, when available, to filter loose directory entries before allocating paths.</param>
    private IEnumerable<Companion> List(int root, string location, Func<string, bool>? matches = null,
        string? exactName = null)
    {
        var directory = DataRoots[root];
        if (_imageRoots[root])
        {
            return ImageList(directory, location, matches);
        }

        switch (location)
        {
            case BsiLocation:
                return ArchiveEntries(directory, BsiArchiveName, matches);
            case GameDataBsiLocation:
                return Child(directory, "GAMEDATA") is { } gameData ? ArchiveEntries(gameData, BsiArchiveName, matches) : [];
            case MeshArchiveLocation:
                return ArchiveEntries(directory, MeshArchiveName, matches);
            case SecondMeshArchiveLocation:
                return ArchiveEntries(directory, SecondMeshArchiveName, matches);
            case GameDataMeshArchiveLocation:
                return Child(directory, "GAMEDATA") is { } meshData ? ArchiveEntries(meshData, MeshArchiveName, matches) : [];
            case GameDataSecondMeshArchiveLocation:
                return Child(directory, "GAMEDATA") is { } secondMeshData
                    ? ArchiveEntries(secondMeshData, SecondMeshArchiveName, matches)
                    : [];
            case Arch3DArchiveLocation:
                return ArchiveEntries(directory, Arch3DArchiveName, matches);
            case Arena2Arch3DArchiveLocation:
                return Child(directory, "ARENA2") is { } arch3DData ? ArchiveEntries(arch3DData, Arch3DArchiveName, matches) : [];
            case BlocksArchiveLocation:
                return ArchiveEntries(directory, BlocksArchiveName, matches);
            case Arena2BlocksArchiveLocation:
                return Child(directory, "ARENA2") is { } blocksData ? ArchiveEntries(blocksData, BlocksArchiveName, matches) : [];
            case GlobalArchiveLocation:
                return ArchiveEntries(directory, ArenaArchiveName, matches);
            default:
                return Folder(location, directory) is { } folder ? Files(folder, matches, exactName) : [];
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
            MapsLocation => Child(root, "maps"),
            FxArtLocation => Child(root, "fxart"),
            ParentLocation => isArt ? parent : null,
            ParentFxArtLocation => isArt && parent is not null ? Child(parent, "fxart") : null,
            _ => null
        };
    }

    /// <summary>
    ///     Every companion one location of an image root holds (see the type remarks): a loose location's folder of the
    ///     image, or the entries of the archive an archive location names in its folder of the image.
    /// </summary>
    private IEnumerable<Companion> ImageList(string image, string location, Func<string, bool>? matches)
    {
        foreach (var (archiveLocation, folder, archive, _) in ImageArchiveLocations)
        {
            if (string.Equals(archiveLocation, location, StringComparison.Ordinal))
            {
                return ImageArchiveEntries(image, folder, archive, matches);
            }
        }

        return location switch
        {
            RootLocation => ImageFiles(image, string.Empty, matches),
            Arena2Location => ImageFiles(image, "ARENA2", matches),
            ArtLocation => ImageFiles(image, "3dart", matches),
            MapsLocation => ImageFiles(image, "maps", matches),
            FxArtLocation => ImageFiles(image, "fxart", matches),
            _ => []
        };
    }

    /// <summary>The files of one folder of an image root as companions, read out of the image when opened.</summary>
    private IEnumerable<Companion> ImageFiles(string image, string folder, Func<string, bool>? matches)
    {
        var outer = _archives[image].Value;
        return ImageDataRoot.FilesIn(outer.Entries, outer.Folder(folder))
            .Where(file => matches is null || matches(file.Name)).Select(file => new Companion(file.Name,
            file.Entry.Compressed ? null : file.Entry.Size, image + "|" + VfsPath.Normalize(file.Entry.FullPath), image,
            file.Entry));
    }

    /// <summary>
    ///     The entries of the archive <paramref name="archiveName" /> in one folder of an image root as companions: the
    ///     archive is read out of the image and opened in memory once, on first use (an archive whose bytes no family
    ///     claims holds none; one this source cannot open inside an image never gets here, its image refused when the
    ///     source opened), and released with this source.
    /// </summary>
    private IEnumerable<Companion> ImageArchiveEntries(string image, string folder, string archiveName,
        Func<string, bool>? matches)
    {
        var outer = _archives[image].Value;
        if (ImageDataRoot.Find(outer.Entries, outer.Folder(folder), archiveName) is not { } stored)
        {
            return [];
        }

        var container = image + "|" + VfsPath.Normalize(stored.FullPath);
        var index = _archives.GetOrAdd(container, _ => new Lazy<ArchiveIndex>(() => outer.OpenNested(stored),
            LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        return index.Entries.Where(entry => matches is null || matches(entry.Name))
            .Select(entry => new Companion(entry.Name, entry.Compressed ? null : entry.Size,
            container + "|" + entry.Name, container, entry));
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
            ? MatchingPaths(directory, name, directories: true).FirstOrDefault()
            : null;
    }

    /// <summary>A folder's files as companions; a length is read only when a caller asks for it.</summary>
    private static IEnumerable<Companion> Files(string folder, Func<string, bool>? matches, string? exactName)
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }

        var paths = exactName is null ? Directory.EnumerateFiles(folder) : MatchingPaths(folder, exactName);
        return paths.Where(path => matches is null || matches(Path.GetFileName(path)))
            .Select(static path =>
            new Companion(Path.GetFileName(path), null, path, path, null));
    }

    /// <summary>
    ///     The entries of the archive <paramref name="archiveName" /> in <paramref name="directory" /> (matched without
    ///     regard to case, an exact match first) as companions; an absent or unreadable archive holds none.
    /// </summary>
    private IEnumerable<Companion> ArchiveEntries(string directory, string archiveName, Func<string, bool>? matches)
    {
        var archivePath = Path.Combine(directory, archiveName);
        var direct = File.Exists(archivePath)
            ? archivePath
            : Directory.Exists(directory)
                ? MatchingPaths(directory, archiveName).FirstOrDefault()
                : null;
        if (direct is null)
        {
            return PackedArchiveEntries(directory, archiveName, matches);
        }

        var index = _archives.GetOrAdd(direct, static path => new Lazy<ArchiveIndex>(() => ArchiveIndex.Open(path),
            LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        return index.Entries.Where(entry => matches is null || matches(entry.Name))
            .Select(entry => new Companion(entry.Name, entry.Compressed ? null : entry.Size,
            direct + "|" + entry.Name, direct, entry));
    }

    /// <summary>
    ///     The entries of an archive the directory's install ships only packed (<see cref="ClassicPackedArchive" />:
    ///     the 1.0 CD's ARCH3D.BSA inside PACKED.DAT), opened in memory once, on first use, and released with this
    ///     source; none when no profile packs the name, a loose copy exists, or the container holds none.
    /// </summary>
    private IEnumerable<Companion> PackedArchiveEntries(string directory, string archiveName,
        Func<string, bool>? matches)
    {
        if (ClassicPackedArchive.Find(directory, archiveName) is not { } source)
        {
            return [];
        }

        var container = source.Label;
        _packedContainers.TryAdd(container, 0);
        var index = _archives.GetOrAdd(container, _ => new Lazy<ArchiveIndex>(() => ArchiveIndex.OpenPacked(source),
            LazyThreadSafetyMode.ExecutionAndPublication)).Value;
        return index.Entries.Where(entry => matches is null || matches(entry.Name))
            .Select(entry => new Companion(entry.Name, entry.Compressed ? null : entry.Size,
            container + "|" + entry.Name, container, entry));
    }

    /// <summary>Filters live directory names before constructing full paths, keeping the filesystem's enumeration order.</summary>
    /// <param name="directory">The existing directory to inspect.</param>
    /// <param name="name">The exact name matched without regard to case.</param>
    /// <param name="directories">True to include directories; false to include files.</param>
    /// <returns>Only matching paths; hidden and system entries remain visible as in ordinary directory enumeration.</returns>
    /// <exception cref="IOException">The directory cannot be enumerated.</exception>
    /// <exception cref="UnauthorizedAccessException">The directory cannot be accessed.</exception>
    private static IEnumerable<string> MatchingPaths(string directory, string name, bool directories = false)
    {
        var paths = new FileSystemEnumerable<string>(directory,
            static (ref FileSystemEntry entry) => entry.ToSpecifiedFullPath(),
            new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false });
        paths.ShouldIncludePredicate = (ref FileSystemEntry entry) => entry.IsDirectory == directories &&
            entry.FileName.Equals(name.AsSpan(), StringComparison.OrdinalIgnoreCase);
        return paths;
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
    /// <param name="Name">The on-disk (or in-archive, or in-image) file name.</param>
    /// <param name="Length">The byte length when known (null for an LZSS entry until extraction).</param>
    /// <param name="Provenance">The full path, or the archive (or image) path and entry name.</param>
    /// <param name="Container">
    ///     The file itself, or the archive that holds the entry (for an image root, the image, or the image path and the
    ///     path inside it of an archive it holds, the key that archive is held under).
    /// </param>
    /// <param name="Entry">The archive entry, or null for a loose file.</param>
    private sealed record Companion(string Name, long? Length, string Provenance, string Container, ArchiveEntry? Entry);

    /// <summary>An opened archive and its entries (an archive that does not open holds none).</summary>
    private sealed class ArchiveIndex
    {
        private readonly object _gate = new();

        private ArchiveIndex(ArchiveHandle? reader, IReadOnlyList<ArchiveEntry> entries)
        {
            Reader = reader;
            Entries = entries;
        }

        public ArchiveHandle? Reader { get; }

        public IReadOnlyList<ArchiveEntry> Entries { get; }

        /// <summary>The installer's authored directory, or the physical root for ordinary archives and images.</summary>
        public string InstallDirectory => Reader is null ? string.Empty : ImageDataRoot.InstallDirectory(Reader);

        /// <summary>Resolves a companion location within the exact typed container's data root.</summary>
        public string Folder(string relative)
        {
            var root = InstallDirectory;
            return root.Length == 0 ? relative : root + "\\" + relative;
        }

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

        /// <summary>
        ///     The index of an archive a directory's install ships only packed (<see cref="ClassicPackedArchive" />),
        ///     opened in memory; one whose container no reader opens, holds no such entry, or does not decode holds
        ///     none, as an unreadable archive on disk holds none.
        /// </summary>
        public static ArchiveIndex OpenPacked(ClassicPackedSource source)
        {
            // The index takes the reader over once it is built; until then this method owns it, and the finally
            // disposes it on every other path (an expected failure gives an empty index, any other is rethrown).
            ArchiveHandle? reader = null;
            try
            {
                reader = ClassicPackedArchive.TryOpen(source);
                if (reader is null)
                {
                    return new ArchiveIndex(null, []);
                }

                var index = new ArchiveIndex(reader, reader.ListFiles());
                reader = null;
                return index;
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException or IOException)
            {
                return new ArchiveIndex(null, []);
            }
            finally
            {
                reader?.Dispose();
            }
        }

        /// <summary>
        ///     Mounts a data root that is a file, a disc image (see the type remarks), by whichever archive reader opens it.
        ///     Unlike an archive a location names, an image root that does not open is refused, since the caller named it
        ///     as the data root.
        /// </summary>
        /// <exception cref="InvalidDataException">No archive reader opens the file.</exception>
        public static ArchiveIndex Mount(string path)
        {
            ArchiveHandle reader;
            try
            {
                reader = ArchiveReader.Open(path);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException
                                              or EndOfStreamException)
            {
                throw new InvalidDataException("The data root " + path + " is a file no archive reader opens as an " +
                                               "image data root: " + error.Message, error);
            }

            try
            {
                return new ArchiveIndex(reader, reader.ListFiles());
            }
            catch
            {
                reader.Dispose();
                throw;
            }
        }

        /// <summary>
        ///     The index of an archive this image holds, read out of it whole and opened in memory
        ///     (<see cref="ImageDataRoot.OpenArchive" />); one whose bytes no family claims holds none, as an unreadable
        ///     archive on disk holds none. An archive the image cannot serve (one these companions do not open from
        ///     inside an image, or one above the bound) never reaches here:
        ///     <see cref="RefuseUnopenableImageArchives" /> refused its image when the source opened.
        /// </summary>
        public ArchiveIndex OpenNested(ArchiveEntry entry)
        {
            try
            {
                ArchiveHandle reader;
                lock (_gate)
                {
                    reader = ImageDataRoot.OpenArchive(ArchiveReader.Opener, Reader!, entry);
                }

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
