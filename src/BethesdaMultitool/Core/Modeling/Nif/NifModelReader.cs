using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The cut-1a NIF model reader (design section 2.3, plan sections 2 and 3): 20.2.0.7, user 11, BS 14, 21, 26, 32
///     and 34, in either byte order, read straight into Shared's <see cref="ModelDocument" /> with an independent census
///     of every header block.
/// </summary>
/// <remarks>
///     <para>
///         Slices 2 and 3: the node hierarchy with names, roles and the TRS rule, units and basis, the stored geometry
///         and morph targets of every placed NiTriShape, BSSegmentedTriShape and NiTriStrips
///         (<see cref="NifModelGeometryReader" />), native state for the header, every block and every primitive, and
///         complete coverage. Materials, textures, skins, billboards, layer sets and console packed geometry are later
///         slices; their blocks are classified NativeOnly with a reason naming the slice, and nothing is fabricated for
///         them. Geometry blocks placed in the hierarchy always become nodes (with their transforms), with a mesh when
///         their geometry was typed.
///     </para>
///     <para>
///         Reading: the bytes are read once under <see cref="MaximumSourceBytes" /> and hashed, parsed by NifParser,
///         checked against the cut-1a key, decoded once per block by <see cref="NifBlockDecoder" /> (strict for NiNode
///         subclasses and the geometry, geometry-data and morph-data types, which this reader types; tolerant for the
///         rest, with any failure reported as a diagnostic and kept in native state), and checked for layout and footer
///         before anything is built. Corrupt input throws <see cref="InvalidDataException" />; an out-of-scope key or
///         animation root throws <see cref="NotSupportedException" />.
///     </para>
/// </remarks>
public sealed class NifModelReader : IModelSourceReader
{
    /// <summary>The largest NIF the reader loads; larger inputs are refused before any allocation beyond it.</summary>
    public const int MaximumSourceBytes = 256 * 1024 * 1024;

    /// <summary>
    ///     The most blocks one file may declare: one native-state row per block plus the header row must fit
    ///     <see cref="ModelDocument.MaximumNativeStates" />, which also keeps the census inside
    ///     <see cref="ModelSourceCoverage.MaximumElements" />. The per-primitive rows are checked once the geometry is
    ///     read, and a file whose blocks and primitives together exceed the row budget is not supported.
    /// </summary>
    public const int MaximumBlocks = ModelDocument.MaximumNativeStates - 1;

    /// <summary>Diagnostic code for a block kept as native state from a partial (tolerant) decode.</summary>
    public const string DecodeIncompleteDiagnostic = "bmt.nif.decode-incomplete";

    private const int MaximumDecodeDiagnostics = 256;

    /// <inheritdoc />
    public string FormatId => "bmt.nif";

    /// <inheritdoc />
    /// <remarks>Slices 2 and 3 decode no image; later slices keep inspection free of pixel decoding (plan section 4).</remarks>
    public bool SupportsInspectionWithoutPixelDecoding => true;

