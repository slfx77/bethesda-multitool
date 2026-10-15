using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The level's composition through Shared's <see cref="ModelSceneComposer" /> (BoS level plan, slices S4, S7, S9,
///     S9b and S9c): the world document is placed first, as <see cref="WorldIdentity" />, at identity, in the scene's own
///     units and basis, so its node indices keep their values in the composed document and the composer's helper root
///     follows them; then every placed object (<see cref="BosLevelSceneObjects" />), as <c>object:&lt;placement
///     index&gt;</c>, places its (mesh, texture) document (an actor's posed by its rest animation) at
///     <see cref="BosLevelSceneObjectMatrix" />'s transform, the same document object for every placement of the
///     document, so the composer installs its mesh, material, image and palette once and copies only its node per
///     placement (the precedent of the Battlespire and Shadowkey scene readers); then every drawn weapon an actor holds,
///     as <c>weapon:&lt;actor placement index&gt;</c> for its stance weapon and
///     <c>weapon:&lt;actor placement index&gt;:&lt;slot&gt;</c> for a later one, at its composed transform (S9c, after
///     every object so the objects' node indices do not move); last, when the level draws a ground record, the collision
///     layer's ground document (<see cref="BosLevelSceneGround" />) as <see cref="GroundIdentity" />, at identity, so every
///     earlier node keeps its index whether or not the level has ground.
/// </summary>
/// <remarks>
///     Bounds, checked before composing: at most <see cref="ModelSceneComposer.MaximumPlacements" /> placements, and the
///     composer admits <see cref="ModelSceneComposer.MaximumRows" /> new rows (nodes, meshes, primitives, materials,
///     images, palettes, samplers and the helper roots). Measured: the largest PS2 world, LAB_2B, holds 3,274 elements
///     (3,257 drawable, 17 water) and its document needs about 17,000 rows (scripts/census_level_scene.py); the objects
///     and actors add at most 515 placements and 1,398 rows to a level (WARE_2 on both discs: 390 objects and 1,076 rows,
///     S9 scripts/census_objects.py, plus 125 actors and 322 rows, S9b scripts/census_actors.py; the most actors, 142,
///     are DCKS_3's); the held weapons add at most 104 placements (DCKS_2 on both consoles; MILL_3's 68 became 79 when
///     every spawned weapon was drawn, <see cref="BosLevelSceneFormat.ActorWeaponRuleId" />; 1,047 over the 54 PS2
///     levels, 1,045 over the 53 Xbox levels) and posed duplicates and weapon documents at most 13 documents (MILL_2 on
///     both consoles: 5 posed duplicates and 8 weapon documents; S9c scratch/scripts/census_s9c.py,
///     bos-weapons-re-20261014-verify); the ground document adds at most 3,066 rows (PS2 LAB_2B: its root, 2,850
///     record nodes, the distinct patch meshes, their primitives and the class materials; slice S7
///     scripts/census_terrace.py) and one placement.
/// </remarks>
internal static class BosLevelSceneComposition
{
    /// <summary>The world document's placement identity, also the name of the composer's helper root.</summary>
    public const string WorldIdentity = "world";

    /// <summary>The ground document's placement identity, also the name of its helper root.</summary>
    public const string GroundIdentity = "ground";

    /// <summary>Composes the world document, the placed objects and the ground document (see the type summary).</summary>
    /// <param name="name">The level's display name.</param>
    /// <param name="world">The world document.</param>
    /// <param name="objects">The level's placed objects (<see cref="BosLevelSceneObjectsResult.Empty" /> for none).</param>
    /// <param name="ground">The collision layer's ground document, or null when the level draws no ground record.</param>
    /// <param name="sourceIdentity">The level occurrence's identity.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>
    ///     The composed document and its placement maps: the world's first, then one per placed object in placement-list
    ///     order, then one per drawn weapon in its actor's placement-list order and slot order, then the ground's.
    /// </returns>
    /// <exception cref="NotSupportedException">The placements or rows exceed the composer's budgets.</exception>
    public static ModelCompositionResult Compose(string name, ModelDocument world, BosLevelSceneObjectsResult objects,
        ModelDocument? ground, string sourceIdentity, CancellationToken cancellationToken)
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

        foreach (var weapon in objects.DrawnWeapons)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var document = weapon.Document!.Document!;
            placements.Add(new ModelScenePlacement(weapon.Identity, document, weapon.Transform!.Value));
            rows += document.Nodes.Count + 1L;
            if (installed.Add(document))
            {
                rows += Rows(document) - document.Nodes.Count;
            }
        }

        if (ground is not null)
        {
            placements.Add(new ModelScenePlacement(GroundIdentity, ground, Matrix4x4.Identity));
            rows += Rows(ground) + 1;
        }

        if (placements.Count > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}': its {placements.Count} placements (the world, the placed objects, the held weapons and the ground) exceed the composer's {ModelSceneComposer.MaximumPlacements}."));
        }

        if (rows > ModelSceneComposer.MaximumRows)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}': its world, object and ground documents need {rows} rows, more than the composer's {ModelSceneComposer.MaximumRows}."));
        }

        return ModelSceneComposer.Compose(name, placements, BosLevelSceneUnits.Units, BosLevelSceneUnits.Basis,
            sourceIdentity, cancellationToken);
    }

    /// <summary>The composed index of the ground document's root, or null when the composition places no ground.</summary>
    /// <param name="composed">The composition.</param>
    /// <returns>The node index.</returns>
    public static int? GroundRoot(ModelCompositionResult composed)
    {
        ArgumentNullException.ThrowIfNull(composed);
        var map = composed.Placements.FirstOrDefault(static candidate =>
            string.Equals(candidate.Placement.Identity, GroundIdentity, StringComparison.Ordinal));
        return map?.NodeOffset;
    }

    /// <summary>The rows one document installs: its nodes, meshes, primitives, materials, images, palettes and samplers.</summary>
    private static long Rows(ModelDocument document)
    {
        return (long)document.Nodes.Count + document.Meshes.Count + document.Materials.Count + document.Images.Count +
               document.Palettes.Count + document.Samplers.Count +
               document.Meshes.Sum(static mesh => (long)mesh.Primitives.Count);
    }
}
