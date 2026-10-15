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
///         sets). A model FALL.EXE does not keep places in the default-off editor layer set as <c>unloaded:&lt;k&gt;</c> or
///         <c>deleted:&lt;k&gt;</c> (<see cref="EditorPlacements" />), after every other placement. Placements follow the
///         slots in table order and, inside a block, the object order. The composer names each placement's helper root
///         after its identity, so a node's world transform is its placement's (<see cref="DaggerfallSceneUnits.ModelMatrix" />
///         or <see cref="DaggerfallSceneUnits.FlatMatrix" />) times the placed document's identity node.
///     </para>
///     <para>
///         Bounds, checked before composing: more than <see cref="ModelSceneComposer.MaximumPlacements" /> placements is
///         <see cref="NotSupportedException" /> (the pre-pass has already refused such a scene; measured, the largest
///         retail dungeon, Wayrest, places 2,497 models and flats, oracle version 4, counting only what FALL.EXE keeps, and
///         2,510 with its 13 editor-layer models; the other dungeons were not re-measured with theirs). The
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

    /// <summary>
    ///     The identity prefix of an editor-layer placement of a model in an object list FALL.EXE never loads
    ///     (<see cref="DaggerfallSceneBlock.EditorLayerSet" />).
    /// </summary>
    public const string UnloadedPrefix = "unloaded:";

    /// <summary>
    ///     The identity prefix of an editor-layer placement of a model FALL.EXE deletes off the dungeon's grid origin
    ///     (<see cref="DaggerfallSceneBlock.EditorLayerSet" />).
    /// </summary>
    public const string DeletedPrefix = "deleted:";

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

    /// <summary>
    ///     The editor-layer placement identity of a model FALL.EXE does not keep
    ///     (<see cref="DaggerfallScenePlacedBlock.IsEditorModel" />): <c>[block:&lt;slot&gt;/]unloaded:&lt;k&gt;</c> for
    ///     one in a list the game never loads, <c>[block:&lt;slot&gt;/]deleted:&lt;k&gt;</c> for one deleted off the grid
    ///     origin, so it never shares a name with a kept model's <c>object:&lt;k&gt;</c>.
    /// </summary>
    /// <param name="placed">The placed block.</param>
    /// <param name="entry">The model object.</param>
    /// <returns>The identity.</returns>
    public static string EditorIdentity(DaggerfallScenePlacedBlock placed, DaggerfallSceneObject entry)
    {
        ArgumentNullException.ThrowIfNull(placed);
        ArgumentNullException.ThrowIfNull(entry);
        return placed.IdentityPrefix + (placed.Block.IsLoaded(entry) ? DeletedPrefix : UnloadedPrefix) +
               entry.Ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     The placements of every placed object (see the type remarks). A TEXTURE.199 marker resolves no sprite
    ///     (<see cref="DaggerfallRdbMarkers" />), so it places nothing.
    /// </summary>
    /// <param name="blocks">Every placed block with its resolutions.</param>
    /// <returns>The placements in composition order.</returns>
    public static IReadOnlyList<ModelScenePlacement> Placements(IReadOnlyList<DaggerfallSceneResolvedBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var placements = new List<ModelScenePlacement>();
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
                else if (value.Flat is not null && block.Flats[entry.Ordinal] is { Placement: { } sprite })
                {
                    placements.Add(new ModelScenePlacement(FlatIdentity(placed, entry.Ordinal), sprite,
                        DaggerfallSceneUnits.FlatMatrix(value.XPos, value.YPos, value.ZPos, placed.GridX, placed.GridZ)));
                }
            }
        }

        return placements;
    }

    /// <summary>
    ///     The editor-layer placements (<see cref="DaggerfallSceneBlock.EditorLayerSet" />, owner ruling 2026-10-14): one
    ///     per model FALL.EXE does not keep whose mesh resolved (<see cref="DaggerfallSceneResolvedBlock.EditorMeshes" />),
    ///     named <see cref="EditorIdentity" /> and placed by the same matrix a kept model takes, in slot order and, inside a
    ///     block, object order. They follow every placement of <see cref="Placements" />, so the kept placements' nodes keep
    ///     their indices.
    /// </summary>
    /// <param name="blocks">Every placed block with its resolutions.</param>
    /// <returns>The editor-layer placements in composition order.</returns>
    public static IReadOnlyList<ModelScenePlacement> EditorPlacements(
        IReadOnlyList<DaggerfallSceneResolvedBlock> blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var placements = new List<ModelScenePlacement>();
        foreach (var block in blocks)
        {
            var placed = block.Placed;
            foreach (var entry in placed.Block.Objects)
            {
                var value = entry.Object;
                if (value.Model is { } model && block.EditorMesh(entry.Ordinal) is { Placement: { } mesh })
                {
                    placements.Add(new ModelScenePlacement(EditorIdentity(placed, entry), mesh,
                        DaggerfallSceneUnits.ModelMatrix(value.XPos, value.YPos, value.ZPos, model.XRotation,
                            model.YRotation, model.ZRotation, placed.GridX, placed.GridZ)));
                }
            }
        }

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
