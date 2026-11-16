using BethesdaMultitool.Core.Formats.Esm.Land.Btd;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>
///     A Fallout 76 world's quadrant map and texture-set table, built once per world load from the terrain file (design
///     r2 3.1 and 6.2): what land textures every quadrant of the map mixes. A quadrant is 64 level-0 file samples a
///     side; the one under file sample s is s &gt;&gt; 6 on each axis (<c>BtdFile.GetCellTextureSet</c>'s quadrant
///     rule; the game's "+201" for Appalachia is res/2 / 64 = 201). The file's quadrant map is 2 x NCells a side (402 x
///     402 for Appalachia, design 3.1); a quadrant outside it has no entry and no set (<see cref="NoSet" />): the
///     clipmap draws it in BMT's untextured terrain color (D16; BMT's choice, the game's past-map look not read, R5).
///     <para>
///         The map is built in sample space through <c>GetCellTextureSet</c> of the cell that covers each quadrant,
///         including the quadrants that lie under no cell of the file's cell range (Appalachia's quadrant 0, file
///         samples 0 to 63, is cell -101's east half): the grids draw those samples (design R2-26), so they keep the
///         file's own entry. Each distinct set is stored once. A set has <see cref="EntriesPerSet" /> entries: [0] the
///         base's texture slot, [1 + k] layer slot k's texture slot (the slot the land-texture word's group k weights,
///         <see cref="Fallout76LandTextureWord" />), [6] and [7] always <see cref="NoTexture" /> (the file's two unused
///         bytes). A texture slot is the index in the file's land-texture table (<see cref="LandTextureFormIds" />),
///         or <see cref="DefaultTextureSlot" /> for a base the quadrant does not declare. As the near terrain's weights
///         (<c>BtdTerrainInjector.BuildTextureLayers</c>, <c>CellLayerWeightTable</c>): a slot byte of 0xFF or a table
///         entry whose FormID is 0 has no texture; a base with no texture takes the engine-default landscape texture
///         (the table's sentinel FormID 0); a layer with no texture is skipped.
///     </para>
///     <para>
///         GPU form (design 3.1, R32_FLOAT, every value an exact integer): <see cref="QuadrantMapTexels" />, row-major
///         south to north, <see cref="QuadrantsX" /> x <see cref="QuadrantsY" />, each a set index; and
///         <see cref="TableTexels" />, set s's 8 entries at s x 8 (a texture 8 wide and <see cref="SetCount" /> high).
///         Pure: it holds no GPU object (the textures of the slots are
///         <see cref="TerrainClipmapTextureEntries{TEntry}" />).
///     </para>
/// </summary>
internal sealed class TerrainClipmapTextureSets
{
    /// <summary>Entries a set holds (the land-texture half of a quadrant's 16 bytes).</summary>
    public const int EntriesPerSet = 8;

    /// <summary>An entry with no texture (a layer that adds nothing; entries 6 and 7).</summary>
    public const int NoTexture = -1;

    /// <summary>The set index of a quadrant past the map.</summary>
    public const int NoSet = -1;

    /// <summary>Level-0 file samples a quadrant side (half a cell).</summary>
    public const int SamplesPerQuadrant = 64;

    private const int QuadrantShift = 6;
    private const int CellSetBytes = 64;
    private const int QuadrantBytes = 16;
    private const byte NoneByte = 0xFF;

    private readonly uint[] _formIds;
    private readonly int[] _map;
    private readonly int[] _table;

    private TerrainClipmapTextureSets(uint[] formIds, int quadrantsX, int quadrantsY, int[] map, int[] table)
    {
        _formIds = formIds;
        QuadrantsX = quadrantsX;
        QuadrantsY = quadrantsY;
        _map = map;
        _table = table;
    }

    /// <summary>The map's quadrants a side on X (2 x the file's cells: 402 for Appalachia).</summary>
    public int QuadrantsX { get; }

