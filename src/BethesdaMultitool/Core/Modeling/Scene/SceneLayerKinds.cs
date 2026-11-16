using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     The six content kinds of a scene document's conventional layer sets (design section 3.8; cut-2 SCENE-3D plan, slice
///     S0; ceilings since 2026-10-09): the five <c>scene convert --include</c> names, lights, markers, collision, editor and
///     terrain, each declared default-off, and ceilings, declared default-ON. Every scene reader declares one
///     <see cref="SceneLayerSet" /> per kind, in <see cref="All" /> order and with the stable identity
///     <see cref="LayerId" />, and leaves a set empty when its source has no such content, so an explicit layer selection
///     that names a conventional kind never fails on a document that lacks it (Shared's write plan refuses an unknown id).
/// </summary>
/// <remarks>
///     <para>
///         The convention is what lets the shell map <c>--include</c> onto Shared's <c>ModelLayerSelection</c> before any
///         document is read (<see cref="SceneLayerOptions" />): a scene document declares no layer set but these six, and
///         only <see cref="Ceilings" /> is default-on, so an explicit selection of the included kinds' ids plus
///         <c>scene.ceilings</c> keeps everything a default selection keeps (unlayered nodes are always drawn; Shared
///         <c>ModelGltfLayers</c> starts every unlayered root enabled) and adds the included kinds. A scene reader that
///         composes documents with their own layer sets breaks the convention and must not be registered until Shared
///         offers a "defaults plus these ids" selection (an ask recorded in the S0 report).
///     </para>
///     <para>
///         The include kinds are the design's list, unchanged; their content arrives reader by reader (S1, Battlespire, has
///         no light, marker, collision, editor or terrain node: its lights stay native rows until SA-L1, so all five of its
///         include sets are empty). The ceilings set holds the interior ceilings a scene draws over its rooms, the faces a
///         viewer's Layers toggle hides to look in from above: the Arena readers' ceiling nodes (the interior ceiling
///         <c>ArenaSceneAssembler</c> builds over every voxel that is not a solid wall), and the Oblivion PSP placement parts'
///         sky-dome models held by ordinary scene objects (<c>OblivionPspZoneModelParts</c>, psp-map-and-picking; the
///         viewer's split scene only, the whole-zone document leaves the set empty), and the Stormhold and Dawnstar map
///         reader's derived ceiling node (<c>TravelsSceneDocuments.CeilingNode</c>; the map's derived floor node is the
///         one member of the default-off terrain set); every other reader declares it empty, its ceilings being part
///         of its meshes. Shared's world view draws every non-exclusive set, so a default-on set
///         changes nothing it draws; the top views (Arena's, Oblivion PSP's) hide it.
///     </para>
/// </remarks>
internal static class SceneLayerKinds
{
    /// <summary>Placed lights.</summary>
    public const string Lights = "lights";

    /// <summary>Markers: spawn points, triggers, paths, doors and other non-drawing placements.</summary>
    public const string Markers = "markers";

    /// <summary>Collision previews.</summary>
    public const string Collision = "collision";

    /// <summary>Editor-only content: helpers and authoring geometry the game never draws.</summary>
    public const string Editor = "editor";

    /// <summary>Terrain the scene places beside its objects.</summary>
    public const string Terrain = "terrain";

    /// <summary>Interior ceilings: the faces over a scene's rooms that a view from above looks through. Default-on.</summary>
    public const string Ceilings = "ceilings";

    /// <summary>The prefix of every conventional kind's layer-set identity.</summary>
    public const string LayerIdPrefix = "scene.";

    /// <summary>
    ///     The <see cref="SceneLayerSet.SourceKind" /> every conventional layer set declares (the name predates the
    ///     default-on ceilings set, which declares it too).
    /// </summary>
    public const string SourceKind = "bmt.scene.include";

    /// <summary>The kinds in declaration order, the order every scene reader declares their layer sets in.</summary>
    public static IReadOnlyList<string> All { get; } = [Lights, Markers, Collision, Editor, Terrain, Ceilings];

    /// <summary>The default-off kinds <c>scene convert --include</c> names, in declaration order.</summary>
    public static IReadOnlyList<string> IncludeKinds { get; } = [Lights, Markers, Collision, Editor, Terrain];

    /// <summary>The default-on kinds, which every explicit selection the shell builds from <c>--include</c> keeps.</summary>
    public static IReadOnlyList<string> DefaultOnKinds { get; } = [Ceilings];

    /// <summary>Whether a value is one of the six kinds (ordinal, lower case).</summary>
    /// <param name="value">The candidate kind.</param>
    /// <returns>True for a kind in <see cref="All" />.</returns>
    public static bool IsKind(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return All.Contains(value, StringComparer.Ordinal);
    }

    /// <summary>Whether a value is one of the five kinds <c>--include</c> names (ordinal, lower case).</summary>
    /// <param name="value">The candidate kind.</param>
    /// <returns>True for a kind in <see cref="IncludeKinds" />.</returns>
    public static bool IsIncludeKind(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return IncludeKinds.Contains(value, StringComparer.Ordinal);
    }

    /// <summary>Whether a kind's layer set is declared default-on.</summary>
    /// <param name="kind">One of the six kinds.</param>
    /// <returns>True for a kind in <see cref="DefaultOnKinds" />.</returns>
    public static bool IsDefaultOn(string kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        return DefaultOnKinds.Contains(kind, StringComparer.Ordinal);
    }

    /// <summary>The stable layer-set identity of a kind: <c>scene.&lt;kind&gt;</c>.</summary>
    /// <param name="kind">One of the six kinds.</param>
    /// <returns>The identity.</returns>
    /// <exception cref="ArgumentException">The value is not a kind.</exception>
    public static string LayerId(string kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (!IsKind(kind))
        {
            throw new ArgumentException("'" + kind + "' is not a scene layer kind (" + string.Join(", ", All) + ").",
                nameof(kind));
        }

        return LayerIdPrefix + kind;
    }

    /// <summary>
    ///     The six layer sets of a scene document, in <see cref="All" /> order: each with its kind's identity, its kind as
    ///     the label, <see cref="SourceKind" />, default-on for <see cref="Ceilings" /> and default-off for the five include
    ///     kinds, and the members <paramref name="members" /> gives it (an empty set for a kind the source does not produce).
    /// </summary>
    /// <param name="members">The node indices of each kind's content; called once per kind.</param>
    /// <returns>The six layer sets.</returns>
    public static IReadOnlyList<SceneLayerSet> CreateLayerSets(Func<string, IEnumerable<int>> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var sets = new List<SceneLayerSet>(All.Count);
        foreach (var kind in All)
        {
            sets.Add(new SceneLayerSet(LayerId(kind), kind, members(kind), IsDefaultOn(kind), SourceKind));
        }

        return sets.AsReadOnly();
    }
}
