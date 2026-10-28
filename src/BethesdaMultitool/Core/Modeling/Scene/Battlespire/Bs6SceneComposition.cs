using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The level's placements through Shared's <see cref="ModelSceneComposer" /> (cut-2 SCENE-3D plan, slice S1), the
///     precedent of <c>ShadowkeyZoneComposition</c>: one placement per resolved OBJD of its mesh's placement-shape document
///     (<see cref="Bs6SceneMeshes" />) and one per resolved FLAD of its sprite's (<see cref="Bs6SceneSprites" />), each
///     document object placed again for every use, so the composer shares meshes, materials, images and palettes.
/// </summary>
/// <remarks>
///     <para>
///         Identities: <c>object:&lt;k&gt;</c> for the k-th OBJD of the first OBJS group and <c>flat:&lt;k&gt;</c> for the
///         k-th FLAD of the first FLAS group (file order, 0-based; IDNB is not unique by construction and stays in the native
///         rows). The composer names each placement's helper root after its identity, so a node's world transform is its
///         placement's (<see cref="Bs6SceneUnits.PlacementMatrix" /> or <see cref="Bs6SceneUnits.FlatMatrix" />) times the
///         mesh document's identity node. A read drawn by palette light programs (the world view's, adoption 7.4) names an
///         OBJD's root <see cref="Bs6ScenePaletteLight.PlacementName" /> instead (<see cref="PlacementIdentity" />), the
///         placement name the palette light route maps a drawn node to its placement record by.
///     </para>
///     <para>
///         Bounds, checked before composing: more than <see cref="ModelSceneComposer.MaximumPlacements" /> placements is
///         <see cref="NotSupportedException" />. Measured: the largest retail level places 1,210 meshes and flats.
///     </para>
///     <para>
///         Lit (the world view only, plan slice B10): point lights give a mesh's placements different rows, so the lit
///         read passes one document per placement (<see cref="PlaceDocuments" />), the same document object for every
///         placement that draws the same rows; the composer shares resources per document object as before.
///     </para>
/// </remarks>
internal static class Bs6SceneComposition
{
    /// <summary>The identity prefix of a mesh placement.</summary>
    public const string ObjectPrefix = "object:";

    /// <summary>The identity prefix of a flat placement.</summary>
    public const string FlatPrefix = "flat:";

    /// <summary>The placement identity of the k-th OBJD.</summary>
    /// <param name="ordinal">The OBJD ordinal.</param>
    /// <returns><c>object:&lt;k&gt;</c>.</returns>
    public static string ObjectIdentity(int ordinal)
    {
        return ObjectPrefix + ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The placement identity of the k-th FLAD.</summary>
    /// <param name="ordinal">The FLAD ordinal.</param>
    /// <returns><c>flat:&lt;k&gt;</c>.</returns>
    public static string FlatIdentity(int ordinal)
    {
        return FlatPrefix + ordinal.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     The k-th OBJD's composition identity: <see cref="ObjectIdentity" />, or, in a read drawn by palette light
    ///     programs, <see cref="Bs6ScenePaletteLight.PlacementName" /> (its record's placement name).
    /// </summary>
    /// <param name="ordinal">The OBJD ordinal.</param>
    /// <param name="placementNames">Whether the read names placements for palette light records.</param>
    /// <returns>The identity.</returns>
    public static string PlacementIdentity(int ordinal, bool placementNames)
    {
        return placementNames ? Bs6ScenePaletteLight.PlacementName(ordinal) : ObjectIdentity(ordinal);
    }

    /// <summary>
    ///     The placements: every OBJD whose mesh resolved, in OBJD order, then every FLAD whose sprite resolved, in FLAD
    ///     order.
    /// </summary>
    /// <param name="file">The parsed level.</param>
    /// <param name="objectMeshes">Per OBJD, its resolved mesh, or null when it is out of range or unresolved.</param>
    /// <param name="flatSprites">Per FLAD, its resolved sprite, or null when it names none or is unresolved.</param>
    /// <returns>The placements in composition order.</returns>
    public static IReadOnlyList<ModelScenePlacement> Placements(Bs6File file, IReadOnlyList<Bs6SceneMesh?> objectMeshes,
        IReadOnlyList<Bs6SceneSprite?> flatSprites)
    {
        ArgumentNullException.ThrowIfNull(objectMeshes);
        ArgumentNullException.ThrowIfNull(flatSprites);
        return PlaceDocuments(file, objectMeshes.Select(static mesh => mesh?.Placement).ToList(),
            flatSprites.Select(static sprite => sprite?.Placement).ToList());
    }

    /// <summary>
    ///     The placements of given documents: every OBJD with a document, in OBJD order, then every FLAD with one, in FLAD
    ///     order. The lit world view passes one document per placement (<see cref="Bs6SceneLighting" />), where a mesh's
    ///     placements can draw different rows.
    /// </summary>
    /// <param name="file">The parsed level.</param>
    /// <param name="objectDocuments">Per OBJD, the document it places, or null when it places none.</param>
    /// <param name="flatDocuments">Per FLAD, the document it places, or null when it places none.</param>
    /// <param name="placementNames">
    ///     Whether the OBJDs are named for palette light placement records (<see cref="PlacementIdentity" />).
    /// </param>
    /// <returns>The placements in composition order.</returns>
    public static IReadOnlyList<ModelScenePlacement> PlaceDocuments(Bs6File file,
        IReadOnlyList<ModelDocument?> objectDocuments, IReadOnlyList<ModelDocument?> flatDocuments,
        bool placementNames = false)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(objectDocuments);
        ArgumentNullException.ThrowIfNull(flatDocuments);
        var placements = new List<ModelScenePlacement>();
        for (var k = 0; k < file.Objects.Count; k++)
        {
            if (objectDocuments[k] is { } document)
            {
                var placed = file.Objects[k];
                placements.Add(new ModelScenePlacement(PlacementIdentity(k, placementNames), document,
                    Bs6SceneUnits.PlacementMatrix(placed.Position, placed.Angles)));
            }
        }

        for (var k = 0; k < file.Flats.Count; k++)
        {
            if (flatDocuments[k] is { } document)
            {
                placements.Add(new ModelScenePlacement(FlatIdentity(k), document,
                    Bs6SceneUnits.FlatMatrix(file.Flats[k].Position)));
            }
        }

        return placements;
    }

    /// <summary>Composes the placements (see the type remarks).</summary>
    /// <param name="name">The level's display name.</param>
    /// <param name="placements">The placements.</param>
    /// <param name="sourceIdentity">The level occurrence's identity.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    /// <returns>The composed document and the per-placement maps.</returns>
    /// <exception cref="NotSupportedException">More placements than the composer admits, or none at all.</exception>
    public static ModelCompositionResult Compose(string name, IReadOnlyList<ModelScenePlacement> placements,
        string sourceIdentity, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(placements);
        if (placements.Count > ModelSceneComposer.MaximumPlacements)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}': {placements.Count} placed meshes and flats exceed the composer's " +
                $"{ModelSceneComposer.MaximumPlacements} placements."));
        }

        return ModelSceneComposer.Compose(name, placements, Bs6SceneUnits.Units, Bs6SceneUnits.Basis, sourceIdentity,
            cancellationToken);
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
