using System.Globalization;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     One RMB block as a scene places it: a block read alone (no cell, grid cell 0, 0) or one cell of a location's layout
///     (<see cref="DaggerfallRmbSceneLayout" />) at its grid cell. A location that uses one block at several cells places the
///     same parsed block once per cell.
/// </summary>
/// <param name="Cell">The layout cell's index, or null for a block read alone.</param>
/// <param name="Block">The parsed block.</param>
/// <param name="Column">The grid column (applied as +4096 X).</param>
/// <param name="Row">The grid row (applied NEGATED as -4096 Z).</param>
/// <param name="GroundShifted">
///     Whether FALL.EXE's stamp writes the block's ground and scenery one tile row south, dropping its RMB row 15
///     (<see cref="DaggerfallRmbSceneGround.ShiftsGround" /> of its far edge; the northmost row of a location with 8 block
///     rows): the caller's to say, as a block states neither its location nor its row. The models and flats do not move.
/// </param>
internal sealed record DaggerfallRmbScenePlacedBlock(
    int? Cell,
    DaggerfallRmbSceneBlock Block,
    int Column,
    int Row,
    bool GroundShifted = false)
{
    /// <summary>The identity prefix of every placement this block makes: empty alone, <c>block:&lt;cell&gt;/</c> in a location.</summary>
    public string IdentityPrefix => Cell is { } cell
        ? "block:" + cell.ToString(CultureInfo.InvariantCulture) + "/"
        : string.Empty;

    /// <summary>The placement identity of one of this block's objects.</summary>
    /// <param name="entry">An object of the block.</param>
    /// <returns>The prefix followed by the object's local identity.</returns>
    public string Identity(DaggerfallRmbSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return IdentityPrefix + entry.LocalIdentity;
    }
}

/// <summary>
///     One placed block with every object's resolution (<see cref="DaggerfallRmbSceneReading" />), indexed by the object's
///     ordinal (<see cref="DaggerfallRmbSceneObject.Ordinal" />).
/// </summary>
/// <param name="Placed">The placed block.</param>
/// <param name="Meshes">Per object: the mesh of a model, else null.</param>
/// <param name="Flats">Per object: the sprite of a drawn flat (the block's own or a sub-block's), else null.</param>
/// <param name="FlatPlans">Per object: what FALL.EXE does with a flat (<see cref="DaggerfallRmbSceneFlatPlan" />), else null.</param>
/// <param name="Scenery">
///     The scenery cells FALL.EXE draws a nature flat at, in cell order, each at the map vertex the stamp writes it to
///     (<see cref="DaggerfallRmbSceneGround" />).
/// </param>
/// <param name="GroundDrawn">Whether the scene's ground document draws this block's tiles.</param>
/// <param name="GroundReason">Why the block's drawable tiles are not drawn, or null.</param>
internal sealed record DaggerfallRmbSceneResolvedBlock(
    DaggerfallRmbScenePlacedBlock Placed,
    IReadOnlyList<DaggerfallSceneMesh?> Meshes,
    IReadOnlyList<DaggerfallSceneFlat?> Flats,
    IReadOnlyList<DaggerfallRmbSceneFlatPlan?> FlatPlans,
    IReadOnlyList<DaggerfallRmbSceneScenery> Scenery,
    bool GroundDrawn,
    string? GroundReason)
{
    /// <summary>Whether the object at an ordinal is placed (a resolved mesh or sprite).</summary>
    /// <param name="ordinal">The object ordinal.</param>
    /// <returns>True when the object is placed.</returns>
    public bool IsPlaced(int ordinal)
    {
        return Meshes[ordinal] is { IsResolved: true } || Flats[ordinal] is { IsResolved: true };
    }

    /// <summary>The placement identity of one of this block's scenery flats.</summary>
    /// <param name="scenery">A scenery cell of the block.</param>
    /// <returns>The block's identity prefix followed by <c>scenery:&lt;index&gt;</c>.</returns>
    public string Identity(DaggerfallRmbSceneScenery scenery)
    {
        ArgumentNullException.ThrowIfNull(scenery);
        return Placed.IdentityPrefix + scenery.LocalIdentity;
    }
}

/// <summary>A scene's inputs to the RMB read (<see cref="DaggerfallRmbSceneReading" />), beside the read context.</summary>
/// <param name="FormatId">The reader's format id.</param>
/// <param name="Name">The scene's display name.</param>
/// <param name="Sha256">The source's SHA-256 (a block's own, or a location layout's, see <see cref="DaggerfallRmbSceneLayout" />).</param>
/// <param name="Placed">Every placed block.</param>
/// <param name="BlocksAreTheSource">True when the one block is the item itself (its bytes are not counted twice).</param>
/// <param name="BlockOccurrences">Each distinct block's occurrence (the companion that served it); absent means the item.</param>
/// <param name="Climate">The climate set the scene's climate-dependent textures come from (<see cref="DaggerfallRmbClimate" />).</param>
/// <param name="ObjectsOnly">
///     Whether the scene places the blocks' models and flats alone, neither their ground nor their scenery: a Daggerfall
///     wilderness draws both from its terrain, into which FALL.EXE's city stamp wrote them (sub_88551).
/// </param>
internal sealed record DaggerfallRmbSceneInputs(
    string FormatId,
    string Name,
    string Sha256,
    IReadOnlyList<DaggerfallRmbScenePlacedBlock> Placed,
    bool BlocksAreTheSource,
    IReadOnlyDictionary<DaggerfallRmbSceneBlock, ModelSourceItem> BlockOccurrences,
    DaggerfallRmbClimate Climate,
    bool ObjectsOnly = false);
