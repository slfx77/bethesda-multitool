using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;

namespace BethesdaMultitool.Core.Formats.Fallout4.Precombined;

/// <summary>
///     The state of one precombined NIF decode (FO4-PRECOMBINE 3.6): the record source, the NIF and the mesh origin,
///     passed as the one optional parameter of the extractor. On first use it decodes every packed extra of the NIF once
///     with BMT's strict nif.xml decoder and builds R9b's NEAR set from all of them; <see cref="TryBuildShape" /> then
///     builds one shape (R9 steps 1 to 5, 7 and 8). The extractor applies the parents' world and subtracts
///     <see cref="Origin" /> (R9 step 6).
/// </summary>
/// <remarks>
///     <para>
///         Every refusal is counted with its reason, and the first eight distinct reasons of a model are logged once.
///         The strict decode throws; <see cref="NifDecodeException" />, <see cref="InvalidDataException" />,
///         <see cref="NotSupportedException" />, <see cref="KeyNotFoundException" /> and
///         <see cref="InvalidCastException" /> (the set <c>ObjectLodInstancedBlock.TryRead</c> catches) become counted
///         refusals, so a bad block never faults the decode task (N-7). A failed first-use read (the decoder, or any
///         packed extra of the NIF that does not read) refuses every shape of the model: NEAR would be incomplete.
///     </para>
///     <para>
///         A shape that builds but keeps no triangle (every instance left out by R9b) yields null without counting as a
///         refusal: "a shape left without a triangle gives no submesh" (R9b).
///     </para>
/// </remarks>
internal sealed class PrecombinedModelGeometry
{
    /// <summary>The distinct refusal reasons of one model that are logged.</summary>
    public const int MaximumLoggedReasons = 8;

    private static readonly Logger Log = Logger.Instance;

    private readonly HashSet<string> _loggedReasons = new(StringComparer.Ordinal);
    private readonly Lazy<ModelState> _state;
    private readonly ICombinedGeometryRecordSource _source;
    private int _exactCopyTriangles;
    private int _leftOutFarInstances;
    private int _leftOutFarTriangles;
    private int _missingRecords;
    private int _refusedShapes;
    private int _shapes;

