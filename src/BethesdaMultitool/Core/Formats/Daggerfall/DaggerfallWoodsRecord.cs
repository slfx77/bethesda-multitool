namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     One map pixel's 47-byte WOODS.WLD record as FALL.EXE's terrain module reads it (sub_C3301: 0x16 header bytes, then
///     the 0x19 grid bytes; docs/formats/daggerfall-fall-exe-wilderness-20261027.md section 1, claims heights-3 and
///     surface-2, verified 2026-10-27).
/// </summary>
/// <param name="PixelIndex">The map pixel, row x 1,000 + column, row 0 north.</param>
/// <param name="Seed">The u32 at +0, the terrain generator's seed for this pixel (sub_C355D reseeds with it at 0xC3570).</param>
/// <param name="Word4">
///     The u16 at +4 as stored (0 on retail). FALL.EXE's main loop overwrites it every exterior frame (0x10DCB..0x10DDD)
///     before the renderer reads it, so the stored word is never drawn.
/// </param>
/// <param name="Word6">The u16 at +6 as stored (2, 102, 302 or 402 on retail); overwritten like <see cref="Word4" />.</param>
/// <param name="ThresholdSetIndex">
///     Byte +8: the threshold set (<see cref="DaggerfallTerrainThresholds" />) that bands the pixel's heights into tiles.
/// </param>
/// <param name="NoiseByte">Byte +9: amplitude in its top three bits, bias in its top two, the explicit-record flag below.</param>
/// <param name="Reserved">Bytes 10 to 21 (zero on retail; read only by the disabled road and river passes).</param>
/// <param name="Grid">The 25 control heights, row 0 north and column 0 west (index row x 5 + column).</param>
internal readonly record struct DaggerfallWoodsRecord(
    int PixelIndex,
    uint Seed,
    ushort Word4,
    ushort Word6,
    byte ThresholdSetIndex,
    byte NoiseByte,
    ReadOnlyMemory<byte> Reserved,
    ReadOnlyMemory<byte> Grid)
{
    /// <summary>The midpoint noise's amplitude, byte 9 &gt;&gt; 5 (1 to 6 on retail).</summary>
    public int Amplitude => NoiseByte >> 5;

    /// <summary>The midpoint noise's bias, byte 9 &gt;&gt; 6 (the amplitude halved).</summary>
    public int Bias => NoiseByte >> 6;

    /// <summary>
    ///     Whether byte 9's low five bits are set, which selects sub_C3301's 64 KiB explicit-height read (0x10000 bytes after
    ///     the grid); no retail record sets them, and BMT's builder refuses such a record.
    /// </summary>
    public bool HasExplicitHeights => (NoiseByte & 0x1F) != 0;
}

/// <summary>
///     One of WOODS.WLD's 256 four-byte threshold sets: the height bands sub_C3B87 maps to the base tile classes (water,
///     dirt or sand, grass, rock) and the window the scenery pass places nature flats in (claim surface-4). Retail holds
///     only sets 0 to 2, (3, 15, 75, 110), (3, 20, 90, 110) and (3, 10, 20, 60).
/// </summary>
/// <param name="T0">The first threshold, also the water level the water flatten writes (3 in every retail set).</param>
/// <param name="T1">The second threshold.</param>
/// <param name="T2">The third threshold.</param>
/// <param name="T3">The fourth threshold, the scenery window's upper bound.</param>
internal readonly record struct DaggerfallTerrainThresholds(byte T0, byte T1, byte T2, byte T3)
{
    /// <summary>A threshold by index, 0 to 3.</summary>
    /// <param name="index">The index.</param>
    /// <returns>The threshold byte.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is not 0 to 3.</exception>
    public byte this[int index] => index switch
    {
        0 => T0,
        1 => T1,
        2 => T2,
        3 => T3,
        _ => throw new ArgumentOutOfRangeException(nameof(index), index, "A threshold set holds four bytes.")
    };
}
