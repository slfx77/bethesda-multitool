namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The skeleton a city location is built on, as 1194:3B84 and 1194:3D05 choose it.
///     <para>
///         The location id is <c>(province &lt;&lt; 5) | local</c> (locals 0-7 city-states, 8-15
///         towns, 16-31 villages); the Imperial City is id 0x100. 1194:3D05 scans the id's low byte
///         through the coastal list, picks the family by type and coast, and returns its count;
///         1194:3BC4 takes <c>id % count</c> as the template index; the skeleton name is the family
///         format with index + 1 (1194:3BDF); the start word is <c>column * 2 + (row &lt;&lt; 8)</c> from
///         the family's start table (1194:3BE4..1194:3BF7); and the reserved-block list is the index,
///         plus 5 on the coast (1194:3BCA), shared by all three city types.
///     </para>
/// </summary>
/// <param name="Province">Province 0-8.</param>
/// <param name="Local">Local index 0-31 (0 for the Imperial City).</param>
/// <param name="Type">The city type (location record +0x25).</param>
/// <param name="Coastal">True when the id is in the coastal list (always false for the Imperial City, which is not scanned).</param>
/// <param name="Imperial">True for the Imperial City (province 8).</param>
/// <param name="TemplateIndex">Zero-based skeleton index within the family.</param>
/// <param name="SkeletonName">The skeleton .MIF.</param>
/// <param name="StartWord">The start word (location record +0x22): the first block's byte offset in a plane.</param>
/// <param name="ReservedListIndex">The reserved-block list, or null for the Imperial City (1194:3BD1 skips 1194:3CD3).</param>
/// <param name="ReservedCells">The plan cells that list reserves.</param>
internal sealed record ArenaCityTemplate(
    int Province,
    int Local,
    ArenaCityType Type,
    bool Coastal,
    bool Imperial,
    int TemplateIndex,
    string SkeletonName,
    ushort StartWord,
    int? ReservedListIndex,
    IReadOnlyList<int> ReservedCells)
{
    /// <summary>The Imperial Province.</summary>
    public const int ImperialProvince = 8;

    /// <summary>The Imperial City's location id (1194:3B89 <c>cmp ax, 0x100</c>).</summary>
    public const int ImperialLocationId = 0x100;

    /// <summary>Locals that are cities (0-31); 32 and up are dungeons.</summary>
    public const int CityLocalCount = 32;

    /// <summary>The plan side: 6 - type (1194:3C47..1194:3C4E, location record +0x21).</summary>
    public int Dimension => 6 - (int)Type;

    /// <summary>The location id: (province &lt;&lt; 5) | local, or 0x100 for the Imperial City.</summary>
    public int LocationId => Imperial ? ImperialLocationId : (Province << 5) | Local;

    /// <summary>The id byte the record stores at +0x2A (0 for the Imperial City, 1194:3B8E).</summary>
    public int LocationIdByte => Imperial ? 0 : LocationId & 0xFF;

    /// <summary>The start column (the start word's low byte halved).</summary>
    public int StartColumn => (StartWord & 0xFF) / 2;

    /// <summary>The start row (the start word's high byte).</summary>
    public int StartRow => StartWord >> 8;

    /// <summary>Chooses the skeleton for a city location.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The location is not a city.</exception>
    public static ArenaCityTemplate Select(ArenaGenerationTables tables, int province, int local)
    {
        ArgumentNullException.ThrowIfNull(tables);
        ArgumentOutOfRangeException.ThrowIfNegative(province);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(province, ImperialProvince);
        ArgumentOutOfRangeException.ThrowIfNegative(local);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(local, CityLocalCount);

        if (province == ImperialProvince)
        {
            if (local != 0)
            {
                throw new ArgumentOutOfRangeException(nameof(local), local, "The Imperial Province holds one city, local 0.");
            }

            // 1194:3D84: the Imperial name, DX = AX = BX = 0, CX = 1; 0x100 % 1 = 0.
            return new ArenaCityTemplate(province, 0, ArenaCityType.CityState, false, true, 0, tables.ImperialSkeleton,
                tables.ImperialStartWord, null, []);
        }

        var id = (province << 5) | local;
        var coastal = tables.IsCoastal(id);
        var type = local switch
        {
            < 8 => ArenaCityType.CityState,
            < 16 => ArenaCityType.Town,
            _ => ArenaCityType.Village
        };
        var family = tables.Family(type, coastal);
        var index = id % family.Count;
        var start = family.StartPositions[index];
        var reservedList = index + (coastal ? 5 : 0);
        return new ArenaCityTemplate(province, local, type, coastal, false, index, family.SkeletonName(index),
            (ushort)(start.Column * 2 + (start.Row << 8)), reservedList, tables.ReservedLists[reservedList]);
    }
}
