using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     What a world-view read needs to draw its level by Shared palette light programs (<see cref="Bs6ScenePaletteLight" />):
///     the publisher of its environment and the LEVELS.TXT line's haze and water inputs, read by the world source through
///     the same loader its sky and water use (<c>BattlespireWorldEnvironment</c>).
/// </summary>
/// <param name="Publish">Registers the read's environment (the world view's palette light registry); thread-safe.</param>
/// <param name="Line">The LEVELS.TXT line the read is lit by.</param>
/// <param name="Haze">The line's haze inputs: HAZE.nnn, far and start (<c>BattlespireEnvironmentSettings.Haze</c>).</param>
/// <param name="LineHaze">The line's haze table, or null when it does not read (then <see cref="Refusal" /> says why).</param>
/// <param name="UnderWaterHaze">HAZE.666, or null when it does not read (then the level has no under-water state).</param>
/// <param name="WaterLevel">The level under which the eye is under water: BS6 y, down; 10,000 on a line without water.</param>
internal sealed record Bs6ScenePaletteLightRequest(
    Action<ScenePaletteLightEnvironment> Publish,
    int Line,
    BattlespireHazeInputs Haze,
    BattlespireColorTables? LineHaze,
    BattlespireColorTables? UnderWaterHaze,
    int WaterLevel)
{
    /// <summary>Why HAZE.666 is missing, when it is.</summary>
    public string? UnderWaterReason { get; init; }

    /// <summary>
    ///     Why the read is not drawn by programs (the line's haze table does not read, or a programmed read did not check),
    ///     or null: a refused request lights the read with the baked variants and the scene notes name the reason.
    /// </summary>
    public string? Refusal { get; init; }

    /// <summary>Whether the read is drawn by programs.</summary>
    public bool Draws => Refusal is null && LineHaze is not null;
}
