using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     The inputs GAME.EXE's haze runs on in one state (H-2 in docs/formats/battlespire-game-exe-sky-water-20261027.md): the
///     table number <c>sub_1109a</c> passes to sprintf('haze.%03d') (0x1101C, 0x11274), the far distance and the start
///     distance, in world units (POSI units) of view depth.
/// </summary>
/// <param name="Table">The haze table number: LEVELS.TXT column 6, or 666 under water.</param>
/// <param name="Far">The far distance: LEVELS.TXT column 3 (an int32, record +0x40, 0x1117B), 1024 under water.</param>
/// <param name="Start">
///     The start distance: 8 when column 4's third letter is 'C', else far - 512 (0x1122A..0x11265); 8 under water.
/// </param>
internal readonly record struct BattlespireHazeInputs(int Table, int Far, int Start)
{
    /// <summary>
    ///     The table's file name, <c>HAZE.</c> and the number as three digits: GAME.EXE builds <c>haze.%03d</c>, and the
    ///     DOS file system matches names without regard to case (retail ships <c>HAZE.444</c>).
    /// </summary>
    public string FileName => "HAZE." + Table.ToString("D3", CultureInfo.InvariantCulture);

    /// <summary>Whether <c>sub_6b778(start)</c> installs a haze at all: not when start is -1 or start &gt;= far (0x6B8D8).</summary>
    public bool Installs => Start != BattlespireHaze.NoStart && Start < Far;

    /// <summary>A short description: <c>HAZE.444 (far 2000, start 8)</c>.</summary>
    /// <returns>The description.</returns>
    public string Describe()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{FileName} (far {Far}, start {Start})");
    }
}

/// <summary>
///     GAME.EXE's haze on a span of one depth (H-1 in docs/formats/battlespire-game-exe-sky-water-20261027.md; read, emulated
///     on 1,995 of 1,995 slope-0 spans and on four real-texture frames, 307,200 of 307,200 pixels each, and independently
///     verified): the level a view depth z selects in a <see cref="BattlespireColorTables" /> haze table.
/// </summary>
/// <remarks>
///     <para>
///         <b>The rule.</b> <c>sub_6b778(start)</c> installs no haze when start is -1 or start &gt;= far; otherwise
///         k = 3840 / (far - start) (the constant at 0xD7550). A slope-0 span (the sky sheet and the water plane, one depth a
///         row) takes no haze when z &lt;= start, level 0 when z &gt;= far, and else fog = trunc(k (start - z)) + 0xF80 and
///         level = (fog &amp; 0xF80) &gt;&gt; 7: 31 at the start distance, 1 just inside the far distance. Every conversion
///         truncates toward zero, as GAME.EXE's x87 control word 0x0C7F does; the arithmetic here is double where GAME.EXE
///         runs the x87 at 24-bit precision, so a boundary case may differ by one level (stated, A8).
///     </para>
///     <para>
///         Near misses the emulation rejected: a rounded fog (1,991 of 1,995 spans), a linear ramp between start and far
///         (1,039), a blend toward the clear word instead of a table, and no haze at all. A sloped span (meshes and flats)
///         advances its fog once per pixel pair (V-3); that is the geometry's haze, which this type does not model (the
///         geometry is not hazed in BMT yet; Shared's palette light program design covers it).
///     </para>
/// </remarks>
internal static class BattlespireHaze
{
    /// <summary>The bias added to k (start - z): 0xF80.</summary>
    public const int FogBias = 0xF80;

    /// <summary>The mask that keeps the level bits of the fog: 0xF80.</summary>
    public const int LevelMask = 0xF80;

    /// <summary>The shift from the masked fog to the level: 7.</summary>
    public const int LevelShift = 7;

    /// <summary>The fog's span between start and far: 3840 (0xD7550).</summary>
    public const double FogSpan = 3840;

    /// <summary>How far before the far distance the haze starts on a line without 'C': 512 (0x11254..0x11265).</summary>
    public const int StartBack = 512;

    /// <summary>The start distance on a 'C' line and under water: 8 (0x1122A..0x11252, 0x11121).</summary>
    public const int NearStart = 8;

    /// <summary>The start distance that installs no haze: -1 (0x6B8D8).</summary>
    public const int NoStart = -1;

    /// <summary>The haze table under water: 666 (0x11103).</summary>
    public const int UnderWaterTable = 666;

    /// <summary>The far distance under water: 1024 (0x11117).</summary>
    public const int UnderWaterFar = 1024;

    /// <summary>The far distance in a door zone: 1500 (0x1118E).</summary>
    public const int ZoneFar = 1500;

    /// <summary>The start distance in a door zone: 988, the far less 512.</summary>
    public const int ZoneStart = ZoneFar - StartBack;

    /// <summary>The level <see cref="Level" /> gives at and past the far distance: 0.</summary>
    public const int FarLevel = 0;

    /// <summary>The inputs under water (U-1): HAZE.666, far 1024, start 8.</summary>
    public static BattlespireHazeInputs UnderWater { get; } = new(UnderWaterTable, UnderWaterFar, NearStart);

    /// <summary>The start distance of a line: 8 on a 'C' line, else far - 512.</summary>
    /// <param name="far">The line's far distance.</param>
    /// <param name="nearStart">Whether column 4's third letter is 'C'.</param>
    /// <returns>The start distance.</returns>
    public static int Start(int far, bool nearStart)
    {
        return nearStart ? NearStart : far - StartBack;
    }

    /// <summary>The haze level of a slope-0 span at view depth z (see the type remarks), or null for no haze.</summary>
    /// <param name="viewDepth">The depth along the camera's forward axis, in world units.</param>
    /// <param name="inputs">The state's inputs.</param>
    /// <returns>Null when the haze is not installed, the depth is not a number, or z &lt;= start; else 0 to 31.</returns>
    public static int? Level(double viewDepth, in BattlespireHazeInputs inputs)
    {
        if (!inputs.Installs || double.IsNaN(viewDepth) || viewDepth <= inputs.Start)
        {
            return null;
        }

        if (viewDepth >= inputs.Far)
        {
            return FarLevel;
        }

        var k = FogSpan / (inputs.Far - inputs.Start);
        var fog = (long)Math.Truncate(k * (inputs.Start - viewDepth)) + FogBias;
        return (int)((fog & LevelMask) >> LevelShift);
    }

    /// <summary>A color hazed at a level through a table, or the color itself when there is no haze.</summary>
    /// <param name="color">The x555 color.</param>
    /// <param name="level">The level from <see cref="Level" />, or null.</param>
    /// <param name="table">The state's haze table.</param>
    /// <returns>The hazed color.</returns>
    public static ushort Apply(ushort color, int? level, BattlespireColorTables table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return level is { } value ? table.Lookup(value, color) : color;
    }
}
