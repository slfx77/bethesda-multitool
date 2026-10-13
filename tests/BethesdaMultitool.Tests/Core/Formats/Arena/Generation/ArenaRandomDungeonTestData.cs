using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     A synthetic RANDOM1.MIF (real LZHUF planes through <see cref="ArenaSceneTestData.Map" />) whose every word says where
///     it came from: chunk k's MAP1 at (x, y) is <c>(k &lt;&lt; 10) | (y &lt;&lt; 5) | x</c> and its FLOR the same with bit 15 set.
///     <list type="bullet">
///         <item>
///             Chunk 0: 30 TARG entries, (i, 31 - i) for i = 0..28 and then (0xF0, 5), an entry whose 16-bit add of a
///             chunk's column offset carries into its row byte (0x05F0 + 0x0020 = 0x0610).
///         </item>
///         <item>Chunk 1: TARG (1, 2), (3, 4), (5, 6), (7, 8); TRIG (9, 10, no text, sound 18); LOCK (11, 12, level 3).</item>
///         <item>Every other chunk k: one TARG, (k, 1).</item>
///     </list>
/// </summary>
internal static class ArenaRandomDungeonTestData
{
    /// <summary>Chunk 0's TARG count.</summary>
    public const int FirstChunkTargets = 30;

    /// <summary>Chunk 1's TARG entries, in order.</summary>
    public static IReadOnlyList<(byte X, byte Y)> SecondChunkTargets { get; } = [(1, 2), (3, 4), (5, 6), (7, 8)];

    /// <summary>The MAP1 word chunk k holds at (x, y).</summary>
    public static ushort Map1Word(int chunk, int x, int y)
    {
        return (ushort)((chunk << 10) | (y << 5) | x);
    }

    /// <summary>The FLOR word chunk k holds at (x, y).</summary>
    public static ushort FloorWord(int chunk, int x, int y)
    {
        return (ushort)(0x8000 | Map1Word(chunk, x, y));
    }

    /// <summary>
    ///     The file, with <paramref name="chunks" /> levels of 32 x 32; <paramref name="map1Xor" /> flips bits of every MAP1
    ///     word, so a second revision of the file can be told from the first.
    /// </summary>
    public static byte[] Random1(int chunks, ushort map1Xor = 0)
    {
        const int size = ArenaRandomDungeonChunks.ChunkSize;
        var map = new ArenaSceneTestData.Map(size, size);
        for (var k = 0; k < chunks; k++)
        {
            var level = map.AddLevel("rd1.inf");
            level.Name = "brush";
            level.Map1 = new ushort[size * size];
            level.Floor = new ushort[size * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    level.Map1[y * size + x] = (ushort)(Map1Word(k, x, y) ^ map1Xor);
                    level.Floor[y * size + x] = FloorWord(k, x, y);
                }
            }

            if (k == 0)
            {
                for (var i = 0; i < FirstChunkTargets - 1; i++)
                {
                    level.Targets.Add(((byte)i, (byte)(31 - i)));
                }

                level.Targets.Add((0xF0, 5));
            }
            else if (k == 1)
            {
                level.Targets.AddRange(SecondChunkTargets);
                level.Triggers.Add((9, 10, -1, 18));
                level.Locks.Add((11, 12, 3));
            }
            else
            {
                level.Targets.Add(((byte)k, 1));
            }
        }

        return map.Build();
    }

    /// <summary>The parsed chunks of <see cref="Random1" />.</summary>
    public static ArenaRandomDungeonChunks Chunks(int chunks)
    {
        return ArenaRandomDungeonChunks.Parse(Random1(chunks), ArenaRandomDungeonChunks.FileName);
    }
}
