using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Types the geometry of every placed NiTriShape, BSSegmentedTriShape and NiTriStrips block (plan section 3,
///     "Geometry"; section 6, slice 3): one <see cref="SceneMesh" /> per geometry block with one
///     <see cref="ScenePrimitive" />, in geometry-block order, which every occurrence of the block places through its
///     node's mesh index. Streams follow <see cref="NifModelGeometryData" />, triangles
///     <see cref="NifStripTriangulator" />, morphs <see cref="NifModelMorphReader" />.
/// </summary>
/// <remarks>
///     <para>
///         Scope: stored (inline) streams in either byte order, which the decoder has already put in host order.
///         Geometry whose data names a BSPackedAdditionalGeometryData (the console packed layout) is not guessed: the
///         geometry, its data and the packed block stay NativeOnly <see cref="NifModelCoverage.PackedGeometryReason" />
///         until slice 10. Data naming an NiAdditionalGeometryData (PC landscape LOD) is typed from its inline streams;
///         the additional block stays NativeOnly <see cref="NifModelCoverage.AdditionalGeometryReason" />.
///     </para>
///     <para>
///         Later slices own the rest: the material index stays null (slice 5) and the skin index stays null (slice 7),
///         while skinned geometry still gets its stored streams. A geometry that yields no triangle or no vertex emits
///         no primitive (Shared rejects empty primitives); it and its data are NativeOnly
///         <see cref="NifModelCoverage.EmptyGeometryReason" /> and its node stays placed without a mesh.
///     </para>
///     <para>
///         Corrupt input throws <see cref="InvalidDataException" />: a geometry whose Data link names a block of the
///         wrong data type, or the data errors listed on <see cref="NifModelGeometryData" />.
///     </para>
/// </remarks>
internal static class NifModelGeometryReader
{
    /// <summary>The native-state kind of the per-primitive rows.</summary>
    public const string PrimitiveKind = "bmt.nif.primitive";

    /// <summary>The payload version of <see cref="PrimitiveKind" /> rows.</summary>
    public const int PrimitivePayloadVersion = 1;

    /// <summary>The console packed-stream block type.</summary>
    public const string PackedAdditionalDataType = "BSPackedAdditionalGeometryData";

    /// <summary>The geometry block types this reader types, with the data type each must reference.</summary>
    private static readonly Dictionary<string, string> DataTypeByGeometryType = new(StringComparer.Ordinal)
    {
        ["NiTriShape"] = "NiTriShapeData",
        ["BSSegmentedTriShape"] = "NiTriShapeData",
        ["NiTriStrips"] = "NiTriStripsData"
    };

    /// <summary>True for the geometry block types this reader types (NiTriShape, BSSegmentedTriShape, NiTriStrips).</summary>
    public static bool IsGeometryType(string type)
    {
        return DataTypeByGeometryType.ContainsKey(type);
    }

    /// <summary>
    ///     The block types whose content this reader turns into typed state, which the reader therefore decodes strictly
    ///     (plan section 1: a typed block type that does not decode exactly is corrupt input).
    /// </summary>
    public static bool IsStrictType(string type)
    {
        return IsGeometryType(type) ||
               type is "NiTriShapeData" or "NiTriStripsData" or NifModelMorphReader.MorphDataType;
    }

    /// <summary>Reads the geometry of every placed geometry block.</summary>
    /// <exception cref="InvalidDataException">See the type remarks.</exception>
    public static NifModelGeometryResult Read(NifModelReadState state, NifModelNodeGraph graph,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(graph);
        var meshes = new List<SceneMesh>();
        var meshByGeometry = new Dictionary<int, int>();
        var meshByFed = new Dictionary<int, int>();
        var dispositions = new Dictionary<int, NifModelBlockDisposition>();
        var rows = new List<NifModelPrimitiveRow>();
        var diagnostics = new NifModelDiagnosticSink();
        var dataCache = new Dictionary<int, NifModelGeometryData>();

        for (var index = 0; index < state.Blocks.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var shape = state.Blocks[index];
            if (graph.OccurrencesByBlock[index].Count == 0 ||
                !DataTypeByGeometryType.TryGetValue(shape.Type, out var expectedDataType))
            {
                continue;
            }

            var dataIndex = DataLink(state, shape, expectedDataType);
            if (dataIndex is null)
            {
                MarkUntyped(state, shape, null, NifModelCoverage.EmptyGeometryReason, dispositions);
                continue;
            }

            if (!dataCache.TryGetValue(dataIndex.Value, out var data))
            {
                data = NifModelGeometryData.Read(state, dataIndex.Value, diagnostics, cancellationToken);
                dataCache.Add(dataIndex.Value, data);
            }

            if (data.UntypedReason is { } reason)
            {
                MarkUntyped(state, shape, data.BlockIndex, reason, dispositions);
                continue;
            }

            var morph = NifModelMorphReader.Read(state, shape, data, diagnostics);
            var name = graph.FactsByBlock.TryGetValue(index, out var facts) ? facts.Name : "";
            var primitive = new ScenePrimitive(NifModelCoverage.Identity(data.BlockIndex), data.Vertices,
                data.Triangulation!.Indices, materialIndex: null, colorEncoding: SceneColorEncoding.FloatingPoint,
                morphTargets: morph.Targets, tangents: data.Tangents,
                additionalTextureCoordinates: data.AdditionalTextureCoordinates, normalMode: data.NormalMode)
            {
                Attributes = data.Attributes,
                PrimaryColorAttributeIndex = data.PrimaryColorAttributeIndex,
                NormalProvenance = data.NormalProvenance
            };

            var meshIndex = meshes.Count;
            meshes.Add(new SceneMesh(name, [primitive]));
            meshByGeometry.Add(index, meshIndex);
            meshByFed.TryAdd(data.BlockIndex, meshIndex);
            Mark(dispositions, index, NifModelBlockDisposition.Typed);
            Mark(dispositions, data.BlockIndex, NifModelBlockDisposition.Typed);
            foreach (var (block, disposition) in morph.Dispositions)
            {
                Mark(dispositions, block, disposition);
            }

            if (morph.TypedDataBlock is { } morphData)
            {
                meshByFed.TryAdd(morphData, meshIndex);
            }

            rows.Add(new NifModelPrimitiveRow(meshIndex, data.BlockIndex,
                PrimitivePayload(state, shape, data, morph, graph.OccurrencesByBlock[index])));
        }

        return new NifModelGeometryResult(meshes.AsReadOnly(), meshByGeometry, meshByFed, dispositions,
            rows.AsReadOnly(), diagnostics.ToList());
    }

    /// <summary>
    ///     Records a decision for a block: Typed wins over NativeOnly (a data block shared by several geometries is typed
    ///     when any of them typed it), and the first NativeOnly reason is kept otherwise.
    /// </summary>
    private static void Mark(Dictionary<int, NifModelBlockDisposition> dispositions, int block,
        NifModelBlockDisposition disposition)
    {
        if (!dispositions.TryGetValue(block, out var existing) || (!existing.IsTyped && disposition.IsTyped))
        {
            dispositions[block] = disposition;
        }
    }

    /// <summary>
    ///     A geometry that yields no primitive: it, its data and the morph data its controllers link are NativeOnly with the
    ///     same reason (unless another geometry typed them).
    /// </summary>
    private static void MarkUntyped(NifModelReadState state, NifDecodedBlock shape, int? dataBlock, string reason,
        Dictionary<int, NifModelBlockDisposition> dispositions)
    {
        var disposition = NifModelBlockDisposition.NativeOnly(reason);
        Mark(dispositions, shape.Index, disposition);
        if (dataBlock is { } data)
        {
            Mark(dispositions, data, disposition);
        }

        foreach (var morphData in NifModelMorphReader.MorphDataBlocks(state, shape))
        {
            Mark(dispositions, morphData, disposition);
        }
    }

    /// <summary>The geometry's data block, or null for a null link.</summary>
    /// <exception cref="InvalidDataException">The link names a block that is not the expected data type.</exception>
    private static int? DataLink(NifModelReadState state, NifDecodedBlock shape, string expectedDataType)
    {
        if (!shape.Root.TryGet("Data", out var value) || value is not NifRefValue link)
        {
            throw new InvalidDataException(
                $"NIF block {shape.Index} ({shape.Type}) did not decode its NiGeometry Data link.");
        }

        if (link.IsNone)
        {
            return null;
        }

        var target = state.Blocks[link.Index].Type;
        return string.Equals(target, expectedDataType, StringComparison.Ordinal)
            ? link.Index
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF block {shape.Index} ({shape.Type}) links block {link.Index} ({target}) as its data; a " +
                $"{shape.Type} requires {expectedDataType}."));
    }

    private static JsonObject PrimitivePayload(NifModelReadState state, NifDecodedBlock shape,
        NifModelGeometryData data, NifModelMorphResult morph, IReadOnlyList<int> occurrences)
    {
        var payload = new JsonObject
        {
            ["geometryBlock"] = shape.Index,
            ["geometryType"] = shape.Type,
            ["nodes"] = NifModelNativeValues.Integers(occurrences)
        };
        foreach (var (key, value) in data.CreateFacts())
        {
            payload[key] = value?.DeepClone();
        }

        if (shape.Root.TryGet("Skin Instance", out var skin) && skin is NifRefValue skinLink)
        {
            payload["skinInstance"] = skinLink.Index;
            if (!skinLink.IsNone)
            {
                payload["skinInstanceType"] = state.Blocks[skinLink.Index].Type;
                payload["skin"] = "not typed yet (slice 7): the geometry is stored as authored, unskinned";
            }
        }

        if (data.Attributes.Count > 0 && data.PrimaryColorAttributeIndex is null)
        {
            payload["primaryColor"] = "none: the stored colors are not finite";
        }

        payload["morph"] = morph.Facts;
        payload["material"] = "not typed yet (slice 5)";
        return payload;
    }
}
