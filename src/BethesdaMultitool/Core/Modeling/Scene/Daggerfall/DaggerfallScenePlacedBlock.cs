using System.Globalization;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     One block as a scene places it: a single RDB read alone (no slot, grid cell 0, 0) or one used slot of a dungeon's
///     block table at its grid cell. A dungeon that uses one block at several cells places the same parsed block once per
///     slot.
/// </summary>
/// <remarks>
///     What FALL.EXE keeps of the block here (<see cref="IsKept" />) depends on the placement as well as on the block: an
///     object in a list the game never loads is dropped wherever the block sits (<see cref="DaggerfallSceneBlock.IsLoaded" />),
///     a 703 or 704 model is deleted only in a dungeon slot off the grid origin (<see cref="IsDeleted" />), and a
///     TEXTURE.199 record-10 flat becomes the start marker only in the slot whose grid entry carries the start flag
///     (<see cref="IsStartBlock" />, <see cref="DaggerfallRdbMarkers.IsCreated" />). A model the game does not keep is placed
///     only in the default-off <c>scene.editor</c> layer set (<see cref="IsEditorModel" />, owner ruling 2026-10-14).
/// </remarks>
/// <param name="Slot">The dungeon block-table slot, or null for a block read alone.</param>
/// <param name="Block">The parsed block.</param>
/// <param name="GridX">The grid column (X index, applied as +2048 X).</param>
/// <param name="GridZ">The grid row (Z index, applied NEGATED as -2048 Z).</param>
internal sealed record DaggerfallScenePlacedBlock(int? Slot, DaggerfallSceneBlock Block, int GridX, int GridZ)
{
    /// <summary>The identity prefix of every placement this block makes: empty alone, <c>block:&lt;slot&gt;/</c> in a dungeon.</summary>
    public string IdentityPrefix => Slot is { } slot
        ? "block:" + slot.ToString(CultureInfo.InvariantCulture) + "/"
        : string.Empty;

    /// <summary>
    ///     Whether the slot's MAPS.BSA grid entry carries the start flag (the block word's 0x400), the test FALL.EXE's
    ///     rdb_parse_objects makes before it creates the record-10 start marker (0x3656C..0x3657E); false for a block read
    ///     alone, which has no grid entry.
    /// </summary>
    public bool IsStartBlock { get; init; }

    /// <summary>
    ///     Whether FALL.EXE deletes an object of this placement (<see cref="DaggerfallSceneBlock.GridDeletionRuleId" />):
    ///     the block fills a dungeon slot (the rule reads the slot's MAPS.BSA grid entry, which a block read alone does not
    ///     have) off the grid origin, the object's list is one the game loads, and the object is a model whose reference
    ///     slot's class is 703 or 704 (<see cref="DaggerfallSceneBlock.IsGridDeletable" />).
    /// </summary>
    /// <param name="entry">An object of the block.</param>
    /// <returns>True when the game creates the object and deletes it again.</returns>
    public bool IsDeleted(DaggerfallSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Slot is not null && (GridX != 0 || GridZ != 0) && Block.IsLoaded(entry) && Block.IsGridDeletable(entry);
    }

    /// <summary>Why FALL.EXE deletes an object of this placement, or null when it does not (<see cref="IsDeleted" />).</summary>
    /// <param name="entry">An object of the block.</param>
    /// <returns>The reason, or null.</returns>
    public string? DeletedReason(DaggerfallSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (!IsDeleted(entry) || entry.Object.Model is not { } model)
        {
            return null;
        }

        var text = Block.Block.ModelReferences[model.ModelIndex].ModelId;
        return string.Create(CultureInfo.InvariantCulture,
            $"model slot {model.ModelIndex} holds '{text}', whose first {DaggerfallSceneBlock.SlotClassCharacters} " +
            $"characters read {DaggerfallSceneBlock.SlotClass(text)}, and this block fills dungeon slot {Slot} at grid " +
            $"({GridX}, {GridZ}), off the grid origin, so FALL.EXE's rdb_parse_objects creates the object and deletes it " +
            $"again ({DaggerfallSceneBlock.GridDeletionRuleId}); the game never shows it, so it is kept as a native " +
            $"row and placed only in the default-off {DaggerfallSceneBlock.EditorLayerSet} layer set, once its mesh " +
            $"resolves");
    }

    /// <summary>Whether FALL.EXE keeps an object of this placement: its list is one the game loads and it is not deleted.</summary>
    /// <param name="entry">An object of the block.</param>
    /// <returns>True when the scene places the object (once its mesh or sprite resolves).</returns>
    public bool IsKept(DaggerfallSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Block.IsLoaded(entry) && !IsDeleted(entry);
    }

    /// <summary>
    ///     Whether an object is a model FALL.EXE does not keep here (<see cref="IsKept" /> false: in a list the game never
    ///     loads, or deleted off the dungeon's grid origin), which the scene places only in the default-off
    ///     <c>scene.editor</c> layer set once its mesh resolves (owner ruling 2026-10-14). A flat or a light the game does
    ///     not keep is no editor model (no retail flat sits in an unloaded list).
    /// </summary>
    /// <param name="entry">An object of the block.</param>
    /// <returns>True for a model the game does not keep.</returns>
    public bool IsEditorModel(DaggerfallSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.Object.Model is not null && !IsKept(entry);
    }

    /// <summary>Why FALL.EXE does not keep an object of this placement (never loaded, or deleted), or null when it does.</summary>
    /// <param name="entry">An object of the block.</param>
    /// <returns>The reason, or null.</returns>
    public string? NotKeptReason(DaggerfallSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return Block.UnloadedReason(entry) ?? DeletedReason(entry);
    }
}
