using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     Where a game's value comes from (design PERF-P3A 4.3). Members are only appended; Unset is never returned.
/// </summary>
internal enum GameValueLabel
{
    /// <summary>No label. Never returned.</summary>
    Unset,

    /// <summary>The number is in the game's files and its use is read in its executable. Card: "As the game".</summary>
    Read,

    /// <summary>
    ///     The number is in the game's files; its use is inferred (from another game, or our reading of a count). Card:
    ///     "Game value".
    /// </summary>
    Inferred,

    /// <summary>The number is in the game's files; its use is not read. Card: "Game value".</summary>
    ValueOnly,

    /// <summary>The app's choice. Card: "Our choice".</summary>
    Ours
}

/// <summary>One game value (design PERF-P3A 4.3): game units, its label and where it was taken.</summary>
/// <param name="Units">The value in game units.</param>
/// <param name="Label">Where the value comes from.</param>
/// <param name="Source">The file, the section and the key the value was taken from.</param>
/// <param name="IsCellCount">Whether the source stores a cell count instead of game units.</param>
internal sealed record GameDetailValue(float Units, GameValueLabel Label, string Source, bool IsCellCount = false);

/// <summary>
///     The games' own values of the View rows (design PERF-P3A 5.2; the numbers are the preset files measured by
///     PERF-PRESETS2's survey, <c>presets.tsv</c> and <c>presets_distance_extra.tsv</c>). Nothing here sizes Fallout
///     76's ground: the game draws it with five grids that follow no draw distance and no fade setting (Read: the
///     ground reads of November 12 and 13, FO76-CLIPMAP-DRAW r2 7.1).
/// </summary>
internal static class GameDetailValues
{
    /// <summary>
    ///     Full models out to 16 cells (Ours): the 3D view's default today (WorldView3DControl's
    ///     DefaultRenderDistanceCells).
    /// </summary>
    internal const float OursFullDetailCells = 16f;

    private const string Fallout4LowSource = "Fallout 4 Low.ini [TerrainManager] fBlockMaximumDistance";
    private const string Fallout4BestSource = "Fallout 4 Ultra.ini [TerrainManager] fBlockMaximumDistance";

    private static readonly GameDetailValue Fallout4Low = new(100_000f, GameValueLabel.Read, Fallout4LowSource);
    private static readonly GameDetailValue Fallout4Best = new(250_000f, GameValueLabel.Read, Fallout4BestSource);

    // Inferred: limits how far the game's far object stand-ins load, as in Fallout 4; the object use in
    // Fallout76.exe is a read owed. The ground ignores it (Read, FO76-CLIPMAP-DRAW r2 7.1).
    private static readonly GameDetailValue Fallout76Low = new(100_000f, GameValueLabel.Inferred,
        "Fallout 76 Low.ini [TerrainManager] fBlockMaximumDistance");

    private static readonly GameDetailValue Fallout76Best = new(250_000f, GameValueLabel.Inferred,
        "Fallout 76 Ultra.ini [TerrainManager] fBlockMaximumDistance (the first run's Prefs also 250000)");

    // The original Skyrim's files (one Skyrim member; Special Edition's Low is 100000).
    private static readonly GameDetailValue SkyrimLow = new(75_000f, GameValueLabel.ValueOnly,
        "Skyrim low.ini [TerrainManager] fBlockMaximumDistance");

    private static readonly GameDetailValue SkyrimBest = new(250_000f, GameValueLabel.ValueOnly,
        "Skyrim VeryHigh.ini [TerrainManager] fBlockMaximumDistance");

    // 125000 in low.ini to VeryHigh.ini and in Fallout_default.ini; which of fBlockLoadDistance, fBlockLoadDistanceLow
    // and uGridDistantCount bounds the view is not read.
    private static readonly GameDetailValue Fallout3Value = new(125_000f, GameValueLabel.ValueOnly,
        "Fallout 3 low.ini to VeryHigh.ini [TerrainManager] fBlockLoadDistance (also Fallout_default.ini)");

    private static readonly GameDetailValue FalloutNewVegasValue = new(125_000f, GameValueLabel.ValueOnly,
        "Fallout New Vegas low.ini to VeryHigh.ini [TerrainManager] fBlockLoadDistance (also Fallout_default.ini)");

    // 25 is the file's; reading it as a radius in cells of 4096 units is ours (25 x 4096 = 102400).
    private static readonly GameDetailValue OblivionValue = new(102_400f, GameValueLabel.Inferred,
        "Oblivion_default.ini [General] uGridDistantCount = 25, read as a radius in cells of 4096 units",
        IsCellCount: true);

    /// <summary>
    ///     The game's draw distance in its Low (<see cref="DetailValueKind.GameLow" />) or best
    ///     (<see cref="DetailValueKind.GameBest" />) preset file; null where the game has none (Morrowind, Starfield)
    ///     and for every other member of <see cref="BethesdaGame" />.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="level">GameLow or GameBest.</param>
    /// <returns>The value with its label and source, or null.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level" /> is not GameLow or GameBest.</exception>
    internal static GameDetailValue? DrawDistance(BethesdaGame game, DetailValueKind level)
    {
        if (level is not (DetailValueKind.GameLow or DetailValueKind.GameBest))
        {
            throw new ArgumentOutOfRangeException(
                nameof(level), level, "A game's draw distance is GameLow or GameBest.");
        }

        var low = level == DetailValueKind.GameLow;
        return game switch
        {
            BethesdaGame.Fallout4 => low ? Fallout4Low : Fallout4Best,
            BethesdaGame.Fallout76 => low ? Fallout76Low : Fallout76Best,
            BethesdaGame.Skyrim => low ? SkyrimLow : SkyrimBest,
            BethesdaGame.Fallout3 => Fallout3Value,
            BethesdaGame.FalloutNewVegas => FalloutNewVegasValue,
            BethesdaGame.Oblivion => OblivionValue,
            _ => null
        };
    }

    /// <summary>
    ///     Whether the app draws this game's own far models for whole cells (its cell LODs). False for every game in
    ///     step P3a: Fallout 76's ground grids are not cell LODs, and the November 11 far-land lane (replaced by the
    ///     ground grids) was not the game's method. Step P7 makes it true for Fallout 76 when its far objects are
    ///     drawn.
    /// </summary>
    /// <param name="game">The game (read from step P7 on).</param>
    /// <returns>False.</returns>
    internal static bool DrawsGameFarModels(BethesdaGame game)
    {
        return false;
    }
}