    /// <summary>The map's quadrants a side on Y.</summary>
    public int QuadrantsY { get; }

    /// <summary>Distinct sets in the table.</summary>
    public int SetCount => _table.Length / EntriesPerSet;

    /// <summary>The file's land-texture table: texture slot i is FormID [i] (43 entries for Appalachia).</summary>
    public IReadOnlyList<uint> LandTextureFormIds => _formIds;

    /// <summary>The texture slot of the engine-default landscape texture: one past the file's table.</summary>
    public int DefaultTextureSlot => _formIds.Length;

    /// <summary>Texture slots in all: the file's table and the default.</summary>
    public int TextureSlotCount => _formIds.Length + 1;

    /// <summary>
    ///     Builds the map and the table from a Fallout 76 terrain file. Reads only the header tables (one
    ///     <c>GetCellTextureSet</c> per cell that covers a quadrant of the map: (NCells + 1)^2 at most); decodes no
    ///     block.
    /// </summary>
    /// <exception cref="ArgumentNullException">A null file.</exception>
    /// <exception cref="NotSupportedException">A Starfield-style file: its terrain program is not read.</exception>
    public static TerrainClipmapTextureSets Build(BtdFile btd)
    {
        ArgumentNullException.ThrowIfNull(btd);
        if (btd.IsStarfield)
        {
            throw new NotSupportedException(
                "The clipmap texture sets are built for Fallout 76 only: the Starfield terrain program is not read.");
        }

        var formIds = new uint[btd.LandTextureCount];
        for (var i = 0; i < formIds.Length; i++)
        {
            formIds[i] = btd.GetLandTexture(i);
        }

        var quadrantsX = btd.NCellsX * 2;
        var quadrantsY = btd.NCellsY * 2;
        var map = new int[quadrantsX * quadrantsY];
        Array.Fill(map, NoSet);
        var table = new List<int>();
        var setIndex = new Dictionary<(int, int, int, int, int, int), int>();

        // Cell c's south-west quadrant is CellOriginSampleX(c) >> 6 = res/128 + 2c (res is a multiple of 128 for a
        // Fallout 76 file, BtdFile's refusal), so quadrant Q lies in cell floor((Q - res/128) / 2).
        var firstQuadrantX = btd.CellOriginSampleX(0) >> QuadrantShift;
        var firstQuadrantY = btd.CellOriginSampleY(0) >> QuadrantShift;
        var cellSet = new byte[CellSetBytes];
        var entries = new int[EntriesPerSet];
        for (var cellY = FloorHalf(-firstQuadrantY); cellY <= FloorHalf(quadrantsY - 1 - firstQuadrantY); cellY++)
        {
            for (var cellX = FloorHalf(-firstQuadrantX); cellX <= FloorHalf(quadrantsX - 1 - firstQuadrantX); cellX++)
            {
                // GetCellTextureSet leaves a quadrant's base byte untouched when no byte is valid: pre-fill "none",
                // as the injector does.
                Array.Fill(cellSet, NoneByte);
                btd.GetCellTextureSet(cellSet, cellX, cellY);
                for (var quadrant = 0; quadrant < 4; quadrant++)
                {
                    var qx = firstQuadrantX + (cellX * 2) + (quadrant & 1);
                    var qy = firstQuadrantY + (cellY * 2) + (quadrant >> 1);
                    if (qx < 0 || qy < 0 || qx >= quadrantsX || qy >= quadrantsY)
                    {
                        continue;
                    }

                    ToEntries(cellSet.AsSpan(quadrant * QuadrantBytes, EntriesPerSet), formIds, entries);
                    var key = (entries[0], entries[1], entries[2], entries[3], entries[4], entries[5]);
                    if (!setIndex.TryGetValue(key, out var index))
                    {
                        index = table.Count / EntriesPerSet;
                        setIndex.Add(key, index);
                        table.AddRange(entries);
                    }

                    map[(qy * quadrantsX) + qx] = index;
                }
            }
        }

        return new TerrainClipmapTextureSets(formIds, quadrantsX, quadrantsY, map, table.ToArray());
    }

