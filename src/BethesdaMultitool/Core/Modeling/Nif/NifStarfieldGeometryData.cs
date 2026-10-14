using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Modeling.Starfield;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Reads a Starfield <c>BSGeometry</c> (cut-2 package K10; nif.xml <c>versions="#STF#"</c>) into the geometry form
///     the NIF scene pipeline types. The block stores no vertices: after its Bounding Sphere, Bounding Box and its
///     Skin, Shader Property and Alpha Property links it stores four LOD slots (<c>Meshes</c>, one BSMeshArray each: a
///     Has Mesh byte, then Indices Size, Num Verts, Flags and a Mesh Path naming an external <c>.mesh</c>). The
///     geometry is the <c>.mesh</c> slot 0 names, read through the read's companion resolver, decoded by the one
///     decoder the renderer and the lone <c>.mesh</c> reader use (<see cref="StarfieldMeshFile.Decode" />), checked by
///     <see cref="StarfieldMeshModelFacts.Measure" /> and built by <see cref="StarfieldMeshModelGeometry.Build" />: no
///     second mesh parser, and the vertices, triangles, tangents, UV sets and source streams are exactly the lone
///     reader's.
/// </summary>
/// <remarks>
///     <para>
///         Path (<see cref="MeshPathRule" />): BMT's renderer's rule (ReferenceMeshDecoder12.LoadExternalGeometryBlob),
///         Assumed for the engine. Retail stores two forms, a bare <c>hash\hash</c> (964,697 slots) and a rooted
///         <c>Geometries\hash\hash.mesh</c> (the 16,591 FaceGen slots), and every one of the 981,288 retail slots of
///         the 120,096 admitted files resolves under the rule to a <c>.mesh</c> the archives hold, whose index and
///         vertex counts equal the slot's Indices Size and Num Verts (measured 2026-10-13:
///         <c>TestOutput/cut2-k10-starfield-nif-reader-20261013/receipts/k10-meshes.json</c>).
///     </para>
///     <para>
///         Level (<see cref="DrawnSlotRule" />): slot 0, which BMT's renderer draws
///         (NifSceneGraphBlockReader.ParseBsGeometry: the first slot with a mesh), Assumed: Starfield.exe's LOD
///         selection has not been read. Retail fills the slots as a prefix (slot 0 alone on 263,528 shapes, 0 and 1 on
///         59,304, 0 to 2 on 48,812, all four on 113,180). Slots 1 to 3 stay in the primitive's native <c>lods</c> fact
///         with one <see cref="LodSlotDiagnostic" /> diagnostic per shape, and the slot-0 <c>.mesh</c>'s own LOD index
///         lists (1,746 retail meshes) stay native too (their count is a fact).
///     </para>
///     <para>
///         NativeOnly, with the reason and a <see cref="MeshDiagnostic" /> diagnostic: inline BSMeshData (NiAVObject
///         Flags bit 512; no admitted retail file, only the four BS 170 editor primitives), a slot 0 with no mesh
///         (<see cref="NifModelCoverage.EmptyGeometryReason" />), a <c>.mesh</c> that does not resolve or read, one
///         that does not decode under the lone reader's rules, and counts that differ from the slot's (none retail).
///         Corrupt input throws <see cref="InvalidDataException" />: Meshes that did not decode as four BSMeshArray
///         structs.
///     </para>
/// </remarks>
internal static class NifStarfieldGeometryData
{
    /// <summary>The Starfield geometry block type.</summary>
    public const string GeometryType = "BSGeometry";

    /// <summary>The LOD slots a BSGeometry stores (nif.xml: <c>length="4"</c>).</summary>
    public const int SlotCount = 4;

    /// <summary>The NiAVObject Flags bit that selects inline BSMeshData over a Mesh Path (nif.xml: the BSMeshArray
    /// arg).</summary>
    public const long InlineMeshDataFlag = 512;

