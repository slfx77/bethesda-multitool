using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     One building name record (1194:40CF): the plane column and row of its door voxel and the two
///     name indices drawn for it. The game stores it as four bytes: column, row, first, second.
/// </summary>
internal readonly record struct ArenaBuildingRecord(int Column, int Row, int First, int Second);

/// <summary>Building counts as three header sums or three final counts: taverns, equipment stores, temples.</summary>
internal readonly record struct ArenaBuildingCounts(int Taverns, int EquipmentStores, int Temples);

/// <summary>
///     The building tables of a city (1194:3EC3, called through 0000:46C1 after the city and its
///     .INF are loaded): the tavern, equipment-store and temple name records, their counts, and the
///     mages guild and palace door cells.
///     <para>
///         The pass seeds the generator with the city seed (1194:3EFC..1194:3F08), REPLAYS the block
///         plan and names (1194:3F2F..1194:3FB7 with 1194:421C and 1194:4189, the same draws as
///         1194:0292) summing each placed block's MHDR counts (+0x1B taverns, +0x1D equipment
///         stores, +0x1F temples; 1194:4201..1194:4212), then 1194:40CF scans MAP1 row-major for the
///         door word <c>(m &lt;&lt; 8) | m</c> of a MENU entry and draws a record per hit:
///     </para>
///     <list type="bullet">
///         <item>taverns, MENU[1], continue the replayed generator: first and second <c>r % 23</c>;</item>
///         <item>equipment stores, MENU[0], restart from the city seed (1194:3FEB): <c>r % 20</c>, <c>r % 10</c>;</item>
///         <item>temples, MENU[3], restart again (1194:4011): <c>r % 3</c>, then <c>r % 5</c>, 9 or 10 by the first.</item>
///     </list>
///     <para>
///         A record whose (first, second) pair repeats an earlier one redraws BOTH (1194:4172 returns
///         to 1194:4113). Each count is the smaller of the header sum and the records found
///         (1194:3FE1, 4007, 402D). In v1.07 and v1.06 the first temple of location id 0x02 (Camlorn) is
///         forced to (1, 7) and of id 0xE0 (Stormhold) to (2, 8) (1194:4071..1194:409B); the v1.04 record
///         builder has no such override (<see cref="ArenaGenerationBuild.ForcesFirstTemples" />), so there
///         those temples keep their drawn pair (TestOutput/arena-building-names-re-verify-20261012, REPORT
///         section 6: (1, 8) and (1, 5) on the v1.07 maps). The Imperial City has
///         no plan of its own but the pass replays one anyway, 6x6 over the plan array as the
///         previous location left it.
///     </para>
/// </summary>
internal sealed class ArenaCityBuildings
{
    private ArenaCityBuildings(
        IReadOnlyList<ArenaBuildingRecord> taverns,
        IReadOnlyList<ArenaBuildingRecord> equipmentStores,
        IReadOnlyList<ArenaBuildingRecord> temples,
        ArenaBuildingCounts headerCounts,
        int? magesGuildCell,
        int? palaceCell)
    {
        Taverns = taverns;
        EquipmentStores = equipmentStores;
        Temples = temples;
        HeaderCounts = headerCounts;
        Counts = new ArenaBuildingCounts(
            Math.Min(headerCounts.Taverns, taverns.Count),
            Math.Min(headerCounts.EquipmentStores, equipmentStores.Count),
            Math.Min(headerCounts.Temples, temples.Count));
        MagesGuildCell = magesGuildCell;
        PalaceCell = palaceCell;
    }

    /// <summary>Every tavern record found (the game names the first <see cref="ArenaBuildingCounts.Taverns" />).</summary>
    public IReadOnlyList<ArenaBuildingRecord> Taverns { get; }

    /// <summary>Every equipment-store record found.</summary>
    public IReadOnlyList<ArenaBuildingRecord> EquipmentStores { get; }

    /// <summary>Every temple record found.</summary>
    public IReadOnlyList<ArenaBuildingRecord> Temples { get; }

