using System.Globalization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The map's placements through Shared's <see cref="ModelSceneComposer" /> (cut-2 SCENE-3D plan, slice S2), the
///     precedent of the Battlespire level scene: one placement per resolved MPSO static and MPOB object of its mesh's
///     placement-shape document (<see cref="RedguardSceneMeshes" />; an actor row's is the still of its rest frame,
///     RG-3DC R9), one per resolved MPSF flat of its key's quad
///     (<see cref="RedguardSceneFlats" />) and the terrain at identity (<see cref="RedguardSceneTerrain" />), each document
///     object placed again for every use, so the composer shares meshes, materials, images and palettes.
/// </summary>
/// <remarks>
///     <para>
///         Identities: <c>static:&lt;k&gt;</c>, <c>object:&lt;k&gt;</c> and <c>flat:&lt;k&gt;</c> for the k-th row of MPSO,
///         MPOB and MPSF (file order, 0-based, the rows' own ordinals), and <c>terrain</c>. The composer names each
///         placement's helper root after its identity, so a node's world transform is its placement's
///         (<see cref="RedguardSceneUnits" />) times the placed document's identity node.
///     </para>
///     <para>
///         Bounds, checked before composing: more than <see cref="ModelSceneComposer.MaximumPlacements" /> placements is
///         <see cref="NotSupportedException" />. Measured: ISLAND places 1,691 statics, 510 objects, 576 flats and its
///         terrain, 2,778 placements, and since RG-3DC its 172 actor stills too, 2,950 (design D-2; the largest map).
///     </para>
/// </remarks>
internal static class RedguardSceneComposition
{
    /// <summary>The identity prefix of a static placement.</summary>
    public const string StaticPrefix = "static:";

    /// <summary>The identity prefix of an object placement.</summary>
    public const string ObjectPrefix = "object:";

    /// <summary>The identity prefix of a flat placement.</summary>
    public const string FlatPrefix = "flat:";

    /// <summary>The identity of the terrain placement.</summary>
    public const string TerrainIdentity = "terrain";

    /// <summary>The placement identity of the k-th MPSO row.</summary>
    /// <param name="ordinal">The row ordinal.</param>
    /// <returns><c>static:&lt;k&gt;</c>.</returns>
    public static string StaticIdentity(int ordinal)
    {
        return StaticPrefix + ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The placement identity of the k-th MPOB row.</summary>
    /// <param name="ordinal">The row ordinal.</param>
    /// <returns><c>object:&lt;k&gt;</c>.</returns>
    public static string ObjectIdentity(int ordinal)
    {
        return ObjectPrefix + ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The placement identity of the k-th MPSF row.</summary>
    /// <param name="ordinal">The row ordinal.</param>
    /// <returns><c>flat:&lt;k&gt;</c>.</returns>
    public static string FlatIdentity(int ordinal)
    {
        return FlatPrefix + ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     The placements: every MPSO row whose mesh resolved, in row order, then every MPOB row whose mesh resolved,
    ///     then every MPSF row whose key resolved, then the terrain.
    /// </summary>
    /// <param name="source">The map's prepared source.</param>
    /// <param name="statics">Per MPSO row, its mesh resolution.</param>
    /// <param name="objects">Per MPOB row, its mesh resolution, or null for a row that names no mesh.</param>
    /// <param name="flats">Per MPSF row, its key resolution.</param>
    /// <param name="terrain">The terrain outcome.</param>
    /// <returns>The placements in composition order.</returns>
    public static IReadOnlyList<ModelScenePlacement> Placements(RedguardSceneSource source,
        IReadOnlyList<RedguardSceneMesh> statics, IReadOnlyList<RedguardSceneMesh?> objects,
        IReadOnlyList<RedguardSceneFlat> flats, RedguardSceneTerrainResult terrain)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(statics);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(flats);
        ArgumentNullException.ThrowIfNull(terrain);
        var placements = new List<ModelScenePlacement>();
        for (var k = 0; k < source.Statics.Count; k++)
        {
            if (statics[k] is { Placement: { } document })
            {
                placements.Add(new ModelScenePlacement(StaticIdentity(k), document,
                    RedguardSceneUnits.Static(source.Statics[k])));
            }
        }

        for (var k = 0; k < source.Objects.Count; k++)
        {
            if (objects[k] is { Placement: { } document })
            {
                placements.Add(new ModelScenePlacement(ObjectIdentity(k), document,
                    RedguardSceneUnits.Object(source.Objects[k])));
            }
        }

        for (var k = 0; k < source.Flats.Count; k++)
        {
            if (flats[k] is { Placement: { } document })
            {
                placements.Add(new ModelScenePlacement(FlatIdentity(k), document,
                    RedguardSceneUnits.Flat(source.Flats[k])));
            }
        }

        if (terrain.Placement is { } ground)
        {
            placements.Add(new ModelScenePlacement(TerrainIdentity, ground, System.Numerics.Matrix4x4.Identity));
        }

        return placements;
    }

    /// <summary>Composes the placements (see the type remarks).</summary>
    /// <param name="name">The map's display name.</param>
    /// <param name="placements">The placements.</param>
    /// <param name="sourceIdentity">The map occurrence's identity.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>The composed document and the per-placement maps.</returns>
    /// <exception cref="NotSupportedException">More placements than the composer admits.</exception>
    public static ModelCompositionResult Compose(string name, IReadOnlyList<ModelScenePlacement> placements,
        string sourceIdentity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(placements);
        if (placements.Count > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}': {placements.Count} placements exceed the composer's {ModelSceneComposer.MaximumPlacements}."));
        }

        return ModelSceneComposer.Compose(name, placements, RedguardSceneUnits.Units, RedguardSceneUnits.Basis,
            sourceIdentity, cancellationToken);
    }

    /// <summary>
    ///     The first placement's map of each placed document, by document object: where the scene re-targets the
    ///     document's native rows, which it keeps once rather than once per placement.
    /// </summary>
    /// <param name="result">The composition.</param>
    /// <returns>The first map per placed document.</returns>
    public static IReadOnlyDictionary<ModelDocument, ModelCompositionMap> FirstMaps(ModelCompositionResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var first = new Dictionary<ModelDocument, ModelCompositionMap>(ReferenceEqualityComparer.Instance);
        foreach (var map in result.Placements)
        {
            first.TryAdd(map.Placement.Model, map);
        }

        return first;
    }

    /// <summary>
    ///     Every composed node one placement contributed: the placed document's copied nodes, then the helper root the
    ///     composer added above each of its forest roots (the composer appends them right after the copied nodes).
    /// </summary>
    /// <param name="result">The composition.</param>
    /// <param name="identity">The placement identity.</param>
    /// <returns>The node indices, or empty when no placement has the identity.</returns>
    public static IReadOnlyList<int> PlacementNodes(ModelCompositionResult result, string identity)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(identity);
        foreach (var map in result.Placements)
        {
            if (!string.Equals(map.Placement.Identity, identity, StringComparison.Ordinal))
            {
                continue;
            }

            var model = map.Placement.Model;
            var children = new HashSet<int>(model.Nodes.SelectMany(static node => node.Children));
            var roots = Enumerable.Range(0, model.Nodes.Count).Count(index => !children.Contains(index));
            return Enumerable.Range(map.NodeOffset, model.Nodes.Count + roots).ToArray();
        }

        return [];
    }
}
