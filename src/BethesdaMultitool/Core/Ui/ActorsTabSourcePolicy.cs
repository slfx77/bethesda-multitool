using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     Which plugins the Actors tab builds from the semantic records rather than from the structural scan (the two
///     App sites: SingleFileTab.PopulateNpcBrowserAsync waits for the semantic parse first, and the analysis step
///     skips the structural pre-population before the parse). Named game by game:
///     <list type="bullet">
///         <item>Skyrim: its browser needs selected GMST evidence the scan does not hold.</item>
///         <item>
///             Morrowind: its actors come from the parsed TES3 records (NpcBrowserWorkflowService
///             .CreateMorrowindAsync), never from the TES4-family appearance scan, which cannot read TES3 framing.
///         </item>
///         <item>Unknown: a plugin whose game no header names.</item>
///     </list>
///     Oblivion, Fallout 3, New Vegas, Fallout 4, Fallout 76, Starfield and every other game are built from the
///     structural index. Before MW-GAME-IDENTITY a Morrowind plugin waited only because its scan game was Unknown.
/// </summary>
internal static class ActorsTabSourcePolicy
{
    /// <summary>
    ///     Whether a plugin whose scan names <paramref name="scanGame" /> waits for its semantic records.
    /// </summary>
    /// <param name="scanGame">The structural scan's game (AnalysisResult.EsmRecords.Game).</param>
    /// <returns>True for Skyrim, Morrowind and Unknown; false for every other game.</returns>
    internal static bool WaitsForSemanticRecords(BethesdaGame scanGame)
    {
        return scanGame is BethesdaGame.Skyrim or BethesdaGame.Morrowind or BethesdaGame.Unknown;
    }
}
