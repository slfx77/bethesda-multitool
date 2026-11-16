using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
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
///     <c>bmt.battlespire.bs6</c>); since slice S2 the Redguard map reader (<see cref="RedguardSceneModelReader" />,
///     <c>bmt.redguard.rgm</c>, a map with its ROB meshes, flats and WLD terrain); since slice S3 the Daggerfall block and
///     dungeon readers (<see cref="DaggerfallRdbSceneModelReader" />, <see cref="DaggerfallDungeonSceneModelReader" />);
///     since slice S5 the Arena map and wilderness chunk readers (<see cref="ArenaMifSceneModelReader" />,
///     <c>bmt.arena.mif</c>, a MIF with a scene per level, and <see cref="ArenaRmdSceneModelReader" />,
///     <c>bmt.arena.rmd</c>, recognized only under a <c>.RMD</c> name because an RMD has no magic); since slice S4 the
///     Daggerfall RMB exterior block reader (<see cref="DaggerfallRmbSceneModelReader" />, <c>bmt.daggerfall.rmb</c>,
///     recognized by exact header arithmetic: its own name reads as text and its declared lengths tile the record to its
///     last byte); and since slice S4 of the BoS level plan the Fallout: Brotherhood of Steel PS2 level reader
///     (<see cref="BosLevelSceneModelReader" />, <c>bmt.bos.level</c>, a level <c>.DDF</c> recognized by its directory
///     arithmetic, header constants and key echo, registered after the BS6 reader); and since psp-zone-export the Oblivion
///     PSP zone reader (<see cref="OblivionPspZoneSceneModelReader" />, <c>bmt.oblivionpsp.world</c>, a zone of a
///     <c>GR.ARC</c> served by <see cref="OblivionPspZoneSource" />, recognized by its class registry declaring
///     <c>CZone</c>: 281 of the 690 retail entries); and since travels-export the Stormhold and Dawnstar map reader
///     (<see cref="TravelsDungeonSceneModelReader" />, <c>bmt.travels.generated</c>, a map of an install served by
///     <see cref="TravelsDungeonSource" />, recognized by its <c>bmt.travels.cells/1</c> line). No input is recognized
///     by two of the ten probes, and the registry
///     breaks no tie by order (two recognitions make a selection ambiguous), so the order is diagnostic only. Planned (plan section 5): the Shadowkey zone moved here from <c>mesh</c> (S6). Every scene
///     reader declares its dimension (<see cref="SceneDimension" />) and the six conventional layer sets
///     (<see cref="SceneLayerKinds" />: the five default-off include kinds and the default-on ceilings).
/// </remarks>
public static class BethesdaSceneRegistration
{
    /// <summary>Creates the registry of BMT scene readers.</summary>
    /// <returns>The registry.</returns>
    public static ModelSourceRegistry CreateReaders()
    {
        return new ModelSourceRegistry([
            new Bs6SceneModelReader(), new BosLevelSceneModelReader(), new RedguardSceneModelReader(),
            new DaggerfallRdbSceneModelReader(),
            new DaggerfallDungeonSceneModelReader(), new ArenaMifSceneModelReader(), new ArenaRmdSceneModelReader(),
            new DaggerfallRmbSceneModelReader(), new OblivionPspZoneSceneModelReader(),
            new TravelsDungeonSceneModelReader()
        ]);
    }

    /// <summary>
    ///     Creates a fresh per-item cache scope: the model workflow's composite (<see cref="BethesdaModelReadCache" />), which
    ///     the scene readers pass to their nested mesh reads for bounded raw companion reuse until the scene read ends.
    /// </summary>
    /// <returns>The scope.</returns>
    public static IModelReadCacheScope CreateCache()
    {
        return BethesdaModelRegistration.CreateCache();
    }
}