    /// <inheritdoc />
    public ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        return NifModelProbe.Probe(candidate);
    }

    /// <inheritdoc />
    public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(context);
        if (item.Reference != context.Item.Reference || !ReferenceEquals(item.Source, context.Item.Source))
        {
            throw new ArgumentException("The reader and context must borrow the same source occurrence.",
                nameof(item));
        }

        if (context.CacheScope is not NifModelReadCache cache)
        {
            throw new ArgumentException("NIF reading requires a fresh NifModelReadCache.", nameof(context));
        }

        cache.Bind(item.Reference);
        cancellationToken.ThrowIfCancellationRequested();
        var units = NifModelUnits.Resolve(context.AppOptions);
        if (item.Length > MaximumSourceBytes)
        {
            throw new NotSupportedException(
                $"The NIF declares {item.Length} bytes, more than the reader's {MaximumSourceBytes}-byte budget.");
        }

        var bytes = ReadBytes(context.Input, MaximumSourceBytes, cancellationToken);
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(bytes));
        var info = NifParser.Parse(bytes)
                   ?? throw new InvalidDataException("The NIF header could not be parsed (truncated or malformed).");
        if (NifModelProbe.ScopeRejection(info.BinaryVersion, info.UserVersion, info.BsVersion) is { } rejection)
        {
            throw new NotSupportedException(rejection);
        }

        if (info.BlockCount > MaximumBlocks)
        {
            throw new NotSupportedException(
                $"The NIF declares {info.BlockCount} blocks, more than the {MaximumBlocks} the model budgets allow.");
        }

        var schema = NifSchema.LoadEmbedded();
        var decoder = new NifBlockDecoder(schema, info, bytes);
        var footer = decoder.ValidateLayout();
        var census = NifModelCoverage.Census(decoder.Header);
        CheckRoots(schema, info, footer);
        var blocks = DecodeBlocks(decoder, schema, info, cancellationToken);

        var state = new NifModelReadState(item, context.NativeDetail, bytes, sha256, info, schema, decoder, footer,
            blocks);
        var graph = NifModelNodeReader.Read(state, cancellationToken);
        state.Diagnostics.AddRange(graph.Diagnostics);
        AddDecodeDiagnostics(state);

        var geometry = NifModelGeometryReader.Read(state, graph, cancellationToken);
        state.Diagnostics.AddRange(geometry.Diagnostics);
        graph = NifModelNodeReader.WithMeshes(graph, geometry.MeshByGeometryBlock);
        if (1L + blocks.Length + geometry.PrimitiveRows.Count > ModelDocument.MaximumNativeStates)
        {
            throw new NotSupportedException(
                $"The NIF's {blocks.Length} blocks and {geometry.PrimitiveRows.Count} primitives need more native-state " +
                $"rows than the {ModelDocument.MaximumNativeStates} a document allows.");
        }

        var reachable = NifModelCoverage.ReferenceReachability(blocks, footer.Roots, cancellationToken);
        var classifications = new ModelSourceClassification[blocks.Length];
        for (var i = 0; i < classifications.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            classifications[i] = NifModelCoverage.Classify(schema, i, blocks[i].Type,
                graph.OccurrencesByBlock[i].Count > 0, reachable[i],
                geometry.Dispositions.TryGetValue(i, out var disposition) ? disposition : null);
        }

        var nativeStates = NifModelNativeState.Build(state, graph, geometry, cancellationToken);
        var name = Path.GetFileNameWithoutExtension(item.Reference.Path);
        var document = new ModelDocument(FormatId, name, [new SceneDefinition(name, graph.RootNodeIndices)],
            graph.Nodes, geometry.Meshes, sourceIdentity: item.Reference.ToString(),
            diagnostics: state.Diagnostics, units: units, sourceBasis: NifModelUnits.Basis,
            nativeStates: nativeStates)
        {
            SourceProvenance = new SceneSourceProvenance(item.Reference.Path, sha256)
        };
        var coverage = NifModelCoverage.Build(item.Reference, decoder.Header, census, classifications,
            cancellationToken);
        return new ModelReadResult(document, coverage);
    }

    /// <summary>Copies at most the budget from the borrowed stream and leaves it open on every outcome.</summary>
    /// <exception cref="NotSupportedException">The stream holds more than <paramref name="maximumBytes" />.</exception>
    internal static byte[] ReadBytes(Stream input, int maximumBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        using var output = new MemoryStream();
        var buffer = new byte[64 * 1024];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = input.Read(buffer, 0, (int)Math.Min(buffer.Length, (long)maximumBytes - output.Length + 1));
            if (count == 0)
            {
                break;
            }

            if (output.Length + count > maximumBytes)
            {
                throw new NotSupportedException(
                    $"The NIF exceeds the reader's {maximumBytes}-byte budget.");
            }

            output.Write(buffer, 0, count);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return output.ToArray();
    }

    /// <summary>
    ///     Every footer root must be an NiAVObject (plan section 1, self-check 7); an animation-sequence root is a
    ///     <c>.kf</c> stream, which is recognized but read from cut 1b.
    /// </summary>
    private static void CheckRoots(NifSchema schema, NifInfo info, NifFooter footer)
    {
        for (var i = 0; i < footer.Roots.Count; i++)
        {
            var root = footer.Roots[i];
            var type = info.Blocks[root].TypeName;
            if (NifModelProbe.IsAnimationRoot(type))
            {
                throw new NotSupportedException(NifModelProbe.AnimationRootReason(type));
            }

            if (!schema.Inherits(type, "NiAVObject"))
            {
                throw new InvalidDataException(
                    $"NIF footer root {i} is block {root} ({type}), which is not an NiAVObject.");
            }
        }
    }

    private static NifDecodedBlock[] DecodeBlocks(NifBlockDecoder decoder, NifSchema schema, NifInfo info,
        CancellationToken cancellationToken)
    {
        var blocks = new NifDecodedBlock[info.Blocks.Count];
        for (var i = 0; i < blocks.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var type = info.Blocks[i].TypeName;
            var mode = schema.Inherits(type, "NiNode") || NifModelGeometryReader.IsStrictType(type)
                ? NifDecodeMode.Strict
                : NifDecodeMode.Tolerant;
            try
            {
                blocks[i] = decoder.Decode(i, mode);
            }
            catch (NifDecodeException failure)
            {
                throw new InvalidDataException(failure.Message, failure);
            }
        }

        return blocks;
    }

    private static void AddDecodeDiagnostics(NifModelReadState state)
    {
        var incomplete = state.Blocks.Where(block => !block.IsComplete).ToList();
        foreach (var block in incomplete.Take(MaximumDecodeDiagnostics))
        {
            var detail = block.Failure?.Message ??
                         (block.Problems.Count > 0
                             ? $"{block.Problems.Count} problem(s), first: {block.Problems[0].Message}"
                             : $"consumed {block.ConsumedBytes} of {block.Size} bytes");
            if (detail.Length > 2048)
            {
                detail = detail[..2048] + " [truncated]";
            }

            state.Diagnostics.Add(new SceneDiagnostic(DecodeIncompleteDiagnostic, DocumentText.Raw(
                $"Block {block.Index} ({block.Type}) is kept as native state from a partial decode: {detail}")));
        }

        if (incomplete.Count > MaximumDecodeDiagnostics)
        {
            state.Diagnostics.Add(new SceneDiagnostic(DecodeIncompleteDiagnostic, DocumentText.Raw(
                $"{incomplete.Count - MaximumDecodeDiagnostics} more block(s) are kept from partial decodes; " +
                "see their bmt.nif.block native state.")));
        }
    }
}
