using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>A wilderness's scene, the level it was built from and its sky.</summary>
/// <param name="Document">The scene document.</param>
/// <param name="Level">The loaded wilderness.</param>
/// <param name="Sky">The sky as FALL.EXE draws it (<see cref="DaggerfallWorldSky" />), or null.</param>
/// <param name="SkyReason">Why the scene shows no FALL.EXE sky, or null.</param>
internal sealed record DaggerfallWildernessSceneResult(WorldSceneDocument Document, DaggerfallWildernessLevel Level,
    DaggerfallSkyRenderer? Sky = null, string? SkyReason = null)
{
    /// <summary>Where the scene opens.</summary>
    public DaggerfallWildernessStart Start => Level.Start;
}

/// <summary>
///     Builds the scene document of one Daggerfall wilderness (docs/formats/daggerfall-fall-exe-wilderness-20261027.md
///     section 14): its frame (shared with its map, <see cref="DaggerfallWildernessFrame" />), the ground, the sixteen scenery
///     chunks and the arrival location's city blocks, its start, its ground collision and its sky.
/// </summary>
/// <remarks>
///     <para>
///         <b>Instances.</b> The ground (<see cref="DaggerfallWildernessGround" />, model key
///         <see cref="DaggerfallWorldIds.WildernessModel(int, int, string, DaggerfallRmbClimate, string)" /> ... <c>/ground</c>), the sixteen scenery chunks
///         (<see cref="DaggerfallWildernessScenery" />, <c>/scenery/0</c> to <c>/scenery/15</c>), all at the identity, then
///         one objects-only block document per resolved exterior slot (<see cref="DaggerfallWorldIds.BlockObjectsModel" />)
///         at <see cref="DaggerfallWildernessUnits.CityBlockTransform" />: at most 81 instances. The content provider loads
///         each when a view first needs it.
///     </para>
///     <para>
///         <b>Walk.</b> The ground collision is FALL.EXE's height query over the resident terrain
///         (<see cref="DaggerfallTerrainCollision" />) covering <c>scene.terrain</c>, so the presenter walks the city's models
///         with its own collision and stands on the higher of the terrain and a model within its step, as the Redguard world
///         documents walk theirs. No motion options and no walk body: no walk rule of FALL.EXE has been read (the exteriors'
///         choice). The start's eye is 64 block units above its feet (the exteriors' eye, the World tab's 1.6 m at the
///         Assumed 0.025 m a block unit), facing north.
///     </para>
///     <para>
///         <b>Background.</b> The sky as FALL.EXE draws it at the scenario's moment under the arrival's climate
///         (<see cref="DaggerfallSkyBackground" />, the exteriors' own), or the viewer's clear color with the reason.
///     </para>
///     <para>
///         <b>Bounds.</b> The block's square from the lowest to the highest height the terrain can take (0 to T[127] = 7,760
///         block units), widened by <see cref="BoundsMargin" /> block units: approximate, for framing and the far plane only.
///     </para>
/// </remarks>
internal static class DaggerfallWildernessSceneBuilder
{
    /// <summary>The layer set the ground collision covers: <c>scene.terrain</c>.</summary>
    public const string TerrainLayerSet = SceneLayerKinds.LayerIdPrefix + SceneLayerKinds.Terrain;

    /// <summary>Block units the bounds extend past the block on every side.</summary>
    public const double BoundsMargin = 1024;

    /// <summary>The highest terrain in block units, T[127].</summary>
    private const double HighestTerrain = 7760;

