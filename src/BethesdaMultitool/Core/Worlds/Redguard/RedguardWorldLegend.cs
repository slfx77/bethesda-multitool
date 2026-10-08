using System.Numerics;
using BethesdaMultitool.Core.Formats;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     The marker categories of every Redguard world map, and the element identities its markers and scene instance carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): WORLD.INI's start marker, the MPMK markers
///         (the table <c>start_marker</c> indexes, where a world change puts the player), the MPOB entries and exits
///         (<c>ENT*</c>, <c>EXT*</c>), the MPOB world-entry markers (type 6, <c>X</c>, carrying a WORLD.INI world index) and
///         the MPOB objects (types 1 and 257), on by default; then, off by default because they are dense, the other MPOB
///         point markers (type 2: sound points, doors), particle emitters (type 3), light objects (type 4) and any other
///         MPOB type, the MPSO statics, the MPSF flats, the MPSL lights, the MPRP ropes and chains and the WDNM navigation
///         nodes. Swatches follow the World tab's category palette: the start white, the rest OKLCH lightness 0.72 and
///         chroma 0.22 on spaced hues (<see cref="FormatRegistry.OklchToArgb" />).
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />, <c>WorldSceneInstance.Id</c>): the top byte is the category
///         ordinal plus one, the low 56 bits the row's ordinal in its chunk (an MPMK slot, an MPOB, MPSO, MPSF, MPSL or MPRP
///         row), or for a navigation node its graph's ordinal above bit 24 and the node's ordinal below. The map's composed
///         geometry, the scene's one instance, is <see cref="GeometryElement" /> (top byte 0x40). Identities are unique
///         within a document and stable across loads of the same file.
///     </para>
/// </remarks>
internal static class RedguardWorldLegend
{
    /// <summary>WORLD.INI's <c>start_world</c> and <c>start_marker</c>: the MPMK slot the game starts in.</summary>
    public const int Start = 0;

    /// <summary>MPMK markers (used slots).</summary>
    public const int Marker = 1;

    /// <summary>MPOB type 2 markers named <c>ENT*</c> or <c>EXT*</c>.</summary>
    public const int Entrance = 2;

    /// <summary>MPOB type 6 world-entry markers.</summary>
    public const int WorldEntry = 3;

    /// <summary>MPOB objects (types 1 and 257).</summary>
    public const int Object = 4;

    /// <summary>MPOB type 2 markers other than entries and exits (sound points, doors).</summary>
    public const int PointMarker = 5;

    /// <summary>MPOB type 3 particle emitters.</summary>
    public const int Emitter = 6;

    /// <summary>MPOB type 4 light objects.</summary>
    public const int LightObject = 7;

    /// <summary>MPOB rows of any other type.</summary>
    public const int OtherObject = 8;

    /// <summary>MPSO statics.</summary>
    public const int Static = 9;

    /// <summary>MPSF flats.</summary>
    public const int Flat = 10;

    /// <summary>MPSL lights.</summary>
    public const int Light = 11;

    /// <summary>MPRP ropes and chains.</summary>
    public const int Rope = 12;

    /// <summary>WDNM navigation nodes.</summary>
    public const int NavigationNode = 13;

    /// <summary>The element identity of a map's composed geometry, its scene's one instance.</summary>
    public const ulong GeometryElement = 0x4000_0000_0000_0000UL;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;
    private const int NodeBits = 24;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("redguard.start", "Start (WORLD.INI)", Vector4.One),
        new MapCategory("redguard.marker", "Markers (MPMK)", Swatch(85)),
        new MapCategory("redguard.entrance", "Entries and exits", Swatch(250)),
        new MapCategory("redguard.world-entry", "World entries", Swatch(320)),
        new MapCategory("redguard.object", "Objects", Swatch(200)),
        new MapCategory("redguard.point", "Sound points and doors", Swatch(145), visibleByDefault: false),
        new MapCategory("redguard.emitter", "Particle emitters", Swatch(25), visibleByDefault: false),
        new MapCategory("redguard.light-object", "Light objects", Swatch(60), visibleByDefault: false),
        new MapCategory("redguard.other-object", "Other objects", Swatch(0), visibleByDefault: false),
        new MapCategory("redguard.static", "Statics (MPSO)", Swatch(170), visibleByDefault: false),
        new MapCategory("redguard.flat", "Flats (MPSF)", Swatch(120), visibleByDefault: false),
        new MapCategory("redguard.light", "Lights (MPSL)", Swatch(95), visibleByDefault: false),
        new MapCategory("redguard.rope", "Ropes and chains", Swatch(40), visibleByDefault: false),
        new MapCategory("redguard.navigation", "Navigation nodes", Swatch(285))
    ]);

    /// <summary>The element identity of a row (see the type remarks).</summary>
    /// <param name="category">The legend ordinal.</param>
    /// <param name="ordinal">The row's ordinal in its chunk, below 2^56.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int category, long ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, Legend.Categories.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((ulong)ordinal, OrdinalMask);
        return ((ulong)(uint)(category + 1) << 56) | (ulong)ordinal;
    }

    /// <summary>The element identity of a navigation node.</summary>
    /// <param name="graph">The graph's ordinal in WDNM.</param>
    /// <param name="node">The node's ordinal in its graph, below 2^24.</param>
    /// <returns>The identity.</returns>
    public static ulong NavigationElement(int graph, int node)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(graph);
        ArgumentOutOfRangeException.ThrowIfNegative(node);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(node, 1 << NodeBits);
        return Element(NavigationNode, ((long)graph << NodeBits) | (long)node);
    }

    /// <summary>The category and ordinal an identity carries, or false for one no marker of this legend carries.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="category">The legend ordinal on success.</param>
    /// <param name="ordinal">The row ordinal on success.</param>
    /// <returns>True for a marker identity.</returns>
    public static bool TryDecode(ulong elementId, out int category, out long ordinal)
    {
        category = (int)(elementId >> 56) - 1;
        ordinal = (long)(elementId & OrdinalMask);
        return category >= 0 && category < Legend.Categories.Count;
    }

    /// <summary>A navigation ordinal's graph and node.</summary>
    /// <param name="ordinal">The ordinal <see cref="TryDecode" /> returned.</param>
    /// <returns>The graph and node ordinals.</returns>
    public static (int Graph, int Node) SplitNavigation(long ordinal)
    {
        return ((int)(ordinal >> NodeBits), (int)(ordinal & ((1 << NodeBits) - 1)));
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}
