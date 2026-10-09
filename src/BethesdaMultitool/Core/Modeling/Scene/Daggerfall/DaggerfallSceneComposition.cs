using System.Globalization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The Daggerfall scene's placements through Shared's <see cref="ModelSceneComposer" /> (cut-2 SCENE-3D plan, slice
///     S3), the precedent of the Battlespire scene: one placement per placed model object of its mesh's placement-shape
///     document (<see cref="DaggerfallSceneMeshes" />) and one per placed flat of its sprite's
///     (<see cref="DaggerfallSceneFlats" />), each document object placed again for every use, so the composer shares
///     meshes, materials, images and palettes.
/// </summary>
/// <remarks>
///     <para>
///         Identities: <c>object:&lt;k&gt;</c> for a model and <c>flat:&lt;k&gt;</c> for a flat, k the object's ordinal over
///         the block's lists (<see cref="DaggerfallSceneObject.Ordinal" />, so a model and a flat never share k), prefixed
///         <c>block:&lt;slot&gt;/</c> in a dungeon (the block-table slot, so a block used at two cells places two distinct
///         sets). Placements follow the slots in table order and, inside a block, the object order. The composer names
///         each placement's helper root after its identity, so a node's world transform is its placement's
///         (<see cref="DaggerfallSceneUnits.ModelMatrix" /> or <see cref="DaggerfallSceneUnits.FlatMatrix" />) times the
///         placed document's identity node.
///     </para>
///     <para>
///         Bounds, checked before composing: more than <see cref="ModelSceneComposer.MaximumPlacements" /> placements is
///         <see cref="NotSupportedException" /> (the pre-pass has already refused such a scene; measured, the largest
///         retail dungeon places 2,497 models and flats, oracle version 4, counting only what FALL.EXE keeps). The
///         composer also bounds the source metadata it carries, once per distinct placed document plus each placement's
///         identity, at one Mi UTF-16 characters (Shared
///         <c>ModelCompositionMetadata.Admit</c>, per document since Shared 87cbb010), and refuses a scene above it
///         (NotSupported, fail closed): the review of 2026-10-06 estimated about 0.56 Mi for Wayrest, the largest retail
///         dungeon, which the retail tests read whole; a scene near the pre-pass maxima (1,024 meshes and 512 sprites)
///         could exceed it.
///     </para>
/// </remarks>
internal static class DaggerfallSceneComposition
{
    /// <summary>The identity prefix of a model placement.</summary>
    public const string ObjectPrefix = "object:";

    /// <summary>The identity prefix of a flat placement.</summary>
    public const string FlatPrefix = "flat:";

    /// <summary>The placement identity of a model object.</summary>
    /// <param name="placed">The placed block.</param>
    /// <param name="ordinal">The object ordinal.</param>
    /// <returns><c>[block:&lt;slot&gt;/]object:&lt;k&gt;</c>.</returns>
    public static string ObjectIdentity(DaggerfallScenePlacedBlock placed, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(placed);
        return placed.IdentityPrefix + ObjectPrefix + ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The placement identity of a flat object.</summary>
    /// <param name="placed">The placed block.</param>
    /// <param name="ordinal">The object ordinal.</param>
    /// <returns><c>[block:&lt;slot&gt;/]flat:&lt;k&gt;</c>.</returns>
    public static string FlatIdentity(DaggerfallScenePlacedBlock placed, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(placed);
        return placed.IdentityPrefix + FlatPrefix + ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The placements of every placed object (see the type remarks).</summary>
    /// <param name="blocks">Every placed block with its resolutions.</param>
    /// <param name="editorIdentities">Receives the identities of the editor flats' placements.</param>
    /// <returns>The placements in composition order.</returns>
    public static IReadOnlyList<ModelScenePlacement> Placements(IReadOnlyList<DaggerfallSceneResolvedBlock> blocks,
        out IReadOnlySet<string> editorIdentities)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var placements = new List<ModelScenePlacement>();
        var editors = new HashSet<string>(StringComparer.Ordinal);
        foreach (var block in blocks)
        {
            var placed = block.Placed;
            foreach (var entry in placed.Block.Objects)
            {
                var value = entry.Object;
                if (value.Model is { } model && block.Meshes[entry.Ordinal] is { Placement: { } mesh })
                {
                    placements.Add(new ModelScenePlacement(ObjectIdentity(placed, entry.Ordinal), mesh,
                        DaggerfallSceneUnits.ModelMatrix(value.XPos, value.YPos, value.ZPos, model.XRotation,
                            model.YRotation, model.ZRotation, placed.GridX, placed.GridZ)));
                }
                else if (value.Flat is not null && block.Flats[entry.Ordinal] is { Placement: { } sprite } flat)
                {
                    var identity = FlatIdentity(placed, entry.Ordinal);
                    placements.Add(new ModelScenePlacement(identity, sprite,
                        DaggerfallSceneUnits.FlatMatrix(value.XPos, value.YPos, value.ZPos, placed.GridX, placed.GridZ)));
                    if (flat.IsEditor)
                    {
                        editors.Add(identity);
                    }
                }
            }
        }

        editorIdentities = editors;
        return placements;
    }

    /// <summary>Composes the placements (see the type remarks).</summary>
    /// <param name="name">The scene's display name.</param>
    /// <param name="placements">The placements.</param>
    /// <param name="sourceIdentity">The scene occurrence's identity.</param>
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
                $"'{name}': {placements.Count} placed models and flats exceed the composer's " +
                $"{ModelSceneComposer.MaximumPlacements} placements."));
        }

        return ModelSceneComposer.Compose(name, placements, DaggerfallSceneUnits.Units, DaggerfallSceneUnits.Basis,
            sourceIdentity, cancellationToken);
    }

    /// <summary>
    ///     The node index of each placement's helper root whose identity is in <paramref name="identities" />: every placed
    ///     document here has exactly one node, a root, so its helper root follows its copied node
    ///     (<see cref="ModelCompositionMap.NodeOffset" /> + the document's node count).
    /// </summary>
    /// <param name="result">The composition.</param>
    /// <param name="identities">The placement identities wanted.</param>
    /// <returns>The helper roots' node indices, in placement order.</returns>
    public static IReadOnlyList<int> HelperRoots(ModelCompositionResult result, IReadOnlySet<string> identities)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(identities);
        var members = new List<int>();
        foreach (var map in result.Placements)
        {
            if (identities.Contains(map.Placement.Identity))
            {
                members.Add(map.NodeOffset + map.Placement.Model.Nodes.Count);
            }
        }

        return members;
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
}
