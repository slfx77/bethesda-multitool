using BethesdaMultitool.Core.Games.Sources;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>What Explore does with a planned opening before it opens anything.</summary>
internal static class ExploreSourceNotice
{
    /// <summary>
    ///     Whether the plan opens nothing new: a program whose game the data does not confirm (no game beside it, or
    ///     several) keeps today's archive plan of the program itself (<see cref="ExploreSourcePlanner" />, the main
    ///     session's ruling that replaced the design's D6), whose opening could only fail (the archive probe's last
    ///     word: "does not open as any archive or disc image this app reads"). Explore then keeps its current source
    ///     and shows the resolution's sentence. A program that placed
    ///     its game, a disc image, a plain file and every folder open as before.
    /// </summary>
    /// <param name="plan">The planner's answer.</param>
    /// <returns>True for an unconfirmed program.</returns>
    internal static bool OpensNothing(ExploreSourcePlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        return plan.AssetKind == ExploreAssetSourceKind.Archive &&
               plan.Resolution is { Input: GameSourceInput.Executable, Kind: not GameSourceKind.Install };
    }
}
