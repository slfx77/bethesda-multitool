using System.Globalization;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The Daggerfall dungeon block scene reader, <c>bmt.daggerfall.rdb</c> (cut-2 SCENE-3D plan, slice S3; design appendix
///     C.1, "Daggerfall RMB, RDB and dungeons, with the lights, flats and actions dropped today"): one RDB record, a
///     BLOCKS.BSA entry or a loose <c>.RDB</c>, read as one composed 3D document of its placed models and flats, registered
///     in the <c>scene</c> registry only (<see cref="BethesdaSceneRegistration" />).
/// </summary>
/// <remarks>
///     <para>
///         Reading: the game option must be absent, <c>auto</c> or Daggerfall; the record is read under
///         <see cref="DaggerfallRdbSceneFormat.MaximumSourceBytes" />, parsed by BMT's <c>DaggerfallRdbBlock</c>
///         (<see cref="DaggerfallSceneBlock" />), counted by the fail-closed pre-pass, and read by the shared Daggerfall
///         scene read (<see cref="DaggerfallSceneReading" />): every model's reference slot names an ARCH3D id, read once as
///         its cut-1c XnGine document (<see cref="DaggerfallSceneMeshes" />, through the context's companion resolver:
///         ARCH3D.BSA, then a loose record), every flat's TEXTURE record becomes one billboard quad document
///         (<see cref="DaggerfallSceneFlats" />) except a TEXTURE.199 flat, which is a marker row and no billboard
///         (<see cref="DaggerfallRdbMarkers" />; a block read alone has no grid entry, so its record-10 flat is kept as a start
///         marker with the reason, and no marker has a serial), and the placements are composed through Shared's
///         <c>ModelSceneComposer</c> (<see cref="DaggerfallSceneComposition" />) with the transforms of
///         <see cref="DaggerfallSceneUnits" />. A block that places nothing at all is declined (NotSupported). Lights and
///         actions stay native rows (SA-L1, SA-L2).
///     </para>
///     <para>
///         Inspection (<see cref="ModelReadPurpose.Inspection" />) decodes no pixel, so
///         <see cref="SupportsInspectionWithoutPixelDecoding" /> holds. The census is every structure of the record
///         (<see cref="DaggerfallSceneCoverage" />).
///     </para>
/// </remarks>
public sealed class DaggerfallRdbSceneModelReader : IModelSourceReader, IModelSourceFormatMetadataProvider
{
    /// <summary>The largest block the reader loads (<see cref="DaggerfallRdbSceneFormat.MaximumSourceBytes" />).</summary>
    public const int MaximumSourceBytes = DaggerfallRdbSceneFormat.MaximumSourceBytes;

    private readonly IXnGineTextureCodec _codec;

    /// <summary>Creates the reader with the production pixel codec.</summary>
    public DaggerfallRdbSceneModelReader()
        : this(XnGineTextureCodec.Instance)
    {
    }

    /// <summary>Creates the reader with a given pixel codec (a spy in tests).</summary>
    /// <param name="codec">Every pixel operation the mesh and sprite reads perform.</param>
    internal DaggerfallRdbSceneModelReader(IXnGineTextureCodec codec)
    {
        ArgumentNullException.ThrowIfNull(codec);
        _codec = codec;
    }

    /// <inheritdoc />
    public string FormatId => DaggerfallRdbSceneFormat.FormatId;

    /// <inheritdoc />
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelSourceFormatMetadata FormatMetadata => DaggerfallRdbSceneFormat.Metadata;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return DaggerfallRdbSceneModelProbe.Probe(candidate);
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
        DaggerfallSceneReading.RequireDaggerfall(context.AppOptions);
        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The block declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget."));
        }

        context = DaggerfallSceneReading.WithCancellationAwareResolver(context);
        var bytes = Bs6SceneModelReader.ReadBounded(context.Input, MaximumSourceBytes, cancellationToken);
        var fileName = Path.GetFileName(item.Reference.Path);
        var block = DaggerfallSceneBlock.Parse(bytes, fileName);
        var inputs = new DaggerfallSceneInputs(FormatId, Path.GetFileNameWithoutExtension(fileName), block.Sha256,
            [new DaggerfallScenePlacedBlock(null, block, 0, 0)], true,
            new Dictionary<DaggerfallSceneBlock, ModelSourceItem>());
        var (document, blocks) = DaggerfallSceneReading.Read(item, context, _codec, inputs, [], [], cancellationToken);
        var coverage = DaggerfallSceneCoverage.BuildBlock(item.Reference, blocks[0], cancellationToken);
        return new ModelReadResult(document, coverage);
    }
}
