using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The typed streams of one NiTriShapeData or NiTriStripsData block (plan section 3, "Primitive fields"), read once
///     from its decoded value tree and shared by every geometry block that references it. Nothing is normalized,
///     clamped, flipped or recomputed: positions, authored normals, UV sets and colors keep their stored bits.
/// </summary>
/// <remarks>
///     <para>
///         Rules. Normals absent: <c>(0, 0, 0)</c> with <see cref="SceneNormalMode.Flat" /> and Flat provenance (Shared
///         requires the two to agree). UV set 0 fills <see cref="SceneVertex.TexCoord" /> with no V flip (NIF, the
///         document and DDS are all top-left origin); later sets become additional coordinate sets, which cannot occur
///         at BS 14-34 because the BS202 "BS Data Flags" carries a single has-UV bit. Colors: finite Color4 values are
///         kept raw in <see cref="SceneVertex.Color" /> and in the primary attribute <see cref="VertexColorAttribute" />
///         (Float32 x4, sRGB Assumed per RE-11); a block holding any non-finite color keeps its exact bits in the
///         non-primary <see cref="RawVertexColorAttribute" /> (UInt32 x4, because Shared rejects non-finite Float32
///         attributes), neutral portable colors and a diagnostic. Tangents: the stored "Tangents" xyz, with
///         w = sign(dot(cross(N, T), B)) and +1 where that is zero or not finite (counted, Assumed); the stored
///         bitangents stay in native state. Triangles: see <see cref="NifStripTriangulator" />. Texture coordinates
///         holding NaN or infinity (measured 2026-09-24: 5 blocks in 4 FNV and 7 blocks in 5 FO3 retail files, e.g.
///         nv_hooverdam_aagun.nif with 152 of 208 components, nv_thetops_pool.nif with 2 of 766) keep the set's exact
///         bits in a <see cref="RawTexCoordAttribute" /> UInt32 x2 attribute and a diagnostic; only the non-finite
///         components read as 0 in the portable coordinates, per component, so the finite vertices of the same set keep
///         their texturing (unlike colors, which are neutralized as a whole block, a bad coordinate poisons only its own
///         vertex).
///     </para>
///     <para>
///         Corrupt input throws <see cref="InvalidDataException" /> naming the block, field, element and offset: a
///         triangle or strip index at or beyond Num Vertices, or a non-finite position or normal (neither occurs in any
///         retail PC file: 0 of 14,880 FNV and 10,988 FO3 meshes).
///     </para>
/// </remarks>
internal sealed class NifModelGeometryData
{
    /// <summary>The primary vertex-color attribute name (finite colors).</summary>
    public const string VertexColorAttribute = "nif.vertexColor";

    /// <summary>The non-primary attribute that keeps a non-finite color array's exact bits.</summary>
    public const string RawVertexColorAttribute = "nif.vertexColor.raw";

    /// <summary>The semantic declared for <see cref="VertexColorAttribute" />.</summary>
    public const string VertexColorSemantic = "bmt.nif.vertex-color";

    /// <summary>The semantic declared for <see cref="RawVertexColorAttribute" />.</summary>
    public const string RawVertexColorSemantic = "bmt.nif.vertex-color-float-bits";

    /// <summary>The evidence recorded for the Assumed sRGB color space.</summary>
    public const string ColorSpaceEvidence =
        "RE-11 (open): Gamebryo multiplies vertex colors in gamma space (inferred, not yet established from the " +
        "FNV shader disassembly); NIF Color4 vertex colors are assumed sRGB.";

