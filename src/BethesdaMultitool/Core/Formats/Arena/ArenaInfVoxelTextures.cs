// Ported from OpenTESArena (MIT License), https://github.com/afritz1/OpenTESArena
//   OpenTESArena/src/Assets/INFFile.cpp — the voxelTextures index model (@FLOORS then @WALLS in
//   discovery order, .SET lines expanded to one slot per tile), the boxCaps/boxSides/menus tables,
//   the *DRYCHASM/*WETCHASM/*LAVACHASM/*LEVELUP/*LEVELDOWN indices and the *WETCHASM fallback
//   (*BOXCAP 6 + 1); and src/Voxels/ArenaVoxelUtils.cpp clampVoxelTextureID (ids wrap modulo 64).
//   License texts are collected centrally in THIRD_PARTY_LICENSES.

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>One slot of the voxel-texture index: an image file and, for a <c>.SET</c>, which tile.</summary>
internal readonly record struct ArenaVoxelTextureSlot(string FileName, int? SetIndex)
{
    /// <summary>A label that names the tile as well as the file, for materials and reports.</summary>
    public string Label => SetIndex is { } tile ? $"{FileName}#{tile}" : FileName;
}

/// <summary>
///     The <c>*CEILING</c> state a level is rendered and walked with: what ACD.EXE's handler 0000:EF7A leaves once the .INF
///     loader has run it on every <c>*CEILING</c> line of the file in order (B7b, the investigator's reading corrected by
///     the verifier, which emulated the handler on all 93 retail .INF files:
///     <c>TestOutput/arena-light-walk-re-20261010-verify/receipts/v_ceiling_emulated.json</c>;
///     docs/formats/arena-light-and-walk-20261010.md).
/// </summary>
/// <param name="Height">
///     The wall height DGROUP:D80C in Arena units (128 per voxel): the LAST line's first number when above 32, else 100
///     (0000:EF97..EFA5). A later bare <c>*CEILING</c> therefore resets it to 100: RD1.INF and RD2.INF end at 100.
/// </param>
/// <param name="BoxScales">
///     Every second number of 32 or more, in file order; each scaled the 56 raised-platform words once, (w x n) &gt;&gt; 8
///     truncated (0000:EFAE..EFC9), and nothing undoes it (<see cref="ArenaRaisedPlatformTable" /> applies them in turn):
///     RD1.INF keeps its 282 and RD2.INF its 308 past their bare second lines.
/// </param>
/// <param name="FogInterior">The last line's fog-interior flag (<see cref="ArenaInfCeiling.FogInterior" />).</param>
/// <param name="TextureIndex">
///     The slot of the texture loaded right after the LAST line, which the interior ceiling draws with (0000:EF85 stores it
///     on every line); null when the file declares no <c>*CEILING</c> or the slot lies past the list.
/// </param>
internal sealed record ArenaVoxelCeiling(int Height, IReadOnlyList<int> BoxScales, bool FogInterior, int? TextureIndex)
{
    /// <summary>The height the game assumes when an .INF declares no <c>*CEILING</c>, or a first number of 32 or less.</summary>
    public const int DefaultHeight = 100;

    /// <summary>
    ///     The largest first number the game reads as <see cref="DefaultHeight" /> (0000:EF97 <c>cmp cx, 0x20; ja</c>).
    /// </summary>
    public const int DefaultHeightThreshold = 32;

    /// <summary>The state of a file without <c>*CEILING</c>: 100 units, no scale, no fog, no texture.</summary>
    public static ArenaVoxelCeiling Default { get; } = new(DefaultHeight, [], false, null);

    /// <summary>Wall height in voxel units — one voxel is 128 Arena units wide.</summary>
    public float Scale => Height / ArenaSceneAssembler.ArenaUnitsPerVoxel;

    /// <summary>Runs the game's handler on every directive in order (see the type).</summary>
    /// <param name="directives">The file's <c>*CEILING</c> lines in order (<see cref="ArenaInfFile.Ceilings" />).</param>
    /// <param name="floorSlots">
    ///     The first slot of each @FLOORS entry, then one past the last floor slot (the first wall slot): the slot loaded
    ///     after a directive with <see cref="ArenaInfCeiling.FloorIndex" /> k is entry k.
    /// </param>
    /// <param name="slotCount">How many slots the index holds.</param>
    /// <returns>The state.</returns>
    public static ArenaVoxelCeiling Resolve(IReadOnlyList<ArenaInfCeiling> directives, IReadOnlyList<int> floorSlots,
        int slotCount)
    {
        ArgumentNullException.ThrowIfNull(directives);
        ArgumentNullException.ThrowIfNull(floorSlots);
        if (directives.Count == 0)
        {
            return Default;
        }

        var height = DefaultHeight;
        var scales = new List<int>();
        var fog = false;
        foreach (var directive in directives)
        {
            height = directive.Height > DefaultHeightThreshold ? directive.Height : DefaultHeight;
            if (directive.BoxScale >= ArenaRaisedPlatformTable.MinimumBoxScale)
            {
                scales.Add(directive.BoxScale);
            }

            fog = directive.FogInterior;
        }

        var next = directives[^1].FloorIndex;
        int? slot = next < floorSlots.Count && floorSlots[next] < slotCount ? floorSlots[next] : null;
        return new ArenaVoxelCeiling(height, scales, fog, slot);
    }
}

