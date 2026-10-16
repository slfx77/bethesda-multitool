namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     The .INF ids ACD.EXE's automap compares a MAP1 word against, as the game holds them: the <c>*LEVELUP</c> byte
///     DGROUP:C932 (copied to A866 when the automap opens, 0000:2CFE), the <c>*LEVELDOWN</c> byte C933 (to A865), the 16
///     <c>*MENU</c> bytes C917 and, for the wilderness, ITEM 15 (C943, the dungeon entrance flat). <see cref="Unset" /> is
///     the value the loader resets every one to (0000:EC64..ECA2), which no MAP1 word's low six bits can equal.
/// </summary>
/// <remarks>
///     <para>
///         The game's wall ids are 1-BASED: the .INF loader's texture counter DGROUP:A86A starts at 1 (0000:ECE2) and each
///         keyword stores its value when the keyword is parsed, the id of the texture the next line loads. So an id is
///         <see cref="ArenaInfVoxelTextures" />' 0-based slot plus 1, the number a solid wall's low byte holds (the
///         investigator's A5 and the verifier's, 2026-10-14; DAGOTH1/2.INF, whose texture lines precede any section header,
///         give LEVELUP 28 and LEVELDOWN 27 because the game's parser has no section gate, as
///         <see cref="ArenaInfVoxelTextures" /> counts them). ITEM 15 is a flat index, the byte <see cref="ArenaFlatItems" />
///         holds.
///     </para>
///     <para>
///         ⚠ <see cref="ArenaInfFile" /> keeps one <c>*MENU</c> per texture line (the last before it), where the game sets
///         every <c>*MENU</c> it reads to the same id: NEWTAV.INF's <c>*MENU 0</c> and <c>*MENU 5</c> both name slot 22,
///         and only MENU 5 holds it here (measured 2026-10-15 over the 93 retail .INF files; every other id agrees). The
///         automap asks only whether an id is ONE of the 16 (<see cref="IsMenu" />), so no color depends on it.
///     </para>
/// </remarks>
internal sealed class ArenaAutomapIds
{
    /// <summary>The value of an id no directive set.</summary>
    public const byte Unset = 0xFF;

    /// <summary>The <c>*MENU</c> table's size (DGROUP:C917).</summary>
    public const int MenuCount = ArenaInfVoxelTextures.DirectiveTableSize;

    /// <summary>The ITEM entry the wilderness reader marks: the dungeon entrance flat (DGROUP:C943).</summary>
    public const int EntranceItem = 15;

    private readonly byte[] _menu;

    private ArenaAutomapIds(byte levelUp, byte levelDown, byte[] menu, byte entranceFlat)
    {
        LevelUp = levelUp;
        LevelDown = levelDown;
        _menu = menu;
        EntranceFlat = entranceFlat;
    }

    /// <summary>Every id unset: a level the automap knows no transition, menu wall or entrance of.</summary>
    public static ArenaAutomapIds None { get; } = new(Unset, Unset, Unset16(), Unset);

    /// <summary>The <c>*LEVELUP</c> id (1-based), or <see cref="Unset" />.</summary>
    public byte LevelUp { get; }

    /// <summary>The <c>*LEVELDOWN</c> id (1-based), or <see cref="Unset" />.</summary>
    public byte LevelDown { get; }

    /// <summary>The 16 <c>*MENU</c> ids (1-based), <see cref="Unset" /> where none.</summary>
    public ReadOnlySpan<byte> Menu => _menu;

    /// <summary>ITEM 15, the dungeon entrance flat's index, or <see cref="Unset" />.</summary>
    public byte EntranceFlat { get; }

    /// <summary>The ids of a level's .INF (see the type remarks).</summary>
    /// <param name="textures">The level's voxel-texture index.</param>
    /// <param name="items">The .INF's ITEM table.</param>
    /// <returns>The ids.</returns>
    public static ArenaAutomapIds FromInf(ArenaInfVoxelTextures textures, ArenaFlatItems items)
    {
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(items);
        var menu = new byte[MenuCount];
        for (var index = 0; index < MenuCount; index++)
        {
            menu[index] = OneBased(textures.Menu(index));
        }

        return new ArenaAutomapIds(OneBased(textures.LevelUpIndex), OneBased(textures.LevelDownIndex), menu,
            items.Entries[EntranceItem]);
    }

