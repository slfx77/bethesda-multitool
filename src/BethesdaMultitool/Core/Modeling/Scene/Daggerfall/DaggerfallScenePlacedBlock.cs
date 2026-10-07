namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     One block as a scene places it: a single RDB read alone (no slot, grid cell 0, 0) or one used slot of a dungeon's
///     block table at its grid cell. A dungeon that uses one block at several cells places the same parsed block once per
///     slot.
/// </summary>
/// <param name="Slot">The dungeon block-table slot, or null for a block read alone.</param>
/// <param name="Block">The parsed block.</param>
/// <param name="GridX">The grid column (X index, applied as +2048 X).</param>
/// <param name="GridZ">The grid row (Z index, applied NEGATED as -2048 Z).</param>
internal sealed record DaggerfallScenePlacedBlock(int? Slot, DaggerfallSceneBlock Block, int GridX, int GridZ)
{
    /// <summary>The identity prefix of every placement this block makes: empty alone, <c>block:&lt;slot&gt;/</c> in a dungeon.</summary>
    public string IdentityPrefix => Slot is { } slot
        ? "block:" + slot.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/"
        : string.Empty;
}
