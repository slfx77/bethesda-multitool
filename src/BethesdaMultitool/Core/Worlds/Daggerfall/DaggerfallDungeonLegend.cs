using System.Numerics;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The marker categories of a Daggerfall dungeon map, and the element identities its markers and scene instance carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): the start marker (TEXTURE.199 record 10 in
///         the start block, the one FALL.EXE creates), the start block (the MAPS.BSA slot whose start flag is set) and the
///         other blocks, on by default; the models, the models that chain an action record (doors, levers and moving
///         parts carry one) and the flats, on by default; then, off by default, the editor flats (TEXTURE.199, drawn by the
///         game only under its <c>marker</c> option), the lights, the objects in object lists FALL.EXE never loads (the
///         78 retail models the scene keeps as native rows, possible cut content), and the models FALL.EXE creates and
///         deletes again in a block off the dungeon's grid origin (a 703 or 704 reference slot, the slot text 70300 alone
///         on retail; the scene keeps them as native rows too). The start marker is white, the rest use the World tab's
///         category palette (<see cref="DaggerfallWorldLegend.Swatch" />).
///     </para>
///     <para>
///         <b>Laid in the top views</b> (<see cref="IsDrawnByTopView" />): the models, the models with an action and the
///         flats are the categories whose objects the top views' surface sets hold (the loaded models in the dungeon's
///         composed geometry, every non-editor flat laid as its sprite, <see cref="DaggerfallTopViewFlats" />). That is not
///         "always visible": "All" keeps the highest surface, so an object under a higher storey's floor is covered, and a
///         storey slice keeps only what lies below its cut, so an object above it is not in that slice; a flat whose
///         sprite does not resolve or whose size factor is 0 builds no quad. The start marker, the blocks, the editor
///         flats, the lights and the objects FALL.EXE never loads or deletes are in no top view.
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />, <c>WorldSceneInstance.Id</c>): the top byte is the category
///         ordinal plus one, bits 32 to 55 the MAPS.BSA block-table slot, the low 32 bits the object's ordinal over its block's
///         lists (<c>DaggerfallSceneObject.Ordinal</c>, the <c>k</c> of the scene's <c>block:slot/object:k</c> and
///         <c>block:slot/flat:k</c> placements), 0 for a block marker. The dungeon's composed geometry, the scene's one
///         instance, is <see cref="GeometryElement" /> (top byte 0x40). Identities are unique within a document and stable
///         across loads of the same install.
///     </para>
/// </remarks>
internal static class DaggerfallDungeonLegend
{
    /// <summary>TEXTURE.199 record 10 in the start block: where the game starts the player.</summary>
    public const int StartMarker = 0;

    /// <summary>The block whose slot carries MAPS.BSA's start flag.</summary>
    public const int StartBlock = 1;

    /// <summary>Every other used block slot.</summary>
    public const int Block = 2;

    /// <summary>Models without an action record.</summary>
    public const int Model = 3;

    /// <summary>Models that chain an action record.</summary>
    public const int ActionModel = 4;

    /// <summary>Flats other than the editor set.</summary>
    public const int Flat = 5;

    /// <summary>Editor flats (TEXTURE.199) other than the start marker.</summary>
    public const int EditorFlat = 6;

    /// <summary>Lights.</summary>
    public const int Light = 7;

    /// <summary>Objects in object lists FALL.EXE never loads.</summary>
    public const int Unloaded = 8;

    /// <summary>Models FALL.EXE deletes off the dungeon's grid origin (a 703 or 704 reference slot).</summary>
    public const int Deleted = 9;

    /// <summary>The element identity of a dungeon's composed geometry, its scene's one instance.</summary>
    public const ulong GeometryElement = 0x4000_0000_0000_0000UL;

    private const int SlotShift = 32;
    private const ulong SlotMask = 0x00FF_FFFF;
    private const ulong OrdinalMask = 0xFFFF_FFFF;

    /// <summary>
    ///     Whether a category's objects are laid in the top views' surface sets (see the type remarks): the models, the
    ///     models with an action and the flats. The dungeon map puts their markers in a layer the top views supersede.
    /// </summary>
    /// <param name="category">The legend ordinal.</param>
    /// <returns>True for <see cref="Model" />, <see cref="ActionModel" /> and <see cref="Flat" />.</returns>
    public static bool IsDrawnByTopView(int category)
    {
        return category is Model or ActionModel or Flat;
    }

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("daggerfall.dungeon.start-marker", "Start marker (TEXTURE.199 record 10)", Vector4.One),
        new MapCategory("daggerfall.dungeon.start-block", "Start block (MAPS.BSA start flag)",
            DaggerfallWorldLegend.Swatch(85)),
        new MapCategory("daggerfall.dungeon.block", "Blocks", DaggerfallWorldLegend.Swatch(250)),
        new MapCategory("daggerfall.dungeon.model", "Models", DaggerfallWorldLegend.Swatch(200)),
        new MapCategory("daggerfall.dungeon.action-model", "Models with an action", DaggerfallWorldLegend.Swatch(25)),
        new MapCategory("daggerfall.dungeon.flat", "Flats", DaggerfallWorldLegend.Swatch(145)),
        new MapCategory("daggerfall.dungeon.editor-flat", "Editor flats (TEXTURE.199)",
            DaggerfallWorldLegend.Swatch(320), visibleByDefault: false),
        new MapCategory("daggerfall.dungeon.light", "Lights", DaggerfallWorldLegend.Swatch(60),
            visibleByDefault: false),
        new MapCategory("daggerfall.dungeon.unloaded", "Not loaded by FALL.EXE", DaggerfallWorldLegend.Swatch(0),
            visibleByDefault: false),
        new MapCategory("daggerfall.dungeon.deleted", "Deleted by FALL.EXE off the grid origin",
            DaggerfallWorldLegend.Swatch(285), visibleByDefault: false)
    ]);

    /// <summary>The element identity of a block or object marker (see the type remarks).</summary>
    /// <param name="category">The legend ordinal.</param>
    /// <param name="slot">The block-table slot, below 2^24.</param>
    /// <param name="ordinal">The object ordinal in the block, or 0 for a block marker.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int category, int slot, int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, Legend.Categories.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(slot);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((ulong)slot, SlotMask);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        return ((ulong)(uint)(category + 1) << 56) | ((ulong)(uint)slot << SlotShift) | (uint)ordinal;
    }

    /// <summary>The category, slot and ordinal an identity carries, or false for one no marker of this legend carries.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="category">The legend ordinal on success.</param>
    /// <param name="slot">The block-table slot on success.</param>
    /// <param name="ordinal">The object ordinal on success.</param>
    /// <returns>True for a marker identity.</returns>
    public static bool TryDecode(ulong elementId, out int category, out int slot, out int ordinal)
    {
        category = (int)(elementId >> 56) - 1;
        slot = (int)((elementId >> SlotShift) & SlotMask);
        ordinal = (int)(elementId & OrdinalMask);
        return category >= 0 && category < Legend.Categories.Count && ordinal >= 0;
    }
}
