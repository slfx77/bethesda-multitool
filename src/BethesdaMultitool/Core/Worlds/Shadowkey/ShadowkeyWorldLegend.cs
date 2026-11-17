using System.Numerics;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     The marker categories of every Shadowkey zone map, and the element identities its markers and scene instance carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): the <c>.zon</c> trigger rectangles, the
///         <c>.pth</c> path points, then the <c>.ent</c> placements by the kind column of the <c>entities.txt</c> row their
///         id names (<see cref="ShadowkeyEntityDef.Kind" />, whose names were measured from the scripts each kind points at):
///         monsters and NPCs (2), merchants (7), doors (11), trapped doors and chests (12), loot containers (8), traps (10),
///         items (3 loose item, 4 weapon, 5 spell, 6 armour, 9 consumable, 14 spell upgrade scroll, 15 shield, 16 special
///         weapon), static props (1, off by default: 5,465 of the 8,258 retail placements), any other kind, and placements
///         whose id <c>entities.txt</c> does not hold; then (2026-10-28) the player start (the <c>.ent</c> id-1 rows, 42
///         retail, whatever kind their id names) and the arrivals the scripts store (<c>SetCameraStart</c>, 49 retail),
///         then the effects a level script's Init creates (<c>Level.CreateEffect</c>: 13 retail, in crypt1 and twilite;
///         the category is in every zone's legend).
///         Swatches follow the World tab's category palette: OKLCH lightness 0.72 and chroma 0.22 on spaced hues
///         (<see cref="FormatRegistry.OklchToArgb" />).
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />, <c>WorldSceneInstance.Id</c>) name the source row, not the
///         category, so they stay stable if a kind moves between categories: the top byte is the family (1 an <c>.ent</c>
///         row, 2 a <c>.zon</c> row, 3 a <c>.pth</c> point, 4 an arrival into the zone, 5 an effect the level script's Init
///         creates), the low 56 bits the row's ordinal in its file (an arrival's in the zone's arrival list, an effect's
///         among the Init's Level.CreateEffect calls), or for a path point its path's ordinal above bit 24 and
///         the point's ordinal below. A placed row's scene instance carries its marker's identity, so one selection holds
///         across 2D and 3D; the zone's geometry, the scene's first instance, is <see cref="GeometryElement" /> (top byte
///         0x40). Identities are unique within a document and stable across loads of the same files.
///     </para>
/// </remarks>
internal static class ShadowkeyWorldLegend
{
    /// <summary>The <c>.zon</c> trigger rectangles.</summary>
    public const int Trigger = 0;

    /// <summary>The <c>.pth</c> path points.</summary>
    public const int PathPoint = 1;

    /// <summary>Monsters and NPCs (kind 2).</summary>
    public const int Creature = 2;

    /// <summary>Merchants (kind 7).</summary>
    public const int Merchant = 3;

    /// <summary>Doors (kind 11).</summary>
    public const int Door = 4;

    /// <summary>Trapped doors and chests (kind 12).</summary>
    public const int TrappedDoorOrChest = 5;

    /// <summary>Loot containers (kind 8).</summary>
    public const int Container = 6;

    /// <summary>Traps (kind 10).</summary>
    public const int Trap = 7;

    /// <summary>Items: kinds 3, 4, 5, 6, 9, 14, 15 and 16.</summary>
    public const int Item = 8;

    /// <summary>Static props (kind 1).</summary>
    public const int Prop = 9;

    /// <summary>Any other kind.</summary>
    public const int OtherKind = 10;

    /// <summary>Placements whose id <c>entities.txt</c> does not hold.</summary>
    public const int Unresolved = 11;

    /// <summary>The player start: the <c>.ent</c> rows with entity id 1 (InitLevel places the camera at the last).</summary>
    public const int PlayerStart = 12;

    /// <summary>The arrivals the scripts store (<c>GetPlayer().SetCameraStart</c> after a level load).</summary>
    public const int Arrival = 13;

    /// <summary>The effects a level script's Init creates (<c>Level.CreateEffect</c>), drawn or not.</summary>
    public const int Effect = 14;

    /// <summary>The family of an <c>.ent</c> row.</summary>
    public const int PlacementFamily = 1;

    /// <summary>The family of a <c>.zon</c> row.</summary>
    public const int TriggerFamily = 2;

    /// <summary>The family of a <c>.pth</c> point.</summary>
    public const int PathFamily = 3;

    /// <summary>The family of an arrival into the zone (ordinal: its index in the zone's arrival list).</summary>
    public const int ArrivalFamily = 4;

    /// <summary>
    ///     The family of an effect a level script's Init creates (ordinal: its index among the Init's Level.CreateEffect
    ///     calls).
    /// </summary>
    public const int EffectFamily = 5;