    /// <summary>The sums of the placed blocks' MHDR counts.</summary>
    public ArenaBuildingCounts HeaderCounts { get; }

    /// <summary>The counts the game keeps (DGROUP:1387 taverns, 138B equipment, 1389 temples).</summary>
    public ArenaBuildingCounts Counts { get; }

    /// <summary>
    ///     The first MENU[2] door, <c>(row &lt;&lt; 8) | column</c> (DGROUP:138D, 1194:4037..1194:4050), or null
    ///     when MAP1 holds none (the game then stores 0x7F7F, the scan's end).
    /// </summary>
    public int? MagesGuildCell { get; }

    /// <summary>The first MENU[11] door (DGROUP:138F, 1194:4053..1194:406C), or null.</summary>
    public int? PalaceCell { get; }

    /// <summary>
    ///     The MHDR building counts of a block .MIF (1194:41E1..1194:4212: the routine seeks to byte 6
    ///     and reads the 0x3D-byte header, then adds the words at +0x1B, +0x1D and +0x1F).
    /// </summary>
    public static ArenaBuildingCounts ReadHeaderCounts(ReadOnlySpan<byte> blockMif)
    {
        if (blockMif.Length < 6 + 0x21 || !blockMif[..4].SequenceEqual("MHDR"u8))
        {
            throw new InvalidDataException("A block .MIF is too short or does not open with MHDR.");
        }

        var header = blockMif[6..];
        return new ArenaBuildingCounts(
            BinaryPrimitives.ReadUInt16LittleEndian(header[0x1B..]),
            BinaryPrimitives.ReadUInt16LittleEndian(header[0x1D..]),
            BinaryPrimitives.ReadUInt16LittleEndian(header[0x1F..]));
    }

    /// <summary>Runs the building pass.</summary>
    /// <param name="template">The city's skeleton selection.</param>
    /// <param name="citySeed">The city seed (<see cref="ArenaLocationRecord.CitySeed" />).</param>
    /// <param name="tables">The executable's tables.</param>
    /// <param name="map1">The city's MAP1 plane, memory convention (0x4000 words).</param>
    /// <param name="menu">The MENU table of the city's .INF.</param>
    /// <param name="headerCounts">The MHDR counts of a block by name.</param>
    /// <param name="imperialPlanCells">For the Imperial City: the plan cells still at 1 from the previous location.</param>
    public static ArenaCityBuildings Build(
        ArenaCityTemplate template,
        uint citySeed,
        ArenaGenerationTables tables,
        ushort[] map1,
        IReadOnlyList<byte> menu,
        Func<string, ArenaBuildingCounts> headerCounts,
        IReadOnlyList<int> imperialPlanCells)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentNullException.ThrowIfNull(map1);
        ArgumentNullException.ThrowIfNull(menu);
        ArgumentNullException.ThrowIfNull(headerCounts);
        ArgumentNullException.ThrowIfNull(imperialPlanCells);

        var random = new ArenaRandom(citySeed);
        var plan = ArenaCityPlanner.Plan(template, template.Imperial ? imperialPlanCells : template.ReservedCells,
            tables, random);
        var sum = new ArenaBuildingCounts(0, 0, 0);
        foreach (var block in plan.Blocks)
        {
            if (block is null)
            {
                continue;
            }

            var counts = headerCounts(block.Name);
            sum = new ArenaBuildingCounts(sum.Taverns + counts.Taverns, sum.EquipmentStores + counts.EquipmentStores,
                sum.Temples + counts.Temples);
        }

        var taverns = Records(map1, menu[1], random, ArenaGenerationTables.TavernPoolSize,
            ArenaGenerationTables.TavernPoolSize, false);
        var equipment = Records(map1, menu[0], new ArenaRandom(citySeed), ArenaGenerationTables.EquipmentPrefixCount,
            ArenaGenerationTables.EquipmentSuffixCount, false);
        var temples = Records(map1, menu[3], new ArenaRandom(citySeed), ArenaGenerationTables.TemplePrefixCount, 2, true);

