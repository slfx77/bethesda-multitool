using System.Numerics;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The element identities of a Daggerfall wilderness's scene instances and map markers, and its map legend.
/// </summary>
/// <remarks>
///     A scene instance or a pixel or plateau marker packs (category + 1) in its top byte, an index (the chunk, the city
///     block's slot or the pixel's slot) in bits 32 to 55 and an ordinal below, as <see cref="DaggerfallExteriorLegend.Element" />
///     packs its own; a location marker carries the location's DLOC FormID, as the world map's does
///     (<see cref="DaggerfallWorldLegend.Element" />), whose top 32 bits are zero, so the two never meet.
/// </remarks>
internal static class DaggerfallWildernessLegend
{
    /// <summary>The ground instance.</summary>
    public const int Ground = 0;

    /// <summary>A scenery chunk instance (index: the chunk).</summary>
    public const int Scenery = 1;

    /// <summary>A city block instance (index: the exterior slot).</summary>
    public const int CityBlock = 2;

    /// <summary>A location marker's legend ordinal (the marker's identity is the location's DLOC FormID).</summary>
    public const int Location = 3;

    /// <summary>A resident pixel's marker (index: the slot).</summary>
    public const int Pixel = 4;

    /// <summary>A flattened rectangle's marker (index: the slot).</summary>
    public const int Plateau = 5;

    private const int CategoryCount = 6;
    private const int IndexShift = 32;
    private const ulong IndexMask = 0x00FF_FFFF;
    private const ulong OrdinalMask = 0xFFFF_FFFF;

    private static readonly string[] Ids =
    [
        "daggerfall.wilderness.ground", "daggerfall.wilderness.scenery", "daggerfall.wilderness.city-block",
        "daggerfall.wilderness.location", "daggerfall.wilderness.pixel", "daggerfall.wilderness.plateau"
    ];

    private static readonly string[] Labels =
        ["Ground", "Scenery", "City block", "Locations", "Map pixels", "Flattened rectangles"];

    private static readonly Vector4[] Colors =
    [
        new(0.45f, 0.55f, 0.35f, 1f), new(0.25f, 0.6f, 0.3f, 1f), new(0.85f, 0.75f, 0.45f, 1f),
        new(0.95f, 0.85f, 0.2f, 1f), new(0.35f, 0.7f, 1f, 1f), new(1f, 0.45f, 0.35f, 1f)
    ];

    /// <summary>The map legend: one category per kind, in ordinal order.</summary>
    public static MapLegend Legend { get; } = new(Enumerable.Range(0, CategoryCount)
        .Select(static category => new MapCategory(Ids[category], Labels[category], Colors[category])).ToArray());

    /// <summary>A category's color.</summary>
    /// <param name="category">The ordinal.</param>
    /// <returns>The straight-alpha color.</returns>
    public static Vector4 Color(int category)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, CategoryCount);
        return Colors[category];
    }

    /// <summary>The identity of a scene instance or of a pixel or plateau marker (see the type remarks).</summary>
    /// <param name="category">The ordinal (not <see cref="Location" />, whose identity is the DLOC FormID).</param>
    /// <param name="index">The index, below 2^24.</param>
    /// <param name="ordinal">The ordinal, 0 or more.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int category, int index, int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, CategoryCount);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((ulong)index, IndexMask);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        return ((ulong)(uint)(category + 1) << 56) | ((ulong)(uint)index << IndexShift) | (uint)ordinal;
    }

    /// <summary>The category, index and ordinal an identity carries, or false for one this legend does not pack.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="category">The ordinal on success.</param>
    /// <param name="index">The index on success.</param>
    /// <param name="ordinal">The ordinal on success.</param>
    /// <returns>True for a packed identity.</returns>
    public static bool TryDecode(ulong elementId, out int category, out int index, out int ordinal)
    {
        category = (int)(elementId >> 56) - 1;
        index = (int)((elementId >> IndexShift) & IndexMask);
        ordinal = (int)(elementId & OrdinalMask);
        return category >= 0 && category < CategoryCount && ordinal >= 0;
    }
}
