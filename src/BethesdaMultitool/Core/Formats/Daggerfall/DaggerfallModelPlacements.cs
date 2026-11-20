using BethesdaMultitool.Core.Formats.Xngine.Bsa;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     How often, and in which blocks, the game's own block archive (<c>BLOCKS.BSA</c>) places each ARCH3D model: one
///     pass over every RMB and RDB record through BMT's own readers (<see cref="DaggerfallRmbBlock.Parse" />,
///     <see cref="DaggerfallRdbBlock.Parse" />), counting each model record of the lists a block names a model in.
///     <para>
///         The lists, as the two readings of 2026-11-18 counted them (TestOutput/matrix-plan-20261116/DF-MODEL-21818,
///         where/ANSWER.md and where-verify/VERIFY.md): an RMB's sub-block exterior models and its block-level models
///         (outside: town and wilderness blocks), an RMB's sub-block interior models (building interiors), each with
///         the id <c>ObjectId1 x 100 + ObjectId2</c>; an RDB's modelled objects (dungeons), each with the id its
///         reference slot's text names (<see cref="DaggerfallRdbModelReference.ModelIdNumber" />). Retail Steam
///         BLOCKS.BSA: 9,982 sub-block exterior, 9,153 block-level, 226,268 interior and 22,961 dungeon model records,
///         2,474 ids. A value that merely equals an id elsewhere in a record (a flat's word, a file offset, an unused
///         reference slot) is never counted: only a model record is read.
///     </para>
///     <para>
///         Dungeon models in a list FALL.EXE never loads (load_dungeon_block walks only lists j x width + i for i, j in
///         {0, 1}, rule <c>bmt.daggerfall.rdb.loaded-lists/1</c>; retail 78 of the 22,961) are counted apart
///         (<see cref="DaggerfallModelPlacement.NeverLoaded" />), never as placements. A count in which every block
///         read is <see cref="IsComplete" />; one with a block that failed is not, and claims nothing.
///     </para>
///     <para>
///         Not counted, as the readings did not count them: quest files and saved games, and the two models FALL.EXE
///         loads by constant (41506 and 41508). How many locations use a block (MAPS.BSA) does not multiply a count,
///         and the per-location deletion of slot class 703 and 704 models
///         (<c>bmt.daggerfall.rdb.grid-deleted-models/1</c>) is a fact of a placed block, not of the archive, so it is
///         not applied.
///     </para>
/// </summary>
internal sealed class DaggerfallModelPlacements
{
    private readonly Dictionary<uint, Tally> _tallies;
    private readonly string[] _blockNames;

    private DaggerfallModelPlacements(Dictionary<uint, Tally> tallies, string[] blockNames, int failedBlocks,
        DaggerfallModelPlacementTotals totals)
    {
        _tallies = tallies;
        _blockNames = blockNames;
        FailedBlocks = failedBlocks;
        Totals = totals;
    }

    /// <summary>How many blocks the counter could not read; a count with any is incomplete.</summary>
    public int FailedBlocks { get; }

    /// <summary>Whether every RMB and RDB record read, so a zero means the blocks place the model nowhere.</summary>
    public bool IsComplete => FailedBlocks == 0;

    /// <summary>The model records counted in each list kind, over the whole archive.</summary>
    public DaggerfallModelPlacementTotals Totals { get; }

    /// <summary>How many distinct ids the blocks name.</summary>
    public int DistinctIds => _tallies.Count;

