using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>What the flats of one level built (<see cref="ArenaSceneFlats.Place" />).</summary>
/// <param name="Nodes">One billboard node per drawn flat, in declaration order; the level's node lists them as children.</param>
/// <param name="Census">The level's flat census.</param>
/// <param name="Rows">The level's <c>bmt.arena.flats</c> row and, when it marks any, its <c>bmt.arena.flats.markers</c> row.</param>
internal sealed record ArenaSceneFlatLevel(
    IReadOnlyList<SceneNode> Nodes,
    ArenaSceneFlatCensus Census,
    IReadOnlyList<SceneNativeState> Rows);

/// <summary>The flat census of a level or a document: every declaration and what became of it.</summary>
internal sealed class ArenaSceneFlatCensus
{
    /// <summary>Flat declarations: MAP1 type-8 words and FLOR words with a low byte.</summary>
    public int Declared { get; set; }

    /// <summary>Flats drawn as billboards.</summary>
    public int Drawn { get; set; }

    /// <summary>Drawn flats whose image is an .IMG.</summary>
    public int Static { get; set; }

    /// <summary>Drawn flats whose image is a .DFA (frame 0 drawn).</summary>
    public int Animated { get; set; }

    /// <summary>MAP1 flats converted to entities (ITEM[32..81]).</summary>
    public int Entities { get; set; }

    /// <summary>MAP1 type-8 words carrying bit 0x0200 in the file.</summary>
    public int EntityHooks { get; set; }

    /// <summary>FLOR flats the level change deletes (ITEM[32..95]).</summary>
    public int FloorDeleted { get; set; }

    /// <summary>Flats that draw nothing: an index past the list, a missing file, not a flat image.</summary>
    public int Unresolved { get; set; }

    /// <summary>Drawn flats without an image (white): the pixels or the palette did not resolve.</summary>
    public int Untextured { get; set; }

    /// <summary>Drawn flats four times their texels (F bit 2).</summary>
    public int Quadrupled { get; set; }

    /// <summary>Drawn flats twice their texels (F bit 6 on an .IMG).</summary>
    public int Doubled { get; set; }

    /// <summary>Drawn flats whose F bit 6 the .DFA path ignores.</summary>
    public int DoubleIgnored { get; set; }

    /// <summary>Drawn flats whose Y byte is above 0: drawn in game only while the eye is below floor level.</summary>
    public int BelowFloor { get; set; }

    /// <summary>Drawn puddles (F bit 1): a screen-space reflection in game.</summary>
    public int Puddles { get; set; }

    /// <summary>Drawn flats with F bit 4 (the untraced alternative blitter).</summary>
    public int Translucent { get; set; }

    /// <summary>Drawn flats with F bit 5 (the *CEILING height added to the anchor).</summary>
    public int CeilingHung { get; set; }

    /// <summary>Drawn flats with F bit 0, which block movement in game.</summary>
    public int Colliders { get; set; }

    /// <summary>Drawn flats with an S light (radius S &lt;&lt; 8).</summary>
    public int Lights { get; set; }

    /// <summary>Drawn flats with an unlit material (F bit 3, or an exterior by day in clear weather).</summary>
    public int Unlit { get; set; }

    /// <summary>Drawn flats the game shades by one light level, which take the lit material.</summary>
    public int Lit { get; set; }

    /// <summary>City lamps drawn in the day state (0x801D drawn as flat 30).</summary>
    public int DayLamps { get; set; }

    /// <summary>MAP1 type-8 words whose high byte is not 0x80 (the light builder 0000:081A takes only 0x80).</summary>
    public int OtherHighBytes { get; set; }

    /// <summary>Adds another census to this one.</summary>
    /// <param name="other">The census to add.</param>
    public void Add(ArenaSceneFlatCensus other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Declared += other.Declared;
        Drawn += other.Drawn;
        Static += other.Static;
        Animated += other.Animated;
        Entities += other.Entities;
        EntityHooks += other.EntityHooks;
        FloorDeleted += other.FloorDeleted;
        Unresolved += other.Unresolved;
        Untextured += other.Untextured;
        Quadrupled += other.Quadrupled;
        Doubled += other.Doubled;
        DoubleIgnored += other.DoubleIgnored;
        BelowFloor += other.BelowFloor;
        Puddles += other.Puddles;
        Translucent += other.Translucent;
        CeilingHung += other.CeilingHung;
        Colliders += other.Colliders;
        Lights += other.Lights;
        Unlit += other.Unlit;
        Lit += other.Lit;
        DayLamps += other.DayLamps;
        OtherHighBytes += other.OtherHighBytes;
    }

    /// <summary>The census as a row object.</summary>
    /// <returns>The object.</returns>
    public JsonObject ToJson()
    {
        return new JsonObject
        {
            ["declared"] = Declared,
            ["drawn"] = Drawn,
            ["static"] = Static,
            ["animated"] = Animated,
            ["entities"] = Entities,
            ["entityHooks"] = EntityHooks,
            ["floorDeleted"] = FloorDeleted,
            ["unresolved"] = Unresolved,
            ["untextured"] = Untextured,
            ["quadrupled"] = Quadrupled,
            ["doubled"] = Doubled,
            ["doubleIgnored"] = DoubleIgnored,
            ["belowFloor"] = BelowFloor,
            ["puddles"] = Puddles,
            ["translucent"] = Translucent,
            ["ceilingHung"] = CeilingHung,
            ["colliders"] = Colliders,
            ["lights"] = Lights,
            ["unlit"] = Unlit,
            ["lit"] = Lit,
            ["dayLamps"] = DayLamps,
            ["otherHighBytes"] = OtherHighBytes
        };
    }
}
