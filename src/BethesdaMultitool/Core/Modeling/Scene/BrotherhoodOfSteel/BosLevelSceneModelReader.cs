using System.Globalization;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The Fallout: Brotherhood of Steel level scene reader, <c>bmt.bos.level</c> (BoS level plan, slices S4 and S5): one
///     PS2 or Xbox level <c>.DDF</c> with its clumps, read as one composed 3D document of its world, registered in the
///     <c>scene</c> registry only (<see cref="BethesdaSceneRegistration" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or Fallout: Brotherhood of Steel; the level file is read under
///         <see cref="BosLevelSceneFormat.MaximumSourceBytes" /> and loaded with its companion clumps through the context's
///         resolver (<see cref="BosLevelSceneLoad" />: a master table such as ALL.DDF, a file with no level record and a
///         level whose disc ships no world, the Xbox LAB_2b, are refused, NotSupported); the console is chosen from the
///         world's content; the world document is built (<see cref="BosLevelSceneWorld" />) and placed once at identity
///         through Shared's <c>ModelSceneComposer</c> (<see cref="BosLevelSceneComposition" />).
///     </para>
///     <para>
///         The document: the composition re-stated under this format id with the level's units and basis
///         (<see cref="BosLevelSceneUnits" />), the level file's path and SHA-256 as provenance, the six conventional layer
///         sets (<see cref="SceneLayerKinds" />: <c>scene.markers</c> holds the markers node, every other set is empty: the
///         three light names stay native rows, the collision layer is slice S7's, and a level has no editor, terrain or
///         ceiling node), the scene's native rows (<see cref="BosLevelSceneNativeState" />) and diagnostics
///         (<see cref="BosLevelSceneDiagnostics" />). The census is every record, world region, element, descriptor and
///         placement (<see cref="BosLevelSceneCoverage" />). No reflected-face rule is declared: every material is
///         double-sided, so a mirrored element's negative-determinant transform loses no face.
///     </para>
///     <para>
///         Inspection (<see cref="ModelReadPurpose.Inspection" />) decodes no pixel: world texture images carry their
///         provenance and no payload and the water image keeps its original section only, so
///         <see cref="SupportsInspectionWithoutPixelDecoding" /> holds; every node, mesh, material and binding is the one a
///         conversion read builds.
///     </para>
/// </remarks>
public sealed class BosLevelSceneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest level file the reader loads (<see cref="BosLevelSceneFormat.MaximumSourceBytes" />).</summary>
    public const int MaximumSourceBytes = BosLevelSceneFormat.MaximumSourceBytes;

    /// <summary>The short <c>bmt.game</c> value the reader accepts beside the enum name.</summary>
    public const string GameAlias = "bos";

    private readonly IBosLevelSceneTextureCodec _codec;

    /// <summary>Creates the reader with the production pixel codec.</summary>
    public BosLevelSceneModelReader()
        : this(BosLevelSceneTextureCodec.Instance)
    {
    }

    /// <summary>Creates the reader with a given pixel codec (a spy in tests).</summary>
    /// <param name="codec">Every pixel operation the read performs.</param>
    internal BosLevelSceneModelReader(IBosLevelSceneTextureCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        _codec = codec;
    }

    /// <inheritdoc />
    public string FormatId => BosLevelSceneFormat.FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => BosLevelSceneFormat.Metadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return BosLevelSceneProbe.Probe(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.", nameof(item));
        }

        cancellationToken.ThrowIfCancellationRequested();
        RequireBrotherhoodOfSteel(context.AppOptions);
        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The level file declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        var bytes = Bs6SceneModelReader.ReadBounded(context.Input, MaximumSourceBytes, cancellationToken);
        var inputs = BosLevelSceneLoad.Load(item, context, bytes, cancellationToken);
        var world = BosLevelSceneWorld.Build(inputs, context.Purpose, _codec, cancellationToken);
        var composed = BosLevelSceneComposition.Compose(inputs.Name, world.Document, item.Reference.ToString(),
            cancellationToken);
        var document = Restate(item, context, inputs, world, composed, cancellationToken);
        var coverage = BosLevelSceneCoverage.Build(inputs, world, cancellationToken);
        return new ModelReadResult(document, coverage);
    }

    /// <summary>
    ///     Accepts an absent or <c>auto</c> game option, the enum name <c>FalloutBrotherhoodOfSteel</c> or
    ///     <see cref="GameAlias" />, without regard to case; refuses any other.
    /// </summary>
    /// <param name="options">The read's application options.</param>
    /// <exception cref="ArgumentException">The option names another game.</exception>
    internal static void RequireBrotherhoodOfSteel(IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.TryGetValue(BethesdaModelRegistration.GameOption, out var value))
        {
            return;
        }

        var trimmed = value.Trim();
        if (string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, GameAlias, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, nameof(BethesdaGame.FalloutBrotherhoodOfSteel), StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        throw new ArgumentException(
            $"A Brotherhood of Steel level is Fallout: Brotherhood of Steel's; the {BethesdaModelRegistration.GameOption} " +
            $"option '{value}' names another game (use {GameAlias} or auto).", nameof(options));
    }

    /// <summary>The composition re-stated as this format's document (see the type remarks).</summary>
    private static ModelDocument Restate(ModelSourceItem item, ModelReadContext context, BosLevelSceneInputs inputs,
        BosLevelSceneWorldResult world, ModelCompositionResult composed, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var scene = composed.Document;
        var nodeOffset = composed.Placements[0].NodeOffset;
        var native = new List<SceneNativeState>(scene.NativeStates);
        native.AddRange(BosLevelSceneNativeState.All(inputs, world, nodeOffset, context.NativeDetail));
        var diagnostics = new List<SceneDiagnostic>(scene.Diagnostics);
        diagnostics.AddRange(BosLevelSceneDiagnostics.All(inputs, world));
        var markers = nodeOffset + world.MarkersNode;
        var layerSets = scene.LayerSets.Concat(SceneLayerKinds.CreateLayerSets(kind =>
            string.Equals(kind, SceneLayerKinds.Markers, StringComparison.Ordinal) ? new[] { markers } : []));
        return new ModelDocument(BosLevelSceneFormat.FormatId, scene.Name, scene.Scenes, scene.Nodes, scene.Meshes,
            materials: scene.Materials, images: scene.Images, samplers: scene.Samplers, animations: scene.Animations,
            defaultSceneIndex: scene.DefaultSceneIndex, sourceIdentity: item.Reference.ToString(),
            extrasJson: scene.ExtrasJson, skins: scene.Skins, diagnostics: diagnostics, units: BosLevelSceneUnits.Units,
            sourceBasis: BosLevelSceneUnits.Basis, nativeStates: native, layerSets: layerSets, palettes: scene.Palettes,
            cameras: scene.Cameras)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, inputs.Sha256),
            ReflectedFaces = scene.ReflectedFaces
        };
    }
}