        if (tables.Build.ForcesFirstTemples && temples.Count > 0 && template.LocationIdByte == 0x02)
        {
            temples[0] = temples[0] with { First = 1, Second = 7 };
        }
        else if (tables.Build.ForcesFirstTemples && temples.Count > 0 && template.LocationIdByte == 0xE0)
        {
            temples[0] = temples[0] with { First = 2, Second = 8 };
        }

        return new ArenaCityBuildings(taverns, equipment, temples, sum, FirstDoor(map1, menu[2]), FirstDoor(map1, menu[11]));
    }

    /// <summary>
    ///     A tavern's name (1194:E539): prefix, a space, suffix. The suffix list is the coastal one
    ///     when the location is in the coastal list and not in the Imperial Province (1194:E56B),
    ///     the inland one otherwise.
    /// </summary>
    public static string TavernName(ArenaBuildingRecord record, ArenaBuildingNamePools pools, bool coastalSuffixes)
    {
        ArgumentNullException.ThrowIfNull(pools);
        var suffixes = coastalSuffixes ? pools.TavernSuffixesCoastal : pools.TavernSuffixesInland;
        return pools.TavernPrefixes[record.First] + " " + suffixes[record.Second];
    }

    /// <summary>A temple's name (1194:E5BE): prefix and the suffix list the prefix selects, with no separator.</summary>
    public static string TempleName(ArenaBuildingRecord record, ArenaBuildingNamePools pools)
    {
        ArgumentNullException.ThrowIfNull(pools);
        return pools.TemplePrefixes[record.First] + pools.TempleSuffixes[Math.Min(record.First, 2)][record.Second];
    }

    /// <summary>
    ///     An equipment store's name TEMPLATE (1194:E626): prefix, a space, suffix, as stored. The game
    ///     then expands its <c>%</c> tokens through 2DA2:000A: <see cref="ArenaBuildingNames.EquipmentName" />
    ///     gives the expanded name.
    /// </summary>
    public static string EquipmentTemplate(ArenaBuildingRecord record, ArenaBuildingNamePools pools)
    {
        ArgumentNullException.ThrowIfNull(pools);
        return pools.EquipmentPrefixes[record.First] + " " + pools.EquipmentSuffixes[record.Second];
    }

    /// <summary>
    ///     1194:40CF: one record per MAP1 word equal to <c>(menuValue &lt;&lt; 8) | menuValue</c>, in plane
    ///     order. The temple mode (entered with the carry set, 1194:4029) changes the second range
    ///     to 5, 9 or 10 after each first draw of 0, 1 or 2.
    /// </summary>
    private static List<ArenaBuildingRecord> Records(ushort[] map1, byte menuValue, ArenaRandom random,
        int firstRange, int secondRange, bool temple)
    {
        var door = (ushort)((menuValue << 8) | menuValue);
        var records = new List<ArenaBuildingRecord>();
        var range = secondRange;
        for (var i = 0; i < ArenaMemoryPlanes.CellCount; i++)
        {
            if (map1[i] != door)
            {
                continue;
            }

            int first;
            int second;
            do
            {
                first = random.NextInRange(0, firstRange);
                if (temple)
                {
                    // [bp-0Ah] keeps its value between draws; a first draw of 0-2 always sets it.
                    range = first switch
                    {
                        0 => 5,
                        1 => 9,
                        2 => 10,
                        _ => range
                    };
                }

                second = random.NextInRange(0, range);
            }
            while (records.Exists(r => r.First == first && r.Second == second));

            records.Add(new ArenaBuildingRecord(i & 0x7F, i >> 7, first, second));
        }

        return records;
    }

    private static int? FirstDoor(ushort[] map1, byte menuValue)
    {
        var door = (ushort)((menuValue << 8) | menuValue);
        var at = Array.IndexOf(map1, door);
        return at < 0 ? null : ((at >> 7) << 8) | (at & 0x7F);
    }
}