    /// <summary>Ids given as the game holds them (a test's, or a reader's that has them).</summary>
    /// <param name="levelUp">The <c>*LEVELUP</c> id.</param>
    /// <param name="levelDown">The <c>*LEVELDOWN</c> id.</param>
    /// <param name="menu">The 16 <c>*MENU</c> ids.</param>
    /// <param name="entranceFlat">ITEM 15.</param>
    /// <returns>The ids.</returns>
    /// <exception cref="ArgumentException">The menu table is not 16 bytes.</exception>
    public static ArenaAutomapIds Create(byte levelUp, byte levelDown, ReadOnlySpan<byte> menu, byte entranceFlat)
    {
        if (menu.Length != MenuCount)
        {
            throw new ArgumentException("The *MENU table holds 16 ids.", nameof(menu));
        }

        return new ArenaAutomapIds(levelUp, levelDown, menu.ToArray(), entranceFlat);
    }

    /// <summary>Whether a wall id is one of the 16 <c>*MENU</c> ids (0000:3825's <c>repne scasb</c> over C917).</summary>
    /// <param name="id">The wall id, a MAP1 word's low six bits.</param>
    /// <returns>True for a menu wall.</returns>
    public bool IsMenu(int id)
    {
        return (uint)id <= byte.MaxValue && _menu.AsSpan().Contains((byte)id);
    }

    /// <summary>A 0-based slot as the game's 1-based byte id (the loader stores the counter's low byte), or unset.</summary>
    private static byte OneBased(int? slot)
    {
        return slot is { } value ? unchecked((byte)(value + 1)) : Unset;
    }

    private static byte[] Unset16()
    {
        var menu = new byte[MenuCount];
        Array.Fill(menu, Unset);
        return menu;
    }
}

/// <summary>
///     The color ACD.EXE's automap draws a voxel in, a pure function of the world kind, the MAP1 word, the FLOR word, the
///     level's .INF ids (<see cref="ArenaAutomapIds" />) and the cell's seen byte: the interior and city reader 0000:303C
///     and the wilderness reader 0000:3161 of ACD.EXE v1.07, instruction-identical in A.EXE v1.06 and v1.04. The colors are
///     indices into AUTOMAP.IMG's own palette (<see cref="ArenaAutomapPalette" />), never PAL.COL. MAP2 is never read.
/// </summary>
/// <remarks>
///     <para>
///         Read, emulated and independently verified (TestOutput/automap-colors-re-20261014 and its -verify sibling): both
///         readers emulated exhaustively (every MAP1 word against 23 stored FLOR words, the four seen values and three EMS
///         frames, 18,087,936 cells, 0 mismatches; the wilderness reader on 4,521,984), and every one of the 1,324,830
///         retail cells (726 .MIF levels, 70 .RMD chunks) equal to the shipped routines.
///     </para>
///     <para>
///         <b>Interior and city reader (0000:303C),</b> s the seen byte, in order: s = 0 draws nothing; a raised platform
///         (MAP1 &gt; 0, high byte != low byte) <see cref="Band" />(0xF4); a transparent wall (type 9) nothing with bit 0x100
///         (walk-through), else <see cref="Gray" />; an edge (type 0xA) gray; a door (type 0xB) 0x4A; types 0xC, 0xD, 0xE
///         and 0xF nothing. Otherwise (air, a flat of type 8, or a solid wall with high byte = low byte) the floor decides:
///         not a chasm draws the wall color (<see cref="WallColor" />) under a solid wall and nothing elsewhere; stored FLOR
///         0x0C00 draws band(0xF4) under a solid wall, else band(0xD4); 0x0D00 band(0xB4); any other chasm word band(0x94),
///         with or without a wall.
///     </para>
///     <para>
///         <b>Wilderness reader (0000:3161),</b> no fog (the seen byte is never read): MAP1 &gt; 0 (a wall or platform) draws
///         0x94 when its low six bits are MENU 1, 5, 8 or 9 (the crypt, tower and two dungeon doors of the wilderness .INF
///         files), else 0x30; a flat (type 8) whose low six bits are ITEM 15 0x94; otherwise stored FLOR 0x0100 (the road)
///         0x30, a chasm 0xB4, anything else nothing.
///     </para>
///     <para>
///         <b>Chasms and the EMS frame.</b> The game compares the FLOR word as it holds it in memory, the stored word plus
///         the EMS page frame F (DGROUP:9030; the loader adds it, 0000:A653), against 0x0C00 + F (0000:A49C), unsigned and
///         16 bits wide: a chasm is 0x0C00 &lt;= stored &lt; 0x10000 - F. With every retail word at or below 0x0E00 that is
///         stored &gt;= 0x0C00 at any frame; the default frame is <see cref="DefaultEmsFrame" />.
///     </para>
///     <para>
///         <b>Seen.</b> Cities are always fully revealed at <see cref="FullySeen" /> (0000:3536 fills the map and a city is
///         filled again after its record loads); an interior shows what the player walked near in three intensities (0x15,
///         0x0E, 0x07). The world viewer and <c>classic map export</c> draw every cell at 0x15, a fully explored level (owner
///         decision), at which the game's second, smoothing pass changes no pixel (emulated). The player's cell (the arrow,
///         0x96) and the notes are not drawn.
///     </para>
/// </remarks>
internal static class ArenaAutomapColors
{
    /// <summary>The seen byte of a fully revealed cell: every city cell, and an interior cell the player stood beside.</summary>
    public const byte FullySeen = 0x15;

