using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     The five content kinds <c>scene convert --include</c> names (design section 3.8; cut-2 SCENE-3D plan, slice S0):
///     lights, markers, collision, editor and terrain. Every scene reader declares one default-off
///     <see cref="SceneLayerSet" /> per kind, in <see cref="All" /> order and with the stable identity
///     <see cref="LayerId" />, and leaves a set empty when its source has no such content, so an explicit layer selection
///     that names an included kind never fails on a document that lacks it (Shared's write plan refuses an unknown id).
/// </summary>
/// <remarks>
///     <para>
///         The convention is what lets the shell map <c>--include</c> onto Shared's <c>ModelLayerSelection</c> before any
///         document is read (<see cref="SceneLayerOptions" />): a scene document declares no layer set but these five, so an
///         explicit selection of the included kinds' ids keeps everything a default selection keeps (unlayered nodes are
///         always drawn; Shared <c>ModelGltfLayers</c> starts every unlayered root enabled) and adds the included kinds.
///         A scene reader that composes documents with their own layer sets breaks the convention and must not be
///         registered until Shared offers a "defaults plus these ids" selection (an ask recorded in the S0 report).
///     </para>
///     <para>
///         The kinds are the design's list, unchanged; their content arrives reader by reader (S1, Battlespire, has no
///         light, marker, collision, editor or terrain node: its lights stay native rows until SA-L1, so all five of its
///         sets are empty).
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

    /// <summary>The prefix of every include kind's layer-set identity.</summary>
    public const string LayerIdPrefix = "scene.";

    /// <summary>The <see cref="SceneLayerSet.SourceKind" /> every include kind's layer set declares.</summary>
    public const string SourceKind = "bmt.scene.include";

    /// <summary>The kinds in declaration order, the order every scene reader declares their layer sets in.</summary>
    public static IReadOnlyList<string> All { get; } = [Lights, Markers, Collision, Editor, Terrain];

    /// <summary>Whether a value is one of the five kinds (ordinal, lower case).</summary>
    /// <param name="value">The candidate kind.</param>
    /// <returns>True for a kind in <see cref="All" />.</returns>
    public static bool IsKind(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return All.Contains(value, StringComparer.Ordinal);
    }

    /// <summary>The stable layer-set identity of a kind: <c>scene.&lt;kind&gt;</c>.</summary>
    /// <param name="kind">One of the five kinds.</param>
    /// <returns>The identity.</returns>
    /// <exception cref="ArgumentException">The value is not a kind.</exception>
    public static string LayerId(string kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (!IsKind(kind))
        {
            throw new ArgumentException("'" + kind + "' is not a scene include kind (" + string.Join(", ", All) + ").",
                nameof(kind));
        }

        return LayerIdPrefix + kind;
    }

    /// <summary>
    ///     The five default-off layer sets of a scene document, in <see cref="All" /> order: each with its kind's identity,
    ///     its kind as the label, <see cref="SourceKind" /> and the members <paramref name="members" /> gives it (an empty set
    ///     for a kind the source does not produce).
    /// </summary>
    /// <param name="members">The node indices of each kind's content; called once per kind.</param>
    /// <returns>The five layer sets.</returns>
    public static IReadOnlyList<SceneLayerSet> CreateLayerSets(Func<string, IEnumerable<int>> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        var sets = new List<SceneLayerSet>(All.Count);
        foreach (var kind in All)
        {
            sets.Add(new SceneLayerSet(LayerId(kind), kind, members(kind), false, SourceKind));
        }

        return sets.AsReadOnly();
    }
}
