namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     Arena's random dungeon generator, read off ACD.EXE v1.07 and verified (2026-10-12, an investigator and an
///     independent verifier, the verifier binding where they differ; TestOutput/arena-random-dungeon-re-20261012 and its
///     -verify sibling). Both read the routines, both emulated the game's own code against a reference, byte for byte on
///     every level, both full planes, TARG, TRIG, the stairs, the base seed and the start (112 named dungeons, the same
///     forced to four levels, wilderness windows and real doors), and found the routines identical in A.EXE v1.06 and the
///     v1.04 floppy A.EXE.
///     <list type="number">
///         <item>
///             Seed: a named dungeon's comes from its CITYDATA position (1194:3B0C, <see cref="ArenaDungeonSeed.Seed" />),
///             a wilderness door's from the city record and the window (0000:0DF2, <see cref="ArenaWildernessDungeonSeed" />).
///         </item>
///         <item>
///             <see cref="Layout" />: <c>N = 1 + Next() % 2</c> (2294:0ED4 through 0000:6EEA, always drawn; four for the
///             active main-quest target), the base seed is the state after that draw (0000:28D4), then the stair list
///             (0000:28F4..0000:2918 calling 0000:2939: row drawn first, each position redrawn until it differs from the
///             previous one).
///         </item>
///         <item>
///             <see cref="Picks" />: level L reseeds its own generator with <c>base + L</c> (0000:29BC..0000:29D1, the
///             global state saved and restored around it), draws the tileset <c>(Next() &amp; 3) * 8</c> and, per chunk
///             slot in row-major order, <c>k = (Next() &amp; 7) + tileset</c>.
///         </item>
///         <item>
///             <see cref="BuildLevel" />: MAP1 starts at 0x0101 (0000:29B6); each chunk's MAP1 and FLOR are copied
///             verbatim, its TARGs offset by the chunk unless the level would pass 64, its TRIGs and LOCKs not offset
///             (0000:2A73); the up stair 0x1D1D and, except on the last level, the down stair 0x1C1C (0000:2A1E); the ring
///             of the level 0x7800 (0000:2CC6); no MAP2; on the last level of a quest target the chest (2294:0F11).
///         </item>
///     </list>
///     The stair voxels are the table at DGROUP:6564 (<see cref="StairVoxel" />), RD1.INF textures every level
///     (<see cref="InfName" />) and the chunks are RANDOM1.MIF as the game opens it, the loose file, else the GLOBAL.BSA
///     entry (<see cref="ArenaRandomDungeonChunks" />).
/// </summary>
internal static class ArenaRandomDungeonGenerator
{
    /// <summary>
    ///     The .INF of every level of every random dungeon: DGROUP:4718, stored as [CB84] at 0000:296D and 0000:0A44.
    ///     RD2.INF is named by no code in any of the three builds.
    /// </summary>
    public const string InfName = "RD1.INF";

    /// <summary>Chunks across, for both kinds.</summary>
    public const int WidthChunks = 2;

    /// <summary>The level count of the active main-quest target (2294:0EF5 and 2294:0F0D, <c>mov cx, 4</c>).</summary>
    public const int QuestLevelCount = 4;

    /// <summary>A.EXE position units per voxel (the start point's x = column * 128 + 64, 0000:2985..0000:298A).</summary>
    public const int UnitsPerVoxel = 128;

    /// <summary>What MAP1 holds before any chunk is copied (0000:29B3..0000:29B9 <c>rep stosw</c> of 0x0101).</summary>
    public const ushort FillWord = 0x0101;

    /// <summary>
    ///     The up stair (0000:2A1E <c>mov ax, 0x1c1d</c>, AL written twice): texture 28, <c>*LEVELUP stairup.img</c> in
    ///     RD1.INF's index space (@FLOORS takes the first 12 slots, four .SET files of three).
    /// </summary>
    public const ushort UpStairWord = 0x1D1D;

    /// <summary>The down stair (AH of the same word): texture 27, <c>*LEVELDOWN stairdwn.img</c>.</summary>
    public const ushort DownStairWord = 0x1C1C;

    /// <summary>The ring around the level (0000:2CCC <c>mov ax, 0x7800</c>): a raised-platform word, height 0, thickness 15.</summary>
    public const ushort BorderWord = 0x7800;

    /// <summary>The most TARG entries a level takes (0000:2AFD <c>cmp ah, 0x40; ja</c>): a chunk that would pass it adds none.</summary>
    public const int TargetCap = 64;

    /// <summary>The flat word bit the quest chest sets (2294:0F22 <c>mov ah, 0x80</c>).</summary>
    public const ushort FlatWordBit = 0x8000;