    /// <summary>The EMS page frame segment the colors are computed at by default (DOSBox's; the verifier's census frame).</summary>
    public const ushort DefaultEmsFrame = 0xE000;

    /// <summary>The index-plane value of a cell the automap draws nothing in: no index the automap draws.</summary>
    public const byte Undrawn = 0xFF;

    /// <summary>The bits of a MAP1 word the automap reads as a wall or flat id.</summary>
    public const int IdMask = 0x3F;

    /// <summary>A door and a menu wall.</summary>
    public const byte DoorColor = 0x4A;

    /// <summary>A <c>*LEVELUP</c> wall.</summary>
    public const byte LevelUpColor = 0x95;

    /// <summary>A <c>*LEVELDOWN</c> wall.</summary>
    public const byte LevelDownColor = 0x97;

    /// <summary>The player arrow (not drawn here).</summary>
    public const byte ArrowColor = 0x96;

    /// <summary>The band of a raised platform, and of a solid wall over a dry chasm.</summary>
    public const byte PlatformBand = 0xF4;

    /// <summary>The band of an open dry chasm (stored FLOR 0x0C00).</summary>
    public const byte DryChasmBand = 0xD4;

    /// <summary>The band of a wet chasm (stored FLOR 0x0D00).</summary>
    public const byte WetChasmBand = 0xB4;

    /// <summary>The band of any other chasm word (lava, 0x0E00).</summary>
    public const byte OtherChasmBand = 0x94;

    /// <summary>The wilderness: buildings, walls, platforms and the road.</summary>
    public const byte WildernessGround = 0x30;

    /// <summary>The wilderness: the crypt, tower and dungeon doors and the entrance flat.</summary>
    public const byte WildernessMarked = 0x94;

    /// <summary>The wilderness: water and every other chasm.</summary>
    public const byte WildernessWater = 0xB4;

    /// <summary>The stored FLOR word of a dry chasm, the first chasm word.</summary>
    public const ushort DryChasmFloor = 0x0C00;

    /// <summary>The stored FLOR word of a wet chasm.</summary>
    public const ushort WetChasmFloor = 0x0D00;

    /// <summary>The stored FLOR word of the wilderness road.</summary>
    public const ushort WildernessRoadFloor = 0x0100;

    /// <summary>The <c>*MENU</c> ids the wilderness reader draws red (DGROUP:C918, C91C, C91F, C920).</summary>
    public static IReadOnlyList<int> WildernessMarkedMenus { get; } = [1, 5, 8, 9];

    /// <summary>The color of one cell (see the type remarks), or null where the automap draws nothing.</summary>
    /// <param name="kind">The world kind: the wilderness reads 0000:3161, interiors and cities 0000:303C.</param>
    /// <param name="map1">The MAP1 word.</param>
    /// <param name="floor">The FLOR word as stored.</param>
    /// <param name="ids">The level's .INF ids.</param>
    /// <param name="seen">The cell's seen byte (interiors and cities only).</param>
    /// <param name="emsFrame">The EMS page frame segment.</param>
    /// <returns>The AUTOMAP.IMG palette index, or null.</returns>
    public static byte? ColorAt(ArenaMapKind kind, ushort map1, ushort floor, ArenaAutomapIds ids,
        byte seen = FullySeen, ushort emsFrame = DefaultEmsFrame)
    {
        return kind == ArenaMapKind.Wilderness
            ? WildernessColor(map1, floor, ids, emsFrame)
            : InteriorColor(map1, floor, seen, ids, emsFrame);
    }