    /// <summary>
    ///     Counts the archive at <paramref name="blocksPath" />: its directory is read once, then each record by
    ///     seeking, into one buffer the size of the largest record (retail 95,708 bytes), so the archive is never held
    ///     whole.
    /// </summary>
    /// <param name="blocksPath">A BLOCKS.BSA on disk.</param>
    /// <param name="cancellationToken">Observed between records.</param>
    /// <returns>The counts.</returns>
    /// <exception cref="InvalidDataException">The file is not a name-record XnGine BSA.</exception>
    public static DaggerfallModelPlacements Count(string blocksPath, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(blocksPath);
        var archive = XnGineBsaParser.Parse(blocksPath);
        if (archive.IsNumbered)
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(blocksPath)}' is a number-record BSA; " +
                $"{DaggerfallBlocksFile.FileName} is name-record.");
        }

        var largest = 0;
        foreach (var entry in archive.Entries)
        {
            largest = Math.Max(largest, entry.Size);
        }

        var buffer = new byte[largest];
        using var file = File.OpenHandle(blocksPath);
        return Count(archive.Entries.Select(entry => (entry.Name, ReadRecord(entry))), cancellationToken);

        ReadOnlyMemory<byte> ReadRecord(XnGineBsaEntry entry)
        {
            var read = 0;
            while (read < entry.Size)
            {
                var got = RandomAccess.Read(file, buffer.AsSpan(read, entry.Size - read), entry.Offset + read);
                if (got <= 0)
                {
                    throw new EndOfStreamException($"{entry.Name} ends early in {Path.GetFileName(blocksPath)}.");
                }

                read += got;
            }

            return buffer.AsMemory(0, entry.Size);
        }
    }

    /// <summary>
    ///     Counts records already in hand, in archive order: an <c>.RMB</c> or <c>.RDB</c> name is read as that block,
    ///     any other name (RDI, the stray FOO) holds no model record and is skipped. Each record's bytes are used only
    ///     until the next one is asked for, so a reused buffer is safe.
    /// </summary>
    /// <param name="records">Each record's archive name and bytes.</param>
    /// <param name="cancellationToken">Observed between records.</param>
    /// <returns>The counts.</returns>
    internal static DaggerfallModelPlacements Count(IEnumerable<(string Name, ReadOnlyMemory<byte> Bytes)> records,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        var tallies = new Dictionary<uint, Tally>();
        var names = new List<string>();
        var failed = 0;
        var totals = new DaggerfallModelPlacementTotals();
        foreach (var (name, bytes) in records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var type = DaggerfallBlocksFile.TypeOf(name);
            if (type is not (DaggerfallBlockType.Rmb or DaggerfallBlockType.Rdb))
            {
                continue;
            }

            var blockIndex = names.Count;
            names.Add(name);
            try
            {
                if (type == DaggerfallBlockType.Rmb)
                {
                    CountRmb(DaggerfallRmbBlock.Parse(bytes, name), blockIndex, tallies, totals);
                }
                else
                {
                    CountRdb(DaggerfallRdbBlock.Parse(bytes, name), blockIndex, tallies, totals);
                }
            }
            catch (Exception e) when (IsBlockParseFailure(e))
            {
                failed++;
            }
        }

        return new DaggerfallModelPlacements(tallies, [.. names], failed, totals);
    }

    /// <summary>
    ///     Where <paramref name="modelId" /> is placed. A model the blocks never name has every count zero; the caller
    ///     must check <see cref="IsComplete" /> before it says so.
    /// </summary>
    /// <param name="modelId">The ARCH3D object id.</param>
    /// <returns>The model's counts and the blocks that hold it, in archive order.</returns>
    public DaggerfallModelPlacement For(uint modelId)
    {
        if (!_tallies.TryGetValue(modelId, out var tally))
        {
            return new DaggerfallModelPlacement(modelId, 0, 0, 0, 0, []);
        }

        return new DaggerfallModelPlacement(modelId, tally.Outside, tally.Interior, tally.Dungeon, tally.NeverLoaded,
            [.. tally.Blocks.Select(index => _blockNames[index])]);
    }

    /// <summary>
    ///     Whether FALL.EXE loads an RDB object list: j x width + i for i, j in {0, 1} (the loaded-lists rule).
    /// </summary>
    /// <param name="block">The dungeon block.</param>
    /// <param name="list">The list index.</param>
    /// <returns>True for a list the game walks.</returns>
    internal static bool IsLoadedList(DaggerfallRdbBlock block, int list)
    {
        ArgumentNullException.ThrowIfNull(block);
        return list == 0 || list == 1 || list == block.Width || list == block.Width + 1;
    }

    /// <summary>
    ///     The failures BMT's block readers raise on a malformed record, which make the block a failed one (the count
    ///     then claims nothing) rather than a failed count: the form of <c>AssetVideoPosterSource.IsDecodeFailure</c>
    ///     and <c>NifModelFamilyAnimationResolver.IsExpectedMalformedNifFailure</c>.
    ///     <see cref="DaggerfallRmbBlock.Parse" /> raises <see cref="IndexOutOfRangeException" /> for a block declaring
    ///     more than 32 sub-blocks (its size table has 32 entries), and a slice past the record's end raises
    ///     <see cref="ArgumentOutOfRangeException" />.
    /// </summary>
    /// <param name="failure">The exception.</param>
    /// <returns>True for a parse failure.</returns>
    internal static bool IsBlockParseFailure(Exception failure) =>
        failure is InvalidDataException or ArgumentException or OverflowException or IndexOutOfRangeException;

    private static void CountRmb(DaggerfallRmbBlock block, int blockIndex, Dictionary<uint, Tally> tallies,
        DaggerfallModelPlacementTotals totals)
    {
        foreach (var subRecord in block.SubRecords)
        {
            foreach (var model in subRecord.Exterior.Models)
            {
                TallyOf(tallies, model.ModelId).Add(DaggerfallPlacementKind.Outside, blockIndex);
                totals.SubBlockExterior++;
            }

            foreach (var model in subRecord.Interior.Models)
            {
                TallyOf(tallies, model.ModelId).Add(DaggerfallPlacementKind.Interior, blockIndex);
                totals.Interior++;
            }
        }

        foreach (var model in block.Misc3dObjects)
        {
            TallyOf(tallies, model.ModelId).Add(DaggerfallPlacementKind.Outside, blockIndex);
            totals.BlockLevel++;
        }
    }

    private static void CountRdb(DaggerfallRdbBlock block, int blockIndex, Dictionary<uint, Tally> tallies,
        DaggerfallModelPlacementTotals totals)
    {
        foreach (var root in block.ObjectRoots)
        {
            var kind = IsLoadedList(block, root.ListIndex)
                ? DaggerfallPlacementKind.Dungeon
                : DaggerfallPlacementKind.NeverLoaded;
            foreach (var entry in root.Objects)
            {
                if (entry.Model is not { } model)
                {
                    continue;
                }

                totals.Dungeon++;
                if (kind == DaggerfallPlacementKind.NeverLoaded)
                {
                    totals.DungeonNeverLoaded++;
                }

                if (model.ModelIndex < block.ModelReferences.Count
                    && block.ModelReferences[model.ModelIndex].ModelIdNumber is { } id)
                {
                    TallyOf(tallies, id).Add(kind, blockIndex);
                }
                else
                {
                    totals.DungeonUnresolved++;
                }
            }
        }
    }

    private static Tally TallyOf(Dictionary<uint, Tally> tallies, uint id)
    {
        if (!tallies.TryGetValue(id, out var tally))
        {
            tally = new Tally();
            tallies[id] = tally;
        }

        return tally;
    }

    /// <summary>One id's running counts and the blocks that hold it (each block once, in archive order).</summary>
    private sealed class Tally
    {
        public int Outside { get; private set; }

        public int Interior { get; private set; }

        public int Dungeon { get; private set; }

        public int NeverLoaded { get; private set; }

        public List<int> Blocks { get; } = [];

        public void Add(DaggerfallPlacementKind kind, int blockIndex)
        {
            switch (kind)
            {
                case DaggerfallPlacementKind.Outside:
                    Outside++;
                    break;
                case DaggerfallPlacementKind.Interior:
                    Interior++;
                    break;
                case DaggerfallPlacementKind.Dungeon:
                    Dungeon++;
                    break;
                default:
                    NeverLoaded++;
                    break;
            }

            if (Blocks.Count == 0 || Blocks[^1] != blockIndex)
            {
                Blocks.Add(blockIndex);
            }
        }
    }
}

