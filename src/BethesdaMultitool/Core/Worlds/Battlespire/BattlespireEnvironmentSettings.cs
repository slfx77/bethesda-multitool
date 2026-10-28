using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>The sky sheet a LEVELS.TXT line turns on (<see cref="BattlespireSkySheet" />).</summary>
/// <param name="Name">The column 5 name, as written (<c>sky1.bsi</c>).</param>
/// <param name="Stem">The image stem GAME.EXE's key decodes to (<c>sky1</c>).</param>
/// <param name="PlaneOffset">The plane's offset from the feet (-400 or -600), or null for world y 0.</param>
/// <param name="Size">S, the quad's half extent: 50 x the line's far (owner call O-2 (a)).</param>
/// <param name="Divisor">The step divisor: 100, the state after the full-screen interface closes (O-2 (a)).</param>
internal sealed record BattlespireSkySettings(string Name, string Stem, int? PlaneOffset, double Size, int Divisor);

/// <summary>The water plane a LEVELS.TXT line and its main level turn on (<see cref="BattlespireWaterPlane" />).</summary>
/// <param name="Level">The water level, world y, y down.</param>
/// <param name="Size">S_w, the quad's half extent: 50 x the line's far.</param>
internal sealed record BattlespireWaterSettings(int Level, double Size);

/// <summary>
///     What GAME.EXE draws beyond a Battlespire level's geometry for one LEVELS.TXT line, before any file is read: the frame
///     clear, the haze inputs, the sky sheet and the water plane the line turns on, and the water level the under-water
///     test compares the eye with (docs/formats/battlespire-game-exe-sky-water-20261027.md section 7).
/// </summary>
/// <remarks>
///     <para>
///         <b>State</b> (owner call O-2 (a), recorded 2026-10-27): the main area after the full-screen interface last closed
///         above water: S = 50 x the line's far and a scroll step each 100 ms for the sky, S_w = 50 x the line's far for the
///         water. After a load GAME.EXE steps the sky each 150 ms from the far in effect before the load (1536 at start-up,
///         the previous level's, a zone's 1500 or the under-water 1024), which depends on how the player arrived; the
///         summary names it.
///     </para>
///     <para>
///         <b>Far</b>: column 3 by C <c>atoi</c>, the parse <see cref="BattlespireLevelLight.ParseAmbientToken" /> states
///         (that <c>sub_69311</c> reads column 3 the same way is Assumed; every retail far is a plain integer).
///     </para>
/// </remarks>
/// <param name="Line">The 1-based LEVELS.TXT line.</param>
/// <param name="Code">The line's short code (<c>Lv5</c>).</param>
/// <param name="ClearWord">The line's frame clear (<see cref="BattlespireWorldSceneBuilder.ClearWord" />).</param>
/// <param name="Haze">The haze inputs above water.</param>
/// <param name="Sky">The sky sheet, or null when the line turns none on or its name does not encode.</param>
/// <param name="SkyReason">Why a sky the line names is not set up, or null.</param>
/// <param name="Water">The water plane, or null.</param>
/// <param name="WaterLevel">
///     The level the under-water test compares the eye with: the water's, or 10,000 on a line without water (U-1: an eye
///     below y 10,000 also enters the under-water state there, with the plane off).
/// </param>
internal sealed record BattlespireEnvironmentSettings(
    int Line,
    string Code,
    ushort ClearWord,
    BattlespireHazeInputs Haze,
    BattlespireSkySettings? Sky,
    string? SkyReason,
    BattlespireWaterSettings? Water,
    int WaterLevel)
{
    /// <summary>The clear under water (0x110F9): (33, 33, 214) by bit replication.</summary>
    public const ushort UnderWaterClearWord = 0x109A;

    /// <summary>The ambient under water (0x11135): 6,144; not applied (the geometry's light is baked; Shared request 8.2).</summary>
    public const int UnderWaterAmbient = 6144;

    /// <summary>The flag letter that sets the haze start to 8: 'C', column 4's third letter.</summary>
    public const char NearStartFlag = 'C';

    /// <summary>
    ///     An Assumed water rule the line and its level reach, for the summary (design review R-17), or null: a line that
    ///     turns the water on over a level holding no WATR (GAME.EXE then keeps 10,000, the investigators' read at 0x22F80,
    ///     not verified), or over a level holding more than one (LoadMap's GNRL loop keeps the last). No retail line reaches
    ///     either.
    /// </summary>
    public string? WaterNote { get; init; }

    /// <summary>Whether the line turns on a sky sheet or a water plane, so the scene draws more than the solid clear.</summary>
    public bool HasEnvironment => Sky is not null || Water is not null;

    /// <summary>The line's far distance.</summary>
    public int Far => Haze.Far;

    /// <summary>The settings of a LEVELS.TXT line and the main level it names (see the type remarks).</summary>
    /// <param name="row">The line.</param>
    /// <param name="level">The main level the line names.</param>
    /// <returns>The settings.</returns>
    public static BattlespireEnvironmentSettings From(BattlespireLevelRow row, Bs6File level)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(level);
        var far = BattlespireLevelLight.ParseAmbientToken(row.Column(BattlespireLevelRow.FarColumn));
        var flags = row.Column(BattlespireLevelRow.FlagsColumn);
        var nearStart = flags is { Length: >= 3 } && flags[2] == NearStartFlag;
        var haze = new BattlespireHazeInputs(row.Haze, far, BattlespireHaze.Start(far, nearStart));
        BattlespireSkySettings? sky = null;
        string? skyReason = null;
        if (row.SkySheet is { } name)
        {
            var (stem, reason) = BattlespireSkySheet.Stem(name);
            skyReason = reason;
            if (stem is not null)
            {
                sky = new BattlespireSkySettings(name, stem, BattlespireSkySheet.PlaneOffset(row.Line),
                    BattlespireSkySheet.Size(far), BattlespireSkySheet.InterfaceDivisor);
            }
        }

        var waterLevel = BattlespireWaterPlane.Level(row, level);
        var water = waterLevel == BattlespireWaterPlane.NoWater
            ? null
            : new BattlespireWaterSettings(waterLevel, BattlespireSkySheet.Size(far));
        return new BattlespireEnvironmentSettings(row.Line, row.Code, BattlespireWorldSceneBuilder.ClearWord(row), haze,
            sky, skyReason, water, waterLevel)
        {
            WaterNote = WaterNoteOf(row, level)
        };
    }

    /// <summary>The <see cref="WaterNote" /> of a line over its level, or null.</summary>
    private static string? WaterNoteOf(BattlespireLevelRow row, Bs6File level)
    {
        if (!BattlespireWaterPlane.IsOn(row))
        {
            return null;
        }

        if (level.WaterLevel is null)
        {
            return "LEVELS.TXT turns the water on, but the level holds no WATR, so the plane stays off at 10,000 " +
                   "(Assumed: the investigators' read at 0x22F80, not verified)";
        }

        return level.WaterLeaves > 1
            ? string.Create(CultureInfo.InvariantCulture,
                $"the level holds {level.WaterLeaves} WATR chunks; the water is the last, as LoadMap's GNRL loop keeps " +
                $"the last it meets (Assumed)")
            : null;
    }
}
