using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Types the geometry of every placed NiTriShape, BSSegmentedTriShape, BSLODTriShape and NiTriStrips block (plan
///     section 3, "Geometry"; section 6, slice 3), since cut-2 package K5 every placed Skyrim SE BSTriShape,
///     BSDynamicTriShape and BSSubIndexTriShape, since cut-2 package K6 every placed Fallout 4 BSTriShape,
///     BSSubIndexTriShape and BSMeshLODTriShape, since cut-2 package K7 every placed Fallout 76 BSTriShape and
///     BSSubIndexTriShape, and since cut-2 package K10 every placed Starfield BSGeometry, whose geometry is the
///     external <c>.mesh</c> its LOD slot 0 names (<see cref="NifStarfieldGeometryData" />): one
///     <see cref="SceneMesh" /> with one <see cref="ScenePrimitive" /> per geometry block and effective material, in
///     geometry-block order. Streams follow <see cref="NifModelGeometryData" /> (<see cref="NifSkyrimSeShapeData" />
///     for the Skyrim SE shapes, which are their own data block), triangles <see cref="NifStripTriangulator" />, morphs
///     <see cref="NifModelMorphReader" />.
/// </summary>
/// <remarks>
///     <para>
///         Materials (slice 5): the caller's material callback gives each placed occurrence its material index (null when
///         no property is effective on it). Occurrences sharing a material share one mesh; a geometry instanced under
///         parents whose properties differ gets one mesh per distinct material, each placing its own occurrences, because
///         the material index lives on the primitive. The vertex data is read once per geometry block.
///     </para>
///     <para>
///         Scope: stored (inline) streams in either byte order, which the decoder has already put in host order, and
///         (slice 10) the console packed streams of a data block whose Additional Data names a BSPackedAdditionalGeometryData,
///         decoded by <see cref="NifPackedGeometryReader" /> under the platform the caller resolved. A packed skinned
///         geometry's vertex order depends on the shape's skin partitions, so its data is read once per (data block,
///         skin instance) pair; a packed block whose layout is unknown, or whose payload does not fit its counts, keeps
///         the geometry, its data and the packed block NativeOnly with the precise reason
///         (<see cref="NifModelCoverage.PackedLayoutUnknownReason" />, <see cref="NifModelCoverage.PackedPayloadReason" />).
///         The decoded packed block is Typed and targets the mesh it fed. Data naming an NiAdditionalGeometryData (PC
///         landscape LOD) is typed from its inline streams; the additional block stays NativeOnly
///         <see cref="NifModelCoverage.AdditionalGeometryReason" />.
///     </para>
///     <para>
///         Skins (slice 7): the caller's <see cref="NifModelSkinReader" /> types the skin of each drawable geometry once;
///         every material variant's primitive carries the same influences, and a dismember skin's faces and Face-domain
///         streams (appended after the geometry's own attributes, so the primary color index is unchanged). The skin
///         reader records each occurrence's skin index for the node. A geometry that yields no primitive hands its skin
///         blocks its own NativeOnly reason. A geometry that yields no triangle or no vertex emits no primitive (Shared
///         rejects empty primitives); it and its data are NativeOnly <see cref="NifModelCoverage.EmptyGeometryReason" />
///         and its node stays placed without a mesh.
///     </para>
///     <para>
///         BSLODTriShape (cut-2 package K4b; nif.xml defines it for Skyrim only) reads as the NiTriShape it extends: its
///         whole triangle list, which is the level TESV.exe draws by default (level 3, BSLODTriShape GetRenderPasses
///         0x00e31b41). Its three LOD sizes are consecutive triangle counts: level L (1 to 3) draws the first
///         size[0] + ... + size[L - 1] triangles from index 0, and level 0x80 | k draws size[k] alone from index 3 x (the
///         sizes before k), the crossfade pass (0x00c57e90, 0x00c57e20). Only the BSFadeNode mesh LOD picks a lower
///         level, by distance (beyond fMeshLODLevel1FadeDist level 1, beyond fMeshLODLevel2FadeDist level 2;
///         0x00e1d2fe). No Shared carrier holds those levels, so they stay in the primitive's native <c>lod</c> fact with
///         one <see cref="LodShapeDiagnostic" /> per block (TestOutput/skyrim-shader-re-20261012/REPORT.md section 1,
///         verified by TestOutput/skyrim-shader-re-verify-20261012/REPORT.md row 7; retail: the sizes sum to Num
///         Triangles on 2,458 of 2,458, and 1,719 draw nothing at level 1).
///     </para>
///     <para>
///         BSMeshLODTriShape (cut-2 package K6; nif.xml defines it for Fallout 4 only) carries its whole stored triangle
///         list too, its LOD0, LOD1 and LOD2 Size kept in the same native 'lod' fact with a <see cref="LodShapeDiagnostic" />
///         diagnostic. Fallout4.exe's rule is Read (1.10.155, FO4-PRECOMBINE2): the three sizes are cumulative steps,
///         level L draws the first size[0] + ... + size[L - 1] stored triangles from index 0
///         (GetNumPrimitivesAtLodMode 0x1428BD260, GetStartIndex 0x1428BD150, BSBatchRenderer::Draw 0x14287F164), and
///         level 3 is the nearest; the BSFadeNode mesh LOD picks 1 or 2 by distance (DetermineMeshLODLevel
///         0x1427D1650). The game draws a tail beyond the sum at no level; the primitive keeps every stored triangle and
///         its 'lod' fact says which part the game draws (retail: the three sizes sum to Num Triangles on 15,622 of the
///         15,622 that store data, <c>TestOutput/cut2-k6-fallout4-reader-20261012/receipts/k6-census.json</c>, so the
///         two agree on every retail shape).
///     </para>
///     <para>
///         RootCollisionNode (cut-2 package K8; nif.xml defines it for NetImmerse 4.0.0.2 only, "Morrowind-specific node
///         for collision mesh"): the geometry placed at or under one of its occurrences is typed with
///         <see cref="ScenePrimitivePurpose.Collision" />, never as ordinary visible geometry, and the node carries
///         <see cref="SceneNodeRole.Collision" /> (<see cref="NifModelNodeReader" />). The engine never draws it, Read
///         (MW-K8): Morrowind.exe hides every collision root at attach (0x4f1670 calls SetAppCulled(1) on it at
///         0x4f16cc, the verifier's confirmed part of K8-5d), the 16 retail RootCollisionNodes whose own Flags leave
///         them visible included; BMT's renderer excludes those shapes too (<c>NifSceneGraphWalker.ClassifyBlocks</c>),
///         and the retail hulls carry no texture (7,292 of 7,353 placed collision shapes have no property of their own).
///         An AvoidNode stays an ordinary node: no code culls it (K8-5c). Occurrences of one geometry that differ in
///         purpose get separate meshes, as differing materials do (no retail geometry is placed both ways).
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

    /// <summary>The Skyrim LOD shape type (cut-2 package K4b).</summary>
    public const string LodShapeType = "BSLODTriShape";

    /// <summary>The Fallout 4 LOD shape type (cut-2 package K6).</summary>
    public const string MeshLodShapeType = NifSkyrimSeShapeData.MeshLodTriShapeType;

    /// <summary>Diagnostic code for a BSLODTriShape read at its default level, its other levels kept native.</summary>
    public const string LodShapeDiagnostic = "bmt.nif.lod-shape";

    /// <summary>The rule a collision primitive's native row states (cut-2 package K8).</summary>
    public const string CollisionPurposeRule =
        "placed at or under a RootCollisionNode (Morrowind's collision hull): typed as Collision-purpose geometry, never " +
        "drawn: Morrowind.exe hides every collision root at attach (0x4f1670 calls SetAppCulled(1) at 0x4f16cc) (Read)";

    /// <summary>The geometry block types this reader types, with the data type each must reference.</summary>
    private static readonly Dictionary<string, string> DataTypeByGeometryType = new(StringComparer.Ordinal)
    {
        ["NiTriShape"] = "NiTriShapeData",
        ["BSSegmentedTriShape"] = "NiTriShapeData",
        [LodShapeType] = "NiTriShapeData",
        ["NiTriStrips"] = "NiTriStripsData"
    };

    /// <summary>
    ///     True for the geometry block types this reader types (NiTriShape, BSSegmentedTriShape, BSLODTriShape,
    ///     NiTriStrips, since cut-2 package K5 the Skyrim SE BSTriShape, BSDynamicTriShape and BSSubIndexTriShape, and
    ///     since cut-2 package K10 the Starfield BSGeometry).
    /// </summary>
    public static bool IsGeometryType(string type)
    {
        return DataTypeByGeometryType.ContainsKey(type) || NifSkyrimSeShapeData.IsVertexDataShape(type) ||
               NifStarfieldGeometryData.IsShape(type);
    }

    /// <summary>
    ///     The block types whose content this reader turns into typed state, which the reader therefore decodes strictly
    ///     (plan section 1: a typed block type that does not decode exactly is corrupt input). The packed block joins
    ///     them in slice 10.
    /// </summary>
    public static bool IsStrictType(string type)
    {
        return IsGeometryType(type) ||
               NifTriangleDataTypes.FieldType(type) is "NiTriShapeData" or "NiTriStripsData" or
                   NifModelMorphReader.MorphDataType or PackedAdditionalDataType;
    }

    /// <summary>
    ///     Reads the geometry of every placed geometry block without a Starfield <c>.mesh</c> source: a placed
    ///     BSGeometry is then NativeOnly (<see cref="NifStarfieldGeometryData.MeshUnresolvedReason" />).
    /// </summary>
    /// <param name="state">The read state.</param>
    /// <param name="graph">The walked hierarchy.</param>
    /// <param name="materialFor">
    ///     The material of one placed occurrence (node index) of drawable geometry, or null for none; null when the
    ///     caller types no materials.
    /// </param>
    /// <param name="skins">The skin reader, or null when the caller types no skins.</param>
    /// <param name="platform">The console platform packed vertex colors are decoded for.</param>
    /// <param name="cancellationToken">Observed per block and per occurrence.</param>
    /// <exception cref="InvalidDataException">See the type remarks and <see cref="NifModelSkinReader.Read" />.</exception>
    public static NifModelGeometryResult Read(NifModelReadState state, NifModelNodeGraph graph,
        Func<int, NifModelGeometryData, int?>? materialFor, NifModelSkinReader? skins,
        NifPackedPlatformSelection platform, CancellationToken cancellationToken)
    {
        return Read(state, graph, materialFor, skins, platform, null, cancellationToken);
    }

    /// <summary>Reads the geometry of every placed geometry block.</summary>
    /// <param name="state">The read state.</param>
    /// <param name="graph">The walked hierarchy.</param>
    /// <param name="materialFor">
    ///     The material of one placed occurrence (node index) of drawable geometry, or null for none; null when the
    ///     caller types no materials.
    /// </param>
    /// <param name="skins">The skin reader, or null when the caller types no skins.</param>
    /// <param name="platform">The console platform packed vertex colors are decoded for.</param>
    /// <param name="starfieldMeshes">
    ///     Reads the external <c>.mesh</c> a Starfield BSGeometry slot names (cut-2 package K10,
    ///     <see cref="NifModelTextureSource.ReadStarfieldMesh" />), or null when the caller resolves none.
    /// </param>
    /// <param name="cancellationToken">Observed per block and per occurrence.</param>
    /// <exception cref="InvalidDataException">See the type remarks and
    /// <see cref="NifModelSkinReader.Read" />.</exception>
    public static NifModelGeometryResult Read(NifModelReadState state, NifModelNodeGraph graph,
        Func<int, NifModelGeometryData, int?>? materialFor, NifModelSkinReader? skins,
        NifPackedPlatformSelection platform, Func<string, NifStarfieldMeshRead>? starfieldMeshes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(platform);
        var meshes = new List<SceneMesh>();
        var meshByGeometry = new Dictionary<int, int>();
        var meshByNode = new Dictionary<int, int>();
        var meshByFed = new Dictionary<int, int>();
        var dispositions = new Dictionary<int, NifModelBlockDisposition>();
        var rows = new List<NifModelPrimitiveRow>();
        var diagnostics = new NifModelDiagnosticSink();
        var dataCache = new Dictionary<(int Data, int Skin), NifModelGeometryData>();
        var collisionNodes = CollisionNodes(state, graph);

        for (var index = 0; index < state.Blocks.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var shape = state.Blocks[index];
            if (graph.OccurrencesByBlock[index].Count == 0 || !IsGeometryType(shape.Type))
            {
                continue;
            }

            int? packedIndex = null;
            NifModelGeometryData data;
            if (NifSkyrimSeShapeData.IsVertexDataShape(shape.Type))
            {
                // Cut-2 package K5: the shape is its own data block (or reads its NiSkinPartition's vertex data).
                data = NifSkyrimSeShapeData.Read(state, shape, diagnostics, cancellationToken);
            }
            else if (NifStarfieldGeometryData.IsShape(shape.Type))
            {
                // Cut-2 package K10: the shape stores no vertices; its geometry is the .mesh its LOD slot 0 names.
                data = NifStarfieldGeometryData.Read(shape, starfieldMeshes, diagnostics, cancellationToken);
            }
            else
            {
                var dataIndex = DataLink(state, shape, DataTypeByGeometryType[shape.Type]);
                if (dataIndex is null)
                {
                    MarkUntyped(state, shape, null, null, NifModelCoverage.EmptyGeometryReason, dispositions, skins);
                    continue;
                }

                var dataBlock = state.Blocks[dataIndex.Value];
                packedIndex = PackedLink(state, dataBlock);
                var cacheKey = (dataIndex.Value, packedIndex is null ? -1 : SkinLink(shape));
                if (!dataCache.TryGetValue(cacheKey, out var cached))
                {
                    cached = packedIndex is { } packed
                        ? NifPackedGeometryReader.Read(state, shape, dataBlock, state.Blocks[packed], platform,
                            diagnostics, cancellationToken)
                        : NifModelGeometryData.Read(state, dataIndex.Value, diagnostics, cancellationToken);
                    dataCache.Add(cacheKey, cached);
                }

                data = cached;
            }

            if (data.UntypedReason is { } reason)
            {
                MarkUntyped(state, shape, data.BlockIndex, packedIndex, reason, dispositions, skins);
                continue;
            }

            var groups = GroupByMaterial(graph.OccurrencesByBlock[index], data, materialFor, collisionNodes,
                cancellationToken);
            var morph = NifModelMorphReader.Read(state, shape, data, diagnostics);
            var skin = skins?.Read(shape, data, graph.OccurrencesByBlock[index]) ?? NifModelShapeSkin.None;
            var binaryTangents = NifModelBinaryTangentReader.Read(state, shape, data, diagnostics, cancellationToken);
            var attributes = skin.FaceAttributes.Count == 0
                ? data.Attributes
                : data.Attributes.Concat(skin.FaceAttributes).ToArray();
            if (binaryTangents is { Attributes.Count: > 0 })
            {
                attributes = attributes.Concat(binaryTangents.Attributes).ToArray();
            }
            var name = graph.FactsByBlock.TryGetValue(index, out var facts) ? facts.Name : "";
            if (string.Equals(shape.Type, LodShapeType, StringComparison.Ordinal))
            {
                var sizes = LodSizes(shape);
                diagnostics.Add(LodShapeDiagnostic, string.Create(CultureInfo.InvariantCulture,
                    $"Block {shape.Index} ({shape.Type}) draws its whole triangle list, TESV.exe's default level 3; its " +
                    $"LOD sizes {sizes[0]}, {sizes[1]} and {sizes[2]} (levels 1 and 2, chosen by the BSFadeNode mesh LOD " +
                    $"distance, and the crossfade ranges) stay in the primitive's native 'lod' fact" +
                    $"{(IsSkyrimSe(state) ? " (Skyrim SE: the TESV.exe rule, Assumed; SkyrimSE.exe has not been read)" : "")}."));
            }
            else if (string.Equals(shape.Type, MeshLodShapeType, StringComparison.Ordinal))
            {
                var sizes = LodSizes(shape);
                diagnostics.Add(LodShapeDiagnostic, string.Create(CultureInfo.InvariantCulture,
                    $"Block {shape.Index} ({shape.Type}) draws its whole triangle list; its LOD0, LOD1 and LOD2 sizes " +
                    $"{sizes[0]}, {sizes[1]} and {sizes[2]} stay in the primitive's native 'lod' fact (Fallout 4: " +
                    $"Fallout4.exe draws level 3, the whole sum, nearest; Read in 1.10.155)."));
            }

            for (var variant = 0; variant < groups.Count; variant++)
            {
                var (material, purpose, nodes) = groups[variant];
                var primitive = new ScenePrimitive(NifModelCoverage.Identity(data.BlockIndex), data.Vertices,
                    data.Triangulation!.Indices, material, SceneColorEncoding.FloatingPoint, morph.Targets,
                    skinInfluences: skin.Influences, tangents: binaryTangents?.Tangents ?? data.Tangents,
                    additionalTextureCoordinates: data.AdditionalTextureCoordinates, normalMode: data.NormalMode)
                {
                    Faces = skin.Faces,
                    PointIndices = data.PointIndices,
                    Attributes = attributes,
                    PrimaryColorAttributeIndex = data.PrimaryColorAttributeIndex,
                    NormalProvenance = data.NormalProvenance,
                    Purpose = purpose
                };

                var meshIndex = meshes.Count;
                meshes.Add(new SceneMesh(name, [primitive]));
                meshByGeometry.TryAdd(index, meshIndex);
                meshByFed.TryAdd(data.BlockIndex, meshIndex);
                if (packedIndex is { } fedPacked)
                {
                    meshByFed.TryAdd(fedPacked, meshIndex);
                }

                foreach (var node in nodes)
                {
                    meshByNode[node] = meshIndex;
                }

                if (morph.TypedDataBlock is { } morphData)
                {
                    meshByFed.TryAdd(morphData, meshIndex);
                }

                var payload = PrimitivePayload(state, shape, data, morph, skin, nodes, material, variant, groups.Count);
                if (purpose != ScenePrimitivePurpose.Render)
                {
                    payload["purpose"] = purpose.ToString();
                    payload["purposeRule"] = CollisionPurposeRule;
                }

                if (binaryTangents is not null)
                {
                    payload["binaryTangentAttachment"] = binaryTangents.Facts.DeepClone();
                    foreach (var tangentBlock in binaryTangents.Blocks)
                    {
                        meshByFed.TryAdd(tangentBlock, meshIndex);
                    }
                }

                rows.Add(new NifModelPrimitiveRow(meshIndex, data.BlockIndex, payload));
            }

            Mark(dispositions, index, NifModelBlockDisposition.Typed);
            Mark(dispositions, data.BlockIndex, NifModelBlockDisposition.Typed);
            if (data.VertexDataBlock is { } vertexDataBlock)
            {
                // Cut-2 package K5: a skinned Skyrim SE shape's NiSkinPartition stores its vertices.
                Mark(dispositions, vertexDataBlock, NifModelBlockDisposition.Typed);
            }

            if (packedIndex is { } typedPacked)
            {
                Mark(dispositions, typedPacked, NifModelBlockDisposition.Typed);
            }

            if (binaryTangents is not null)
            {
                foreach (var tangentBlock in binaryTangents.Blocks)
                {
                    Mark(dispositions, tangentBlock, binaryTangents.Reason is { } tangentReason
                        ? NifModelBlockDisposition.NativeOnly(tangentReason) : NifModelBlockDisposition.Typed);
                }
            }

            foreach (var (block, disposition) in morph.Dispositions)
            {
                Mark(dispositions, block, disposition);
            }
        }

        return new NifModelGeometryResult(meshes.AsReadOnly(), meshByGeometry, meshByNode, meshByFed, dispositions,
            rows.AsReadOnly(), diagnostics.ToList());
    }

    /// <summary>
    ///     The occurrences of one geometry grouped by material and (cut-2 package K8) purpose, in first-occurrence order.
    /// </summary>
    private static List<(int? Material, ScenePrimitivePurpose Purpose, List<int> Nodes)> GroupByMaterial(
        IReadOnlyList<int> occurrences, NifModelGeometryData data, Func<int, NifModelGeometryData, int?>? materialFor,
        HashSet<int> collisionNodes, CancellationToken cancellationToken)
    {
        var groups = new List<(int? Material, ScenePrimitivePurpose Purpose, List<int> Nodes)>();
        foreach (var node in occurrences)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var material = materialFor?.Invoke(node, data);
            var purpose = collisionNodes.Contains(node) ? ScenePrimitivePurpose.Collision : ScenePrimitivePurpose.Render;
            var group = groups.FindIndex(g => g.Material == material && g.Purpose == purpose);
            if (group < 0)
            {
                groups.Add((material, purpose, new List<int> { node }));
            }
            else
            {
                groups[group].Nodes.Add(node);
            }
        }

        return groups;
    }

    /// <summary>
    ///     The node occurrences at or under a RootCollisionNode occurrence (cut-2 package K8), whose geometry is collision.
    ///     Empty for every file without that block type.
    /// </summary>
    internal static HashSet<int> CollisionNodes(NifModelReadState state, NifModelNodeGraph graph)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(graph);
        var result = new HashSet<int>();
        var pending = new Stack<int>();
        for (var block = 0; block < graph.OccurrencesByBlock.Count; block++)
        {
            if (!string.Equals(state.Blocks[block].Type, NifModelNodeReader.RootCollisionNodeType,
                    StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var node in graph.OccurrencesByBlock[block])
            {
                pending.Push(node);
            }
        }

        while (pending.TryPop(out var node))
        {
            if (!result.Add(node))
            {
                continue;
            }

            foreach (var child in graph.Nodes[node].Children)
            {
                pending.Push(child);
            }
        }

        return result;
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
    ///     A geometry that yields no primitive: it, its data, its packed block, the morph data its controllers link and
    ///     its skin blocks are NativeOnly with the same reason (unless another geometry typed them).
    /// </summary>
    private static void MarkUntyped(NifModelReadState state, NifDecodedBlock shape, int? dataBlock, int? packedBlock,
        string reason, Dictionary<int, NifModelBlockDisposition> dispositions, NifModelSkinReader? skins)
    {
        skins?.MarkUntyped(shape, reason);
        var disposition = NifModelBlockDisposition.NativeOnly(reason);
        Mark(dispositions, shape.Index, disposition);
        if (dataBlock is { } data)
        {
            Mark(dispositions, data, disposition);
        }

        if (packedBlock is { } packed)
        {
            Mark(dispositions, packed, disposition);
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
        return string.Equals(NifTriangleDataTypes.FieldType(target), expectedDataType, StringComparison.Ordinal)
            ? link.Index
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF block {shape.Index} ({shape.Type}) links block {link.Index} ({target}) as its data; a " +
                $"{shape.Type} requires {expectedDataType}."));
    }

    /// <summary>The BSPackedAdditionalGeometryData the data block's Additional Data names, or null.</summary>
    private static int? PackedLink(NifModelReadState state, NifDecodedBlock dataBlock)
    {
        return NifModelGeometryData.AdditionalDataType(state, dataBlock) is PackedAdditionalDataType
            ? NifModelGeometryData.AdditionalDataIndex(state, dataBlock)
            : null;
    }

    /// <summary>True for a file of the Skyrim SE key (cut-2 package K5).</summary>
    private static bool IsSkyrimSe(NifModelReadState state)
    {
        return NifModelProbe.IsSkyrimSeKey(state.Info.BinaryVersion, state.Info.UserVersion, state.Info.BsVersion,
            state.Info.IsBigEndian);
    }

    /// <summary>The shape's Skin Instance link as stored (-1 for none), for the packed data cache key.</summary>
    private static int SkinLink(NifDecodedBlock shape)
    {
        return shape.Root.TryGet("Skin Instance", out var value) && value is NifRefValue { IsNone: false } link
            ? link.Index
            : -1;
    }

    /// <summary>A BSLODTriShape's LOD0, LOD1 and LOD2 Size, exactly as stored.</summary>
    /// <exception cref="InvalidDataException">A size did not decode as an integer.</exception>
    private static ulong[] LodSizes(NifDecodedBlock shape)
    {
        var sizes = new ulong[3];
        for (var level = 0; level < sizes.Length; level++)
        {
            var field = string.Create(CultureInfo.InvariantCulture, $"LOD{level} Size");
            sizes[level] = shape.Root.TryGet(field, out var value) && value is NifIntegerValue integer
                ? integer.RawBits
                : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"NIF block {shape.Index} ({shape.Type}) did not decode its '{field}'."));
        }

        return sizes;
    }

    /// <summary>The native facts of a BSLODTriShape's levels (see the type remarks).</summary>
    private static JsonObject LodFacts(NifDecodedBlock shape)
    {
        var sizes = LodSizes(shape);
        var levels = new JsonArray();
        var start = 0UL;
        for (var level = 0; level < sizes.Length; level++)
        {
            levels.Add((JsonNode)new JsonObject
            {
                ["level"] = level + 1,
                ["triangles"] = start + sizes[level],
                ["crossfadeFirstIndex"] = 3 * start,
                ["crossfadeTriangles"] = sizes[level]
            });
            start += sizes[level];
        }

        return new JsonObject
        {
            ["sizes"] = new JsonArray(sizes.Select(size => (JsonNode?)size).ToArray()),
            ["drawnLevel"] = 3,
            ["levels"] = levels,
            ["rule"] = "TESV.exe draws level 3 (the whole stored list) by default; level L draws the first " +
                       "size[0] + ... + size[L - 1] stored triangles from index 0, and the crossfade pass of level k " +
                       "draws size[k] triangles from index 3 x (the sizes before k); the BSFadeNode mesh LOD picks " +
                       "level 1 or 2 by distance. The primitive carries level 3; the ranges index the stored triangle " +
                       "list, before degenerate triangles are dropped."
        };
    }

    private static JsonObject PrimitivePayload(NifModelReadState state, NifDecodedBlock shape,
        NifModelGeometryData data, NifModelMorphResult morph, NifModelShapeSkin skin, IReadOnlyList<int> occurrences,
        int? material, int variant, int variants)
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

        if (NifModelSkinReader.SkinLinkValue(shape, out var skinValue) && skinValue is NifRefValue skinLink)
        {
            payload["skinInstance"] = skinLink.Index;
            if (!skinLink.IsNone)
            {
                payload["skinInstanceType"] = state.Blocks[skinLink.Index].Type;
                payload["skin"] = skin.Facts?.DeepClone();
            }
        }

        // A Starfield shape's colors are a non-primary source stream by rule (its 'vertexColors' fact), not because they
        // are not finite (cut-2 package K10).
        if (data.Attributes.Count > 0 && data.PrimaryColorAttributeIndex is null &&
            !NifStarfieldGeometryData.IsShape(shape.Type))
        {
            payload["primaryColor"] = "none: the stored colors are not finite";
        }

        if (string.Equals(shape.Type, LodShapeType, StringComparison.Ordinal))
        {
            payload["lod"] = LodFacts(shape);
        }
        else if (string.Equals(shape.Type, MeshLodShapeType, StringComparison.Ordinal))
        {
            // drawnLevel stays LodFacts' 3: Fallout4.exe's nearest level, which BMT's renderer draws (FO4-PRECOMBINE2).
            var lod = LodFacts(shape);
            lod["rule"] = "Fallout4.exe (Read, 1.10.155): level L draws the first size[0] + ... + size[L - 1] stored " +
                          "triangles; the BSFadeNode mesh LOD picks 1 or 2 by distance. The primitive holds every " +
                          "stored triangle; at level 3 the game draws the first size[0] + size[1] + size[2] of them " +
                          "(all of them on retail data). The ranges index the stored triangle list, before degenerate " +
                          "triangles are dropped.";
            payload["lod"] = lod;
        }

        payload["morph"] = morph.Facts?.DeepClone();
        payload["material"] = material is { } index
            ? JsonValue.Create(index)
            : JsonValue.Create("none: no property is effective on these placements");
        payload["materialVariant"] = new JsonObject { ["ordinal"] = variant, ["count"] = variants };
        return payload;
    }
}