    /// <summary>Builds the scene of a loaded wilderness.</summary>
    /// <param name="level">The level.</param>
    /// <param name="content">The provider that resolves the instances' model keys.</param>
    /// <param name="sky">The sky, or null to declare no screen background.</param>
    /// <param name="skyReason">Why there is no sky, or null.</param>
    /// <returns>The scene.</returns>
    public static DaggerfallWildernessSceneResult Build(DaggerfallWildernessLevel level,
        IWorldSceneContentProvider content, DaggerfallSkyRenderer? sky = null, string? skyReason = null)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(content);
        var document = new WorldSceneDocument(DaggerfallWildernessFrame.Coordinates(level.Document.Id),
            DaggerfallWorldFrame.WorldUp, DaggerfallWildernessUnits.Units, Bounds())
        {
            Instances = Instances(level, true),
            StartPose = StartPose(level),
            Content = content,
            GroundCollision = new WorldSceneGroundCollision(new DaggerfallTerrainCollision(level), TerrainLayerSet),
            ScreenBackground = sky is { } renderer ? new DaggerfallSkyBackground(renderer) : null
        };
        return new DaggerfallWildernessSceneResult(document, level, sky, sky is null ? skyReason : null);
    }

    /// <summary>
    ///     The instances (see the type remarks): the ground, the scenery chunks when <paramref name="scenery" /> is true, and
    ///     the city blocks.
    /// </summary>
    /// <param name="level">The level.</param>
    /// <param name="scenery">
    ///     Whether to place the scenery chunks (the 3D view and, since DF-FLATS-TOP-VIEWS, the top view, which lays
    ///     their flats down as sprites, both do).
    /// </param>
    /// <returns>The instances.</returns>
    public static WorldSceneInstance[] Instances(DaggerfallWildernessLevel level, bool scenery)
    {
        ArgumentNullException.ThrowIfNull(level);
        var instances = new List<WorldSceneInstance>(1 + DaggerfallWildernessScenery.ChunkCount + level.CityBlocks.Count)
        {
            new(DaggerfallWildernessLegend.Element(DaggerfallWildernessLegend.Ground, 0, 0),
                DaggerfallWorldIds.WildernessModel(level, DaggerfallWorldIds.GroundPart), Matrix4x4.Identity)
        };
        if (scenery)
        {
            for (var chunk = 0; chunk < DaggerfallWildernessScenery.ChunkCount; chunk++)
            {
                instances.Add(new WorldSceneInstance(
                    DaggerfallWildernessLegend.Element(DaggerfallWildernessLegend.Scenery, chunk, 0),
                    DaggerfallWorldIds.WildernessModel(level, DaggerfallWorldIds.SceneryPart(chunk)), Matrix4x4.Identity));
            }
        }

        foreach (var block in level.CityBlocks)
        {
            instances.Add(new WorldSceneInstance(
                DaggerfallWildernessLegend.Element(DaggerfallWildernessLegend.CityBlock, block.Block.Slot.Slot, 0),
                block.ModelKey, block.Transform));
        }

        return [.. instances];
    }

    /// <summary>The start pose: the eye 64 block units above the start's feet, facing north (the map's top), +Y up.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The pose.</returns>
    public static CameraPose StartPose(DaggerfallWildernessLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var start = level.Start;
        var point = level.MapPointOf(start.X, start.Z);
        return new CameraPose(DaggerfallWildernessFrame.ToDocument(point, start.Feet + DaggerfallWildernessStart.EyeHeight),
            DaggerfallWorldFrame.MapUp, DaggerfallWorldFrame.WorldUp);
    }

    /// <summary>The scene's bounds (see the type remarks), in document units.</summary>
    /// <returns>The bounds.</returns>
    public static Bounds3 Bounds()
    {
        var margin = BoundsMargin * DaggerfallWildernessFrame.NativeUnitsPerBlockUnit;
        var side = (double)DaggerfallWildernessFrame.BlockSide * DaggerfallWildernessFrame.NativeUnitsPerBlockUnit;
        var top = HighestTerrain * DaggerfallWildernessFrame.NativeUnitsPerBlockUnit;
        return new Bounds3(new Vector3((float)-margin, (float)-margin, (float)-margin),
            new Vector3((float)(side + margin), (float)(top + margin), (float)(side + margin)));
    }
}