/// <summary>
///     The voxel-texture INDEX a level's ids resolve through, rebuilt from a parsed
///     <see cref="ArenaInfFile" /> the way the game's own loader lays it out.
///     <para>
///         ⚑ The index is ONE list: every <c>@FLOORS</c> entry, then every <c>@WALLS</c> entry, in
///         file order, and a <c>name.SET #N</c> line occupies N consecutive slots (tile 0..N-1). A
///         FLOR id, a MAP1 wall id and a MAP2 id are all positions in that list — the sections do
///         not have separate numbering. Measured over the 93 retail .INF files (2026-09-08):
///         <c>@FLOORS</c> precedes <c>@WALLS</c> in 91, and the two that open with a bare
///         <c>*BOXCAP</c> (DAGOTH1/2) are parsed as floors first by the game too, so "floors then
///         walls" and "file order" are the same rule on every retail file; list lengths run 42..62
///         (59 on 37 files).
///     </para>
///     <para>
///         ⚠ An id at or past 64 wraps modulo 64 before lookup (the game's <c>TOTAL_VOXEL_IDS</c>),
///         and an id past the end of the list falls back to slot 0. Retail data wraps:
///         <c>40852494.MIF</c> carries 135 diagonal walls whose texture byte is 0xC4 against a
///         42-entry ELDEN1.INF. No retail FLOR word carries bit 15 in its texture byte, inside or
///         beyond width x depth, in a .MIF or an .RMD (re-measured 2026-10-14 over the 726 levels and
///         70 chunks; a former remark here counted 3,464). Callers that want to count either case go
///         through <see cref="TryResolve" />.
///     </para>
/// </summary>
internal sealed class ArenaInfVoxelTextures
{
    /// <summary>The game's voxel-id range; ids at or above it wrap.</summary>
    public const int TotalVoxelIds = 64;

    /// <summary>Slots the <c>*BOXCAP</c>/<c>*BOXSIDE</c>/<c>*MENU</c> tables have.</summary>
    public const int DirectiveTableSize = 16;

    private readonly int?[] _boxCaps = new int?[DirectiveTableSize];
    private readonly int?[] _boxSides = new int?[DirectiveTableSize];
    private readonly int?[] _menus = new int?[DirectiveTableSize];
    private readonly List<ArenaVoxelTextureSlot> _slots = [];

    private ArenaInfVoxelTextures(string name)
    {
        Name = name;
        Ceiling = ArenaVoxelCeiling.Default;
    }

    /// <summary>The .INF this index was built from.</summary>
    public string Name { get; }

    /// <summary>The index, in slot order.</summary>
    public IReadOnlyList<ArenaVoxelTextureSlot> Slots => _slots;

    /// <summary>Slot the <c>*DRYCHASM</c> directive names, if any.</summary>
    public int? DryChasmIndex { get; private set; }

    /// <summary>
    ///     Slot the <c>*WETCHASM</c> directive names — or, when the file has none, one past its
    ///     <c>*BOXCAP 6</c> texture, the fallback the reference observes some interiors relying on.
    /// </summary>
    public int? WetChasmIndex { get; private set; }

    /// <summary>Slot the <c>*LAVACHASM</c> directive names, if any.</summary>
    public int? LavaChasmIndex { get; private set; }

    /// <summary>Slot the <c>*LEVELUP</c> directive names, if any.</summary>
    public int? LevelUpIndex { get; private set; }

    /// <summary>Slot the <c>*LEVELDOWN</c> directive names, if any.</summary>
    public int? LevelDownIndex { get; private set; }

    /// <summary>True when the wet-chasm slot came from the <c>*BOXCAP 6</c> fallback.</summary>
    public bool WetChasmIsFallback { get; private set; }

    /// <summary>
    ///     The level's ceiling state: every <c>*CEILING</c> line of the file run in turn (<see cref="ArenaVoxelCeiling" />).
    /// </summary>
    public ArenaVoxelCeiling Ceiling { get; private set; }

