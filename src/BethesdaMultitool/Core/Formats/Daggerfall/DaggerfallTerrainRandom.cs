namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     FALL.EXE's terrain generator, 0x153990 (1.0 CD 0x151E90): s = (s &amp; 0xFFFF) x 797 mod 4,099 with a 16-bit
///     multiply and a 32/16-bit divide, returning the new s (0 to 4,098). The terrain module reseeds it with each map
///     pixel's record seed (sub_C355D at 0xC3570) and never for the scenery pass, whose draws continue from the last build
///     (claims heights-6 and surface-3, read and emulated, verified 2026-10-27).
/// </summary>
/// <remarks>
///     Not <see cref="DaggerfallRandom" />, the C runtime's generator, which the sky and the dungeon tables use. Every draw
///     of the module is "r = next &amp; mask; while r &gt; limit: r &gt;&gt;= 1" (<see cref="Draw" />). Seed 1 gives 797,
///     3,963, 2,281, 2,100, 1,308, 1,330.
/// </remarks>
internal sealed class DaggerfallTerrainRandom
{
    /// <summary>The rule.</summary>
    public const string RuleId = "bmt.daggerfall.terrain-random/1";

    /// <summary>The evidence of <see cref="RuleId" />.</summary>
    public const string Evidence =
        "read and emulated from FALL.EXE 1.07 and the 1.0 CD (claims heights-6, surface-3, verified 2026-10-27): 0x153990 " +
        "keeps a dword state, multiplies its low 16 bits by 797 and keeps the remainder of the division by 4,099; sub_C355D " +
        "seeds it with the pixel record's u32 at +0 (0xC3570) and the scenery pass sub_C3A60 never reseeds it; near misses " +
        "(height cells of 5 blocks): the C runtime's rand 42,004 to 60,444 differ, seeding with the pixel index 41,940 to " +
        "60,592";

    /// <summary>The multiplier (16-bit MUL by 0x31D).</summary>
    public const uint Multiplier = 797;

    /// <summary>The divisor (0x1003).</summary>
    public const uint Modulus = 4099;

    /// <summary>Creates a generator at a seed.</summary>
    /// <param name="seed">The seed (the whole dword is kept; only its low 16 bits enter the next draw).</param>
    public DaggerfallTerrainRandom(uint seed)
    {
        State = seed;
    }

    /// <summary>The state dword (the last value returned, or the seed).</summary>
    public uint State { get; private set; }

    /// <summary>The draws since the generator was created.</summary>
    public long Calls { get; private set; }

    /// <summary>Reseeds the generator, as sub_C355D does for every pixel.</summary>
    /// <param name="seed">The seed.</param>
    public void Seed(uint seed)
    {
        State = seed;
    }

    /// <summary>The next value: (state &amp; 0xFFFF) x 797 mod 4,099, which becomes the state.</summary>
    /// <returns>0 to 4,098.</returns>
    public int Next()
    {
        Calls++;
        State = (State & 0xFFFFu) * Multiplier % Modulus;
        return (int)State;
    }

    /// <summary>One draw of the module: r = next &amp; mask, halved while above the limit.</summary>
    /// <param name="mask">The mask (0x7F, 0x0F or 7 in the module).</param>
    /// <param name="limit">The largest value kept unhalved (0 or more).</param>
    /// <returns>0 to <paramref name="limit" />.</returns>
    public int Draw(int mask, int limit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        var value = Next() & mask;
        while (value > limit)
        {
            value >>= 1;
        }

        return value;
    }
}
