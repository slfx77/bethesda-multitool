using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>One exterior block slot of a location: its grid place, its MAPS.BSA bytes, its name and what BLOCKS.BSA answers.</summary>
/// <param name="Slot">The slot index, <c>row * width + column</c>.</param>
/// <param name="Row">The grid row; row 0 is the southern edge.</param>
/// <param name="Column">The grid column; column 0 is the western edge.</param>
/// <param name="BlockIndex">The block index byte (exterior +49 + slot).</param>
/// <param name="BlockNumber">The block number byte (exterior +113 + slot).</param>
/// <param name="BlockCharacter">The block character byte (exterior +177 + slot).</param>
/// <param name="Name">The name <see cref="DaggerfallRmbBlockName.Build" /> makes, or null.</param>
/// <param name="EntryName">The BLOCKS.BSA entry the game's lookup finds, or null.</param>
/// <param name="Reason">Why the slot resolves to no entry, or null.</param>
internal sealed record DaggerfallExteriorSlot(
    int Slot,
    int Row,
    int Column,
    byte BlockIndex,
    byte BlockNumber,
    byte BlockCharacter,
    string? Name,
    string? EntryName,
    string? Reason)
{
    /// <summary>Whether the slot names a BLOCKS.BSA entry.</summary>
    public bool IsResolved => EntryName is not null;
}

/// <summary>
///     A MAPS.BSA location's exterior as FALL.EXE lays it out (RE-30, 2026-10-08, read from <c>load_city_blocks</c> at 1.07
///     0x1EC32 and the city entry <c>sub_86b0b</c>, confirmed by an independent verifier;
///     <c>docs/formats/daggerfall-fall-exe-rmb-names-20261008.md</c>): its grid, its origin and, per slot, the RMB block
///     the game names (<see cref="DaggerfallRmbBlockName" />) and the BLOCKS.BSA entry its lookup finds
///     (<see cref="DaggerfallRmbBlockDirectory" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Grid.</b> Width = the record header's byte 103, height = byte 104 (copied into the location object at +0x20 and
///         +0x21, the loop bounds at 0x1ECE1/0x1ED07), NOT the exterior data's bytes +40 and +41: the two differ on exactly
///         two retail taverns (36:61 The Unfortunate Porcupine Hostel, 37:270 The Feather and Barbarian Tavern), whose header
///         width is 0, so the game loads no block there although the exterior data says 1 x 1. Slot = row x width + column,
///         rows the outer loop (0x1ED5C..0x1ED70). Retail grids run from 1 x 1 (11,805 locations) to 8 x 8 (3: Daggerfall,
///         Sentinel, Wayrest), 45,425 slots in all.
///     </para>
///     <para>
///         <b>Placement.</b> Origin X = the header's int32 at +7 and Z = its int32 at +15 (<see cref="DaggerfallLocation.WorldX" />
///         and <see cref="DaggerfallLocation.WorldY" />), used as stored; block (row, column) has its placement origin at
///         X0 = X + 4,096 column and Z0 = Z + 4,096 (row + 1) (0x1ED26..0x1ED4F), its north-west corner, and covers
///         [X + 4,096 column, X + 4,096 (column + 1)] x [Z + 4,096 row, Z + 4,096 (row + 1)]; a sub-block sits at
///         (X0 + slot.x, Z0 - slot.z) (sub_1E854, RE-26). +Z is north and +X east, so slot 0 is the south-west block; the
///         verifier settled the direction against the game's own map lookups (X &gt;&gt; 15 is the longitude pixel and
///         Z &gt;&gt; 15 the latitude pixel on 15,251 of 15,251 locations, both mirrors 0) and by block-edge continuity.
///     </para>
///     <para>
///         <b>Automap.</b> The 64 x 64 automap of block (row, column) is composited into cell row height - 1 - row
///         (<c>sub_888c2(col, h-1-row)</c>, 0x1ED7A..0x1ED90) with automap row 0 at the top of its cell, the north edge
///         (<see cref="AutomapCellRow" />).
///     </para>
///     <para>
///         Not read by RE-30 (left to the scene, never guessed here): the terrain height under a block (<c>sub_14b45b</c>),
///         the use of header byte 105 (kept raw, <see cref="DaggerfallLocation.HeaderByte105" />), and how a sub-block pairs
///         with a MAPS.BSA building record beyond the fatal check at 0x1EDF8..0x1EE36.
///     </para>
/// </remarks>
internal sealed class DaggerfallExteriorLayout
{
    /// <summary>The side of an RMB block in the engine's units (<c>shl 0xc</c> in <c>load_city_blocks</c>).</summary>
    public const int BlockSide = DaggerfallRmbBlock.UnitsPerBlock;

    /// <summary>The block table's length in the exterior data (index, number and character tables of 64 bytes each).</summary>
    public const int MaximumSlots = 64;

    private DaggerfallExteriorLayout(int width, int height, int originX, int originZ, byte letter,
        DaggerfallExteriorSlot[] slots, string? emptyReason)
    {
        Width = width;
        Height = height;
        OriginX = originX;
        OriginZ = originZ;
        Letter = letter;
        Slots = slots;
        EmptyReason = emptyReason;
        ResolvedCount = slots.Count(static slot => slot.IsResolved);
    }

    /// <summary>The grid width in blocks (record header byte 103).</summary>
    public int Width { get; }