    /// <summary>The root every external geometry blob lives under.</summary>
    public const string GeometriesRoot = "geometries\\";

    /// <summary>The external geometry extension.</summary>
    public const string MeshExtension = ".mesh";

    /// <summary>Diagnostic code for a shape whose slots 1 to 3 name meshes that stay native.</summary>
    public const string LodSlotDiagnostic = "bmt.nif.starfield-lod-slots";

    /// <summary>Diagnostic code for a shape whose slot-0 geometry is not typed.</summary>
    public const string MeshDiagnostic = "bmt.nif.starfield-mesh";

    /// <summary>The path rule recorded in the primitive's native row.</summary>
    public const string MeshPathRule =
        "Mesh Path with '/' read as '\\', trimmed, a leading '\\' removed, 'geometries\\' prefixed unless already there " +
        "and '.mesh' appended unless already there (BMT's renderer, ReferenceMeshDecoder12.LoadExternalGeometryBlob; " +
        "Assumed: Starfield.exe not read); resolved through the read's companion resolver without regard to case";

    /// <summary>The drawn-level rule recorded in the primitive's native row.</summary>
    public const string DrawnSlotRule =
        "LOD slot 0 is the geometry drawn (BMT's renderer draws the first slot with a mesh; Assumed: Starfield.exe's LOD " +
        "selection not read); slots 1 to 3 and the .mesh's own LOD index lists stay native";

    /// <summary>The rule for the typed streams, recorded in the primitive's native row.</summary>
    public const string StreamsRule =
        "built by the lone .mesh reader (StarfieldMeshModelGeometry.Build): positions fl32(q x scale / 32767) in binary64, " +
        "Dec4 normals and tangents by the correctly rounded route (the zero sentinel kept), tangent w -1 for code 3 and +1 " +
        "for code 0, UV0 and UV1 the half values (0 when not finite, the bits in starfield.uvN.raw), colors the non-primary " +
        "stream starfield.color, weights the streams starfield.bone.k and starfield.weight.k, every stored triangle kept";

    /// <summary>Coverage reason for a BSGeometry that stores its mesh inline.</summary>
    public const string InlineMeshReason =
        "later-cut(2): a BSGeometry that stores inline BSMeshData (NiAVObject Flags bit 512) is not read; only external " +
        ".mesh geometry is";

    /// <summary>Coverage reason for a BSGeometry whose slot-0 .mesh did not resolve or read.</summary>
    public const string MeshUnresolvedReason =
        "the external .mesh the BSGeometry's LOD slot 0 names was not resolved or read (missing, ambiguous, unread, an " +
        "empty path, or no companion source)";

    /// <summary>Coverage reason for a BSGeometry whose slot-0 .mesh did not decode.</summary>
    public const string MeshUndecodedReason =
        "the external .mesh the BSGeometry's LOD slot 0 names does not decode under the .mesh reader's rules";

    /// <summary>Coverage reason for a BSGeometry whose slot-0 counts differ from its .mesh.</summary>
    public const string MeshCountsReason =
        "the BSGeometry's LOD slot 0 Indices Size or Num Verts differs from the external .mesh it names";

    /// <summary>True for the Starfield geometry block type.</summary>
    public static bool IsShape(string type)
    {
        return string.Equals(type, GeometryType, StringComparison.Ordinal);
    }

    /// <summary>The virtual path a slot's Mesh Path names (<see cref="MeshPathRule" />).</summary>
    /// <param name="authored">The Mesh Path, exactly as stored.</param>
    public static string MeshPath(string authored)
    {
        ArgumentNullException.ThrowIfNull(authored);
        var normalized = authored.Replace('/', '\\').Trim().TrimStart('\\');
        if (!normalized.StartsWith(GeometriesRoot, StringComparison.OrdinalIgnoreCase))
        {
            normalized = GeometriesRoot + normalized;
        }

        if (!normalized.EndsWith(MeshExtension, StringComparison.OrdinalIgnoreCase))
        {
            normalized += MeshExtension;
        }

        return normalized;
    }