    /// <summary>
    ///     The color of a cell of a level, or null where the automap draws nothing: outside the level (a negative column or
    ///     row, or one at or past the width or depth) both readers draw nothing.
    /// </summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="kind">The world kind.</param>
    /// <param name="column">The voxel column (0 is the east edge).</param>
    /// <param name="row">The voxel row (0 is the north edge).</param>
    /// <param name="ids">The level's .INF ids.</param>
    /// <param name="seen">The cell's seen byte.</param>
    /// <param name="emsFrame">The EMS page frame segment.</param>
    /// <returns>The palette index, or null.</returns>
    public static byte? ColorAt(ArenaLevelPlanes planes, ArenaMapKind kind, int column, int row, ArenaAutomapIds ids,
        byte seen = FullySeen, ushort emsFrame = DefaultEmsFrame)
    {
        ArgumentNullException.ThrowIfNull(planes);
        if (column < 0 || row < 0 || column >= planes.Width || row >= planes.Depth)
        {
            return null;
        }

        return ColorAt(kind, ArenaLevelPlanes.At(planes.Map1, planes.Width, planes.Depth, column, row),
            ArenaLevelPlanes.At(planes.Floor, planes.Width, planes.Depth, column, row), ids, seen, emsFrame);
    }

    /// <summary>The interior and city reader 0000:303C (see the type remarks).</summary>
    /// <param name="map1">The MAP1 word.</param>
    /// <param name="floor">The FLOR word as stored.</param>
    /// <param name="seen">The cell's seen byte.</param>
    /// <param name="ids">The level's .INF ids.</param>
    /// <param name="emsFrame">The EMS page frame segment.</param>
    /// <returns>The palette index, or null.</returns>
    public static byte? InteriorColor(ushort map1, ushort floor, byte seen, ArenaAutomapIds ids,
        ushort emsFrame = DefaultEmsFrame)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (seen == 0)
        {
            return null;
        }

        var high = map1 >> 8;
        var low = map1 & 0xFF;
        if (map1 is > 0 and < 0x8000 && high != low)
        {
            return Band(PlatformBand, seen);
        }

        var type = map1 >> 12;
        if (type == 0x9)
        {
            return (map1 & 0x0100) != 0 ? null : Gray(seen);
        }

        if (type == 0xA)
        {
            return Gray(seen);
        }

        if (type == 0xB)
        {
            return DoorColor;
        }

        if (type >= 0xC)
        {
            return null;
        }

        // Air, a flat (type 8) or a solid wall: the floor decides.
        var wall = map1 is > 0 and < 0x8000;
        var held = unchecked((ushort)(floor + emsFrame));
        var chasm = unchecked((ushort)(DryChasmFloor + emsFrame));
        if (held < chasm)
        {
            return wall ? WallColor(map1, seen, ids) : null;
        }

        if (held == chasm)
        {
            return Band(wall ? PlatformBand : DryChasmBand, seen);
        }

