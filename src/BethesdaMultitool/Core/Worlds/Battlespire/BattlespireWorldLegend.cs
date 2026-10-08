using System.Numerics;
using BethesdaMultitool.Core.Formats;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     The marker categories of every Battlespire level map, and the element identities its markers and scene instance carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below): first the nine kinds of FLAD that GAME.EXE's
///         BS6 loader turns into markers it never draws (object type 0x22, <see cref="Bs6FlatRules.MarkerRules" />, in the
///         order the loader tests them: start, rstart, bstart, restart, trigger, stuff, monster1, monster2, user), each named
///         by the loader's test, not by a decoded meaning; then the FLADs GAME.EXE draws, on by default; then, off by default
///         because they are dense, the OBJD mesh placements and the LITD lights. Swatches follow the World tab's category
///         palette: the start markers white, the rest OKLCH lightness 0.72 and chroma 0.22 on spaced hues
///         (<see cref="FormatRegistry.OklchToArgb" />); the hues carry no meaning.
///     </para>
///     <para>
///         Element identities (<see cref="MapMarker.Id" />, <c>WorldSceneInstance.Id</c>): the top byte is the category
///         ordinal plus one, the low 56 bits the row's ordinal in its group (the FLAD ordinal in FLAS for a marker or a drawn
///         flat, the OBJD ordinal in OBJS for a placement, the LITD ordinal in LITS for a light: the reader's
///         <c>flat:k</c> and <c>object:k</c> numbering). The level's composed geometry, the scene's one instance, is
///         <see cref="GeometryElement" /> (top byte 0x40). Identities are unique within a document and stable across loads
///         of the same level.
///     </para>
/// </remarks>
internal static class BattlespireWorldLegend
{
    /// <summary>The number of marker kinds, the first categories (<see cref="Bs6FlatRules.MarkerRules" />).</summary>
    public const int MarkerKinds = 9;

    /// <summary>The FLADs GAME.EXE draws as flats (object type 0x21).</summary>
    public const int DrawnFlat = MarkerKinds;

    /// <summary>The OBJD mesh placements.</summary>
    public const int Placement = MarkerKinds + 1;

    /// <summary>The LITD lights.</summary>
    public const int Light = MarkerKinds + 2;

    /// <summary>The element identity of a level's composed geometry, its scene's one instance.</summary>
    public const ulong GeometryElement = 0x4000_0000_0000_0000UL;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = CreateLegend();

    /// <summary>The category of a marker kind: its position in the loader's test order.</summary>
    /// <param name="rule">The marker test a FLAD matched.</param>
    /// <returns>The legend ordinal.</returns>
    /// <exception cref="ArgumentException">The rule is not one of the loader's nine.</exception>
    public static int MarkerCategory(Bs6FlatMarkerRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var rules = Bs6FlatRules.MarkerRules;
        for (var k = 0; k < rules.Count; k++)
        {
            if (string.Equals(rules[k].Name, rule.Name, StringComparison.Ordinal))
            {
                return k;
            }
        }

        throw new ArgumentException("The rule is not one of GAME.EXE's marker tests.", nameof(rule));
    }

    /// <summary>The element identity of a row (see the type remarks).</summary>
    /// <param name="category">The legend ordinal.</param>
    /// <param name="ordinal">The row's ordinal in its group, below 2^56.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int category, long ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, Legend.Categories.Count);
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((ulong)ordinal, OrdinalMask);
        return ((ulong)(uint)(category + 1) << 56) | (ulong)ordinal;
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

    private static MapLegend CreateLegend()
    {
        var rules = Bs6FlatRules.MarkerRules;
        if (rules.Count != MarkerKinds)
        {
            throw new InvalidOperationException("GAME.EXE's marker tests and the Battlespire legend disagree.");
        }

        var categories = new List<MapCategory>(MarkerKinds + 3);
        foreach (var rule in rules)
        {
            categories.Add(new MapCategory("battlespire.marker." + rule.Name, rule.Name + " markers",
                MarkerSwatch(rule.Name)));
        }

        categories.Add(new MapCategory("battlespire.flat", "Drawn flats", Swatch(120)));
        categories.Add(new MapCategory("battlespire.placement", "Placed meshes (OBJD)", Swatch(170),
            visibleByDefault: false));
        categories.Add(new MapCategory("battlespire.light", "Lights (LITD)", Swatch(95), visibleByDefault: false));
        return new MapLegend(categories);
    }

    /// <summary>A marker kind's swatch: white for start, else a spaced hue (no meaning attached).</summary>
    private static Vector4 MarkerSwatch(string kind)
    {
        return kind switch
        {
            "start" => Vector4.One,
            "rstart" => Swatch(25),
            "bstart" => Swatch(250),
            "restart" => Swatch(145),
            "trigger" => Swatch(60),
            "stuff" => Swatch(85),
            "monster1" => Swatch(320),
            "monster2" => Swatch(290),
            _ => Swatch(200)
        };
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}