    /// <summary>Reads one placed BSGeometry (see the type remarks).</summary> <param name="shape">The BSGeometry block,
    /// decoded strictly.</param> <param name="readMesh">Reads a slot's <c>.mesh</c> through the companion resolver;
    /// null when the caller has none.</param> <param name="diagnostics">Where the slot and mesh diagnostics go.</param>
    /// <param name="cancellationToken">Observed before the read and by the build.</param>
    /// <exception cref="InvalidDataException">The Meshes slots did not decode as four BSMeshArray structs.</exception>
    public static NifModelGeometryData Read(NifDecodedBlock shape, Func<string, NifStarfieldMeshRead>? readMesh,
        NifModelDiagnosticSink diagnostics, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(diagnostics);
        cancellationToken.ThrowIfCancellationRequested();
        var slots = Slots(shape);
        var flags = NifModelPropertyFields.Integer(shape, shape.Root, "Flags").Value;
        var others = slots.Skip(1).Where(static slot => slot.HasMesh).ToList();
        if (others.Count > 0)
        {
            diagnostics.Add(LodSlotDiagnostic, string.Create(CultureInfo.InvariantCulture,
                $"Block {shape.Index} ({shape.Type}) draws LOD slot 0; its slots " +
                $"{string.Join(", ", others.Select(static slot => slot.Lod))} name meshes that stay in the primitive's " +
                $"native 'lods' fact (Starfield.exe's LOD selection is not read; BMT's renderer draws slot 0)."));
        }

        var first = slots[0];
        if ((flags & InlineMeshDataFlag) != 0 || first.Inline)
        {
            return Untyped(shape, InlineMeshReason, string.Create(CultureInfo.InvariantCulture,
                $"its Flags 0x{flags:X} select inline BSMeshData"), diagnostics);
        }

        if (!first.HasMesh)
        {
            return Untyped(shape, NifModelCoverage.EmptyGeometryReason, "its LOD slot 0 names no mesh",
                diagnostics);
        }

        if (first.Path is not { } authored || authored.Replace('/', '\\').Trim().TrimStart('\\').Length == 0)
        {
            return Untyped(shape, MeshUnresolvedReason, "its LOD slot 0 stores an empty Mesh Path", diagnostics);
        }

        if (readMesh is null)
        {
            return Untyped(shape, MeshUnresolvedReason, string.Create(CultureInfo.InvariantCulture,
                $"no companion source was given to resolve '{MeshPath(authored)}'"), diagnostics);
        }

        var read = readMesh(authored);
        if (read.Bytes is not { } bytes)
        {
            return Untyped(shape, MeshUnresolvedReason, read.Detail ?? read.Outcome, diagnostics);
        }

        var mesh = StarfieldMeshFile.Decode(bytes, out var failure);
        if (mesh is null)
        {
            return Untyped(shape, MeshUndecodedReason, string.Create(CultureInfo.InvariantCulture,
                $"'{MeshPath(authored)}' does not decode: {failure?.ToString() ?? "no reason given"}"),
                diagnostics);
        }

        StarfieldMeshModelFacts facts;
        try
        {
            facts = StarfieldMeshModelFacts.Measure(mesh, bytes.Length);
        }
        catch (Exception refused) when (refused is InvalidDataException or NotSupportedException)
        {
            return Untyped(shape, MeshUndecodedReason, string.Create(CultureInfo.InvariantCulture,
                $"'{MeshPath(authored)}' is refused by the .mesh reader's rules: {refused.Message}"),
                diagnostics);
        }

        if (first.IndicesSize != mesh.IndexCount || first.NumVerts != facts.VertexCount)
        {
            return Untyped(shape, MeshCountsReason, string.Create(CultureInfo.InvariantCulture,
                $"slot 0 stores Indices Size {first.IndicesSize} and Num Verts {first.NumVerts}, but " +
                $"'{MeshPath(authored)}' stores {mesh.IndexCount} indices and {facts.VertexCount} vertices"),
                diagnostics);
        }

        var built = StarfieldMeshModelGeometry.Build(mesh, facts, NifModelCoverage.Identity(shape.Index),
            cancellationToken);
        var uvSets = (mesh.Uv0Bits is null ? 0 : 1) + (mesh.Uv1Bits is null ? 0 : 1);
        return NifModelGeometryData.FromExternalMesh(shape, built.Primary, uvSets,
            facts.Uv0NonFinite + facts.Uv1NonFinite, MeshFacts(shape, slots, read, mesh, facts));
    }