        return held == unchecked((ushort)(chasm + 0x100)) ? Band(WetChasmBand, seen) : Band(OtherChasmBand, seen);
    }

    /// <summary>The wilderness reader 0000:3161 (see the type remarks); it reads no seen byte.</summary>
    /// <param name="map1">The MAP1 word.</param>
    /// <param name="floor">The FLOR word as stored.</param>
    /// <param name="ids">The wilderness .INF's ids (MENU 1, 5, 8, 9 and ITEM 15).</param>
    /// <param name="emsFrame">The EMS page frame segment.</param>
    /// <returns>The palette index, or null.</returns>
    public static byte? WildernessColor(ushort map1, ushort floor, ArenaAutomapIds ids,
        ushort emsFrame = DefaultEmsFrame)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var id = map1 & IdMask;
        if (map1 is > 0 and < 0x8000)
        {
            foreach (var menu in WildernessMarkedMenus)
            {
                if (ids.Menu[menu] == id)
                {
                    return WildernessMarked;
                }
            }

            return WildernessGround;
        }

        if (map1 >> 12 == 0x8 && id == ids.EntranceFlat)
        {
            return WildernessMarked;
        }

        var held = unchecked((ushort)(floor + emsFrame));
        if (held == unchecked((ushort)(WildernessRoadFloor + emsFrame)))
        {
            return WildernessGround;
        }

        return held >= unchecked((ushort)(DryChasmFloor + emsFrame)) ? WildernessWater : null;
    }

    /// <summary>
    ///     A solid wall's color (0000:3825): its id, the low six bits, is the <c>*LEVELDOWN</c> id (0x97), else the
    ///     <c>*LEVELUP</c> id (0x95), else one of the 16 <c>*MENU</c> ids (0x4A), else gray.
    /// </summary>
    /// <param name="map1">The wall's MAP1 word.</param>
    /// <param name="seen">The cell's seen byte.</param>
    /// <param name="ids">The level's .INF ids.</param>
    /// <returns>The palette index.</returns>
    public static byte WallColor(ushort map1, byte seen, ArenaAutomapIds ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var id = map1 & IdMask;
        if (id == ids.LevelDown)
        {
            return LevelDownColor;
        }

        if (id == ids.LevelUp)
        {
            return LevelUpColor;
        }

        return ids.IsMenu(id) ? DoorColor : Gray(seen);
    }

    /// <summary>The wall gray of a seen byte: 0x3F - (s &gt;&gt; 1), 8 bits (0x35 at full intensity).</summary>
    /// <param name="seen">The seen byte.</param>
    /// <returns>The palette index.</returns>
    public static byte Gray(byte seen)
    {
        return unchecked((byte)(0x3F - (seen >> 1)));
    }

    /// <summary>
    ///     A band color dimmed by its seen byte (0000:30E8..3150): b - (0x15 - s) in 8 bits, drawn when the result, read as a
    ///     signed byte, is at least b &amp; 0xC0 read the same way (verifier C3). For the four bands this agrees with "drawn
    ///     while it stays in its 64-color block" at every s from 1 to 0x20, so at every value the game produces (7, 0x0E,
    ///     0x15), and parts from it above 0x20; at 0x15 the band is b itself.
    /// </summary>
    /// <param name="color">The band's full-intensity color.</param>
    /// <param name="seen">The seen byte.</param>
    /// <returns>The palette index, or null where the game draws nothing.</returns>
    public static byte? Band(byte color, byte seen)
    {
        var dim = unchecked((byte)(FullySeen - seen));
        var value = unchecked((byte)(color - dim));
        return unchecked((sbyte)value) >= unchecked((sbyte)(color & 0xC0)) ? value : null;
    }

    /// <summary>
    ///     The colors of every cell of a level, laid out as the game's automap and the 2D maps draw them: row 0 the north
    ///     edge, and image column x showing voxel column width - 1 - x (column 0, east, on the right); one byte a cell,
    ///     <see cref="Undrawn" /> where nothing is drawn (the verifier's index-plane convention).
    /// </summary>
    /// <param name="planes">The level's planes.</param>
    /// <param name="kind">The world kind.</param>
    /// <param name="ids">The level's .INF ids.</param>
    /// <param name="seen">The seen byte every cell is drawn at.</param>
    /// <param name="emsFrame">The EMS page frame segment.</param>
    /// <returns>Width x depth bytes, row-major.</returns>
    public static byte[] IndexPlane(ArenaLevelPlanes planes, ArenaMapKind kind, ArenaAutomapIds ids,
        byte seen = FullySeen, ushort emsFrame = DefaultEmsFrame)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(ids);
        var width = planes.Width;
        var plane = new byte[width * planes.Depth];
        for (var row = 0; row < planes.Depth; row++)
        {
            for (var x = 0; x < width; x++)
            {
                plane[row * width + x] = ColorAt(planes, kind, width - 1 - x, row, ids, seen, emsFrame) ?? Undrawn;
            }
        }

        return plane;
    }

    /// <summary>How many cells of an index plane take each value, <see cref="Undrawn" /> included.</summary>
    /// <param name="plane">The plane.</param>
    /// <returns>The counts, by value.</returns>
    public static SortedDictionary<byte, int> Census(ReadOnlySpan<byte> plane)
    {
        var counts = new SortedDictionary<byte, int>();
        foreach (var value in plane)
        {
            counts[value] = counts.GetValueOrDefault(value) + 1;
        }

        return counts;
    }
}
