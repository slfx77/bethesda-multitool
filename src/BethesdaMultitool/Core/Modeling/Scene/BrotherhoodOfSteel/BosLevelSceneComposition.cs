using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The level's composition through Shared's <see cref="ModelSceneComposer" /> (BoS level plan, slices S4, S9 and
///     S9b): the world document is placed first, as <see cref="WorldIdentity" />, at identity, in the scene's own units
///     and basis, so its node indices keep their values in the composed document and the composer's helper root follows
///     them; then every placed object (<see cref="BosLevelSceneObjects" />), as <c>object:&lt;placement index&gt;</c>,
///     places its (mesh, texture) document at <see cref="BosLevelSceneObjectMatrix" />'s transform, the same document
///     object for every placement of the pair, so the composer installs its mesh, material, image and palette once and
///     copies only its node per placement (the precedent of the Battlespire and Shadowkey scene readers).
/// </summary>
/// <remarks>
///     Bounds, checked before composing: at most <see cref="ModelSceneComposer.MaximumPlacements" /> placements, and the
///     composer admits <see cref="ModelSceneComposer.MaximumRows" /> new rows (nodes, meshes, primitives, materials,
///     images, palettes, samplers and the helper roots). Measured: the largest PS2 world, LAB_2B, holds 3,274 elements
///     (3,257 drawable, 17 water) and its document needs about 17,000 rows (scripts/census_level_scene.py); the objects
///     and actors add at most 515 placements and 1,398 rows to a level (WARE_2 on both discs: 390 objects and 1,076 rows,
///     S9 scripts/census_objects.py, plus 125 actors and 322 rows, S9b scripts/census_actors.py; the most actors, 142,
///     are DCKS_3's).
/// </remarks>
internal static class BosLevelSceneComposition
{
    /// <summary>The world document's placement identity, also the name of the composer's helper root.</summary>
    public const string WorldIdentity = "world";

    /// <summary>Composes the world document and the placed objects (see the type summary).</summary>
    /// <param name="name">The level's display name.</param>
    /// <param name="world">The world document.</param>
    /// <param name="objects">The level's placed objects (<see cref="BosLevelSceneObjectsResult.Empty" /> for none).</param>
    /// <param name="sourceIdentity">The level occurrence's identity.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>
    ///     The composed document and its placement maps: the world's first, then one per placed object in placement-list
    ///     order.
    /// </returns>
    /// <exception cref="NotSupportedException">The placements or rows exceed the composer's budgets.</exception>
    public static ModelCompositionResult Compose(string name, ModelDocument world, BosLevelSceneObjectsResult objects,
        string sourceIdentity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(objects);
        var placements = new List<ModelScenePlacement> { new(WorldIdentity, world, Matrix4x4.Identity) };
        var rows = Rows(world) + 1;
        var installed = new HashSet<ModelDocument>(ReferenceEqualityComparer.Instance);
        foreach (var outcome in objects.Placed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var document = outcome.Document!.Document!;
            placements.Add(new ModelScenePlacement(outcome.Identity, document, outcome.Transform!.Value));
            rows += document.Nodes.Count + 1L;
            if (installed.Add(document))
            {
                rows += Rows(document) - document.Nodes.Count;
            }
        }

        if (placements.Count > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}': the world and {placements.Count - 1} placed objects exceed the composer's {ModelSceneComposer.MaximumPlacements} placements."));
        }

        if (rows > ModelSceneComposer.MaximumRows)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}': its world and object documents need {rows} rows, more than the composer's {ModelSceneComposer.MaximumRows}."));
        }

        return ModelSceneComposer.Compose(name, placements, BosLevelSceneUnits.Units, BosLevelSceneUnits.Basis,
            sourceIdentity, cancellationToken);
    }

    /// <summary>The rows one document installs: its nodes, meshes, primitives, materials, images, palettes and samplers.</summary>
    private static long Rows(ModelDocument document)
    {
        return (long)document.Nodes.Count + document.Meshes.Count + document.Materials.Count + document.Images.Count +
               document.Palettes.Count + document.Samplers.Count +
               document.Meshes.Sum(static mesh => (long)mesh.Primitives.Count);
    }
}
