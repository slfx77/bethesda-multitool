using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     GAME.EXE's water plane as static rules (W-1 to W-5 in docs/formats/battlespire-game-exe-sky-water-20261027.md; read,
///     emulated and independently verified 2026-10-27): a world plane at the main level's WATR height whose WATER2.BSI texel
///     picks a level of the WATER.001 per-channel tint applied to whatever lies FARTHER than the surface.
/// </summary>
/// <remarks>
///     <para>
///         <b>On</b> (W-1, V-8): <c>sub_26238</c> turns the plane on when LEVELS.TXT column 4's second letter is 'Y'
///         (0x262AC; the compare at 0x266A0 is case-sensitive), LoadMap reads the main BS6's WATR, and LoadMap's tail
///         <c>sub_26481</c> forces the level to 10,000 for levels 1 and 2 and turns the plane off for levels 7 and 8 before its
///         own 'Y' test, and <c>sub_1109a</c> turns the plane off whenever the level is 10,000. So the water is on exactly
///         when the second letter is 'Y', the line is not 1, 2 or 7, and the main level holds a WATR other than 10,000.
///         ⚠ <c>sub_26481</c> tests the global level number [0xDA43A], and what that holds on the multiplayer lines 8 to 17
///         is not established (only <c>sub_26238</c> sets a local 9 for them), so the line form of the test is Assumed
///         there; every retail multiplayer line is 'N'.
///     </para>
///     <para>
///         <b>Texture</b> (W-3, W-4): WATER2.BSI (the string at 0xD5920), 128 x 128, frame (clock / BHDR+0x10) mod frames (142
///         ms on retail), mapped as the sky with the water plane: texel coordinates mod 128, origin bits(float32(-S_w / 2)),
///         no scroll, S_w = 50 x the far in effect when <c>sub_71370</c> last ran: the line's far in the main area above and
///         below water once the full-screen interface last closed above water (the interface close re-runs
///         <c>sub_71370</c> after <c>sub_71c00</c>, 0x26461..0x26472).
///     </para>
///     <para>
///         <b>Tint</b> (W-5): per pixel pair, texel t, level m = t / 2 (shl 6 at 0xC0A41: m times 128 bytes), out =
///         R[m][r] | G[m][g] | B[m][b] of the color behind, through tint slot BHDR+0x12 (slot 1 is WATER.001). ⚠ GAME.EXE
///         reads the tint row at byte t &lt;&lt; 6, which equals level t / 2 only for an even texel, and a texel of 64 or more
///         reads past the table's 32 levels; BMT declines a water image holding such a texel (Assumed: retail WATER2 texels are
///         2 to 24, all even).
///     </para>
/// </remarks>
internal static class BattlespireWaterPlane
{
    /// <summary>The water level that means no water: 10,000.</summary>
    public const int NoWater = 10_000;

    /// <summary>The image name the 'Y' path passes to <c>sub_71370</c> (the string at 0xD5920).</summary>
    public const string ImageName = "water2.bsi";

    /// <summary>The tint table of slot 1, loaded at start-up by <c>sub_72a6c</c> (0x10FC9..0x10FD3).</summary>
    public const string TintTableName = "WATER.001";

    /// <summary>The tint slot whose table is known: 1, WATER.001.</summary>
    public const int TintSlotWaterTable = 1;

    /// <summary>The water image's side: 128.</summary>
    public const int ImageSize = 128;

    /// <summary>The mask of a water texel coordinate: 0x7F (the 0x7FFF7FFF masks).</summary>
    public const int TexelMask = 0x7F;

    /// <summary>The largest texel whose tint level lies in the table: 63 (level 31; GAME.EXE reads byte t &lt;&lt; 6).</summary>
    public const int MaximumTexel = 2 * BattlespireColorTables.Levels - 1;

    /// <summary>The flag letter that turns the water on: 'Y', column 4's second letter.</summary>
    public const char OnFlag = 'Y';

    /// <summary>Whether a LEVELS.TXT line turns the water plane on (see the type remarks), before its level's WATR.</summary>
    /// <param name="row">The line.</param>
    /// <returns>True when column 4's second letter is 'Y' and the line is not 1, 2 or 7.</returns>
    public static bool IsOn(BattlespireLevelRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return row.Column(BattlespireLevelRow.FlagsColumn) is { Length: >= 2 } flags && flags[1] == OnFlag &&
               row.Line is not (1 or 2 or 7);
    }

    /// <summary>The water level GAME.EXE keeps for a line and its main level: the WATR when the plane is on, else 10,000.</summary>
    /// <param name="row">The line.</param>
    /// <param name="level">The main level the line names.</param>
    /// <returns>The level, world y, y down; <see cref="NoWater" /> for none.</returns>
    public static int Level(BattlespireLevelRow row, Bs6File level)
    {
        ArgumentNullException.ThrowIfNull(level);
        return IsOn(row) && level.WaterLevel is { } water ? water : NoWater;
    }

    /// <summary>The frame a clock shows: (clock / period) mod frames (<c>sub_8a090</c>, 0x8A0E3..0x8A106).</summary>
    /// <param name="renderClock">The render clock, 0 to 99,999 ms.</param>
    /// <param name="period">The image's frame period, positive.</param>
    /// <param name="frames">The image's frame count, positive.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An argument is outside its range.</exception>
    public static int Frame(int renderClock, int period, int frames)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(renderClock);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(period);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frames);
        return (renderClock / period) % frames;
    }

    /// <summary>The tint level of an even water texel: t &gt;&gt; 1 (see the type remarks).</summary>
    /// <param name="texel">The texel.</param>
    /// <returns>The level.</returns>
    public static int TintLevel(int texel)
    {
        return texel >> 1;
    }
}
