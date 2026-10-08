using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The three 128x128 voxel planes (FLOR, MAP1, MAP2) as the game holds them in memory while a
///     city or a wilderness window is loaded: 0x4000 words each at a pitch of 128 words (one 32 KiB
///     block per plane; the MIF loader writes rows 0x100 bytes apart, 0000:EB6B).
///     <para>
///         Memory convention, which is what the generation vectors hash: every FLOR word carries the
///         EMS page frame segment added to it (DGROUP:9030; 0xE000 under DOSBox), and a city's cells
///         outside its skeleton's width x depth hold that segment in all three planes (0000:F321).
///         <see cref="ToLevelPlanes" /> converts to the file convention every other Arena consumer
///         reads: FLOR without the addend, cropped to width x depth.
///     </para>
/// </summary>
internal sealed class ArenaMemoryPlanes
{
    /// <summary>Words per plane row.</summary>
    public const int Pitch = 128;

    /// <summary>Words per plane.</summary>
    public const int CellCount = Pitch * Pitch;

    /// <summary>The EMS page frame segment DOSBox provides (DGROUP:9030), the default FLOR addend.</summary>
    public const ushort DefaultFrameSegment = 0xE000;

    /// <summary>Creates empty planes for a level of the given size.</summary>
    public ArenaMemoryPlanes(int width, int depth, ushort frameSegment)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(depth, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, Pitch);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(depth, Pitch);
        Width = width;
        Depth = depth;
        FrameSegment = frameSegment;
    }

    /// <summary>The level width (the skeleton's MHDR width; 128 for a wilderness window).</summary>
    public int Width { get; }

    /// <summary>The level depth.</summary>
    public int Depth { get; }

    /// <summary>The FLOR addend and out-of-level fill.</summary>
    public ushort FrameSegment { get; }

    /// <summary>FLOR words, memory convention.</summary>
    public ushort[] Floor { get; } = new ushort[CellCount];

    /// <summary>MAP1 words.</summary>
    public ushort[] Map1 { get; } = new ushort[CellCount];

    /// <summary>MAP2 words.</summary>
    public ushort[] Map2 { get; } = new ushort[CellCount];

    /// <summary>
    ///     Loads a city skeleton the way 0000:E87C does: the start level (MHDR +18, DGROUP:BB0A; a city
    ///     load leaves the override DGROUP:BB0B at 0xFF), each plane's width words per row copied at
    ///     a pitch of 128 with the FLOR words offset by the frame segment (0000:EB53..0000:EB6B, the
    ///     addend passed in AX from DGROUP:9030) and MAP1/MAP2 unchanged, then every cell outside
    ///     width x depth set to the frame segment in all three planes (0000:F321).
    /// </summary>
    /// <exception cref="InvalidDataException">The skeleton's start level lacks a plane.</exception>
    public static ArenaMemoryPlanes LoadSkeleton(ArenaMifFile skeleton, ushort frameSegment)
    {
        ArgumentNullException.ThrowIfNull(skeleton);
        if (skeleton.StartingLevelIndex >= skeleton.Levels.Count)
        {
            throw new InvalidDataException($"{skeleton.Name} starts on level {skeleton.StartingLevelIndex} but has {skeleton.Levels.Count}.");
        }

        var level = skeleton.Levels[skeleton.StartingLevelIndex];
        return FromLevel(skeleton.Name, skeleton.Width, skeleton.Depth, level.Floor, level.Map1, level.Map2, frameSegment);
    }

    /// <summary>
    ///     <see cref="LoadSkeleton" /> over a level's decoded planes (row-major, <c>width</c> words per
    ///     row): copied at a pitch of 128, FLOR offset by the frame segment, every cell outside
    ///     width x depth set to the frame segment in all three planes.
    /// </summary>
    /// <exception cref="InvalidDataException">A plane is missing or short.</exception>
    public static ArenaMemoryPlanes FromLevel(string name, int width, int depth, ushort[] floor, ushort[] map1,
        ushort[] map2, ushort frameSegment)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(floor);
        ArgumentNullException.ThrowIfNull(map1);
        ArgumentNullException.ThrowIfNull(map2);

        var planes = new ArenaMemoryPlanes(width, depth, frameSegment);
        Copy(floor, planes.Floor, frameSegment, "FLOR");
        Copy(map1, planes.Map1, 0, "MAP1");
        Copy(map2, planes.Map2, 0, "MAP2");
        return planes;

        void Copy(ushort[] source, ushort[] target, ushort addend, string tag)
        {
            if (source.Length < width * depth)
            {
                throw new InvalidDataException($"{name} has no full {tag} plane on its start level.");
            }

            for (var row = 0; row < Pitch; row++)
            {
                for (var column = 0; column < Pitch; column++)
                {
                    target[row * Pitch + column] = row < depth && column < width
                        ? (ushort)(source[row * width + column] + addend)
                        : frameSegment;
                }
            }
        }
    }

    /// <summary>
    ///     1194:05A9, run over the whole MAP1 plane right after the skeleton loads and before any block
    ///     is stitched.
    ///     <list type="bullet">
    ///         <item>
    ///             A type-8 voxel (<c>0x8xxx</c>) whose low byte is one of the five snow-removable flats
    ///             is cleared when the weather byte DGROUP:BB09 is 0x82 or 0x02 (1194:05C4..1194:05F5).
    ///             The five are ITEM[17..20] and ITEM[29] (DGROUP:C945..C948, C951) of the .INF loaded
    ///             LAST, which is not the city's own (it loads after), so they are a parameter.
    ///         </item>
    ///         <item>
    ///             A type-9 voxel with low byte 0x34 or 0x35 becomes <c>(v &amp; 0x3F) | 0xA500</c>,
    ///             oriented by its position (1194:0601..1194:065D): first row, <c>^ 1</c> and <c>| 0x80</c>;
    ///             last row, unchanged; column 0, <c>| 0x40</c>; elsewhere <c>^ 1</c> (unless its low six
    ///             bits are 0x33, which they never are here) and <c>| 0xC0</c>. The routine measures
    ///             rows with the SKELETON width as the pitch and the column as
    ///             <c>(SI - 2) % width</c> on the byte offset SI after the <c>lodsw</c>, although the
    ///             plane's pitch is 128 words; ported as written.
    ///         </item>
    ///     </list>
    /// </summary>
    /// <param name="infWeatherByte">DGROUP:BB09 (<see cref="ArenaWeather.InfWeatherByte" />).</param>
    /// <param name="snowRemovableFlats">ITEM[17..20], ITEM[29] of the previously loaded .INF (empty: nothing removed).</param>
    public void ApplySkeletonPostPass(byte infWeatherByte, ReadOnlySpan<byte> snowRemovableFlats)
    {
        var snow = infWeatherByte is 0x82 or 0x02;
        var firstRowEnd = Width * 2;
        var lastRowStart = (ushort)(Width * 2 * Depth - 2 * Width);
        for (var i = 0; i < CellCount; i++)
        {
            var voxel = Map1[i];
            if ((voxel & 0x8000) == 0)
            {
                continue;
            }

            var si = 2 * i + 2;
            var kind = voxel >> 12;
            var low = (byte)voxel;
            if (kind == 8)
            {
                if (snow && snowRemovableFlats.Contains(low))
                {
                    Map1[i] = 0;
                }
            }
            else if (kind == 9 && (low is 0x34 or 0x35))
            {
                var oriented = (ushort)((voxel & 0x3F) | 0xA500);
                if (si <= firstRowEnd)
                {
                    oriented = (ushort)((oriented ^ 1) | 0x80);
                }
                else if (si >= lastRowStart)
                {
                    // Last row: stored as built.
                }
                else if ((si - 2) % Width == 0)
                {
                    oriented |= 0x40;
                }
                else
                {
                    if ((oriented & 0x3F) != 0x33)
                    {
                        oriented ^= 1;
                    }

                    oriented |= 0xC0;
                }

                Map1[i] = oriented;
            }
        }
    }

    /// <summary>
    ///     Copies one 20x20 block into the planes at plane (row, column) (1194:04DD FLOR, 1194:0542 MAP1,
    ///     1194:051A MAP2). The game reads the block's first 400 decoded words in order, 20 per row,
    ///     whatever the block's own MHDR size (two retail blocks are 20x21). FLOR words 0x0C00 and
    ///     0x0E00 become 0x0D00 and take the frame addend (1194:04F8..1194:0505); MAP1 and MAP2 are
    ///     copied unchanged (the MAP1 remap at 1194:055F..1194:0587 is dead code behind a
    ///     <c>jmp 0x589</c>). A plane the block does not carry is left as it is.
    /// </summary>
    public void StitchBlock(ArenaMifLevel block, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(block);
        StitchBlock(block.Floor, block.Map1, block.Map2, row, column);
    }

    /// <summary>
    ///     <see cref="StitchBlock(ArenaMifLevel, int, int)" /> over a block's decoded planes (each read
    ///     as its first 400 words; an empty plane is skipped).
    /// </summary>
    public void StitchBlock(ushort[] floor, ushort[] map1, ushort[] map2, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(floor);
        ArgumentNullException.ThrowIfNull(map1);
        ArgumentNullException.ThrowIfNull(map2);
        if (row < 0 || column < 0 || row + ArenaCityPlanner.BlockSize > Pitch || column + ArenaCityPlanner.BlockSize > Pitch)
        {
            throw new InvalidDataException($"A block at ({column}, {row}) would be written past the 128x128 planes.");
        }

        const int words = ArenaCityPlanner.BlockSize * ArenaCityPlanner.BlockSize;
        Copy(floor, Floor, true);
        Copy(map1, Map1, false);
        Copy(map2, Map2, false);

        void Copy(ushort[] source, ushort[] target, bool isFloor)
        {
            if (source.Length == 0)
            {
                return;
            }

            if (source.Length < words)
            {
                throw new InvalidDataException($"A block plane holds {source.Length} words; the game copies {words}.");
            }

            for (var r = 0; r < ArenaCityPlanner.BlockSize; r++)
            {
                for (var c = 0; c < ArenaCityPlanner.BlockSize; c++)
                {
                    var value = source[r * ArenaCityPlanner.BlockSize + c];
                    if (isFloor)
                    {
                        if (value is 0x0C00 or 0x0E00)
                        {
                            value = 0x0D00;
                        }

                        value = (ushort)(value + FrameSegment);
                    }

                    target[(row + r) * Pitch + column + c] = value;
                }
            }
        }
    }

    /// <summary>
    ///     The adapter every Arena consumer reads (<see cref="ArenaSceneAssembler" />, the 2D level
    ///     source, the map renderer): the planes in FILE convention, FLOR without the frame addend,
    ///     cropped to width x depth so they index exactly like a parsed .MIF level
    ///     (<c>x + z * width</c>).
    /// </summary>
    public ArenaLevelPlanes ToLevelPlanes()
    {
        var floor = new ushort[Width * Depth];
        var map1 = new ushort[Width * Depth];
        var map2 = new ushort[Width * Depth];
        for (var row = 0; row < Depth; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                var from = row * Pitch + column;
                var to = row * Width + column;
                floor[to] = (ushort)(Floor[from] - FrameSegment);
                map1[to] = Map1[from];
                map2[to] = Map2[from];
            }
        }

        return new ArenaLevelPlanes(Width, Depth, floor, map1, map2);
    }

    /// <summary>A plane as little-endian bytes (what the generation vectors hash).</summary>
    public static byte[] ToBytes(ushort[] plane)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var bytes = new byte[plane.Length * 2];
        for (var i = 0; i < plane.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(i * 2), plane[i]);
        }

        return bytes;
    }
}
