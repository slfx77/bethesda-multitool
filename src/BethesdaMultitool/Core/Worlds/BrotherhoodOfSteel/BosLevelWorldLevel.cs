using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     A Brotherhood of Steel level loaded for its scene document (<see cref="Load" />): the S1 level (record, slots,
///     console and world, <see cref="BosLevel" />) and its placement list, the inputs of the start pose and the ground
///     collision. The geometry is not here: the scene reader composes it later, through the scene's content provider.
/// </summary>
/// <remarks>
///     <para>
///         <b>Load.</b> The S1 loader (<see cref="BosLevelLocator.TryLoad" />, one load path) runs over a tree of exactly two
///         files, the level file and its level clump: the world and the placement list are level-clump sections on every
///         retail level of both discs (S1 census, slice S5), and a level whose world is in no clump the tree holds is refused
///         with the loader's own reason (the Xbox disc's LAB_2b: "the Xbox disc ships no world for LAB_2b"). The global, sound
///         and texture clumps are left out on purpose: the start and the ground read nothing from them, and on a disc image
///         each would be read whole (the <c>_T</c> clump up to 37 MB) only for the scene reader to read it again. So the load
///         costs the level file (at most 260,096 bytes on retail) and, on a loose tree, the clump's header, table, world and
///         placement list; on a disc image the level clump whole (at most 5,824,512 bytes, Xbox LAB_3a).
///     </para>
///     <para>
///         <b>Placements</b> (slot 1) resolve against the level file as the engine resolves them (spec 14.3,
///         <see cref="BosPlacementList" />); a list that does not read is kept as <see cref="PlacementProblem" /> and the
///         level still opens, at the extent's center.
///     </para>
///     <para>
///         <b>Level file</b> (bos-level-instances, design 3.B.6): the level file's bytes are kept (at most
///         <see cref="BosLevelWorldInstall.MaximumDataFileBytes" />, 260,096 on retail), so the 2D map's object and actor
///         markers are decided by the placed-object pass's own record checks (<c>BosLevelSceneObjects.Precheck</c>) without
///         reading a model. <see cref="Elements" /> is the per-element table of the level's scene, set by the world source once
///         it has read the level's parts (null until then), so a marker can say whether its 3D instance was drawn.
///     </para>
/// </remarks>
internal sealed class BosLevelWorldLevel
{
    private BosLevelWorldElementTable? _elements;

    /// <summary>What the catalog read of the level.</summary>
    public required BosLevelWorldSummary Summary { get; init; }

    /// <summary>The level file's bytes, as read (the records the placements name).</summary>
    public required byte[] DataFileBytes { get; init; }

    /// <summary>
    ///     The element table of the level's scene once the world source has read the level's parts, else null (see the type
    ///     remarks). Written and read across threads, so through volatile access.
    /// </summary>
    public BosLevelWorldElementTable? Elements
    {
        get => Volatile.Read(ref _elements);
        internal set => Volatile.Write(ref _elements, value);
    }

    /// <summary>The S1 level: record, slots, console and parsed world.</summary>
    public required BosLevel Level { get; init; }

    /// <summary>The placement list, or null when it does not read (<see cref="PlacementProblem" />).</summary>
    public BosPlacementList? Placements { get; init; }

    /// <summary>Why <see cref="Placements" /> is null, or null.</summary>
    public string? PlacementProblem { get; init; }

    /// <summary>The parsed world (slot 0).</summary>
    public BosWorldFile World => Level.World;

    /// <summary>Loads a level of the catalog (see the type remarks).</summary>
    /// <param name="install">The install.</param>
    /// <param name="summary">The level, which shows a scene.</param>
    /// <param name="cancellationToken">Checked between reads.</param>
    /// <returns>The level.</returns>
    /// <exception cref="ArgumentException">The level shows no scene.</exception>
    /// <exception cref="NotSupportedException">The level file, the clump or the world does not load (the S1 loader's reason).</exception>
    public static BosLevelWorldLevel Load(BosLevelWorldInstall install, BosLevelWorldSummary summary,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(summary);
        if (!summary.HasScene || summary.LevelClumpPath is not { } clumpPath)
        {
            throw new ArgumentException("The level shows no scene: " + summary.Refusal, nameof(summary));
        }

        var directory = summary.Directory;
        var dataFile = install.ReadBounded(directory.DataFilePath, BosLevelWorldInstall.MaximumDataFileBytes,
                           out var reason) ??
                       throw new NotSupportedException(reason);
        cancellationToken.ThrowIfCancellationRequested();
        var opener = install.ClumpOpener(clumpPath, out reason) ?? throw new NotSupportedException(reason);
        cancellationToken.ThrowIfCancellationRequested();
        var tree = new LevelTree(directory.DataFilePath, dataFile, clumpPath, opener);
        if (!new BosLevelLocator(tree).TryLoad(directory, out var level, out reason))
        {
            throw new NotSupportedException(reason);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var (placements, problem) = ReadPlacements(tree, level, dataFile, Path.GetFileName(directory.DataFilePath));
        return new BosLevelWorldLevel
        {
            Summary = summary,
            DataFileBytes = dataFile,
            Level = level,
            Placements = placements,
            PlacementProblem = problem
        };
    }

    /// <summary>Reads and resolves the placement list (slot 1) within its bound, or says why not.</summary>
    private static (BosPlacementList? List, string? Problem) ReadPlacements(LevelTree tree, BosLevel level,
        byte[] dataFile, string fileName)
    {
        var culture = CultureInfo.InvariantCulture;
        var slot = level.Slots[BosLevelRecord.PlacementSlot];
        if (slot.Slot.IsEmpty)
        {
            return (null, "the placement slot (slot 1) is empty");
        }

        if (!slot.IsResolved || slot.ClumpPath is not { } path)
        {
            return (null, string.Create(culture,
                $"the placement list (slot 1, tag 0x{slot.Slot.Tag:X8}) is not a section of the level clump"));
        }

        if (slot.Section.Size > BosLevelSceneFormat.MaximumPlacementBytes)
        {
            return (null, string.Create(culture,
                $"the {slot.Section.Size}-byte placement list is larger than the {BosLevelSceneFormat.MaximumPlacementBytes}-byte bound"));
        }

        byte[] bytes;
        try
        {
            using var stream = tree.OpenRead(path) ?? throw new IOException(path + " does not open.");
            bytes = BosClumpFile.ReadSection(stream, slot.Section);
        }
        catch (Exception error) when (error is IOException or InvalidDataException)
        {
            return (null, path + ": " + error.Message);
        }

        if (!BosDataFile.TryParse(dataFile, fileName, out var levelFile, out var reason))
        {
            return (null, reason);
        }

        return BosPlacementList.TryParse(bytes, levelFile, fileName + " placement list", out var list, out reason)
            ? (list, null)
            : (null, reason);
    }

    /// <summary>
    ///     The two-file tree one load hands the S1 loader: the level file's bytes and the level clump's opener, each at the
    ///     path the install spells it, matched without regard to case.
    /// </summary>
    private sealed class LevelTree : IBosFileTree
    {
        private readonly string _clumpPath;
        private readonly byte[] _dataFile;
        private readonly string _dataFilePath;
        private readonly Func<Stream> _openClump;

        public LevelTree(string dataFilePath, byte[] dataFile, string clumpPath, Func<Stream> openClump)
        {
            _dataFilePath = dataFilePath;
            _dataFile = dataFile;
            _clumpPath = clumpPath;
            _openClump = openClump;
        }

        /// <inheritdoc />
        public string Label => _dataFilePath;

        /// <inheritdoc />
        public IEnumerable<string> EnumerateFiles()
        {
            return [_dataFilePath, _clumpPath];
        }

        /// <inheritdoc />
        public Stream? OpenRead(string path)
        {
            ArgumentNullException.ThrowIfNull(path);
            var normalized = path.Replace('\\', '/');
            if (normalized.Equals(_dataFilePath, StringComparison.OrdinalIgnoreCase))
            {
                return new MemoryStream(_dataFile, false);
            }

            return normalized.Equals(_clumpPath, StringComparison.OrdinalIgnoreCase) ? _openClump() : null;
        }
    }
}
