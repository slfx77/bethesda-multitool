using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     One map's drawable RGM rows, retaining the reader's exact immutable placement documents and transforms.
///     Each distinct model has one shared document with indexed native rows, retargeted normally by Shared per placement.
///     The terrain, a model placed once, or an empty metadata placement carries document-native rows, diagnostics and
///     conventional layer sets once. At the 4,096-placement cap with no unique model, only the first placement gets a
///     separate metadata wrapper instead of exceeding the cap. All typed resources and immutable payloads are reused.
/// </summary>
internal sealed class RedguardWorldParts
{
    private readonly IReadOnlyDictionary<string, ModelDocument> _models;

    private RedguardWorldParts(string documentKey, IReadOnlyDictionary<string, ModelDocument> models,
        IReadOnlyList<WorldSceneInstance> instances, IReadOnlyDictionary<ulong, MapMarker> markers)
    {
        DocumentKey = documentKey;
        _models = models;
        Instances = instances;
        Markers = markers;
    }

    /// <summary>The unchanged external whole-map model key.</summary>
    public string DocumentKey { get; }

    /// <summary>The reader's drawable placements in composition order, followed by an empty metadata owner when needed.</summary>
    public IReadOnlyList<WorldSceneInstance> Instances { get; }

    /// <summary>The existing 2D markers of drawable rows only; terrain has no marker.</summary>
    public IReadOnlyDictionary<ulong, MapMarker> Markers { get; }

    /// <summary>Resolves an internal part key without another model read.</summary>
    public bool TryGetModel(string key, [NotNullWhen(true)] out ModelDocument? model) => _models.TryGetValue(key, out model);

    /// <summary>Publishes already-resolved placements without changing their geometry, resources or transforms.</summary>
    public static RedguardWorldParts Build(RedguardWorldLevel level, ModelDocument composed,
        IReadOnlyList<ModelScenePlacement> placements, RedguardSceneParts source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(composed);
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(source);
        var allMarkers = RedguardWorldMarkers.Build(level, cancellationToken);
        var byId = allMarkers.Entries.Concat(allMarkers.Placements).ToDictionary(static marker => marker.Id);
        var markers = new Dictionary<ulong, MapMarker>();
        var models = new Dictionary<string, ModelDocument>(StringComparer.Ordinal);
        var keys = new Dictionary<ModelDocument, string>(ReferenceEqualityComparer.Instance);
        var documents = SourceDocuments(source);
        var decorated = new Dictionary<ModelDocument, ModelDocument>(ReferenceEqualityComparer.Instance);
        var counts = new Dictionary<ModelDocument, int>(ReferenceEqualityComparer.Instance);
        foreach (var placement in placements)
        {
            counts[placement.Model] = counts.GetValueOrDefault(placement.Model) + 1;
        }
        var instances = new List<WorldSceneInstance>(placements.Count);
        var terrain = placements.FirstOrDefault(static placement => placement.Identity == RedguardSceneComposition.TerrainIdentity);
        var metadataOwner = terrain ?? placements.FirstOrDefault(placement => counts[placement.Model] == 1);
        var cappedOwner = metadataOwner is null && placements.Count == ModelSceneComposer.MaximumPlacements
            ? placements[0]
            : null;
        var documentStates = composed.NativeStates.Where(static state => state.Target.Kind == SceneElementKind.Document)
            .ToArray();
        foreach (var placement in placements)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var id = Element(level, placement.Identity);
            if (!decorated.TryGetValue(placement.Model, out var model))
            {
                // Use the reader's original local targets and payloads. The whole-map reader had stripped them for
                // composition and restored them only on the final document through each model's first placement.
                var native = documents[placement.Model].NativeStates
                    .Where(static state => state.Target.Kind != SceneElementKind.Document).ToArray();
                model = native.Length > 0 ? WithMetadata(placement.Model, [], native, null) : placement.Model;
                if (ReferenceEquals(placement, metadataOwner))
                {
                    var members = ReferenceEquals(placement, terrain)
                        ? Enumerable.Range(0, model.Nodes.Count).ToArray()
                        : [];
                    model = WithMetadata(model, composed.Diagnostics, model.NativeStates.Concat(documentStates), members);
                }
                decorated.Add(placement.Model, model);
            }

            if (ReferenceEquals(placement, cappedOwner))
            {
                model = WithMetadata(model, composed.Diagnostics, model.NativeStates.Concat(documentStates), []);
            }
            if (!keys.TryGetValue(model, out var key))
            {
                key = level.Document.ModelKey + "#part/" + placement.Identity;
                keys.Add(model, key);
                models.Add(key, model);
            }

            if (byId.TryGetValue(id, out var marker))
            {
                markers.Add(id, marker);
            }
            instances.Add(new WorldSceneInstance(id, key, placement.Transform));
        }