    /// <summary>The quadrant index of a level-0 file sample on one axis: floor(sample / 64).</summary>
    public static long QuadrantOfSample(long sample)
    {
        return sample >> QuadrantShift;
    }

    /// <summary>
    ///     The quadrant index of a world coordinate on one axis, for a file of <paramref name="sampleResolution" />
    ///     samples on that axis: floor((x / 32 + res/2) / 64) (design 6.2). Appalachia (25,728): world 0 is quadrant
    ///     201.
    /// </summary>
    public static long QuadrantOfWorld(double world, int sampleResolution)
    {
        var sample = (world / TerrainClipmapLayout.UnitsPerSample) + (sampleResolution / 2);
        return (long)Math.Floor(sample / SamplesPerQuadrant);
    }

    /// <summary>
    ///     The set of map quadrant (<paramref name="quadrantX" />, <paramref name="quadrantY" />), or
    ///     <see cref="NoSet" /> past the map.
    /// </summary>
    public int SetAt(long quadrantX, long quadrantY)
    {
        if (quadrantX < 0 || quadrantY < 0 || quadrantX >= QuadrantsX || quadrantY >= QuadrantsY)
        {
            return NoSet;
        }

        return _map[(int)((quadrantY * QuadrantsX) + quadrantX)];
    }

    /// <summary>
    ///     The set under level-0 file sample (<paramref name="sampleX" />, <paramref name="sampleY" />), or
    ///     <see cref="NoSet" />.
    /// </summary>
    public int SetAtSample(long sampleX, long sampleY)
    {
        return SetAt(QuadrantOfSample(sampleX), QuadrantOfSample(sampleY));
    }

    /// <summary>The <see cref="EntriesPerSet" /> entries of set <paramref name="set" />.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A set outside 0..<see cref="SetCount" /> - 1.</exception>
    public ReadOnlySpan<int> Set(int set)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(set);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(set, SetCount);
        return _table.AsSpan(set * EntriesPerSet, EntriesPerSet);
    }

    /// <summary>
    ///     The FormID of a texture slot: the file's entry, or 0 (the engine-default sentinel) for the default slot.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A slot outside 0..<see cref="DefaultTextureSlot" />.</exception>
    public uint FormIdOfSlot(int slot)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(slot, DefaultTextureSlot);
        return slot == DefaultTextureSlot ? 0u : _formIds[slot];
    }

    /// <summary>The quadrant map as R32_FLOAT texels, row-major south to north (a new array each call).</summary>
    public float[] QuadrantMapTexels()
    {
        var texels = new float[_map.Length];
        for (var i = 0; i < texels.Length; i++)
        {
            texels[i] = _map[i];
        }

        return texels;
    }

    /// <summary>The set table as R32_FLOAT texels, set s's entries at s x 8 (a new array each call).</summary>
    public float[] TableTexels()
    {
        var texels = new float[_table.Length];
        for (var i = 0; i < texels.Length; i++)
        {
            texels[i] = _table[i];
        }

        return texels;
    }

    /// <summary>
    ///     A quadrant's 8 land-texture bytes (<c>GetCellTextureSet</c>: [0] the base, [1 + k] layer slot k, [6] and [7]
    ///     unused, each a table index or 0xFF) as texture-slot entries.
    /// </summary>
    private static void ToEntries(ReadOnlySpan<byte> bytes, uint[] formIds, Span<int> entries)
    {
        entries[0] = HasTexture(bytes[0], formIds) ? bytes[0] : formIds.Length;
        for (var entry = 1; entry < EntriesPerSet; entry++)
        {
            entries[entry] = entry <= Fallout76LandTextureWord.LayerCount && HasTexture(bytes[entry], formIds)
                ? bytes[entry]
                : NoTexture;
        }
    }

    private static bool HasTexture(byte index, uint[] formIds)
    {
        return index != NoneByte && index < formIds.Length && formIds[index] != 0;
    }

    private static int FloorHalf(int value)
    {
        return value >> 1;
    }
}