    /// <summary>Creates the state of one NIF decode.</summary>
    /// <param name="source">The <c>.csg</c> records.</param>
    /// <param name="nif">The whole NIF.</param>
    /// <param name="info">The parsed header of <paramref name="nif" />.</param>
    /// <param name="origin">The mesh origin (R8): the decode stores every position minus it.</param>
    public PrecombinedModelGeometry(ICombinedGeometryRecordSource source, byte[] nif, NifInfo info, Vector3 origin)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(nif);
        ArgumentNullException.ThrowIfNull(info);
        _source = source;
        Origin = origin;
        _state = new Lazy<ModelState>(() => ReadExtras(nif, info), LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>The mesh origin (R8).</summary>
    public Vector3 Origin { get; }

    /// <summary>Shapes asked for.</summary>
    public int Shapes => Volatile.Read(ref _shapes);

    /// <summary>Shapes refused (each counted once, with its reason).</summary>
    public int RefusedShapes => Volatile.Read(ref _refusedShapes);

    /// <summary>Objects of refused shapes whose record the source does not resolve.</summary>
    public int MissingRecords => Volatile.Read(ref _missingRecords);

    /// <summary>Far-only instances R9b left out, over the built shapes.</summary>
    public int LeftOutFarInstances => Volatile.Read(ref _leftOutFarInstances);

    /// <summary>The triangles of those instances.</summary>
    public int LeftOutFarTriangles => Volatile.Read(ref _leftOutFarTriangles);

    /// <summary>Triangles the per-object exact-copy rule left out (R9 step 8), over the built shapes.</summary>
    public int ExactCopyTriangles => Volatile.Read(ref _exactCopyTriangles);

    /// <summary>
    ///     Builds one shape: the block must be a complete BSTriShape or BSMeshLODTriShape with Data Size 0 that lists
    ///     exactly one packed extra, its rotation exactly the identity and its scale exactly 1 (R9 step 3, PR-09); its
    ///     Num Vertices and Num Triangles must equal the extra's totals.
    /// </summary>
    /// <param name="shapeIndex">The shape's block index.</param>
    /// <param name="localTranslation">
    ///     The shape's own translation (F3: it never places a vertex; the extractor takes it out of the shape's world).
    /// </param>
    /// <returns>The geometry, or null when the shape is refused or keeps no triangle.</returns>
    public PrecombinedShapeGeometry? TryBuildShape(int shapeIndex, out Vector3 localTranslation)
    {
        localTranslation = Vector3.Zero;
        Interlocked.Increment(ref _shapes);
        var state = _state.Value;
        if (state.Refusal is { } failed)
        {
            Refuse(shapeIndex, failed, 0);
            return null;
        }

        try
        {
            if ((uint)shapeIndex >= (uint)state.Decoder!.BlockCount)
            {
                Refuse(shapeIndex, string.Create(CultureInfo.InvariantCulture,
                    $"block {shapeIndex} is not a block of the {state.Decoder.BlockCount}-block NIF"), 0);
                return null;
            }

            var block = state.Decoder.Decode(shapeIndex, NifDecodeMode.Strict);
            if (!string.Equals(block.Type, "BSTriShape", StringComparison.Ordinal) &&
                !string.Equals(block.Type, "BSMeshLODTriShape", StringComparison.Ordinal))
            {
                Refuse(shapeIndex, "a " + block.Type + " is not a precombined shape type", 0);
                return null;
            }

            if (!block.IsComplete)
            {
                Refuse(shapeIndex, string.Create(CultureInfo.InvariantCulture,
                    $"the {block.Type} consumed {block.ConsumedBytes} of its {block.Size} bytes"), 0);
                return null;
            }

            var shape = block.Root;
            var problem = CheckShape(shape, state, out var extra, out var translation);
            if (problem is not null)
            {
                Refuse(shapeIndex, problem, 0);
                return null;
            }

            (int, int, int)? lodSizes = null;
            if (string.Equals(block.Type, "BSMeshLODTriShape", StringComparison.Ordinal))
            {
                lodSizes = (ReadCount(shape, "LOD0 Size"), ReadCount(shape, "LOD1 Size"),
                    ReadCount(shape, "LOD2 Size"));
            }

            var geometry = PrecombinedShapeBuilder.Build(extra!, ReadVertexDesc(shape), lodSizes, _source,
                state.Near, out var refusal, out var missing);
            if (geometry is null)
            {
                Refuse(shapeIndex, refusal ?? "the shape builder returned no geometry", missing);
                return null;
            }

            Interlocked.Add(ref _leftOutFarInstances, geometry.LeftOutFarInstances);
            Interlocked.Add(ref _leftOutFarTriangles, geometry.LeftOutFarTriangles);
            Interlocked.Add(ref _exactCopyTriangles, geometry.ExactCopyTriangles);
            localTranslation = translation;
            return geometry.Triangles.Length == 0 ? null : geometry;
        }
        catch (Exception exception) when (IsDecodeFailure(exception))
        {
            Refuse(shapeIndex, exception.Message, 0);
            return null;
        }
    }

    private static string? CheckShape(NifStructValue shape, ModelState state, out PackedCombinedGeometryExtra? extra,
        out Vector3 translation)
    {
        extra = null;
        translation = ReadVector3(shape, "Translation");
        if (ReadUInt32(shape, "Data Size") != 0)
        {
            return "the shape stores its own vertex data (Data Size is not 0)";
        }

        var rotation = shape.Get<NifStructValue>("Rotation").Fields;
        if (rotation.Count != 9)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the shape's rotation decoded {rotation.Count} fields, not 9");
        }

        for (var i = 0; i < 9; i++)
        {
            var expected = i % 4 == 0 ? 1f : 0f;
            if (((NifFloatValue)rotation[i].Value).Value != expected)
            {
                return "the shape's own rotation is not exactly the identity";
            }
        }

        var scale = shape.Get<NifFloatValue>("Scale").Value;
        if (scale != 1f)
        {
            return string.Create(CultureInfo.InvariantCulture, $"the shape's own scale is {scale:R}, not 1");
        }

        var listed = new List<int>(1);
        if (shape.TryGet("Extra Data List", out var list) && list is NifArrayValue references)
        {
            foreach (var item in references.Items)
            {
                if (item is NifRefValue { IsNone: false } reference && state.Extras.ContainsKey(reference.Index))
                {
                    listed.Add(reference.Index);
                }
            }
        }

        if (listed.Count != 1)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the shape lists {listed.Count} {PackedCombinedGeometryExtra.BlockType} blocks, not 1");
        }