    /// <summary>Diagnostic code for a color array holding a non-finite value.</summary>
    public const string NonFiniteColorDiagnostic = "bmt.nif.non-finite-vertex-colors";
    /// <summary>
    ///     The attribute name prefix that keeps a non-finite texture-coordinate set's exact bits; the set index follows
    ///     (<c>nif.texCoord0.raw</c>).
    /// </summary>
    public const string RawTexCoordAttribute = "nif.texCoord";
    /// <summary>The semantic declared for a <see cref="RawTexCoordAttribute" /> attribute.</summary>
    public const string RawTexCoordSemantic = "bmt.nif.texture-coordinate-float-bits";
    /// <summary>Diagnostic code for a texture-coordinate set holding a non-finite value.</summary>
    public const string NonFiniteTexCoordDiagnostic = "bmt.nif.non-finite-texture-coordinates";

    /// <summary>Diagnostic code for a tangent array holding a non-finite value.</summary>
    public const string NonFiniteTangentDiagnostic = "bmt.nif.non-finite-tangents";

    /// <summary>The handedness rule recorded in native state.</summary>
    public const string HandednessRule = "w = sign(dot(cross(N, T), B)) from the stored Normals, Tangents and " +
                                         "Bitangents; +1 where the product is zero or not finite";

    private readonly NifDecodedBlock _block;
    private readonly NifFloatArrayValue? _bitangents;
    private readonly int _colorNonFinite;
    private readonly int _texCoordNonFinite;
    private readonly int _colorOutOfUnitRange;
    private readonly int _handednessNegative;
    private readonly int _handednessPositive;
    private readonly int _handednessUndetermined;