    /// <summary>
    ///     The four slots as stored: Has Mesh, and when it is 1 the BSMesh's Indices Size, Num Verts, Flags and either
    ///     its Mesh Path or the presence of inline Mesh Data.
    /// </summary>
    /// <exception cref="InvalidDataException">Meshes is not four structs, or a slot with Has Mesh 1 holds no
    /// Mesh.</exception>
    private static List<Slot> Slots(NifDecodedBlock shape)
    {
        if (!shape.Root.TryGet("Meshes", out var value) || value is not NifArrayValue { IsRows: false } meshes ||
            meshes.Count != SlotCount)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"NIF block {shape.Index} ({shape.Type}) did not decode its {SlotCount} Meshes slots."));
        }

        var slots = new List<Slot>(SlotCount);
        for (var lod = 0; lod < meshes.Count; lod++)
        {
            if (meshes.Items[lod] is not NifStructValue entry)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"NIF block {shape.Index} ({shape.Type}) decoded Meshes[{lod}] as {meshes.Items[lod].Kind}, not a " +
                    $"BSMeshArray."));
            }

            var hasMesh = NifModelPropertyFields.Integer(shape, entry, "Has Mesh").Value;
            if (hasMesh != 1)
            {
                slots.Add(new Slot(lod, false, hasMesh, null, null, null, null, false));
                continue;
            }

            if (!entry.TryGet("Mesh", out var meshValue) || meshValue is not NifStructValue mesh)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"NIF block {shape.Index} ({shape.Type}) Meshes[{lod}] stores Has Mesh 1 but decoded no BSMesh."));
            }

            slots.Add(new Slot(lod, true, hasMesh,
                NifModelPropertyFields.Integer(shape, mesh, "Indices Size").Value,
                NifModelPropertyFields.Integer(shape, mesh, "Num Verts").Value,
                NifModelPropertyFields.Integer(shape, mesh, "Flags").Value,
                NifModelPropertyFields.OptionalSizedString(shape, mesh, "Mesh Path")?.Text,
                mesh.Contains("Mesh Data")));
        }

        return slots;
    }

    /// <summary>A shape whose slot-0 geometry is not typed: its reason and a diagnostic.</summary>
    private static NifModelGeometryData Untyped(NifDecodedBlock shape, string reason, string detail,
        NifModelDiagnosticSink diagnostics)
    {
        diagnostics.Add(MeshDiagnostic, string.Create(CultureInfo.InvariantCulture,
            $"Block {shape.Index} ({shape.Type}) is not typed ({reason}): {detail}. Its node stays placed without a mesh."));
        return NifModelGeometryData.Untyped(shape, reason, detail);
    }

    /// <summary>The facts of the primitive's native row (see the type remarks for the rules they record).</summary>
    private static JsonObject MeshFacts(NifDecodedBlock shape, List<Slot> slots, NifStarfieldMeshRead read,
        StarfieldMeshFile mesh, StarfieldMeshModelFacts facts)
    {
        var meshlets = mesh.Meshlets.Length / 4;
        var meshFacts = new JsonObject
        {
            ["resolution"] = read.Facts.DeepClone(),
            ["version"] = mesh.Version,
            ["indexCount"] = mesh.IndexCount,
            ["vertexCount"] = facts.VertexCount,
            ["scale"] = NifModelNativeValues.Float(mesh.Scale),
            ["quantizedMaxAbs"] = facts.QuantizedMaxAbs,
            ["weightsPerVertex"] = mesh.WeightsPerVertex,
            ["uv0"] = mesh.Uv0Bits is not null,
            ["uv1"] = mesh.Uv1Bits is not null,
            ["colors"] = mesh.ColorBytes is not null,
            ["lodIndexLists"] = mesh.LodIndexLists.Count,
            ["meshletTail"] = mesh.HasMeshletTail,
            ["meshlets"] = meshlets,
            ["normalW"] = NifModelNativeValues.Integers(facts.NormalW),
            ["tangentW"] = NifModelNativeValues.Integers(facts.TangentW),
            ["dec4Sentinels"] = facts.Sentinels,
            ["uvNonFinite"] = NifModelNativeValues.Integers([facts.Uv0NonFinite, facts.Uv1NonFinite]),
            ["unusedVertices"] = facts.UnusedVertices,
            ["rule"] = "a .mesh read on its own (bmt.starfield.mesh) keeps its LOD lists, meshlets and cull records " +
                       "in full; this row records their counts"
        };
        var lods = new JsonArray();
        foreach (var slot in slots)
        {
            lods.Add((JsonNode)SlotFacts(slot));
        }

        return new JsonObject
        {
            ["dataBlock"] = shape.Index,
            ["dataType"] = shape.Type,
            ["source"] = "external .mesh",
            ["drawnSlot"] = 0,
            ["drawnSlotRule"] = DrawnSlotRule,
            ["meshPathRule"] = MeshPathRule,
            ["mesh"] = meshFacts,
            ["lods"] = lods,
            ["normals"] = mesh.NormalCodes is null
                ? "absent: normals are (0, 0, 0) with NormalMode Flat and Flat provenance"
                : "authored (.mesh Dec4 normals)",
            ["uvVFlip"] = false,
            ["vertexColors"] = mesh.ColorBytes is null
                ? new JsonObject { ["state"] = "absent", ["portable"] = "(1, 1, 1, 1)" }
                : new JsonObject
                {
                    ["state"] = "source stream",
                    ["attribute"] = StarfieldMeshModelGeometry.ColorAttribute,
                    ["primary"] = false,
                    ["portable"] = "(1, 1, 1, 1)",
                    ["evidence"] = StarfieldMeshModelGeometry.ColorEvidence
                },
            ["triangles"] = new JsonObject
            {
                ["form"] = "list",
                ["stored"] = mesh.Indices.Length / 3,
                ["kept"] = mesh.Indices.Length / 3,
                ["droppedRepeatedIndex"] = 0,
                ["rule"] = "every stored triangle is kept (the .mesh reader's rule; no retail triangle repeats a vertex)"
            },
            ["streamsRule"] = StreamsRule
        };
    }

    /// <summary>One slot's stored values.</summary>
    private static JsonObject SlotFacts(Slot slot)
    {
        var facts = new JsonObject { ["slot"] = slot.Lod, ["hasMesh"] = slot.HasMeshByte };
        if (!slot.HasMesh)
        {
            return facts;
        }

        facts["indicesSize"] = slot.IndicesSize;
        facts["numVerts"] = slot.NumVerts;
        facts["flags"] = slot.Flags;
        facts["meshPath"] = slot.Path;
        facts["inlineMeshData"] = slot.Inline;
        if (slot.Path is { } path)
        {
            facts["lookupPath"] = MeshPath(path);
        }

        return facts;
    }

    /// <summary>One BSMeshArray as stored.</summary>
    private readonly record struct Slot(int Lod, bool HasMesh, long HasMeshByte, long? IndicesSize, long? NumVerts,
        long? Flags, string? Path, bool Inline);
}
