using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The level's composition through Shared's <see cref="ModelSceneComposer" /> (BoS level plan, slice S4: "World
///     document (one placement at identity in the composition)"): the world document is placed once, as
///     <see cref="WorldIdentity" />, at identity, in the scene's own units and basis, so its node indices keep their
///     values in the composed document and the composer's helper root follows them.
/// </summary>
/// <remarks>
///     Bounds, checked before composing: the composer admits <see cref="ModelSceneComposer.MaximumRows" /> new rows (nodes,
///     meshes, primitives, materials, images, palettes and the rest). Measured: the largest PS2 world, LAB_2B, holds 3,274
///     elements (3,257 drawable, 17 water) and its document needs about 17,000 rows (scripts/census_level_scene.py).
/// </remarks>
internal static class BosLevelSceneComposition
{
    /// <summary>The world document's placement identity, also the name of the composer's helper root.</summary>
    public const string WorldIdentity = "world";

    /// <summary>Composes the world document (see the type remarks).</summary>
    /// <param name="name">The level's display name.</param>
    /// <param name="world">The world document.</param>
    /// <param name="sourceIdentity">The level occurrence's identity.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>The composed document and its one placement map.</returns>
    /// <exception cref="NotSupportedException">The document exceeds the composer's row budget.</exception>
    public static ModelCompositionResult Compose(string name, ModelDocument world, string sourceIdentity,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(world);
        var rows = (long)world.Nodes.Count + world.Meshes.Count + world.Materials.Count + world.Images.Count +
                   world.Palettes.Count + world.Meshes.Sum(static mesh => (long)mesh.Primitives.Count);
        if (rows > ModelSceneComposer.MaximumRows)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}': its world document needs {rows} rows, more than the composer's {ModelSceneComposer.MaximumRows}."));
        }

        return ModelSceneComposer.Compose(name,
            [new ModelScenePlacement(WorldIdentity, world, Matrix4x4.Identity)], BosLevelSceneUnits.Units,
            BosLevelSceneUnits.Basis, sourceIdentity, cancellationToken);
    }
}
