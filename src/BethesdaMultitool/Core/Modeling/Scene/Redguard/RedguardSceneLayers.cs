using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The Redguard scene's layer sets and the include-semantics restriction the S0 shell imposes
///     (<see cref="SceneLayerKinds" />): <c>scene convert --include</c> becomes an EXPLICIT layer selection of the included
///     kinds' ids, plus the default-on <c>scene.ceilings</c>, before any document is read (<see cref="SceneLayerOptions" />),
///     and an explicit selection turns off every other declared layer set, so a scene reader may declare no layer set but
///     the six conventional kinds, or an include would hide authored default-on content.
/// </summary>
/// <remarks>
///     <para>
///         Why this reader meets the restriction without a "defaults plus included" selection, from the code: the
///         composed document's layer sets are exactly the placed documents' layer sets, copied once per placement (Shared
///         <c>ModelCompositionBuilder.Append</c>), and none of the documents this reader places declares one: the XnGine
///         <c>.3D</c> reader builds its document without layer sets (<c>XnGineModelReader.Read</c>), the <c>.3DC</c> reader
///         likewise (<c>Redguard3DcModelReader.Read</c>: one node, one scene, a pose clip, no layer set), and the flat
///         quads and the terrain are built here without one (<see cref="RedguardSceneFlats" />,
///         <see cref="RedguardSceneTerrain" />). The reader then adds only the six conventional sets: the five include
///         sets, default-off, and the default-on ceilings set, empty (a map's ceilings are part of its placed meshes).
///     </para>
///     <para>
///         The proof is also enforced: <see cref="RequireNoSourceLayerSets" /> refuses a composition that carries any layer
///         set, so a future placed reader that adds one (a LOD or variant group) fails loudly here instead of making
///         <c>--include</c> hide its default-on members. Lifting that needs Shared's "defaults plus these ids" selection or
///         an S0 change, not a change here.
///     </para>
/// </remarks>
internal static class RedguardSceneLayers
{
    /// <summary>The refusal message of a composition that carries a placed document's layer set.</summary>
    public const string RestrictionMessage =
        "A placed document declares its own layer set, which an explicit --include selection would turn off: the scene " +
        "include convention admits only the six conventional sets (SceneLayerKinds) until a 'defaults plus included' " +
        "layer selection exists.";

    /// <summary>Refuses a composed document that carries any layer set (see the type remarks).</summary>
    /// <param name="composed">The composition's document, before the include sets are added.</param>
    /// <exception cref="NotSupportedException">A placed document brought a layer set of its own.</exception>
    public static void RequireNoSourceLayerSets(ModelDocument composed)
    {
        ArgumentNullException.ThrowIfNull(composed);
        if (composed.LayerSets.Count != 0)
        {
            throw new NotSupportedException(RestrictionMessage + " First: '" + composed.LayerSets[0].Id + "'.");
        }
    }

    /// <summary>
    ///     The six conventional sets (<see cref="SceneLayerKinds.CreateLayerSets" />): the terrain placement's nodes in
    ///     <c>scene.terrain</c>, and the lights, markers, collision and editor sets empty, because this reader keeps lights,
    ///     markers and collision spheres as native rows until Shared's SceneLight and SceneMarker exist and the RGM declares
    ///     no editor-only geometry; the default-on ceilings set is empty, a map's ceilings being part of its placed meshes.
    /// </summary>
    /// <param name="terrainMembers">The composed node indices of the terrain placement (empty without terrain).</param>
    /// <returns>The six layer sets, in <see cref="SceneLayerKinds.All" /> order.</returns>
    public static IReadOnlyList<SceneLayerSet> Create(IReadOnlyList<int> terrainMembers)
    {
        ArgumentNullException.ThrowIfNull(terrainMembers);
        return SceneLayerKinds.CreateLayerSets(kind =>
            string.Equals(kind, SceneLayerKinds.Terrain, StringComparison.Ordinal) ? terrainMembers : Array.Empty<int>());
    }
}
