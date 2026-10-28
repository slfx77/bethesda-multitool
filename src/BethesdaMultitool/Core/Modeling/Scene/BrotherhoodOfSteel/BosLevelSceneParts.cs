using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     What one level read builds before its composition (bos-level-instances, design 3.B.1): the loaded level, the world
///     document, the placed objects, actors and held weapons with their documents, and the ground, as
///     <see cref="BosLevelSceneModelReader.ReadParts" /> reads them. <see cref="BosLevelSceneModelReader.Compose" /> turns them
///     into the composed level document (<c>scene info</c>, <c>scene convert</c> and the bare level key of the world view);
///     the world view places the part documents themselves, one instance per placed object, actor and held weapon.
/// </summary>
/// <remarks>
///     The part documents (<see cref="BosLevelSceneWorldResult.Document" />, the objects' documents and
///     <see cref="BosLevelSceneGroundResult.Document" />) declare no layer set, so the composition and its restatement
///     declare each conventional set exactly once. A view that places the parts on their own takes
///     <see cref="WorldDocumentForView" /> and <see cref="GroundDocumentForView" /> instead: the same documents with the one
///     set each needs, <c>scene.markers</c> (the world's markers node) and <c>scene.collision</c> (the ground document's
///     root, node 0), as the composed document declares them (design in-11, Read: BosLevelSceneWorld's markers node,
///     BosLevelSceneGround's root). Every object document keeps none: no object node belongs to a set.
/// </remarks>
internal sealed class BosLevelSceneParts
{
    /// <summary>Creates the parts of one read and the view documents of its world and ground.</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="world">The world document's build.</param>
    /// <param name="objects">The placed objects, actors and held weapons.</param>
    /// <param name="ground">The ground's build.</param>
    public BosLevelSceneParts(BosLevelSceneInputs inputs, BosLevelSceneWorldResult world,
        BosLevelSceneObjectsResult objects, BosLevelSceneGroundResult ground)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(ground);
        Inputs = inputs;
        World = world;
        Objects = objects;
        Ground = ground;
        WorldDocumentForView = WithLayerSet(world.Document, SceneLayerKinds.Markers, world.MarkersNode);
        GroundDocumentForView = ground.Document is { } document
            ? WithLayerSet(document, SceneLayerKinds.Collision, 0)
            : null;
    }

    /// <summary>The loaded level.</summary>
    public BosLevelSceneInputs Inputs { get; }

    /// <summary>The world document's build.</summary>
    public BosLevelSceneWorldResult World { get; }

    /// <summary>The placed objects, actors and held weapons, with their documents.</summary>
    public BosLevelSceneObjectsResult Objects { get; }

    /// <summary>The ground's build (its document null when the level draws no ground record).</summary>
    public BosLevelSceneGroundResult Ground { get; }

    /// <summary>The world document with its <c>scene.markers</c> set (the markers node) for a view that places it alone.</summary>
    public ModelDocument WorldDocumentForView { get; }

    /// <summary>
    ///     The ground document with its <c>scene.collision</c> set (its root, node 0) for a view that places it alone, or
    ///     null when the level draws no ground record.
    /// </summary>
    public ModelDocument? GroundDocumentForView { get; }

    /// <summary>
    ///     A part document with the one conventional layer set of <paramref name="kind" /> holding <paramref name="member" />,
    ///     labeled and sourced as <see cref="SceneLayerKinds.CreateLayerSets" /> labels the composed document's.
    /// </summary>
    private static ModelDocument WithLayerSet(ModelDocument document, string kind, int member)
    {
        var id = SceneLayerKinds.LayerId(kind);
        var sets = SceneLayerKinds.CreateLayerSets(candidate => candidate == kind ? new[] { member } : [])
            .Where(set => string.Equals(set.Id, id, StringComparison.Ordinal));
        return new ModelDocument(document.SourceFormat, document.Name, document.Scenes, document.Nodes,
            document.Meshes, materials: document.Materials, images: document.Images, samplers: document.Samplers,
            animations: document.Animations, defaultSceneIndex: document.DefaultSceneIndex,
            sourceIdentity: document.SourceIdentity, extrasJson: document.ExtrasJson, skins: document.Skins,
            diagnostics: document.Diagnostics, units: document.Units, sourceBasis: document.SourceBasis,
            nativeStates: document.NativeStates, layerSets: document.LayerSets.Concat(sets),
            palettes: document.Palettes, cameras: document.Cameras)
        {
            SourceProvenance = document.SourceProvenance,
            ReflectedFaces = document.ReflectedFaces
        };
    }
}
