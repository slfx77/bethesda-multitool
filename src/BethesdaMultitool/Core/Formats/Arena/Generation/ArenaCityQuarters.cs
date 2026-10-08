namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The four city quarters the game writes as WILD001..WILD004.RMD when the player leaves a city
///     (217B:027A, reached from the city gate handler 0000:43A0): only the city's walls, gates and
///     floors survive into the wilderness.
/// </summary>
internal static class ArenaCityQuarters
{
    /// <summary>Words in one quarter: three 64x64 layers.</summary>
    public const int WordsPerQuarter = 3 * ArenaRmdFile.VoxelsPerLayer;

    /// <summary>
    ///     217B:027A over the city planes. On a copy of MAP1 (the game works in place, on a city it is
    ///     leaving), rows at or past the skeleton depth and, above them, columns at or past its width
    ///     are zeroed first (217B:0287..217B:02C9), undoing the out-of-level fill. Then each quarter
    ///     (byte offset from <paramref name="quarterOffsets" />, 64 rows of 64 words at a pitch of 128)
    ///     becomes three layers:
    ///     <list type="bullet">
    ///         <item>layer 0: <c>(FLOR - frame) &amp; 0x0FFF</c> (217B:0369..217B:0372);</item>
    ///         <item>
    ///             layers 1 and 2 from the MAP1 word v (217B:030C..217B:035F): 0, 0 unless its two bytes
    ///             are equal and v is not 0; with bit 15 set, (0x3030, 0xB0B0) when v &gt;&gt; 12 is 0xA and
    ///             its low six bits are 0x33..0x35, else 0, 0; without, a low byte of 0x2F, 0x2D or 0x2E
    ///             gives 0x3030, 0x2F2F or 0x2E2E, and layer 2 is <c>0x3030 | (MAP2[next cell] &amp; 0x8080)</c>
    ///             (<c>gs:[si]</c> after the <c>lodsw</c> is the NEXT word).
    ///         </item>
    ///     </list>
    ///     The next-cell read past the last cell of the plane (quarter 4's last voxel) falls into the
    ///     next heap block's header, whose first word is always 0 (0000:51F2), so it reads 0.
    /// </summary>
    /// <returns>Four arrays of <see cref="WordsPerQuarter" /> words, quarters 1 to 4.</returns>
    public static ushort[][] Build(ArenaMemoryPlanes city, IReadOnlyList<ushort> quarterOffsets)
    {
        ArgumentNullException.ThrowIfNull(city);
        ArgumentNullException.ThrowIfNull(quarterOffsets);

        const int pitch = ArenaMemoryPlanes.Pitch;
        var map1 = (ushort[])city.Map1.Clone();
        if (city.Depth != pitch)
        {
            Array.Clear(map1, city.Depth * pitch, (pitch - city.Depth) * pitch);
        }

        if (city.Width != pitch)
        {
            for (var row = 0; row < city.Depth; row++)
            {
                Array.Clear(map1, row * pitch + city.Width, pitch - city.Width);
            }
        }

        var quarters = new ushort[quarterOffsets.Count][];
        for (var q = 0; q < quarterOffsets.Count; q++)
        {
            var words = new ushort[WordsPerQuarter];
            var first = quarterOffsets[q] / 2;
            for (var row = 0; row < ArenaRmdFile.Depth; row++)
            {
                for (var column = 0; column < ArenaRmdFile.Width; column++)
                {
                    var i = first + row * pitch + column;
                    var o = row * ArenaRmdFile.Width + column;
                    var (walls, upper) = Layers(map1[i], i + 1 < ArenaMemoryPlanes.CellCount ? city.Map2[i + 1] : (ushort)0);
                    words[o] = (ushort)((city.Floor[i] - city.FrameSegment) & 0x0FFF);
                    words[ArenaRmdFile.VoxelsPerLayer + o] = walls;
                    words[2 * ArenaRmdFile.VoxelsPerLayer + o] = upper;
                }
            }

            quarters[q] = words;
        }

        return quarters;
    }

    /// <summary>The four quarters encoded as the game writes them (<see cref="ArenaRmdWordEncoder" />).</summary>
    public static byte[][] Encode(ushort[][] quarters)
    {
        ArgumentNullException.ThrowIfNull(quarters);
        return [.. quarters.Select(q => ArenaRmdWordEncoder.Encode(q))];
    }

    /// <summary>Layers 1 and 2 of one voxel (217B:030C..217B:035F).</summary>
    public static (ushort Walls, ushort Upper) Layers(ushort map1, ushort nextMap2)
    {
        var low = map1 & 0xFF;
        if (low != map1 >> 8 || map1 == 0)
        {
            return (0, 0);
        }

        if ((map1 & 0x8000) != 0)
        {
            return map1 >> 12 == 0xA && (low & 0x3F) is >= 0x33 and <= 0x35 ? ((ushort)0x3030, (ushort)0xB0B0) : ((ushort)0, (ushort)0);
        }

        var walls = (ushort)(low switch
        {
            0x2F => 0x3030,
            0x2D => 0x2F2F,
            0x2E => 0x2E2E,
            _ => 0
        });

        return walls == 0 ? ((ushort)0, (ushort)0) : (walls, (ushort)(0x3030 | (nextMap2 & 0x8080)));
    }
}
