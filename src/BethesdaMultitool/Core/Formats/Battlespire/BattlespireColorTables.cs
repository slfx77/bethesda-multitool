using System.Buffers.Binary;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     A Battlespire per-channel color table, a <c>HAZE.nnn</c> haze table or the <c>WATER.001</c> tint table, read the way
///     GAME.EXE reads it (docs/formats/battlespire-game-exe-sky-water-20261027.md sections 2 and 3, W-5 and H-3): exactly
///     <see cref="Length" /> bytes, three channel blocks <see cref="ChannelStride" /> bytes apart (red at +0, green at
///     +0x1000, blue at +0x2000), each <see cref="Levels" /> levels of <see cref="Inputs" /> little-endian dwords. The dword
///     at channel base + 128 level + 4 input is that channel's output for a 5-bit input, already shifted into its x555 field
///     (red &lt;&lt; 10, green &lt;&lt; 5, blue as is), and a color's three outputs are ORed (<see cref="Lookup" />).
/// </summary>
/// <remarks>
///     <para>
///         GAME.EXE's set-up <c>sub_6b5a0</c> copies the three blocks and replicates each entry d into d &lt;&lt; 16 | d, so
///         one lookup serves a pixel pair; one pixel needs only the low 16 bits, which this type keeps. The high half of every
///         retail dword is 0 [Measured, the design's receipt d01]; a nonzero one is dropped here (what the replication does
///         with it is not traced). The outputs are ORed raw, without masking, as GAME.EXE ORs them, so a stray bit behaves
///         as in the game.
///     </para>
///     <para>
///         Retail [Measured]: HAZE.444, HAZE.555 and HAZE.666 hold the identity at levels 30 and 31 and fade toward their
///         level 0, which equals the line's frame clear (HAZE.555) or lies within 2 five-bit steps of it (HAZE.444);
///         WATER.001 holds no identity level: red and green become 0 or 1 at every level, blue runs from 5 + 0.3 b at level 0
///         to the identity at level 11, levels 12 to 27 are 0 and levels 28 to 31 carry stray green bits. SHA-256: HAZE.444
///         0d681646...3a70, HAZE.555 81e1c080...986b, HAZE.666 aad4e6ef...8b65, WATER.001 8077b253...8e36 (equal in the
///         Steam and CD builds).
///     </para>
/// </remarks>
internal sealed class BattlespireColorTables
{
    /// <summary>The table's length in bytes: three channels of 32 levels of 32 dwords.</summary>
    public const int Length = 12_288;

    /// <summary>The channels: red, green and blue, in that order.</summary>
    public const int Channels = 3;

    /// <summary>The levels per channel.</summary>
    public const int Levels = 32;

    /// <summary>The 5-bit inputs per level.</summary>
    public const int Inputs = 32;

    /// <summary>The distance between two channel blocks in bytes.</summary>
    public const int ChannelStride = 0x1000;

    /// <summary>The distance between two levels of one channel in bytes.</summary>
    public const int LevelStride = 128;

    /// <summary>The channel index of red.</summary>
    public const int Red = 0;

    /// <summary>The channel index of green.</summary>
    public const int Green = 1;

    /// <summary>The channel index of blue.</summary>
    public const int Blue = 2;

    private const int EntryBytes = 4;
    private const int ChannelBits = 0x1F;

    private readonly byte[] _bytes;
    private readonly ushort[] _entries;

    private BattlespireColorTables(ushort[] entries, byte[] bytes, string sha256)
    {
        _entries = entries;
        _bytes = bytes;
        Sha256 = sha256;
    }

    /// <summary>
    ///     The table's bytes exactly as read, high halves included: what a Shared palette light <c>ChannelTables</c> table
    ///     carries (its layout is this file's: channel blocks 0x1000 apart, 128 bytes a level, one dword an input), so the
    ///     geometry's haze reads the file GAME.EXE reads, not this type's 16-bit copy.
    /// </summary>
    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>The SHA-256 of the table's bytes, lower-case hexadecimal (the renderer's identity and the Inspection).</summary>
    public string Sha256 { get; }

    /// <summary>Reads a table, or returns null when the bytes are not exactly <see cref="Length" /> long.</summary>
    /// <param name="bytes">The file's bytes.</param>
    /// <returns>The table, or null.</returns>
    public static BattlespireColorTables? TryRead(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != Length)
        {
            return null;
        }

        var entries = new ushort[Channels * Levels * Inputs];
        for (var channel = 0; channel < Channels; channel++)
        {
            for (var level = 0; level < Levels; level++)
            {
                for (var input = 0; input < Inputs; input++)
                {
                    var offset = channel * ChannelStride + level * LevelStride + input * EntryBytes;
                    entries[Index(channel, level, input)] =
                        (ushort)(BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]) & 0xFFFF);
                }
            }
        }

        return new BattlespireColorTables(entries, bytes.ToArray(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    /// <summary>The low 16 bits of one entry: the dword at channel x 0x1000 + level x 128 + input x 4.</summary>
    /// <param name="channel">0 red, 1 green, 2 blue.</param>
    /// <param name="level">The level, 0 to 31.</param>
    /// <param name="input">The 5-bit input, 0 to 31.</param>
    /// <returns>The entry, already in its channel's x555 field.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An index is outside its range.</exception>
    public ushort Entry(int channel, int level, int input)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(channel);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(channel, Channels);
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, Levels);
        ArgumentOutOfRangeException.ThrowIfNegative(input);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(input, Inputs);
        return _entries[Index(channel, level, input)];
    }

    /// <summary>
    ///     A color through one level, as GAME.EXE draws it: red's entry for bits 10 to 14, green's for bits 5 to 9 and blue's
    ///     for bits 0 to 4, ORed (bit 15 of the color is ignored).
    /// </summary>
    /// <param name="level">The level, 0 to 31.</param>
    /// <param name="color">The x555 color.</param>
    /// <returns>The output color.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is outside 0 to 31.</exception>
    public ushort Lookup(int level, ushort color)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(level, Levels);
        return (ushort)(_entries[Index(Red, level, (color >> 10) & ChannelBits)] |
                        _entries[Index(Green, level, (color >> 5) & ChannelBits)] |
                        _entries[Index(Blue, level, color & ChannelBits)]);
    }

    private static int Index(int channel, int level, int input)
    {
        return (channel * Levels + level) * Inputs + input;
    }
}
