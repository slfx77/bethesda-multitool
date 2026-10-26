using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool;

/// <summary>
///     Captures one selected actor preview/export, including its exact generated inventory when supplied.
///     A null generation preserves existing static resolution; an empty generation clears equipment.
/// </summary>
/// <param name="HeadOnly">Whether composition omits the body.</param>
/// <param name="NoEquip">Whether composition omits armor and clothing.</param>
/// <param name="NoWeapon">Whether composition omits the selected weapon.</param>
/// <param name="BindPose">Whether the native scene retains the skeleton bind pose.</param>
/// <param name="PreviewPlayerLevel">Explicit level supplied to legacy level-aware resolution.</param>
/// <param name="Generation">Retained concrete inventory shared by the selected preview and exports; null uses authored resolution.</param>
/// <param name="HavokAnimationPath">Explicit preview-only animation asset; null preserves ordinary composition.</param>
/// <param name="HavokSkeletonPath">Explicit preview-only original skeleton asset paired with the animation.</param>
internal sealed record NpcRenderOptions(
    bool HeadOnly,
    bool NoEquip,
    bool NoWeapon,
    bool BindPose,
    ushort? PreviewPlayerLevel = null,
    ActorInventoryGeneration? Generation = null,
    string? HavokAnimationPath = null,
    string? HavokSkeletonPath = null)
{
    /// <summary>Distinguishes an explicit request, including an incomplete pair, from ordinary preview.</summary>
    internal bool HasHavokSelection => HavokAnimationPath is not null || HavokSkeletonPath is not null;

    /// <summary>Admits a selected pair without ignoring head-only, bind-pose, game or actor-kind choices.</summary>
    /// <param name="game">The actual assembled scene's game.</param>
    /// <param name="isCreature">Whether the selected row is a creature rather than an NPC.</param>
    /// <returns>Whether this complete request can use the existing original-Skyrim attachment service.</returns>
    internal bool CanBindHavok(BethesdaGame game, bool isCreature) =>
        HasHavokSelection && !string.IsNullOrWhiteSpace(HavokAnimationPath) &&
        !string.IsNullOrWhiteSpace(HavokSkeletonPath) && !HeadOnly && !BindPose &&
        game == BethesdaGame.Skyrim && !isCreature;
}
