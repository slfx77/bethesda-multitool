using System.Numerics;
using BethesdaMultitool.Core.Formats;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     The marker categories of every Arena world map, and the element identities its markers and scene instances share.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): start points, doors, level transitions
///         (up and down), menu walls, building doors and city gates of a generated city (on by default), then locks, triggers,
///         targets and flats (off by default: dense, and useful only when looked for). Swatches follow the World tab's
///         category palette: start points white like its map markers, the rest OKLCH lightness 0.72 and chroma 0.22 on
///         spaced hues (<see cref="FormatRegistry.OklchToArgb" />).
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />, <c>WorldSceneInstance.Id</c>): the top byte is the category
///         ordinal plus one, then a 16-bit ordinal (a start point's MHDR slot, a lock, trigger or target's index in its
///         chunk, 0 for a voxel scan), the voxel row and the voxel column, 16 bits each. The level's voxel geometry, the one
///         scene instance, is <see cref="GeometryElement" /> (top byte 0x40). Identities are unique within a document and
///         stable across loads of the same data.
///     </para>
/// </remarks>
internal static class ArenaWorldLegend
{
    /// <summary>Start points (MHDR).</summary>
    public const int Start = 0;

    /// <summary>Door voxels (MAP1 0xB).</summary>
    public const int Door = 1;

    /// <summary>Walls textured with the .INF's <c>*LEVELUP</c> slot.</summary>
    public const int LevelUp = 2;

    /// <summary>Walls textured with the .INF's <c>*LEVELDOWN</c> slot.</summary>
    public const int LevelDown = 3;

    /// <summary>Walls textured with a <c>*MENU</c> slot.</summary>
    public const int Menu = 4;

    /// <summary>A generated city's doors that open an interior (or whose handler does nothing).</summary>
    public const int BuildingDoor = 5;

    /// <summary>A generated city's gates, whose handler leaves the city.</summary>
    public const int CityGate = 6;

    /// <summary>Locks (LOCK).</summary>
    public const int Lock = 7;

    /// <summary>Triggers (TRIG).</summary>
    public const int Trigger = 8;

    /// <summary>Targets (TARG).</summary>
    public const int Target = 9;

    /// <summary>Flats (MAP1 0x8).</summary>
    public const int Flat = 10;

    /// <summary>The element identity of a level's voxel geometry, its scene's one instance.</summary>
    public const ulong GeometryElement = 0x4000_0000_0000_0000UL;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("arena.start", "Start points", Vector4.One),
        new MapCategory("arena.door", "Doors", Swatch(250)),
        new MapCategory("arena.level-up", "Level up", Swatch(145)),
        new MapCategory("arena.level-down", "Level down", Swatch(60)),
        new MapCategory("arena.menu", "Menu walls", Swatch(320)),
        new MapCategory("arena.building-door", "Building doors", Swatch(200)),
        new MapCategory("arena.city-gate", "City gates", Swatch(25)),
        new MapCategory("arena.lock", "Locks", Swatch(90), visibleByDefault: false),
        new MapCategory("arena.trigger", "Triggers", Swatch(285), visibleByDefault: false),
        new MapCategory("arena.target", "Targets", Swatch(170), visibleByDefault: false),
        new MapCategory("arena.flat", "Flats", Swatch(120), visibleByDefault: false)
    ]);

    /// <summary>The element identity of a marker (see the type remarks).</summary>
    /// <param name="category">The legend ordinal.</param>
    /// <param name="ordinal">The marker's ordinal within its source list, 0 to 65,535.</param>
    /// <param name="column">The voxel column, 0 to 65,535.</param>
    /// <param name="row">The voxel row, 0 to 65,535.</param>
    /// <returns>The identity.</returns>
    public static ulong MarkerElement(int category, int ordinal, int column, int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, Legend.Categories.Count);
        return ((ulong)(uint)(category + 1) << 56) | ((ulong)(ushort)ordinal << 32) | ((ulong)(ushort)row << 16) |
               (ushort)column;
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}