    /// <summary>The grid height in blocks (record header byte 104).</summary>
    public int Height { get; }

    /// <summary>The location's X (record header int32 +7), the grid's western edge.</summary>
    public int OriginX { get; }

    /// <summary>The location's Z (record header int32 +15), the grid's southern edge.</summary>
    public int OriginZ { get; }

    /// <summary>The location's exterior byte +46, the 5th letter of every bit-4 block's name.</summary>
    public byte Letter { get; }

    /// <summary>Every slot in slot order (empty when <see cref="EmptyReason" /> is set).</summary>
    public IReadOnlyList<DaggerfallExteriorSlot> Slots { get; }

    /// <summary>Why the layout holds no slot (a zero width or height, or a grid past the block table), or null.</summary>
    public string? EmptyReason { get; }

    /// <summary>The slots that name a BLOCKS.BSA entry.</summary>
    public int ResolvedCount { get; }

    /// <summary>The number of distinct entries the resolved slots name.</summary>
    public int DistinctEntries => Slots.Where(static slot => slot.IsResolved)
        .Select(static slot => slot.EntryName!).Distinct(StringComparer.OrdinalIgnoreCase).Count();

    /// <summary>Lays out a location's exterior and resolves every slot (see the type remarks).</summary>
    /// <param name="location">The location.</param>
    /// <param name="directory">BLOCKS.BSA's directory, or null when it is not available.</param>
    /// <param name="directoryReason">Why the directory is not available (used when <paramref name="directory" /> is null).</param>
    /// <returns>The layout.</returns>
    public static DaggerfallExteriorLayout Create(DaggerfallLocation location, DaggerfallRmbBlockDirectory? directory,
        string? directoryReason = null)
    {
        ArgumentNullException.ThrowIfNull(location);
        var width = location.GridWidth;
        var height = location.GridHeight;
        var letter = location.ExteriorLetter;
        if (width == 0 || height == 0)
        {
            return new DaggerfallExteriorLayout(width, height, location.WorldX, location.WorldY, letter, [],
                string.Create(CultureInfo.InvariantCulture,
                    $"the record header gives a {width} x {height} block grid (bytes 103 and 104, the bounds of load_city_blocks' loops), so FALL.EXE loads no exterior block; the exterior data's own bytes +40 and +41 say {location.BlocksWide} x {location.BlocksHigh}"));
        }

        if (width * height > MaximumSlots)
        {
            return new DaggerfallExteriorLayout(width, height, location.WorldX, location.WorldY, letter, [],
                string.Create(CultureInfo.InvariantCulture,
                    $"the record header gives a {width} x {height} block grid, more than the exterior data's {MaximumSlots}-slot block tables hold (retail grids are at most 8 x 8)"));
        }

        var indices = location.BlockIndices.Span;
        var numbers = location.BlockNumbers.Span;
        var characters = location.BlockCharacters.Span;
        var slots = new DaggerfallExteriorSlot[width * height];
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var slot = row * width + column;
                slots[slot] = Slot(slot, row, column, indices[slot], numbers[slot], characters[slot], letter, directory,
                    directoryReason);
            }
        }

        return new DaggerfallExteriorLayout(width, height, location.WorldX, location.WorldY, letter, slots, null);
    }

    /// <summary>A block's placement origin (its north-west corner) in the engine's units: (X + 4,096 column, Z + 4,096 (row + 1)).</summary>
    /// <param name="column">The grid column.</param>
    /// <param name="row">The grid row.</param>
    /// <returns>(X0, Z0).</returns>
    public (long X, long Z) BlockOrigin(int column, int row)
    {
        return (OriginX + (long)BlockSide * column, OriginZ + (long)BlockSide * (row + 1));
    }

    /// <summary>The composed automap's cell row of a grid row: height - 1 - row (row 0, the south, at the bottom).</summary>
    /// <param name="row">The grid row.</param>
    /// <returns>The cell row counted from the top.</returns>
    public int AutomapCellRow(int row)
    {
        return Height - 1 - row;
    }

    /// <summary>The slot at a grid place.</summary>
    /// <param name="column">The grid column.</param>
    /// <param name="row">The grid row.</param>
    /// <returns>The slot.</returns>
    public DaggerfallExteriorSlot SlotAt(int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, Width);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Height);
        return Slots[row * Width + column];
    }

    private static DaggerfallExteriorSlot Slot(int slot, int row, int column, byte index, byte number, byte character,
        byte letter, DaggerfallRmbBlockDirectory? directory, string? directoryReason)
    {
        if (DaggerfallRmbBlockName.Refusal(index, character, letter) is { } refusal)
        {
            return new DaggerfallExteriorSlot(slot, row, column, index, number, character, null, null, refusal);
        }

        var name = DaggerfallRmbBlockName.Build(index, number, character, letter)!;
        if (directory is null)
        {
            return new DaggerfallExteriorSlot(slot, row, column, index, number, character, name, null,
                directoryReason ?? "BLOCKS.BSA's directory is not available");
        }

        var entry = directory.Find(name);
        return entry is null
            ? new DaggerfallExteriorSlot(slot, row, column, index, number, character, name, null,
                "BLOCKS.BSA holds no entry whose first 8 characters are " +
                name[..DaggerfallRmbBlockName.SignificantCharacters] + " (FALL.EXE would stop with \"File not found\")")
            : new DaggerfallExteriorSlot(slot, row, column, index, number, character, name, entry, null);
    }
}
