using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The per-channel color tables as GAME.EXE reads them (H-3, W-5 in docs/formats/battlespire-game-exe-sky-water-20261027.md):
///     12,288 bytes, red at +0, green at +0x1000, blue at +0x2000, the dword at channel base + 128 level + 4 input, its low
///     16 bits already in the channel's x555 field, a color's three outputs ORed.
/// </summary>
public sealed class BattlespireColorTablesTests
{
    /// <summary>
    ///     ⚑ Entry reads the dword at channel x 0x1000 + level x 128 + input x 4 and keeps its low half: a table whose dword
    ///     encodes (channel, level, input) in the low half and 0xABCD in the high half reads back exactly the code. ⛔ Near
    ///     misses: a level stride of 32 bytes (level 1 input 0 would read level 0 input 8), green and red blocks swapped, the
    ///     high half kept.
    /// </summary>
    [Fact]
    public void Entry_ReadsTheDwordAtChannelLevelAndInput()
    {
        var table = BattlespireColorTables.TryRead(Coded());

        Assert.NotNull(table);
        Assert.Equal(Code(0, 0, 0), table.Entry(0, 0, 0));
        Assert.Equal(Code(0, 1, 0), table.Entry(0, 1, 0));
        Assert.NotEqual(Code(0, 0, 8), table.Entry(0, 1, 0));
        Assert.Equal(Code(1, 7, 19), table.Entry(BattlespireColorTables.Green, 7, 19));
        Assert.NotEqual(Code(0, 7, 19), table.Entry(BattlespireColorTables.Green, 7, 19));
        Assert.Equal(Code(2, 31, 31), table.Entry(BattlespireColorTables.Blue, 31, 31));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Entry(3, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Entry(0, 32, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Entry(0, 0, 32));
    }

    /// <summary>
    ///     ⚑ Lookup ORs red's entry for bits 10 to 14, green's for 5 to 9 and blue's for 0 to 4, raw: a table holding the
    ///     identity at levels 30 and 31 (each input shifted into its field, as retail stores them) gives every color back
    ///     there, and a level that keeps green and clears red and blue gives green alone. ⛔ Near miss: unshifted values,
    ///     which would OR three 5-bit inputs into bits 0 to 4.
    /// </summary>
    [Fact]
    public void Lookup_OrsTheThreeChannels()
    {
        var bytes = new byte[BattlespireColorTables.Length];
        for (var level = 0; level < 32; level++)
        {
            for (var input = 0; input < 32; input++)
            {
                var identity = level >= 30;
                Write(bytes, 0, level, input, identity ? (uint)input << 10 : 0);
                Write(bytes, 1, level, input, (uint)input << 5);
                Write(bytes, 2, level, input, identity ? (uint)input : 0);
            }
        }

        var table = BattlespireColorTables.TryRead(bytes);

        Assert.NotNull(table);
        foreach (var color in new ushort[] { 0x0000, 0x0421, 0x3DEF, 0x109A, 0x7FFF })
        {
            Assert.Equal(color, table.Lookup(30, color));
            Assert.Equal(color, table.Lookup(31, color));
            Assert.Equal((ushort)(color & 0x03E0), table.Lookup(12, color));
        }

        Assert.Equal((ushort)0x0421, table.Lookup(31, 0x8421));
        Assert.NotEqual((ushort)(1 | 1 | 1), table.Lookup(31, 0x0421));
        Assert.Throws<ArgumentOutOfRangeException>(() => table.Lookup(32, 0));
    }

    /// <summary>⚑ Only 12,288 bytes are a table: 12,287 and 12,289 are refused. The SHA-256 is of the bytes.</summary>
    [Fact]
    public void TryRead_RefusesAnyOtherLength()
    {
        Assert.Null(BattlespireColorTables.TryRead(new byte[12_287]));
        Assert.Null(BattlespireColorTables.TryRead(new byte[12_289]));
        var table = BattlespireColorTables.TryRead(new byte[12_288]);
        Assert.NotNull(table);
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(new byte[12_288])),
            table.Sha256);
    }

    /// <summary>The coded table: the dword of (channel, level, input) is 0xABCD in the high half and its code in the low.</summary>
    private static byte[] Coded()
    {
        var bytes = new byte[BattlespireColorTables.Length];
        for (var channel = 0; channel < 3; channel++)
        {
            for (var level = 0; level < 32; level++)
            {
                for (var input = 0; input < 32; input++)
                {
                    Write(bytes, channel, level, input, 0xABCD_0000u | Code(channel, level, input));
                }
            }
        }

        return bytes;
    }

    /// <summary>A distinct 16-bit code for (channel, level, input).</summary>
    private static ushort Code(int channel, int level, int input)
    {
        return (ushort)((channel << 12) | (level << 5) | input);
    }

    private static void Write(byte[] bytes, int channel, int level, int input, uint value)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(channel * 0x1000 + level * 128 + input * 4), value);
    }
}