/// <summary>The lists a block names a model in, as the placement count sorts them.</summary>
internal enum DaggerfallPlacementKind
{
    /// <summary>An RMB's sub-block exterior or block-level models: town and wilderness blocks, outside.</summary>
    Outside,

    /// <summary>An RMB's sub-block interior models: building interiors.</summary>
    Interior,

    /// <summary>An RDB's modelled objects in a list FALL.EXE loads: dungeons.</summary>
    Dungeon,

    /// <summary>An RDB's modelled objects in a list FALL.EXE never loads.</summary>
    NeverLoaded
}

/// <summary>The model records counted over the whole archive, list by list (the readings' control totals).</summary>
internal sealed class DaggerfallModelPlacementTotals
{
    /// <summary>RMB sub-block exterior models (retail 9,982).</summary>
    public int SubBlockExterior { get; set; }

    /// <summary>RMB block-level models (retail 9,153).</summary>
    public int BlockLevel { get; set; }

    /// <summary>RMB sub-block interior models (retail 226,268).</summary>
    public int Interior { get; set; }

    /// <summary>RDB modelled objects in every list (retail 22,961).</summary>
    public int Dungeon { get; set; }

    /// <summary>Of <see cref="Dungeon" />, those in lists FALL.EXE never loads (retail 78).</summary>
    public int DungeonNeverLoaded { get; set; }

    /// <summary>Of <see cref="Dungeon" />, those whose slot names no number (retail 0); counted for no id.</summary>
    public int DungeonUnresolved { get; set; }
}

/// <summary>Where the game's blocks place one model.</summary>
/// <param name="ModelId">The ARCH3D object id.</param>
/// <param name="Outside">Placements in town and wilderness blocks, outside.</param>
/// <param name="Interior">Placements in building interiors.</param>
/// <param name="Dungeon">Placements in dungeon blocks, in lists the game loads.</param>
/// <param name="NeverLoaded">Records in dungeon lists the game never loads; not placements.</param>
/// <param name="Blocks">The blocks holding any of them, each once, in archive order.</param>
internal sealed record DaggerfallModelPlacement(
    uint ModelId,
    int Outside,
    int Interior,
    int Dungeon,
    int NeverLoaded,
    IReadOnlyList<string> Blocks)
{
    /// <summary>Placements the game loads: outside, interiors and dungeons.</summary>
    public int Total => Outside + Interior + Dungeon;
}