    /// <summary>Builds the index from a parsed .INF.</summary>
    public static ArenaInfVoxelTextures FromInf(ArenaInfFile inf)
    {
        ArgumentNullException.ThrowIfNull(inf);

        var result = new ArenaInfVoxelTextures(inf.Name);
        var floorSlots = new List<int>(inf.Floors.Count + 1);
        foreach (var floor in inf.Floors)
        {
            var first = result.Append(floor);
            floorSlots.Add(first);
            foreach (var cap in floor.BoxCapIds)
            {
                Set(result._boxCaps, cap, first);
            }
        }

        floorSlots.Add(result._slots.Count);
        foreach (var wall in inf.Walls)
        {
            var first = result.Append(wall);
            foreach (var cap in wall.BoxCapIds)
            {
                Set(result._boxCaps, cap, first);
            }

            foreach (var side in wall.BoxSideIds)
            {
                Set(result._boxSides, side, first);
            }

            if (wall.MenuId is { } menu)
            {
                Set(result._menus, menu, first);
            }

            if (wall.Flags.HasFlag(ArenaInfVoxelFlags.DryChasm))
            {
                result.DryChasmIndex = first;
            }

            if (wall.Flags.HasFlag(ArenaInfVoxelFlags.WetChasm))
            {
                result.WetChasmIndex = first;
            }

            if (wall.Flags.HasFlag(ArenaInfVoxelFlags.LavaChasm))
            {
                result.LavaChasmIndex = first;
            }

            if (wall.Flags.HasFlag(ArenaInfVoxelFlags.LevelUp))
            {
                result.LevelUpIndex = first;
            }

            if (wall.Flags.HasFlag(ArenaInfVoxelFlags.LevelDown))
            {
                result.LevelDownIndex = first;
            }
        }

        if (result.WetChasmIndex is null && result._boxCaps[6] is { } boxCap6)
        {
            result.WetChasmIndex = boxCap6 + 1;
            result.WetChasmIsFallback = true;
        }

        result.Ceiling = ArenaVoxelCeiling.Resolve(inf.Ceilings, floorSlots, result._slots.Count);
        return result;
    }

    /// <summary>Slot a <c>*BOXCAP n</c> texture occupies, or null when the file declares none.</summary>
    public int? BoxCap(int id)
    {
        return (uint)id < DirectiveTableSize ? _boxCaps[id] : null;
    }

    /// <summary>
    ///     Slot a <c>*BOXSIDE n</c> texture occupies. Falls back to <c>*BOXSIDE 0</c> when the
    ///     requested id is undeclared, as the reference does — NOBLE1.INF's first level asks for
    ///     side 14, which the file never defines.
    /// </summary>
    public int? BoxSide(int id)
    {
        if ((uint)id < DirectiveTableSize && _boxSides[id] is { } slot)
        {
            return slot;
        }

        return _boxSides[0];
    }

    /// <summary>Slot a <c>*MENU n</c> texture occupies, or null.</summary>
    public int? Menu(int id)
    {
        return (uint)id < DirectiveTableSize ? _menus[id] : null;
    }

    /// <summary>
    ///     Resolves a voxel texture id to its slot the way the game does: wrap at 64, then fall
    ///     back to slot 0 past the end. <paramref name="clamped" /> reports that either happened,
    ///     so a caller can count it rather than let a wrong id pass as a right one.
    /// </summary>
    public ArenaVoxelTextureSlot? TryResolve(int id, out bool clamped)
    {
        clamped = false;
        if (_slots.Count == 0)
        {
            return null;
        }

        if (id >= TotalVoxelIds)
        {
            id %= TotalVoxelIds;
            clamped = true;
        }

        if (id < 0 || id >= _slots.Count)
        {
            id = 0;
            clamped = true;
        }

        return _slots[id];
    }

    /// <summary>Resolves to the wrapped-and-bounded slot INDEX rather than the slot.</summary>
    public int ResolveIndex(int id, out bool clamped)
    {
        clamped = false;
        if (id >= TotalVoxelIds)
        {
            id %= TotalVoxelIds;
            clamped = true;
        }

        if (id < 0 || id >= _slots.Count)
        {
            clamped = true;
            return 0;
        }

        return id;
    }

    private int Append(ArenaInfVoxelTexture texture)
    {
        var first = _slots.Count;
        var name = texture.FileName.ToUpperInvariant();
        if (texture.SetSize is { } setSize && setSize > 0)
        {
            for (var i = 0; i < setSize; i++)
            {
                _slots.Add(new ArenaVoxelTextureSlot(name, i));
            }
        }
        else
        {
            _slots.Add(new ArenaVoxelTextureSlot(name, null));
        }

        return first;
    }

    private static void Set(int?[] table, int id, int slot)
    {
        if ((uint)id < (uint)table.Length)
        {
            table[id] = slot;
        }
    }
}