    private NifModelGeometryData(NifDecodedBlock block, string? untypedReason, string? untypedDetail)
    {
        _block = block;
        UntypedReason = untypedReason;
        UntypedDetail = untypedDetail;
        Vertices = Array.Empty<SceneVertex>();
        AdditionalTextureCoordinates = Array.Empty<SceneTextureCoordinates>();
        Attributes = Array.Empty<SceneAttributeStream>();
        NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat);
        NormalMode = SceneNormalMode.Flat;
        UvSetCount = 0;
    }

    private NifModelGeometryData(NifDecodedBlock block, int vertexCount, NifFloatArrayValue positions,
        IReadOnlyList<SceneVertex> vertices, NifTriangulation triangulation, bool normalsAuthored,
        SceneTangents? tangents, NifFloatArrayValue? bitangents, (int Positive, int Negative, int Undetermined) handedness,
        IReadOnlyList<SceneTextureCoordinates> additional, int uvSetCount, IReadOnlyList<SceneAttributeStream> attributes,
        int? primaryColor, int colorNonFinite, int colorOutOfUnitRange, bool hasTangentArrays, int texCoordNonFinite)
    {
        _block = block;
        VertexCount = vertexCount;
        Positions = positions;
        Vertices = vertices;
        Triangulation = triangulation;
        NormalsAuthored = normalsAuthored;
        NormalMode = normalsAuthored ? SceneNormalMode.Vertex : SceneNormalMode.Flat;
        NormalProvenance = new SceneNormalProvenance(normalsAuthored
            ? SceneNormalProvenanceKind.Authored
            : SceneNormalProvenanceKind.Flat);
        Tangents = tangents;
        _bitangents = bitangents;
        (_handednessPositive, _handednessNegative, _handednessUndetermined) = handedness;
        AdditionalTextureCoordinates = additional;
        UvSetCount = uvSetCount;
        Attributes = attributes;
        PrimaryColorAttributeIndex = primaryColor;
        _colorNonFinite = colorNonFinite;
        _colorOutOfUnitRange = colorOutOfUnitRange;
        _texCoordNonFinite = texCoordNonFinite;
        HasTangentArrays = hasTangentArrays;
    }

    /// <summary>The data block's index.</summary>
    public int BlockIndex => _block.Index;

    /// <summary>The data block's type (NiTriShapeData or NiTriStripsData).</summary>
    public string BlockType => _block.Type;

    /// <summary>Null when the block yields a primitive; otherwise its NativeOnly coverage reason.</summary>
    public string? UntypedReason { get; }

    /// <summary>A short explanation of why the block yields no primitive (null when it does).</summary>
    public string? UntypedDetail { get; }

    /// <summary>True when the block yields a primitive.</summary>
    public bool IsDrawable => UntypedReason is null;

    /// <summary>The stored Num Vertices.</summary>
    public int VertexCount { get; }

    /// <summary>The stored positions exactly as decoded (null when the block is not drawable).</summary>
    public NifFloatArrayValue? Positions { get; }

    /// <summary>The document vertices in stored order.</summary>
    public IReadOnlyList<SceneVertex> Vertices { get; }

    /// <summary>The kept triangles and drop counts (null when the block is not drawable).</summary>
    public NifTriangulation? Triangulation { get; }

    /// <summary>True when the block stores normals.</summary>
    public bool NormalsAuthored { get; }

    /// <summary>Vertex for authored normals, Flat otherwise.</summary>
    public SceneNormalMode NormalMode { get; }

    /// <summary>Authored or Flat, agreeing with <see cref="NormalMode" />.</summary>
    public SceneNormalProvenance NormalProvenance { get; }

    /// <summary>The typed tangent basis, or null when none is stored (or a stored tangent is not finite).</summary>
    public SceneTangents? Tangents { get; }

    /// <summary>True when the block stores Tangents and Bitangents arrays.</summary>
    public bool HasTangentArrays { get; }

    /// <summary>UV sets 1 and later.</summary>
    public IReadOnlyList<SceneTextureCoordinates> AdditionalTextureCoordinates { get; }

    /// <summary>The stored UV set count (UV set 0 is in <see cref="SceneVertex.TexCoord" />).</summary>
    public int UvSetCount { get; }

    /// <summary>The source attribute streams (the vertex-color stream when colors are stored).</summary>
    public IReadOnlyList<SceneAttributeStream> Attributes { get; }

    /// <summary>The primary color attribute (0) for finite colors; null otherwise.</summary>
    public int? PrimaryColorAttributeIndex { get; }

    /// <summary>Reads one data block (see the type remarks for the rules).</summary>
    /// <param name="state">The read state.</param>
    /// <param name="blockIndex">A NiTriShapeData or NiTriStripsData block that decoded strictly.</param>
    /// <param name="diagnostics">Where non-finite color and tangent diagnostics go.</param>
    /// <param name="cancellationToken">Observed between streams.</param>
    /// <exception cref="InvalidDataException">An index is out of range or a required value is not finite.</exception>
    public static NifModelGeometryData Read(NifModelReadState state, int blockIndex,
        NifModelDiagnosticSink diagnostics, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(diagnostics);
        var block = state.Blocks[blockIndex];
        if (AdditionalDataType(state, block) is NifModelGeometryReader.PackedAdditionalDataType)
        {
            return new NifModelGeometryData(block, NifModelCoverage.PackedGeometryReason,
                "its streams live in BSPackedAdditionalGeometryData");
        }

        var vertexCount = checked((int)RequireInteger(block, "Num Vertices"));
        var triangulation = string.Equals(block.Type, "NiTriStripsData", StringComparison.Ordinal)
            ? ReadStrips(block, vertexCount)
            : ReadList(block, vertexCount);
        cancellationToken.ThrowIfCancellationRequested();

        var positions = OptionalFloats(block, "Vertices", 3, vertexCount);
        if (vertexCount == 0 || positions is null)
        {
            return new NifModelGeometryData(block, NifModelCoverage.EmptyGeometryReason, "it stores no vertices");
        }

        if (triangulation is null || triangulation.StoredTriangles == 0)
        {
            return new NifModelGeometryData(block, NifModelCoverage.EmptyGeometryReason, "it stores no triangles");
        }

        if (triangulation.KeptTriangles == 0)
        {
            return new NifModelGeometryData(block, NifModelCoverage.EmptyGeometryReason, string.Create(
                CultureInfo.InvariantCulture,
                $"all {triangulation.StoredTriangles} stored triangle(s) repeat a vertex index"));
        }

        RequireFinite(block, positions, "Vertices", 0);
        var normals = OptionalFloats(block, "Normals", 3, vertexCount);
        if (normals is not null)
        {
            RequireFinite(block, normals, "Normals", 0);
        }

        var uvSets = UvSets(block, vertexCount);
        cancellationToken.ThrowIfCancellationRequested();

        var colors = OptionalFloats(block, "Vertex Colors", 4, vertexCount);
        var (colorNonFinite, colorOutOfRange) = colors is null ? (0, 0) : ColorCensus(colors);
        var attributes = new List<SceneAttributeStream>();
        int? primaryColor = null;
        var texCoordNonFinite = 0;
        for (var set = 0; set < uvSets.Count; set++)
        {
            var first = FirstNonFinite(uvSets[set]);
            if (first < 0)
            {
                continue;
            }

            var count = CountNonFinite(uvSets[set]);
            texCoordNonFinite += count;
            attributes.Add(new SceneAttributeStream(
                string.Create(CultureInfo.InvariantCulture, $"{RawTexCoordAttribute}{set}.raw"), RawTexCoordSemantic,
                SceneAttributeDomain.Vertex, SceneAttributeComponentType.UInt32, 2, vertexCount,
                LittleEndianBits(uvSets[set])));
            diagnostics.Add(NonFiniteTexCoordDiagnostic, string.Create(CultureInfo.InvariantCulture,
                $"Block {block.Index} ({block.Type}): {count} texture-coordinate component(s) of UV set {set} are NaN " +
                $"or infinite (first at element {first / 2}, offset " +
                $"0x{ElementOffset(block, "UV Sets", set * vertexCount * 2 + first, 4):X}). Those components read as 0 " +
                $"in the portable coordinates; the set's exact bits are kept in the '{RawTexCoordAttribute}{set}.raw' " +
                $"attribute and native state."));
        }

        if (colors is not null)
        {
            var bytes = LittleEndianBits(colors);
            if (colorNonFinite == 0)
            {
                attributes.Add(new SceneAttributeStream(VertexColorAttribute, VertexColorSemantic,
                    SceneAttributeDomain.Vertex, SceneAttributeComponentType.Float32, 4, vertexCount, bytes,
                    colorSpace: SceneColorSpace.Srgb, colorSpaceProvenance: SceneValueProvenance.Assumed,
                    colorSpaceEvidence: ColorSpaceEvidence));
                primaryColor = attributes.Count - 1;
            }
            else
            {
                attributes.Add(new SceneAttributeStream(RawVertexColorAttribute, RawVertexColorSemantic,
                    SceneAttributeDomain.Vertex, SceneAttributeComponentType.UInt32, 4, vertexCount, bytes));
                diagnostics.Add(NonFiniteColorDiagnostic, string.Create(CultureInfo.InvariantCulture,
                    $"Block {block.Index} ({block.Type}): {colorNonFinite} vertex-color component(s) are NaN or " +
                    $"infinite (first at offset 0x{ElementOffset(block, "Vertex Colors", FirstNonFinite(colors), 4):X}). " +
                    $"The portable vertex colors are neutral (1, 1, 1, 1); the exact bits are kept in the " +
                    $"'{RawVertexColorAttribute}' attribute and native state."));
            }
        }

        var tangentValues = OptionalFloats(block, "Tangents", 3, vertexCount);
        var bitangents = OptionalFloats(block, "Bitangents", 3, vertexCount);
        SceneTangents? tangents = null;
        (int Positive, int Negative, int Undetermined) handedness = (0, 0, 0);
        if (tangentValues is not null && normals is not null)
        {
            var firstNonFinite = FirstNonFinite(tangentValues);
            if (firstNonFinite < 0)
            {
                (tangents, handedness) = BuildTangents(normals, tangentValues, bitangents, vertexCount);
            }
            else
            {
                diagnostics.Add(NonFiniteTangentDiagnostic, string.Create(CultureInfo.InvariantCulture,
                    $"Block {block.Index} ({block.Type}): a stored tangent is NaN or infinite (element " +
                    $"{firstNonFinite / 3}, offset 0x{ElementOffset(block, "Tangents", firstNonFinite, 4):X}); " +
                    $"the primitive carries no typed tangents and the stored arrays stay in native state."));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        var vertices = new SceneVertex[vertexCount];
        var uv0 = uvSets.Count > 0 ? uvSets[0] : null;
        for (var i = 0; i < vertexCount; i++)
        {
            var normal = normals is null
                ? Vector3.Zero
                : new Vector3(normals.Get(i, 0), normals.Get(i, 1), normals.Get(i, 2));
            var color = colors is null || colorNonFinite > 0
                ? Vector4.One
                : new Vector4(colors.Get(i, 0), colors.Get(i, 1), colors.Get(i, 2), colors.Get(i, 3));
            var uv = uv0 is null ? Vector2.Zero : new Vector2(Finite(uv0.Get(i, 0)), Finite(uv0.Get(i, 1)));
            vertices[i] = new SceneVertex(
                new Vector3(positions.Get(i, 0), positions.Get(i, 1), positions.Get(i, 2)), normal, color, uv);
        }

        var additional = new List<SceneTextureCoordinates>();
        for (var set = 1; set < uvSets.Count; set++)
        {
            var values = new Vector2[vertexCount];
            for (var i = 0; i < vertexCount; i++)
            {
                values[i] = new Vector2(Finite(uvSets[set].Get(i, 0)), Finite(uvSets[set].Get(i, 1)));
            }

            additional.Add(new SceneTextureCoordinates(values, cancellationToken));
        }

        return new NifModelGeometryData(block, vertexCount, positions, vertices, triangulation, normals is not null,
            tangents, bitangents, handedness, additional.AsReadOnly(), uvSets.Count, attributes.AsReadOnly(),
            primaryColor, colorNonFinite, colorOutOfRange, tangentValues is not null, texCoordNonFinite);
    }

    /// <summary>
    ///     The native facts of this block for a <c>bmt.nif.primitive</c> row, built fresh on each call so several
    ///     primitives sharing the block each own their JSON.
    /// </summary>
    public JsonObject CreateFacts()
    {
        var root = _block.Root;
        var facts = new JsonObject
        {
            ["dataBlock"] = BlockIndex,
            ["dataType"] = BlockType,
            ["groupId"] = Field(root, "Group ID"),
            ["keepFlags"] = Field(root, "Keep Flags"),
            ["compressFlags"] = Field(root, "Compress Flags"),
            ["hasVertices"] = Field(root, "Has Vertices"),
            ["numVertices"] = Field(root, "Num Vertices")
        };
        if (root.Contains("BS Data Flags"))
        {
            facts["bsDataFlags"] = Field(root, "BS Data Flags");
        }

        if (root.Contains("Data Flags"))
        {
            facts["dataFlags"] = Field(root, "Data Flags");
        }

        facts["consistencyFlags"] = Field(root, "Consistency Flags");
        facts["boundingSphere"] = Field(root, "Bounding Sphere");
        facts["additionalData"] = Field(root, "Additional Data");
        facts["normals"] = NormalsAuthored
            ? "authored"
            : "absent: normals are (0, 0, 0) with NormalMode Flat and Flat provenance";
        facts["uvSets"] = UvSetCount;
        facts["texCoordNonFiniteComponents"] = _texCoordNonFinite;
        facts["uvVFlip"] = false;
        facts["vertexColors"] = ColorFacts(root);
        facts["triangles"] = TriangleFacts(root);
        if (root.Contains("Match Groups"))
        {
            facts["matchGroups"] = Field(root, "Match Groups");
        }

        if (HasTangentArrays)
        {
            facts["tangents"] = new JsonObject
            {
                ["typed"] = Tangents is not null,
                ["source"] = "the stored Tangents array, raw",
                ["handedness"] = new JsonObject
                {
                    ["positive"] = _handednessPositive,
                    ["negative"] = _handednessNegative,
                    ["undeterminedAsPositive"] = _handednessUndetermined
                },
                ["rule"] = HandednessRule,
                ["provenance"] = nameof(SceneValueProvenance.Assumed)
            };
            facts["bitangents"] = _bitangents is null ? null : NifModelNativeValues.ToJson(_bitangents);
        }

        if (!IsDrawable)
        {
            facts["untyped"] = UntypedDetail;
        }

        return facts;
    }

    private JsonObject ColorFacts(NifStructValue root)
    {
        if (!root.Contains("Vertex Colors"))
        {
            return new JsonObject { ["state"] = "absent", ["portable"] = "(1, 1, 1, 1)" };
        }

        return _colorNonFinite > 0
            ? new JsonObject
            {
                ["state"] = "non-finite",
                ["nonFiniteComponents"] = _colorNonFinite,
                ["portable"] = "(1, 1, 1, 1)",
                ["attribute"] = RawVertexColorAttribute,
                ["values"] = Field(root, "Vertex Colors")
            }
            : new JsonObject
            {
                ["state"] = "finite",
                ["componentsOutsideUnitRange"] = _colorOutOfUnitRange,
                ["attribute"] = VertexColorAttribute,
                ["colorSpace"] = nameof(SceneColorSpace.Srgb),
                ["colorSpaceProvenance"] = nameof(SceneValueProvenance.Assumed)
            };
    }

    private JsonObject TriangleFacts(NifStructValue root)
    {
        var isStrips = string.Equals(BlockType, "NiTriStripsData", StringComparison.Ordinal);
        var triangles = new JsonObject
        {
            ["form"] = isStrips ? "strips" : "list",
            ["numTriangles"] = Field(root, "Num Triangles")
        };
        if (isStrips)
        {
            triangles["numStrips"] = Field(root, "Num Strips");
            triangles["stripLengths"] = Field(root, "Strip Lengths");
            triangles["hasPoints"] = Field(root, "Has Points");
        }
        else
        {
            triangles["numTrianglePoints"] = Field(root, "Num Triangle Points");
            triangles["hasTriangles"] = Field(root, "Has Triangles");
        }

        if (Triangulation is { } result)
        {
            triangles["stored"] = result.StoredTriangles;
            triangles["kept"] = result.KeptTriangles;
            triangles["droppedRepeatedIndex"] = result.DroppedTriangles;
            triangles["droppedOrdinals"] = NifModelNativeValues.Integers(result.DroppedOrdinals);
            if (isStrips)
            {
                triangles["droppedPerStrip"] = NifModelNativeValues.Integers(result.DroppedPerStrip);
            }

            triangles["rule"] = isStrips
                ? "for i in 0..L-3: (p[i], p[i+1], p[i+2]); repeated index dropped; odd i emits (a, c, b); " +
                  "parity from the strip start including dropped triangles"
                : "triangles repeating a vertex index are dropped; zero-area triangles with distinct indices are kept";
        }

        return triangles;
    }

    private static (SceneTangents Tangents, (int, int, int) Handedness) BuildTangents(NifFloatArrayValue normals,
        NifFloatArrayValue tangents, NifFloatArrayValue? bitangents, int vertexCount)
    {
        var values = new Vector4[vertexCount];
        int positive = 0, negative = 0, undetermined = 0;
        for (var i = 0; i < vertexCount; i++)
        {
            float tx = tangents.Get(i, 0), ty = tangents.Get(i, 1), tz = tangents.Get(i, 2);
            var w = 1f;
            if (bitangents is null)
            {
                undetermined++;
            }
            else
            {
                double nx = normals.Get(i, 0), ny = normals.Get(i, 1), nz = normals.Get(i, 2);
                double cx = ny * tz - nz * ty, cy = nz * tx - nx * tz, cz = nx * ty - ny * tx;
                var dot = cx * bitangents.Get(i, 0) + cy * bitangents.Get(i, 1) + cz * bitangents.Get(i, 2);
                if (dot > 0)
                {
                    positive++;
                }
                else if (dot < 0)
                {
                    w = -1f;
                    negative++;
                }
                else
                {
                    undetermined++;
                }
            }

            values[i] = new Vector4(tx, ty, tz, w);
        }

        return (new SceneTangents(values), (positive, negative, undetermined));
    }

    private static NifTriangulation? ReadList(NifDecodedBlock block, int vertexCount)
    {
        if (!block.Root.TryGet("Triangles", out var value))
        {
            return null;
        }

        if (value is not NifUInt16ArrayValue { ComponentsPerElement: 3 } triangles)
        {
            throw Shape(block, "Triangles", value);
        }

        var components = triangles.Values;
        for (var i = 0; i < components.Length; i++)
        {
            if (components[i] >= vertexCount)
            {
                throw IndexOutOfRange(block, "Triangles", i / 3, components[i], vertexCount,
                    ElementOffset(block, "Triangles", i, 2));
            }
        }

        return NifStripTriangulator.FilterList(components);
    }

    private static NifTriangulation? ReadStrips(NifDecodedBlock block, int vertexCount)
    {
        if (!block.Root.TryGet("Points", out var value))
        {
            return null;
        }

        if (value is not NifArrayValue { IsRows: true } rows)
        {
            throw Shape(block, "Points", value);
        }

        var strips = new List<ushort[]>(rows.Count);
        var flat = 0;
        foreach (var row in rows.Items)
        {
            if (row is not NifUInt16ArrayValue { ComponentsPerElement: 1 } points)
            {
                throw Shape(block, "Points", row);
            }

            var copy = points.Values.ToArray();
            for (var i = 0; i < copy.Length; i++)
            {
                if (copy[i] >= vertexCount)
                {
                    throw IndexOutOfRange(block, $"Points[{strips.Count}]", i, copy[i], vertexCount,
                        ElementOffset(block, "Points", flat + i, 2));
                }
            }

            flat += copy.Length;
            strips.Add(copy);
        }

        return NifStripTriangulator.Triangulate(strips);
    }

    private static List<NifFloatArrayValue> UvSets(NifDecodedBlock block, int vertexCount)
    {
        var sets = new List<NifFloatArrayValue>();
        if (!block.Root.TryGet("UV Sets", out var value))
        {
            return sets;
        }

        if (value is not NifArrayValue { IsRows: true } rows)
        {
            throw Shape(block, "UV Sets", value);
        }

        foreach (var row in rows.Items)
        {
            if (row is not NifFloatArrayValue { ComponentsPerElement: 2 } set || set.Count != vertexCount)
            {
                throw Shape(block, "UV Sets", row);
            }

            sets.Add(set);
        }

        return sets;
    }

    private static string? AdditionalDataType(NifModelReadState state, NifDecodedBlock block)
    {
        if (!block.Root.TryGet("Additional Data", out var value) || value is not NifRefValue { IsNone: false } link)
        {
            return null;
        }

        return (uint)link.Index < (uint)state.Blocks.Count ? state.Blocks[link.Index].Type : null;
    }

    private static NifFloatArrayValue? OptionalFloats(NifDecodedBlock block, string field, int components,
        int vertexCount)
    {
        if (!block.Root.TryGet(field, out var value))
        {
            return null;
        }

        if (value is not NifFloatArrayValue array || array.ComponentsPerElement != components ||
            array.Count != vertexCount)
        {
            throw Shape(block, field, value);
        }

        return array;
    }

    private static long RequireInteger(NifDecodedBlock block, string field)
    {
        return block.Root.TryGet(field, out var value) && value is NifIntegerValue integer
            ? integer.Value
            : throw new InvalidDataException(
                $"NIF block {block.Index} ({block.Type}) did not decode the integer '{field}'.");
    }

    /// <summary>Throws for the first non-finite component; <paramref name="baseComponent" /> offsets row arrays.</summary>
    private static void RequireFinite(NifDecodedBlock block, NifFloatArrayValue values, string field,
        int baseComponent)
    {
        var index = FirstNonFinite(values);
        if (index < 0)
        {
            return;
        }

        var element = index / values.ComponentsPerElement;
        var bits = values.Bits[index];
        throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"NIF block {block.Index} ({block.Type}), field '{field}' element {element} component " +
            $"{index % values.ComponentsPerElement} at offset 0x{ElementOffset(block, field, baseComponent + index, 4):X}: " +
            $"the value 0x{bits:X8} is not finite."));
    }

    /// <summary>A stored component, or 0 when it is NaN or infinite (the portable value of a non-finite coordinate).</summary>
    private static float Finite(float value)
    {
        return float.IsFinite(value) ? value : 0f;
    }

    /// <summary>The number of NaN or infinite components in the array.</summary>
    private static int CountNonFinite(NifFloatArrayValue values)
    {
        var count = 0;
        foreach (var bits in values.Bits)
        {
            if (!float.IsFinite(BitConverter.UInt32BitsToSingle(bits)))
            {
                count++;
            }
        }

        return count;
    }

    private static int FirstNonFinite(NifFloatArrayValue values)
    {
        var bits = values.Bits;
        for (var i = 0; i < bits.Length; i++)
        {
            if (!float.IsFinite(BitConverter.UInt32BitsToSingle(bits[i])))
            {
                return i;
            }
        }

        return -1;
    }

    private static (int NonFinite, int OutOfRange) ColorCensus(NifFloatArrayValue colors)
    {
        int nonFinite = 0, outOfRange = 0;
        foreach (var bits in colors.Bits)
        {
            var value = BitConverter.UInt32BitsToSingle(bits);
            if (!float.IsFinite(value))
            {
                nonFinite++;
            }
            else if (value is < 0f or > 1f)
            {
                outOfRange++;
            }
        }

        return (nonFinite, outOfRange);
    }

    private static byte[] LittleEndianBits(NifFloatArrayValue values)
    {
        var bits = values.Bits;
        var bytes = new byte[bits.Length * 4];
        for (var i = 0; i < bits.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(i * 4), bits[i]);
        }

        return bytes;
    }

    /// <summary>The file offset of one component of an array field (its span start plus the component's position).</summary>
    private static long ElementOffset(NifDecodedBlock block, string field, int component, int componentSize)
    {
        foreach (var span in block.Spans)
        {
            if (string.Equals(span.Path, field, StringComparison.Ordinal))
            {
                return span.Offset + (long)component * componentSize;
            }
        }

        return block.Offset;
    }

    private static JsonNode? Field(NifStructValue root, string name)
    {
        return root.TryGet(name, out var value) ? NifModelNativeValues.ToJson(value) : null;
    }

    private static InvalidDataException Shape(NifDecodedBlock block, string field, NifValue value)
    {
        return new InvalidDataException(
            $"NIF block {block.Index} ({block.Type}) decoded '{field}' as {value}, not the expected array shape.");
    }

    private static InvalidDataException IndexOutOfRange(NifDecodedBlock block, string field, int element, int index,
        int vertexCount, long offset)
    {
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"NIF block {block.Index} ({block.Type}), field '{field}' element {element} at offset 0x{offset:X}: " +
            $"vertex index {index} is not below Num Vertices ({vertexCount})."));
    }
}