        if (metadataOwner is null && cappedOwner is null)
        {
            var key = level.Document.ModelKey + "#part/metadata";
            var metadata = new ModelDocument(composed.SourceFormat, composed.Name,
                [new SceneDefinition(composed.Name, [])], [], [], sourceIdentity: composed.SourceIdentity,
                diagnostics: composed.Diagnostics, units: composed.Units, sourceBasis: composed.SourceBasis,
                nativeStates: documentStates, layerSets: RedguardSceneLayers.Create([]))
            {
                SourceProvenance = composed.SourceProvenance
            };
            models.Add(key, metadata);
            instances.Add(new WorldSceneInstance(RedguardWorldLegend.GeometryElement, key, Matrix4x4.Identity));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return new RedguardWorldParts(level.Document.ModelKey, models, instances.AsReadOnly(), markers);
    }

    private static ulong Element(RedguardWorldLevel level, string identity)
    {
        if (identity == RedguardSceneComposition.TerrainIdentity)
        {
            return RedguardWorldLegend.GeometryElement;
        }
        var separator = identity.IndexOf(':');
        if (separator < 0 || !int.TryParse(identity.AsSpan(separator + 1), NumberStyles.None,
                CultureInfo.InvariantCulture, out var ordinal))
        {
            throw new InvalidDataException("The Redguard placement has no RGM row identity: " + identity);
        }
        var kind = identity[..separator] switch
        {
            "static" when (uint)ordinal < (uint)level.Rgm.StaticMeshes.Count => RedguardWorldLegend.Static,
            "object" when (uint)ordinal < (uint)level.Rgm.Placements.Count =>
                RedguardWorldMarkers.Category(level.Rgm.Placements[ordinal]),
            "flat" when (uint)ordinal < (uint)level.Rgm.Flats.Count => RedguardWorldLegend.Flat,
            _ => throw new InvalidDataException("The Redguard placement is outside its RGM rows: " + identity)
        };
        return RedguardWorldLegend.Element(kind, ordinal);
    }

    private static Dictionary<ModelDocument, ModelDocument> SourceDocuments(RedguardSceneParts source)
    {
        var documents = new Dictionary<ModelDocument, ModelDocument>(ReferenceEqualityComparer.Instance);
        foreach (var mesh in source.Meshes)
        {
            if (mesh is { Placement: { } placement, Document: { } document })
            {
                documents.TryAdd(placement, document);
            }
        }

        foreach (var flat in source.Flats)
        {
            if (flat is { Placement: { } placement, Document: { } document })
            {
                documents.TryAdd(placement, document);
            }
        }

        if (source.Terrain is { Placement: { } terrain, Document: { } ground })
        {
            documents.Add(terrain, ground);
        }

        return documents;
    }

    private static ModelDocument WithMetadata(ModelDocument model, IReadOnlyList<SceneDiagnostic> diagnostics,
        IEnumerable<SceneNativeState> native, IReadOnlyList<int>? terrainMembers)
    {
        return new ModelDocument(model.SourceFormat, model.Name, model.Scenes, model.Nodes, model.Meshes,
            model.Materials, model.Images, model.Samplers, model.Animations, model.DefaultSceneIndex,
            model.SourceIdentity, model.ExtrasJson, model.Skins, diagnostics, model.Units, model.SourceBasis,
            native, terrainMembers is null ? model.LayerSets : RedguardSceneLayers.Create(terrainMembers),
            model.Palettes, model.Cameras)
        {
            ReflectedFaces = model.ReflectedFaces,
            SourceProvenance = model.SourceProvenance
        };
    }
}