    /// <summary>
    ///     The rule statement a generated document carries: every rule with its address, and its provenance.
    /// </summary>
    public const string RuleStatement =
        "ReverseEngineered from ACD.EXE v1.07 (identical in A.EXE v1.06 and the v1.04 floppy A.EXE; investigator and " +
        "verifier, TestOutput/arena-random-dungeon-re-20261012 and -verify, the verifier binding): seed 1194:3B0C for a " +
        "named dungeon (NOT(ROL32(x | y << 16 with the province added to the low byte without carry, 5))) or 0000:0DF2 " +
        "for a wilderness door (the city record's +0x34 dword + (((wy << 6) + wx) & 0xFFFF), window 217B:0434 = (cx - " +
        "(lx < 32), cy - (ly < 32))); generator 0000:6E10 (state *= 0x006D002D, Next = state >> 16); level count " +
        "2294:0ED4 (1 + Next % 2, four for the active main-quest target); 2 x 1 chunks named, 2 x 2 wilderness " +
        "(0000:0E19, 0000:28BC); base seed = the state after the count draw (0000:28D4); stairs 0000:2939 (row drawn " +
        "first, each redrawn until it differs; [p0, p1, p1, ..., pN]; voxels from DGROUP:6564, column 10 + 32c, row 10 + " +
        "32r); level L 0000:299F (state = base + L; MAP1 0x0101; tileset (Next & 3) * 8; chunks row-major, k = (Next & " +
        "7) + tileset, RANDOM1.MIF level k, the file 0000:6B26 opens: the loose one, else GLOBAL.BSA's (0000:692E) only " +
        "when the loose open fails); chunk reader 0000:2A73 (MAP1 and FLOR verbatim, TARG + the chunk offset unless the " +
        "level would pass 64, TRIG and LOCK not offset); up stair " +
        "0x1D1D, down stair 0x1C1C except on the last level (0000:2A1E); ring 0x7800 (0000:2CC6); no MAP2; RD1.INF on " +
        "every level (DGROUP:4718, 0000:296D); player start 0000:2978 (the voxel south of the up stair); quest chest " +
        "2294:0E90/0F11 (0x8000 | ITEM[7] of RD1.INF on the last TARG of the last level, that TARG consumed)";

    /// <summary>What a generated document does not draw: the monsters, which the game spawns at run time.</summary>
    public const string SpawnerStatement =
        "the runtime monster spawner is not synthesized and nothing of it is drawn: RANDOM1.MIF places no creature, and " +
        "1194:86F2 (read, not emulated) runs once a game minute when no creature is alive, no NPC is active and the " +
        "player is not on a platform, counts down 10 to 29 minutes, rolls d100 against the region's chance (8 percent " +
        "in dungeons) and places a group from the table at 3276:4C65 (by region, player level and a random draw) on " +
        "random voxels near the player (0000:1B19); it is game state, not part of the level";

    /// <summary>The level's lead on a quest target: what the option changes and why it is off by default.</summary>
    public const string QuestStatement =
        "generated as no main-quest target, the default: BMT has no save context, and only a save game knows the two " +
        "targets ([FE2]..[FE5]); as the active target the game extends the same dungeon to four levels (2294:0ED4) and " +
        "writes the chest 0x8000 | ITEM[7] of RD1.INF on the last TARG of the last level (2294:0E90 -> 2294:0F11)";

    /// <summary>
    ///     The stair table at DGROUP:6564 (0000:2A24 and 0000:297D <c>mov ax, [bx + 0x6564]</c> with BX the position byte):
    ///     words <c>row * 256 + column * 2</c> for rows and columns 10, 42, 74 and 106. Its sixteenth word is 0x69D4
    ///     (row 105) where the pattern gives 0x6AD4, a data slip no 2 x 2 grid reaches; the table is kept as stored.
    /// </summary>
    private static readonly ushort[] StairTable =
    [
        0x0A14, 0x0A54, 0x0A94, 0x0AD4, 0x2A14, 0x2A54, 0x2A94, 0x2AD4,
        0x4A14, 0x4A54, 0x4A94, 0x4AD4, 0x6A14, 0x6A54, 0x6A94, 0x69D4
    ];

    /// <summary>Chunks down: one for a named dungeon, two for a wilderness one (0000:0E19 BX, then 0000:28BC <c>inc bx</c>).</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The depth in chunks.</returns>
    public static int DepthChunksOf(ArenaRandomDungeonKind kind)
    {
        return kind == ArenaRandomDungeonKind.Wilderness ? 2 : 1;
    }

    /// <summary>
    ///     The voxel of a stair position byte <c>(row &lt;&lt; 3) + (column &lt;&lt; 1)</c>: the table word at DGROUP:6564 plus
    ///     the byte, which is <c>row * 256 + column * 2</c> of a memory plane, so (column, row) = ((word &amp; 0xFF) / 2,
    ///     word &gt;&gt; 8): column 10 + 32c and row 10 + 32r for every position a dungeon can draw.
    /// </summary>
    /// <param name="position">The position byte (even, below 32).</param>
    /// <returns>The voxel (column, row).</returns>
    public static (int Column, int Row) StairVoxel(byte position)
    {
        if ((position & 1) != 0 || position >> 1 >= StairTable.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "A stair position byte is even and below 32.");
        }