    /// <summary>The element identity of a zone's composed geometry, its scene's one instance.</summary>
    public const ulong GeometryElement = 0x4000_0000_0000_0000UL;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;
    private const int PointBits = 24;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("shadowkey.trigger", "Trigger zones (.zon)", Swatch(85)),
        new MapCategory("shadowkey.path", "Path points (.pth)", Swatch(320)),
        new MapCategory("shadowkey.creature", "Monsters and NPCs", Swatch(25)),
        new MapCategory("shadowkey.merchant", "Merchants", Swatch(145)),
        new MapCategory("shadowkey.door", "Doors", Swatch(250)),
        new MapCategory("shadowkey.trapped", "Trapped doors and chests", Swatch(0)),
        new MapCategory("shadowkey.container", "Loot containers", Swatch(60)),
        new MapCategory("shadowkey.trap", "Traps", Swatch(345)),
        new MapCategory("shadowkey.item", "Items", Swatch(200)),
        new MapCategory("shadowkey.prop", "Static props", Swatch(170), visibleByDefault: false),
        new MapCategory("shadowkey.other", "Other kinds", Swatch(285)),
        new MapCategory("shadowkey.unresolved", "Unresolved placements", Swatch(110)),
        new MapCategory("shadowkey.start", "Player start (.ent entity id 1)", Swatch(225)),
        new MapCategory("shadowkey.arrival", "Arrivals (SetCameraStart)", Swatch(300)),
        new MapCategory("shadowkey.effect", ShadowkeyLevelEffects.Label, Swatch(42))
    ]);

    /// <summary>The legend category of an <c>entities.txt</c> kind (see the type remarks).</summary>
    /// <param name="kind">The kind column, or null for a placement whose id the table does not hold.</param>
    /// <returns>The legend ordinal.</returns>
    public static int Category(int? kind)
    {
        return kind switch
        {
            null => Unresolved,
            1 => Prop,
            2 => Creature,
            7 => Merchant,
            8 => Container,
            10 => Trap,
            11 => Door,
            12 => TrappedDoorOrChest,
            3 or 4 or 5 or 6 or 9 or 14 or 15 or 16 => Item,
            _ => OtherKind
        };
    }

    /// <summary>
    ///     The name of an <c>entities.txt</c> kind, as <see cref="ShadowkeyEntityDef.Kind" /> records it (measured from the
    ///     scripts each kind points at), or null for a value retail does not use.
    /// </summary>
    /// <param name="kind">The kind column.</param>
    /// <returns>The name, or null.</returns>
    public static string? KindName(int kind)
    {
        return kind switch
        {
            1 => "static prop",
            2 => "monster or NPC",
            3 => "loose item",
            4 => "weapon",
            5 => "spell",
            6 => "armour",
            7 => "merchant",
            8 => "loot container",
            9 => "consumable",
            10 => "trap",
            11 => "door",
            12 => "trapped door or chest",
            14 => "spell upgrade scroll",
            15 => "shield",
            16 => "special weapon",
            _ => null
        };
    }

    /// <summary>The element identity of a row.</summary>
    /// <param name="family">The family (<see cref="PlacementFamily" /> to <see cref="EffectFamily" />).</param>
    /// <param name="ordinal">The row's ordinal in its file, below 2^56.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int family, long ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(family, PlacementFamily);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(family, EffectFamily);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((ulong)ordinal, OrdinalMask);
        return ((ulong)(uint)family << 56) | (ulong)ordinal;
    }

    /// <summary>The element identity of a path point.</summary>
    /// <param name="path">The path's ordinal in the <c>.pth</c>.</param>
    /// <param name="point">The point's ordinal in its path, below 2^24.</param>
    /// <returns>The identity.</returns>
    public static ulong PathElement(int path, int point)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(path);
        ArgumentOutOfRangeException.ThrowIfNegative(point);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(point, 1 << PointBits);
        return Element(PathFamily, ((long)path << PointBits) | (long)point);
    }

    /// <summary>The family and ordinal an identity carries, or false for one no marker of this legend carries.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="family">The family on success.</param>
    /// <param name="ordinal">The row ordinal on success.</param>
    /// <returns>True for a marker identity.</returns>
    public static bool TryDecode(ulong elementId, out int family, out long ordinal)
    {
        family = (int)(elementId >> 56);
        ordinal = (long)(elementId & OrdinalMask);
        return family is >= PlacementFamily and <= EffectFamily;
    }

    /// <summary>A path ordinal's path and point.</summary>
    /// <param name="ordinal">The ordinal <see cref="TryDecode" /> returned for a path point.</param>
    /// <returns>The path and point ordinals.</returns>
    public static (int Path, int Point) SplitPath(long ordinal)
    {
        return ((int)(ordinal >> PointBits), (int)(ordinal & ((1 << PointBits) - 1)));
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}