        extra = state.Extras[listed[0]];
        var vertices = ReadUInt32(shape, "Num Vertices");
        var triangles = ReadUInt32(shape, "Num Triangles");
        if (vertices != extra.TotalVertices || triangles != extra.TotalPrimitives)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"the shape declares {vertices} vertices and {triangles} triangles, its extra {extra.TotalVertices} and {extra.TotalPrimitives}");
        }

        return null;
    }

    private static ModelState ReadExtras(byte[] nif, NifInfo info)
    {
        try
        {
            var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, nif);
            var extras = new Dictionary<int, PackedCombinedGeometryExtra>();
            var near = new HashSet<PackedInstanceTransform>();
            for (var i = 0; i < info.Blocks.Count; i++)
            {
                if (!string.Equals(info.Blocks[i].TypeName, PackedCombinedGeometryExtra.BlockType,
                        StringComparison.Ordinal))
                {
                    continue;
                }

                var block = decoder.Decode(i, NifDecodeMode.Strict);
                if (!PackedCombinedGeometryExtra.TryRead(block, out var extra, out var refusal))
                {
                    return ModelState.Failed(decoder, "the packed extras do not read: " + refusal);
                }

                extras.Add(i, extra);
                foreach (var item in extra.Objects)
                {
                    if (!item.IsNearBearing)
                    {
                        continue;
                    }

                    foreach (var instance in item.Instances)
                    {
                        near.Add(instance.Transform);
                    }
                }
            }

            return new ModelState(decoder, extras, near, null);
        }
        catch (Exception exception) when (IsDecodeFailure(exception))
        {
            return ModelState.Failed(null, "the packed extras do not read: " + exception.Message);
        }
    }

    private static bool IsDecodeFailure(Exception exception)
    {
        return exception is NifDecodeException or InvalidDataException or NotSupportedException or
            KeyNotFoundException or InvalidCastException;
    }

    private void Refuse(int shapeIndex, string reason, int missingRecords)
    {
        Interlocked.Increment(ref _refusedShapes);
        Interlocked.Add(ref _missingRecords, missingRecords);
        bool log;
        lock (_loggedReasons)
        {
            log = _loggedReasons.Count < MaximumLoggedReasons && _loggedReasons.Add(reason);
        }

        if (log)
        {
            Log.Warn(string.Create(CultureInfo.InvariantCulture,
                $"Precombined geometry: shape block {shapeIndex} refused: {reason}"));
        }
    }

    private static ulong ReadVertexDesc(NifStructValue shape)
    {
        return shape.Get("Vertex Desc") is NifIntegerValue { ByteWidth: 8 } descriptor
            ? descriptor.RawBits
            : throw new InvalidDataException("the shape's Vertex Desc did not decode as a 64-bit BSVertexDesc");
    }

    private static uint ReadUInt32(NifStructValue owner, string field)
    {
        return (uint)owner.Get<NifIntegerValue>(field).RawBits;
    }

    private static int ReadCount(NifStructValue owner, string field)
    {
        var value = ReadUInt32(owner, field);
        return value <= int.MaxValue
            ? (int)value
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"the shape's {field} {value} does not fit a count"));
    }

    private static Vector3 ReadVector3(NifStructValue owner, string field)
    {
        var vector = owner.Get<NifStructValue>(field);
        return new Vector3(vector.Get<NifFloatValue>("x").Value, vector.Get<NifFloatValue>("y").Value,
            vector.Get<NifFloatValue>("z").Value);
    }

    private sealed record ModelState(
        NifBlockDecoder? Decoder,
        IReadOnlyDictionary<int, PackedCombinedGeometryExtra> Extras,
        IReadOnlySet<PackedInstanceTransform> Near,
        string? Refusal)
    {
        public static ModelState Failed(NifBlockDecoder? decoder, string refusal)
        {
            return new ModelState(decoder, new Dictionary<int, PackedCombinedGeometryExtra>(),
                new HashSet<PackedInstanceTransform>(), refusal);
        }
    }
}