/// <summary>
///     The textures of a world's texture slots (<see cref="TerrainClipmapTextureSets" />), each resolved once at world
///     load (design r2 3.1: "the 43 land textures resolved through the near terrain's TerrainTextureResolver12 once"),
///     and the live-admission check over them (addendum A9: a land texture held by the texture cache is reported as
///     held, as the near terrain reports its cells'). Generic so it stays pure: the renderer instantiates it with
///     <c>GpuTextureCache12.Entry</c> and passes the resolver's members (<c>Resolve</c>, <c>ResolveLandscapeNormal</c>,
///     <c>EngineDefault</c>, <c>EngineDefaultNormal</c>, <c>IsLiveAdmissionHeld</c>); the tests pass strings.
///     <para>
///         Slot i &lt; the table's length takes the diffuse of FormID [i] (the default diffuse when that FormID is 0,
///         as <c>TerrainDrawBindings12.ResolveSlotTextureIndices</c> routes the sentinel), the last slot the default.
///         The normals likewise; for Fallout 76 the resolver returns null for both (landscape normal maps are Fallout 3
///         and New Vegas only, <c>TerrainTextureResolver12.LandscapeNormalMappingEnabled</c>; design 6.2).
///     </para>
/// </summary>
/// <typeparam name="TEntry">The texture entry type.</typeparam>
internal sealed class TerrainClipmapTextureEntries<TEntry>
    where TEntry : class
{
    private readonly TEntry[] _diffuse;
    private readonly TEntry?[] _normal;

    /// <summary>Resolves every slot once, in slot order.</summary>
    /// <exception cref="ArgumentNullException">A null table or delegate, or a null default diffuse.</exception>
    public TerrainClipmapTextureEntries(IReadOnlyList<uint> landTextureFormIds, Func<uint, TEntry> resolveDiffuse,
        Func<uint, TEntry?> resolveNormal, TEntry defaultDiffuse, TEntry? defaultNormal)
    {
        ArgumentNullException.ThrowIfNull(landTextureFormIds);
        ArgumentNullException.ThrowIfNull(resolveDiffuse);
        ArgumentNullException.ThrowIfNull(resolveNormal);
        ArgumentNullException.ThrowIfNull(defaultDiffuse);
        _diffuse = new TEntry[landTextureFormIds.Count + 1];
        _normal = new TEntry?[landTextureFormIds.Count + 1];
        for (var slot = 0; slot < landTextureFormIds.Count; slot++)
        {
            var formId = landTextureFormIds[slot];
            _diffuse[slot] = formId == 0 ? defaultDiffuse : resolveDiffuse(formId);
            _normal[slot] = formId == 0 ? defaultNormal : resolveNormal(formId);
        }

        _diffuse[^1] = defaultDiffuse;
        _normal[^1] = defaultNormal;
    }

    /// <summary>The diffuse entry of each texture slot (the last is the default).</summary>
    public IReadOnlyList<TEntry> Diffuse => _diffuse;

    /// <summary>The normal entry of each texture slot, null where there is none.</summary>
    public IReadOnlyList<TEntry?> Normal => _normal;

    /// <summary>
    ///     Whether any diffuse or normal entry is held by live admission (<paramref name="isHeld" /> per entry).
    /// </summary>
    /// <exception cref="ArgumentNullException">A null predicate.</exception>
    public bool AnyHeld(Func<TEntry?, bool> isHeld)
    {
        ArgumentNullException.ThrowIfNull(isHeld);
        foreach (var entry in _diffuse)
        {
            if (isHeld(entry))
            {
                return true;
            }
        }

        foreach (var entry in _normal)
        {
            if (entry is not null && isHeld(entry))
            {
                return true;
            }
        }

        return false;
    }
}