        var word = StairTable[position >> 1];
        return ((word & 0xFF) >> 1, word >> 8);
    }

    /// <summary>
    ///     The level count, base seed and stair list a seed gives (see the type remarks), with no chunk read.
    /// </summary>
    /// <param name="seed">The dungeon seed.</param>
    /// <param name="kind">Named or wilderness.</param>
    /// <param name="questTarget">Whether the dungeon is the active main-quest target (four levels).</param>
    /// <returns>The layout.</returns>
    public static ArenaRandomDungeonLayout Layout(uint seed, ArenaRandomDungeonKind kind, bool questTarget = false)
    {
        var random = new ArenaRandom(seed);

        // 2294:0ED4: AX = 1, BX = 3 through 0000:6EEA, so 1 + Next() % 2; drawn even for a quest target, whose CX the
        // routine then overwrites with 4.
        int count = random.NextInRange(1, 3);
        if (questTarget)
        {
            count = QuestLevelCount;
        }

        var baseSeed = random.State;
        var depth = DepthChunksOf(kind);
        var stairs = new byte[2 * count];
        var at = 0;
        stairs[at++] = Position(random, depth);
        for (var remaining = count; remaining >= 1; remaining--)
        {
            byte position;
            do
            {
                position = Position(random, depth);
            } while (position == stairs[at - 1]);

            stairs[at++] = position;
            if (remaining != 1)
            {
                stairs[at++] = position;
            }
        }

        return new ArenaRandomDungeonLayout(seed, kind, count, baseSeed, stairs);
    }

    /// <summary>The tileset and chunks of one level (see <see cref="ArenaRandomDungeonPicks" />), with no chunk read.</summary>
    /// <param name="layout">The dungeon's layout.</param>
    /// <param name="level">The level.</param>
    /// <returns>The picks.</returns>
    public static ArenaRandomDungeonPicks Picks(ArenaRandomDungeonLayout layout, int level)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, layout.LevelCount);

        // 0000:29C1..0000:29D1: [91F6] = [05FC] + the level, a 32-bit add.
        var random = new ArenaRandom(unchecked(layout.BaseSeed + (uint)level));
        var tileset = (random.Next() & 3) * 8;
        var chunks = new int[layout.WidthChunks * layout.DepthChunks];
        for (var slot = 0; slot < chunks.Length; slot++)
        {
            chunks[slot] = (random.Next() & 7) + tileset;
        }

        return new ArenaRandomDungeonPicks(tileset, chunks);
    }

    /// <summary>
    ///     Assembles one level from its picks (see the type remarks): the chunks' planes and lists, the stairs, the ring and,
    ///     on the last level of a quest target, the chest.
    /// </summary>
    /// <param name="layout">The dungeon's layout.</param>
    /// <param name="level">The level.</param>
    /// <param name="picks">The level's tileset and chunks (<see cref="Picks" />, or any for a test).</param>
    /// <param name="chunks">RANDOM1.MIF's chunks.</param>
    /// <param name="quest">The quest-target option, or null for no quest's target.</param>
    /// <returns>The level.</returns>
    /// <exception cref="InvalidDataException">A pick names a chunk the file lacks, or the quest chest has no TARG to take.</exception>
    public static ArenaRandomDungeonLevel BuildLevel(ArenaRandomDungeonLayout layout, int level, ArenaRandomDungeonPicks picks,
        ArenaRandomDungeonChunks chunks, ArenaRandomDungeonQuestTarget? quest)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(picks);
        ArgumentNullException.ThrowIfNull(chunks);
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, layout.LevelCount);
        if (picks.Chunks.Count != layout.WidthChunks * layout.DepthChunks)
        {
            throw new ArgumentException("The picks name one chunk per chunk slot of the layout.", nameof(picks));
        }

        const int size = ArenaRandomDungeonChunks.ChunkSize;
        var width = layout.Width;
        var depth = layout.Depth;
        var floor = new ushort[width * depth];
        var map1 = new ushort[width * depth];
        Array.Fill(map1, FillWord);
        var targets = new List<ArenaMifTarget>();
        var triggers = new List<ArenaMifTrigger>();
        var locks = new List<ArenaMifLock>();
        for (var slot = 0; slot < picks.Chunks.Count; slot++)
        {
            var slotRow = slot / layout.WidthChunks;
            var slotColumn = slot % layout.WidthChunks;
            var chunk = chunks.Chunk(picks.Chunks[slot]);
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var to = (slotRow * size + y) * width + slotColumn * size + x;
                    map1[to] = chunk.Map1[y * size + x];
                    floor[to] = chunk.Floor[y * size + x];
                }
            }

            // 0000:2AF5..0000:2B00: the chunk's count added to the level's as bytes; past 64 the chunk adds none, and a
            // later, smaller chunk may still fit. 0000:2B1E..0000:2B25 add (32 row) << 8 | 32 column to each WORD.
            if ((byte)(targets.Count + chunk.Targets.Count) <= TargetCap)
            {
                var offset = ((slotRow * size) << 8) | (slotColumn * size);
                foreach (var target in chunk.Targets)
                {
                    var word = (ushort)((target.X | (target.Y << 8)) + offset);
                    targets.Add(new ArenaMifTarget(word & 0xFF, word >> 8));
                }
            }

            triggers.AddRange(chunk.Triggers);
            locks.AddRange(chunk.Locks);
        }

        var up = layout.UpStair(level);
        map1[up.Column + up.Row * width] = UpStairWord;
        var down = layout.DownStair(level);
        if (down is { } stair)
        {
            map1[stair.Column + stair.Row * width] = DownStairWord;
        }

        for (var column = 0; column < width; column++)
        {
            map1[column] = BorderWord;
            map1[column + (depth - 1) * width] = BorderWord;
        }

        for (var row = 0; row < depth; row++)
        {
            map1[row * width] = BorderWord;
            map1[width - 1 + row * width] = BorderWord;
        }

        ArenaRandomDungeonQuestChest? chest = null;
        if (quest is not null && level == layout.LevelCount - 1)
        {
            chest = PlaceChest(map1, width, depth, targets, quest.ChestFlat);
        }

        var planes = new ArenaLevelPlanes(width, depth, floor, map1, []);
        return new ArenaRandomDungeonLevel(level, picks, planes, targets, triggers, locks, up, down, chest);
    }

    /// <summary>Generates a whole dungeon (see the type remarks).</summary>
    /// <param name="seed">The dungeon seed.</param>
    /// <param name="kind">Named or wilderness.</param>
    /// <param name="chunks">RANDOM1.MIF's chunks (<see cref="ArenaRandomDungeonChunks.TryRead" />: the loose file, else GLOBAL.BSA's).</param>
    /// <param name="quest">The quest-target option; null, the default, generates no quest's target.</param>
    /// <returns>The dungeon.</returns>
    /// <exception cref="InvalidDataException">A pick names a chunk the file lacks, or the quest chest has no TARG to take.</exception>
    public static ArenaRandomDungeon Generate(uint seed, ArenaRandomDungeonKind kind, ArenaRandomDungeonChunks chunks,
        ArenaRandomDungeonQuestTarget? quest = null)
    {
        ArgumentNullException.ThrowIfNull(chunks);
        var layout = Layout(seed, kind, quest is not null);
        var levels = new ArenaRandomDungeonLevel[layout.LevelCount];
        for (var level = 0; level < levels.Length; level++)
        {
            levels[level] = BuildLevel(layout, level, Picks(layout, level), chunks, quest);
        }

        return new ArenaRandomDungeon(layout, levels, quest is not null, chunks);
    }

    /// <summary>
    ///     0000:2939: <c>(Next() % depth) &lt;&lt; 3</c>, the row drawn first, plus <c>(Next() % width) &lt;&lt; 1</c>, each a
    ///     16-bit <c>div</c>.
    /// </summary>
    private static byte Position(ArenaRandom random, int depthChunks)
    {
        var row = random.Next() % depthChunks;
        var column = random.Next() % WidthChunks;
        return (byte)((row << 3) + (column << 1));
    }

    /// <summary>
    ///     2294:0F11: the last TARG comes off the list and its voxel (the word's low byte the column, shifted into a byte
    ///     offset by <c>shl bl, 1</c>; its high byte the row) takes the chest word.
    /// </summary>
    private static ArenaRandomDungeonQuestChest PlaceChest(ushort[] map1, int width, int depth, List<ArenaMifTarget> targets,
        byte chestFlat)
    {
        if (targets.Count == 0)
        {
            throw new InvalidDataException(
                "The quest chest takes the last TARG of the last level, which has none; the game would read before its list.");
        }

        var target = targets[^1];
        targets.RemoveAt(targets.Count - 1);
        var column = ((target.X << 1) & 0xFF) >> 1;
        var row = target.Y;
        if (column >= width || row >= depth)
        {
            throw new InvalidDataException("The quest chest's TARG lies outside the level; the game would write past its area.");
        }

        var index = column + row * width;
        var replaced = map1[index];
        var word = (ushort)(FlatWordBit | chestFlat);
        map1[index] = word;
        return new ArenaRandomDungeonQuestChest(column, row, word, replaced);
    }
}
