using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Tests.CLI.Commands.Scene;

/// <summary>
///     A scene reader for the <c>scene</c> shell tests (cut-2 SCENE-3D plan, slice S0): it recognizes content opening with
///     <see cref="Magic" /> and, by its <see cref="FakeSceneBehavior" />, returns a two-node document (an unlayered
///     <c>body</c> and a <c>lightbulb</c> in the default-off <c>scene.lights</c> set, beside the other conventional kinds'
///     empty sets), or, when asked, a three-node document whose <c>ceiling</c> is the one member of the default-on
///     <c>scene.ceilings</c> set; it throws a corrupt-input failure, or cancels the caller's token mid-read. Its format
///     metadata declares the 3D dimension rule unless told not to.
/// </summary>
internal sealed class FakeSceneReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The four bytes the reader recognizes.</summary>
    public static readonly byte[] Magic = "SCNE"u8.ToArray();

    /// <summary>The lights set's one member, node 1.</summary>
    private static readonly int[] LightMembers = [1];

    /// <summary>The ceilings set's one member, node 2.</summary>
    private static readonly int[] CeilingMembers = [2];

    private readonly FakeSceneBehavior _behavior;
    private readonly Action? _cancel;
    private readonly bool _declaresDimension;
    private readonly bool _withCeiling;

    /// <summary>Creates a reader.</summary>
    /// <param name="formatId">The format id.</param>
    /// <param name="behavior">What a read does.</param>
    /// <param name="cancel">Cancels the caller's token, for <see cref="FakeSceneBehavior.Cancel" />.</param>
    /// <param name="declaresDimension">Whether the metadata carries the dimension rule.</param>
    /// <param name="withCeiling">Whether the document adds a <c>ceiling</c> node in <c>scene.ceilings</c>.</param>
    public FakeSceneReader(string formatId, FakeSceneBehavior behavior = FakeSceneBehavior.Succeed,
        Action? cancel = null, bool declaresDimension = true, bool withCeiling = false)
    {
        FormatId = formatId;
        _behavior = behavior;
        _cancel = cancel;
        _declaresDimension = declaresDimension;
        _withCeiling = withCeiling;
    }

    /// <inheritdoc />
    public string FormatId { get; }

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => new("Fake scene", ["SCNE"], new SceneUnits(1d,
            SceneValueProvenance.Assumed, "test units"), "fixed",
        _declaresDimension ? new[] { SceneDimension.ThreeDRule } : Array.Empty<ModelStaticAdmissionRule>());

    /// <summary>The number of reads that started.</summary>
    public int Reads { get; private set; }

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return candidate.Content.Length >= Magic.Length && candidate.Content[..Magic.Length].SequenceEqual(Magic)
            ? new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed,
                new ModelProbeEvidence(0, Magic.Length, "SCNE magic"))
            : ModelProbeResult.NotAModel;
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        Reads++;
        switch (_behavior)
        {
            case FakeSceneBehavior.Throw:
                throw new InvalidDataException("The fake scene is corrupt.");
            case FakeSceneBehavior.Cancel:
                _cancel?.Invoke();
                throw new OperationCanceledException(cancellationToken);
        }

        var vertices = new[]
        {
            new SceneVertex(Vector3.Zero, Vector3.UnitZ, Vector4.One, Vector2.Zero),
            new SceneVertex(Vector3.UnitX, Vector3.UnitZ, Vector4.One, Vector2.UnitX),
            new SceneVertex(Vector3.UnitY, Vector3.UnitZ, Vector4.One, Vector2.UnitY)
        };
        var mesh = new SceneMesh("tri", [new ScenePrimitive("tri", vertices, [0, 1, 2], materialIndex: 0)]);
        var material = new SceneMaterial("plain", Vector4.One, doubleSided: true, unlit: false);
        var nodes = new List<SceneNode>
        {
            new("body", Matrix4x4.Identity, meshIndex: 0),
            new("lightbulb", Matrix4x4.CreateTranslation(0f, 2f, 0f), meshIndex: 0)
        };
        if (_withCeiling)
        {
            nodes.Add(new SceneNode("ceiling", Matrix4x4.CreateTranslation(0f, 4f, 0f), meshIndex: 0));
        }

        var layers = SceneLayerKinds.CreateLayerSets(kind => kind switch
        {
            SceneLayerKinds.Lights => LightMembers,
            SceneLayerKinds.Ceilings when _withCeiling => CeilingMembers,
            _ => Array.Empty<int>()
        });
        var document = new ModelDocument(FormatId, "fake",
            [new SceneDefinition("fake", Enumerable.Range(0, nodes.Count))], nodes, [mesh],
            materials: [material], units: new SceneUnits(1d, SceneValueProvenance.Assumed, "test units"),
            sourceBasis: new SceneSourceBasis(Vector3.UnitY, Vector3.UnitZ, SceneHandedness.RightHanded,
                provenance: SceneValueProvenance.Assumed, evidence: "test basis"),
            layerSets: layers);
        var coverage = new ModelSourceCoverage(item.Reference, "the whole fake file",
            [new ModelSourceElement("whole", "fake")],
            [new ModelSourceClassification("whole", ModelSourceCoverageKind.Typed)], cancellationToken);
        return new ModelReadResult(document, coverage);
    }
}
