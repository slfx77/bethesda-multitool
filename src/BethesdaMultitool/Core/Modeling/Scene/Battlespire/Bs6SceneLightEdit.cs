using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     One placed document of a lit scene under edit (<see cref="Bs6SceneLighting" />): its first mesh's primitives, its
///     materials and images as lists that only grow at the end or change in place, so every index the read document's
///     native rows and composition maps name keeps its meaning; and the variants already added, so one (image, ramp, row)
///     is one image per document.
/// </summary>
internal sealed class Bs6SceneLightEdit
{
    private readonly List<SceneMaterial> _materials;
    private readonly List<SceneImage> _images;
    private readonly List<ScenePrimitive> _primitives;
    private readonly Dictionary<(int Image, string Ramp, int Row), int> _variantImages = [];

    /// <summary>Opens a document for editing.</summary>
    /// <param name="source">A placed document with at least one mesh.</param>
    /// <exception cref="ArgumentException">The document holds no mesh.</exception>
    public Bs6SceneLightEdit(ModelDocument source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Meshes.Count == 0)
        {
            throw new ArgumentException("A lit document holds at least one mesh.", nameof(source));
        }

        Source = source;
        _primitives = [.. source.Meshes[0].Primitives];
        _materials = [.. source.Materials];
        _images = [.. source.Images];
    }

    /// <summary>The document as it was read.</summary>
    public ModelDocument Source { get; }

    /// <summary>The first mesh's primitives as edited.</summary>
    public IReadOnlyList<ScenePrimitive> Primitives => _primitives;

    /// <summary>The images as edited.</summary>
    public IReadOnlyList<SceneImage> Images => _images;

    /// <summary>The variant images added so far.</summary>
    public int VariantImages => _variantImages.Count;

    /// <summary>Whether anything was changed.</summary>
    public bool Changed { get; private set; }

    /// <summary>Replaces one material.</summary>
    /// <param name="index">The material's index.</param>
    /// <param name="material">The replacement.</param>
    public void SetMaterial(int index, SceneMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        _materials[index] = material;
        Changed = true;
    }

    /// <summary>Appends a material.</summary>
    /// <param name="material">The material.</param>
    /// <returns>Its index.</returns>
    public int AddMaterial(SceneMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        _materials.Add(material);
        Changed = true;
        return _materials.Count - 1;
    }

    /// <summary>Replaces one primitive of the first mesh.</summary>
    /// <param name="index">The primitive's index.</param>
    /// <param name="primitive">The replacement.</param>
    public void SetPrimitive(int index, ScenePrimitive primitive)
    {
        ArgumentNullException.ThrowIfNull(primitive);
        _primitives[index] = primitive;
        Changed = true;
    }

    /// <summary>Appends a primitive to the first mesh.</summary>
    /// <param name="primitive">The primitive.</param>
    public void AddPrimitive(ScenePrimitive primitive)
    {
        ArgumentNullException.ThrowIfNull(primitive);
        _primitives.Add(primitive);
        Changed = true;
    }

    /// <summary>The variant image already added for an image, a ramp and a row, if any.</summary>
    /// <param name="image">The base image's index.</param>
    /// <param name="ramp">The ramp's identity.</param>
    /// <param name="row">The row.</param>
    /// <param name="variant">The variant image's index.</param>
    /// <returns>True when it was added before.</returns>
    public bool TryGetVariantImage(int image, string ramp, int row, out int variant)
    {
        return _variantImages.TryGetValue((image, ramp, row), out variant);
    }

    /// <summary>Appends a variant image for an image, a ramp and a row.</summary>
    /// <param name="image">The base image's index.</param>
    /// <param name="ramp">The ramp's identity.</param>
    /// <param name="row">The row.</param>
    /// <param name="variant">The variant image.</param>
    /// <returns>Its index.</returns>
    public int AddVariantImage(int image, string ramp, int row, SceneImage variant)
    {
        ArgumentNullException.ThrowIfNull(variant);
        _images.Add(variant);
        Changed = true;
        _variantImages.Add((image, ramp, row), _images.Count - 1);
        return _images.Count - 1;
    }

    /// <summary>The edited document, or the read document itself when nothing changed.</summary>
    /// <returns>The document.</returns>
    public ModelDocument Build()
    {
        if (!Changed)
        {
            return Source;
        }

        var meshes = new List<SceneMesh>(Source.Meshes);
        var first = Source.Meshes[0];
        meshes[0] = new SceneMesh(first.Name, _primitives, first.ExtrasJson, first.MorphWeights);
        return new ModelDocument(Source.SourceFormat, Source.Name, Source.Scenes, Source.Nodes, meshes,
            materials: _materials, images: _images, samplers: Source.Samplers, animations: Source.Animations,
            defaultSceneIndex: Source.DefaultSceneIndex, sourceIdentity: Source.SourceIdentity,
            extrasJson: Source.ExtrasJson, skins: Source.Skins, diagnostics: Source.Diagnostics, units: Source.Units,
            sourceBasis: Source.SourceBasis, nativeStates: Source.NativeStates, layerSets: Source.LayerSets,
            palettes: Source.Palettes, cameras: Source.Cameras)
        {
            SourceProvenance = Source.SourceProvenance,
            ReflectedFaces = Source.ReflectedFaces
        };
    }
}
