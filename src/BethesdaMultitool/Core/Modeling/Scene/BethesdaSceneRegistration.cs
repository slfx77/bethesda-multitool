using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     The <c>scene</c> command's composition root (cut-2 SCENE-3D plan, slice S0): its own reader registry, separate from
///     <c>mesh</c>'s (<see cref="BethesdaModelRegistration" />), because a scene reader resolves placements and a mesh
///     reader exports one authored model (design section 3.8). The writers, the per-item cache and the app option keys
///     are the model workflow's (<see cref="BethesdaModelWorkflow" />, <see cref="BethesdaModelRegistration" />).
/// </summary>
/// <remarks>
///     Registered readers, in order: since slice S1 the Battlespire level reader (<see cref="Bs6SceneModelReader" />,
///     <c>bmt.battlespire.bs6</c>). Planned (plan section 5): Redguard RGM and WLD (S2), Daggerfall RDB blocks and
///     dungeons (S3), Daggerfall RMB blocks (S4), Arena MIF and RMD (S5), and the Shadowkey zone moved here from
///     <c>mesh</c> (S6). Every scene reader declares its dimension (<see cref="SceneDimension" />) and the five include
///     layer sets (<see cref="SceneLayerKinds" />).
/// </remarks>
public static class BethesdaSceneRegistration
{
    /// <summary>Creates the registry of BMT scene readers.</summary>
    /// <returns>The registry.</returns>
    public static ModelSourceRegistry CreateReaders()
    {
        return new ModelSourceRegistry([new Bs6SceneModelReader()]);
    }

    /// <summary>
    ///     Creates a fresh per-item cache scope: the model workflow's composite (<see cref="BethesdaModelReadCache" />), which
    ///     the scene readers pass to the mesh reads they make and which no classic reader takes state from.
    /// </summary>
    /// <returns>The scope.</returns>
    public static IModelReadCacheScope CreateCache()
    {
        return BethesdaModelRegistration.CreateCache();
    }
}
