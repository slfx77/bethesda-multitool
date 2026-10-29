using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Redguard;

/// <summary>
///     The native-state rows of a Redguard <c>.3DC</c> document (cut-1c plan section 4, "Native state"), each at payload
///     version <see cref="PayloadVersion" />: <see cref="HeaderKind" /> and <see cref="PreambleKind" /> (document);
///     the <c>.3D</c> per-plane row <see cref="XnGineModelNativeState.PlanesKind" /> (mesh 0; the plane list is byte for
///     byte the <c>.3D</c> layout, and it keeps the texture keys, plan decision D3) and, only when a plane yields no
///     triangle, <see cref="XnGineModelNativeState.OmittedPlanesKind" />; <see cref="FramesKind" /> (mesh 0: the frame
///     table with its fourth dwords, the block lengths and every normal and plane-data block's digest); with
///     <see cref="ModelNativeDetail.Full" /> one <see cref="FrameNormalsKind" /> and one <see cref="FramePlaneDataKind" />
///     row per frame carrying the raw block; <see cref="UnreferencedPointsKind" /> (mesh 0, only when a point reaches no
///     vertex: its stored value in every frame); <see cref="CellIndexKind" /> (document, when the region exists: the face
///     query's decoded cell index, C5); <see cref="UvWordsKind" /> (document, in parts: every textured plane's stored
///     corner slots and recovered words, R4 and R5); <see cref="ClipKind" /> (the clip, or the document for a
///     single-frame stack; not for a still); <see cref="StillKind" /> (a still only); the <c>.3D</c> rule row
///     <see cref="XnGineModelNativeState.UvRuleKind" /> with the pose-union triangulation (a still: the static one); and
///     <see cref="XnGineModelNativeState.ContainerKind" /> when the source answered container facts.
/// </summary>
/// <remarks>
///     Bounds (the cut-1a rule): the per-frame list is summarized as its count plus the SHA-256 of
///     <see cref="FramesCanonicalEncoding" /> when it has more than <see cref="XnGineModelNativeState.MaximumInlineElements" />
///     entries, unless the read asked for full detail; raw bytes are retained only with full detail. The header's
///     +24/+48/+52 offsets are recorded with the measured note that they are frame 1's on wide files only; the reader
///     takes every block from the frame table.
/// </remarks>
internal static class Redguard3DcModelNativeState
{
    /// <summary>The header row kind.</summary>
    public const string HeaderKind = "bmt.redguard.3dc.header";

    /// <summary>The frame-block preamble row kind.</summary>
    public const string PreambleKind = "bmt.redguard.3dc.preamble";

    /// <summary>The frame-table row kind.</summary>
    public const string FramesKind = "bmt.redguard.3dc.frames";

    /// <summary>The raw per-frame normal block row kind (full detail only).</summary>
    public const string FrameNormalsKind = "bmt.redguard.3dc.frame-normals";

    /// <summary>The raw per-frame plane-data block row kind (full detail only).</summary>
    public const string FramePlaneDataKind = "bmt.redguard.3dc.frame-plane-data";

    /// <summary>
    ///     The cell-index row kind (C5): the one region the tiling leaves, decoded as the face query 0x34FF60's uniform-cube
    ///     plane index (it was the "unaccounted" region until RG-3DC).
    /// </summary>
    public const string CellIndexKind = "bmt.redguard.3dc.cell-index";

    /// <summary>The UV-words row kind (R4, R5): per textured plane its stored corner slots and its recovered words.</summary>
    public const string UvWordsKind = "bmt.redguard.3dc.uv-words";

    /// <summary>The still row kind: the frame a still draws and how its lighting normals were made (R9, design review D5).</summary>
    public const string StillKind = "bmt.redguard.3dc.still";

    /// <summary>The most planes one UV-words row part holds.</summary>
    public const int PlanesPerPart = 1024;

    /// <summary>
    ///     The unreferenced-points row kind (slice-6 review finding 2): the points no primitive vertex names, with their
    ///     stored value in every frame, which no vertex, morph target or other row carries (7 points in 4 retail files:
    ///     LASRA001 1, SKELA001, SKELA002 and SKELA004 2 each).
    /// </summary>
    public const string UnreferencedPointsKind = "bmt.redguard.3dc.unreferenced-points";

    /// <summary>
    ///     The encoding the unreferenced-points digest and raw content use: per unreferenced point, ascending, the int32
    ///     point index, then for frames 0 to N-1 the point's bytes exactly as that frame's point block stores them (12,
    ///     int32 x, y, z, for the keyframe and every wide frame; 6, int16 dx, dy, dz, for a narrow later frame), all
    ///     little-endian.
    /// </summary>
    public const string UnreferencedPointsCanonicalEncoding = "bmt.redguard.3dc.unreferenced-points-canonical/1";

    /// <summary>The clip row kind.</summary>
    public const string ClipKind = "bmt.redguard.3dc.clip";

    /// <summary>
    ///     The payload schema version of every kind: 2 since RG-3DC (the preamble's fields named, the normals and plane
    ///     data decoded, the cell index and the UV words added).
    /// </summary>
    public const int PayloadVersion = 2;

    /// <summary>
    ///     The encoding the per-frame summary digest is computed over: per frame, int32 ordinal, int32 point, normal and
    ///     plane-data offsets, u8 whether a fourth dword exists, int32 fourth dword (0 when absent), then the 32-byte
    ///     SHA-256 of the normal block and of the plane-data block (all little-endian).
    /// </summary>
    public const string FramesCanonicalEncoding = "bmt.redguard.3dc.frames-canonical/1";

    /// <summary>The measured note on the header's +24/+48/+52 offsets.</summary>
    public const string HeaderOffsetsNote =
        "header +24, +48 and +52 are frame 1's plane-data, point and normal block offsets on the 37 retail wide files " +
        "only; on the 110 narrow files they name no frame and on 22 of them +24 lies past the end of the file; the " +
        "reader takes every block from the frame table";

    /// <summary>Everything the rows describe for one read.</summary>
    /// <param name="Item">The source occurrence.</param>
    /// <param name="Bytes">The file the reader parsed.</param>
    /// <param name="Sha256">The file's SHA-256.</param>
    /// <param name="File">The parsed frame stack.</param>
    /// <param name="Mesh">The stored-UV keyframe parse.</param>
    /// <param name="GameEvidence">How the game was established.</param>
    /// <param name="Container">The container facts, or null.</param>
    /// <param name="Planes">The pose-union triangulation per plane.</param>
    /// <param name="Rules">The UV rule result per plane.</param>
    /// <param name="Geometry">The built geometry.</param>
    /// <param name="PoseDependentNgons">The n-gons whose pose-union kept corners differ from the keyframe's own.</param>
    /// <param name="UnreferencedPoints">The points no primitive vertex names, ascending.</param>
    /// <param name="Tiling">The byte-area tiling.</param>
    /// <param name="Detail">The requested native detail.</param>
    /// <param name="Textures">Each primitive key's texture resolution, in primitive order (its texel size).</param>
    /// <param name="Words">The recovered UV words.</param>
    /// <param name="StillFrame">The frame a still draws, or null for the morphing document.</param>
    public sealed record Inputs(
        ModelSourceItem Item,
        byte[] Bytes,
        string Sha256,
        Redguard3DcFile File,
        XnGineMesh Mesh,
        string GameEvidence,
        ClassicContainerFacts? Container,
        IReadOnlyList<XnGineTriangulatedPlane> Planes,
        IReadOnlyList<XnGineUvRuleResult> Rules,
        XnGineModelGeometryResult Geometry,
        IReadOnlyList<int> PoseDependentNgons,
        IReadOnlyList<int> UnreferencedPoints,
        ByteAreaTiling Tiling,
        ModelNativeDetail Detail,
        IReadOnlyList<XnGineTextureResolution> Textures,
        Redguard3DcUvWords Words,
        int? StillFrame = null);

    /// <summary>Builds every row (see the type summary).</summary>
    /// <exception cref="NotSupportedException">The omitted-planes list alone exceeds the payload budget.</exception>
    public static IReadOnlyList<SceneNativeState> Build(Inputs inputs, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var full = inputs.Detail == ModelNativeDetail.Full;
        var file = inputs.File;
        var document = new SceneElementRef(SceneElementKind.Document);
        var mesh = new SceneElementRef(SceneElementKind.Mesh, 0);
        var rows = new List<SceneNativeState>
        {
            new(document, HeaderKind, PayloadVersion, Header(inputs).ToJsonString(),
                Location(inputs, Redguard3DcModelCoverage.HeaderElement, 0, XnGineMesh.HeaderLength)),
            new(document, PreambleKind, PayloadVersion, Preamble(file).ToJsonString(),
                Location(inputs, Redguard3DcModelCoverage.FrameBlockElement, file.FrameBlockOffset,
                    file.FrameTableOffset - file.FrameBlockOffset)),
            new(mesh, XnGineModelNativeState.PlanesKind, XnGineModelNativeState.PayloadVersion,
                XnGineModelNativeState.PlanesPayload(inputs.Mesh.Planes, full),
                Location(inputs, "planes", file.PlaneListOffset, file.PlaneListEnd - file.PlaneListOffset))
        };

        if (inputs.Planes.Any(static plane => plane.IsOmitted))
        {
            var omitted = XnGineModelNativeState.OmittedPlanesPayload(inputs.Mesh, inputs.Planes,
                inputs.Geometry.EmptiedKeys).ToJsonString();
            if (omitted.Length > SceneNativeState.MaximumPayloadCharacters)
            {
                throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                    $"The stack's omitted planes need {omitted.Length} payload characters, more than the " +
                    $"{SceneNativeState.MaximumPayloadCharacters} one native-state row allows."));
            }

            rows.Add(new SceneNativeState(mesh, XnGineModelNativeState.OmittedPlanesKind,
                XnGineModelNativeState.PayloadVersion, omitted));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var blocks = Enumerable.Range(0, file.FrameCount).Select(file.FrameBlocks).ToList();
        rows.Add(new SceneNativeState(mesh, FramesKind, PayloadVersion, Frames(file, blocks, full),
            Location(inputs, Redguard3DcModelCoverage.FrameTableElement, file.FrameTableOffset,
                file.PlaneListOffset - file.FrameTableOffset)));
        if (full)
        {
            foreach (var block in blocks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                rows.Add(Range(inputs, mesh, FrameNormalsKind, block.Normals, block.Frame));
                rows.Add(Range(inputs, mesh, FramePlaneDataKind, block.PlaneData, block.Frame));
            }
        }

        if (inputs.UnreferencedPoints.Count > 0)
        {
            rows.Add(UnreferencedPointsRow(inputs, mesh, full));
        }

        foreach (var gap in inputs.Tiling.Gaps)
        {
            var payload = RangePayload(inputs, gap);
            payload["declaredLength"] = file.CellIndexLength;
            AddCellIndex(payload, file, full);
            ReadOnlyMemory<byte> raw = inputs.Bytes.AsMemory(gap.Start, gap.Length);
            rows.Add(new SceneNativeState(document, CellIndexKind, PayloadVersion, payload.ToJsonString(),
                Location(inputs, Redguard3DcModelCoverage.CellIndexElement, gap.Start, gap.Length),
                full ? raw : (ReadOnlyMemory<byte>?)null));
        }

        rows.AddRange(UvWordsRows(inputs, document, cancellationToken));
        if (inputs.StillFrame is { } still)
        {
            rows.Add(new SceneNativeState(document, StillKind, PayloadVersion, StillPayload(inputs, still).ToJsonString()));
        }
        else
        {
            var clipTarget = file.FrameCount >= 2 ? new SceneElementRef(SceneElementKind.Animation, 0) : document;
            rows.Add(new SceneNativeState(clipTarget, ClipKind, PayloadVersion,
                Redguard3DcModelAnimation.NativePayload(file.FrameCount).ToJsonString()));
        }

        var rule = XnGineModelNativeState.UvRulePayload(inputs.Planes, inputs.Rules, inputs.Geometry, false,
            inputs.Detail, inputs.StillFrame is null ? XnGineTriangulation.PoseUnionRuleId : XnGineTriangulation.RuleId,
            inputs.Textures);
        rule["textureSizeRule"] =
            "a resolved image divides by its own width and height; a solid color by the legacy swatch (32); an " +
            "unresolved key by the legacy 64-texel fallback (Assumed)";
        if (inputs.StillFrame is null)
        {
            rule["keptCornerRule"] = "an n-gon corner is kept when the reference corner test keeps it in at least one pose";
            rule["poseDependentNgons"] = inputs.PoseDependentNgons.Count;
            rule["poseDependentNgonOrdinals"] =
                full || inputs.PoseDependentNgons.Count <= XnGineModelNativeState.MaximumInlineElements
                    ? XnGineModelNativeState.Integers(inputs.PoseDependentNgons)
                    : new JsonObject
                    {
                        ["count"] = inputs.PoseDependentNgons.Count,
                        ["note"] = "summarized: more than 64 ordinals; read with full native detail"
                    };
            rule["normals"] =
                "Flat on every primitive (plan decision D4): the stored per-frame normals are decoded (R3) and kept in " +
                "the frame blocks, and Flat shading derives each pose's directions from its own triangles";
        }
        else
        {
            rule["normals"] =
                "Vertex normals, Authored: the frame's stored normals (R3) rescaled to unit length (Approximated: the " +
                "stored magnitudes range below and above 256, and RG.EXE's use of them is not traced)";
        }

        rule["uvDecoded"] = true;
        rule["uvNote"] =
            "corner 0 from its slot shifted right 4 (0x34817F), corners 1 and 2 the shared words recovered from the " +
            "stored gradients (0x348363 inverted, " + Redguard3DcModelNativeState.UvWordsKind + "); the portable UVs apply " +
            "the .3D reference rule to them without the packed-UV unfold, per vertex (RG.EXE's span arithmetic, C3c, is " +
            "not traced; an n-gon's corners 3 and up keep the drawn frame's fit)";
        rows.Add(XnGineModelNativeState.UvRuleRow(rule, inputs.Mesh, inputs.Geometry));

        if (inputs.Container is { } container)
        {
            rows.Add(new SceneNativeState(document, XnGineModelNativeState.ContainerKind,
                XnGineModelNativeState.PayloadVersion, XnGineModelNativeState.ContainerPayload(container).ToJsonString()));
        }

        return rows;
    }

    /// <summary>The SHA-256 of the per-frame canonical encoding (<see cref="FramesCanonicalEncoding" />).</summary>
    public static string FramesDigest(Redguard3DcFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> fixedPart = stackalloc byte[21];
        for (var frame = 0; frame < file.FrameCount; frame++)
        {
            var record = file.FrameTable[frame];
            var blocks = file.FrameBlocks(frame);
            BinaryPrimitives.WriteInt32LittleEndian(fixedPart, frame);
            BinaryPrimitives.WriteInt32LittleEndian(fixedPart[4..], record.PointOffset);
            BinaryPrimitives.WriteInt32LittleEndian(fixedPart[8..], record.NormalOffset);
            BinaryPrimitives.WriteInt32LittleEndian(fixedPart[12..], record.PlaneDataOffset);
            fixedPart[16] = record.FourthDword is null ? (byte)0 : (byte)1;
            BinaryPrimitives.WriteInt32LittleEndian(fixedPart[17..], record.FourthDword ?? 0);
            hash.AppendData(fixedPart);
            hash.AppendData(SHA256.HashData(blocks.NormalBytes.Span));
            hash.AppendData(SHA256.HashData(blocks.PlaneDataBytes.Span));
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    ///     The canonical bytes (<see cref="UnreferencedPointsCanonicalEncoding" />) of <paramref name="points" />: each
    ///     point's index, then its bytes copied from every frame's point block of <paramref name="bytes" /> (12 bytes from
    ///     the key frame and every wide frame, 6 from a narrow delta frame; design review D4).
    /// </summary>
    internal static byte[] UnreferencedPointsCanonical(ReadOnlySpan<byte> bytes, Redguard3DcFile file,
        IReadOnlyList<int> points)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(points);
        var perPoint = 4;
        for (var frame = 0; frame < file.FrameCount; frame++)
        {
            perPoint += file.PointLength(frame);
        }

        var canonical = new byte[points.Count * perPoint];
        var cursor = 0;
        foreach (var point in points)
        {
            BinaryPrimitives.WriteInt32LittleEndian(canonical.AsSpan(cursor), point);
            cursor += 4;
            for (var frame = 0; frame < file.FrameCount; frame++)
            {
                var length = file.PointLength(frame);
                bytes.Slice(file.FrameTable[frame].PointOffset + point * length, length).CopyTo(canonical.AsSpan(cursor));
                cursor += length;
            }
        }

        return canonical;
    }

    /// <summary>
    ///     The UV-words rows (<see cref="UvWordsKind" />), one per <see cref="PlanesPerPart" /> textured planes (at least
    ///     one row, with the totals): per plane its ordinal, the three stored corner slots as dwords (corner 0's stored
    ///     shifted left 4; corners 1 and 2 what 0x348CB0 wrote there, stale), the decoded corner 0, the recovered words
    ///     (u1, u2, v1, v2), the stages and the valid and reproduced frames.
    /// </summary>
    private static IEnumerable<SceneNativeState> UvWordsRows(Inputs inputs, SceneElementRef document,
        CancellationToken cancellationToken)
    {
        var words = inputs.Words;
        var stored = inputs.File.StoredMesh.Planes;
        var textured = words.Planes.Where(static plane => plane is not null).Select(static plane => plane!).ToList();
        var parts = Math.Max(1, (textured.Count + PlanesPerPart - 1) / PlanesPerPart);
        for (var part = 0; part < parts; part++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var planes = new JsonArray();
            foreach (var plane in textured.Skip(part * PlanesPerPart).Take(PlanesPerPart))
            {
                var corners = stored[plane.Plane].Points;
                planes.Add((JsonNode)new JsonObject
                {
                    ["plane"] = plane.Plane,
                    ["storedSlots"] = new JsonArray(Slot(corners[0]), Slot(corners[1]), Slot(corners[2])),
                    ["corner0"] = XnGineModelNativeState.Integers([plane.U0, plane.V0]),
                    ["words"] = XnGineModelNativeState.Integers([plane.U1, plane.U2, plane.V1, plane.V2]),
                    ["stages"] = XnGineModelNativeState.Integers([(int)plane.UStage, (int)plane.VStage]),
                    ["validFrames"] = plane.ValidFrames,
                    ["reproducedFrames"] = plane.ReproducedFrames
                });
            }

            var payload = new JsonObject
            {
                ["part"] = part,
                ["first"] = part * PlanesPerPart,
                ["texturedPlanes"] = words.TexturedPlanes,
                ["exactPlanes"] = words.ExactPlanes,
                ["partialPlanes"] = words.PartialPlanes,
                ["unrecoveredPlanes"] = words.UnrecoveredPlanes,
                ["componentStages"] = XnGineModelNativeState.Integers(words.ComponentStages.Skip(1).ToArray()),
                ["validPlaneFrames"] = words.ValidPlaneFrames,
                ["reproducedPlaneFrames"] = words.ReproducedPlaneFrames,
                ["bailPlaneFrames"] = words.BailPlaneFrames,
                ["searchBudgetReached"] = words.SearchBudgetReached,
                ["rule"] = "R5: per textured plane and component, stage 1 samples six frames at wrap window 1, stage 2 " +
                           "every frame at window 8, stage 3 keeps the best pair, stage 4 (0, 0); exact reproduction of " +
                           "the stored gradients through 0x348363 is the acceptance",
                ["columns"] = "storedSlots: the three stored UV dwords (u | v << 16); corner0: (u0, v0); words: (u1, u2, " +
                              "v1, v2); stages: (u, v), 1 sampled, 2 widened, 3 partial, 4 unrecovered",
                ["planes"] = planes
            };
            yield return new SceneNativeState(document, UvWordsKind, PayloadVersion, payload.ToJsonString());
        }
    }

    /// <summary>A stored corner's UV slot as the dword the file holds: u in the low half, v in the high half.</summary>
    private static JsonNode Slot(XnGinePlanePoint corner)
    {
        return JsonValue.Create(unchecked((int)((uint)(ushort)corner.U | ((uint)(ushort)corner.V << 16))));
    }

    /// <summary>The still row's payload (<see cref="StillKind" />).</summary>
    private static JsonObject StillPayload(Inputs inputs, int frame)
    {
        var stored = inputs.File.Normals(frame);
        var zero = stored.Count(static normal => normal is { X: 0, Y: 0, Z: 0 });
        var unit = stored.Count(static normal =>
            (long)normal.X * normal.X + (long)normal.Y * normal.Y + (long)normal.Z * normal.Z == 256L * 256L);
        return new JsonObject
        {
            ["frame"] = frame,
            ["frameCount"] = inputs.File.FrameCount,
            ["reason"] = "rest frame of an actor row (R8)",
            ["normals"] = "the frame's stored normals (R3) rescaled to length 256, a zero normal replaced by the " +
                          "frame's Newell normal of its corners (Approximated: RG.EXE's use of the stored magnitude is " +
                          "not traced)",
            ["normalProvenance"] = SceneValueProvenance.Assumed.ToString(),
            ["storedNormals"] = stored.Count,
            ["storedUnitLength"] = unit,
            ["storedZero"] = zero
        };
    }

    /// <summary>Adds the decoded cell index (or why it is not decoded) to the cell-index row's payload.</summary>
    private static void AddCellIndex(JsonObject payload, Redguard3DcFile file, bool full)
    {
        payload["headerOffset"] =
            BinaryPrimitives.ReadInt32LittleEndian(file.Bytes.Span[Redguard3DcFile.CellIndexOffsetField..]);
        if (file.CellIndex is not { } index)
        {
            payload["decoded"] = false;
            payload["reason"] = file.CellIndexReason;
            return;
        }

        payload["decoded"] = true;
        payload["declaredCount"] = index.DeclaredCount;
        payload["queried"] = index.IsQueried;
        payload["queryNote"] = index.IsQueried
            ? "header +0x20 is the record count the face query 0x34FF60 reads"
            : "header +0x20 is 0, so the face query reads none of the records (0x36D067 zeroes it, 0x36D081 restores only +0x1C)";
        payload["cells"] = index.Cells.Count;
        payload["entries"] = index.Cells.Sum(static cell => cell.Entries.Count);
        if (full || index.Cells.Count <= XnGineModelNativeState.MaximumInlineElements)
        {
            var cells = new JsonArray();
            foreach (var cell in index.Cells)
            {
                cells.Add((JsonNode)new JsonObject
                {
                    ["origin"] = XnGineModelNativeState.Integers([cell.X, cell.Y, cell.Z]),
                    ["size"] = cell.Size,
                    ["entries"] = new JsonArray(cell.Entries
                        .Select(static entry => (JsonNode?)XnGineModelNativeState.Integers([entry.PlaneListOffset, entry.Raw]))
                        .ToArray())
                });
            }

            payload["records"] = cells;
            if (payload.ToJsonString().Length > SceneNativeState.MaximumPayloadCharacters)
            {
                payload.Remove("records");
                payload["note"] = "summarized: the records exceed one row's payload budget; the raw content holds them";
            }
        }
        else
        {
            payload["note"] = "summarized: more than 64 records; read with full native detail";
        }
    }

    /// <summary>
    ///     The unreferenced-points row (<see cref="UnreferencedPointsKind" />): the count, the layout, the SHA-256 of the
    ///     canonical encoding, and each point with its keyframe triple and its later-frame values exactly as stored
    ///     (<c>later</c>, frames 1 to N-1: wide int32 poses, narrow int16 deltas from the keyframe) inline with full detail
    ///     or up to <see cref="XnGineModelNativeState.MaximumInlineElements" /> points (else, or past the row's payload
    ///     budget, summarized); with full detail the canonical bytes are the raw content, so the points survive a dump at
    ///     any count.
    /// </summary>
    private static SceneNativeState UnreferencedPointsRow(Inputs inputs, SceneElementRef target, bool full)
    {
        var file = inputs.File;
        var canonical = UnreferencedPointsCanonical(inputs.Bytes, file, inputs.UnreferencedPoints);
        var payload = new JsonObject
        {
            ["count"] = inputs.UnreferencedPoints.Count,
            ["pointCount"] = file.PointCount,
            ["frameCount"] = file.FrameCount,
            ["width"] = file.WideFrames ? "wide" : "narrow",
            ["rule"] = XnGineModelNativeState.UnreferencedPointsRule,
            ["keyFrame"] = file.KeyFrameIndex,
            ["keyframeValues"] = "frame 0's values as stored: int32 x, y, z (the key frame, or any wide frame)",
            ["laterValues"] = file.WideFrames
                ? "int32 x, y, z poses of frames 1 to N-1, as stored"
                : "frames 1 to N-1 as stored: the key frame's int32 x, y, z, every other frame's int16 dx, dy, dz " +
                  "deltas from the key frame, unshifted (never accumulated)",
            ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(canonical)),
            ["hashOf"] = UnreferencedPointsCanonicalEncoding
        };
        if (full || inputs.UnreferencedPoints.Count <= XnGineModelNativeState.MaximumInlineElements)
        {
            payload["points"] = UnreferencedPointValues(canonical, file);
            if (payload.ToJsonString().Length > SceneNativeState.MaximumPayloadCharacters)
            {
                payload.Remove("points");
                payload["note"] = "summarized: the values exceed one row's payload budget; the raw content holds them";
            }
        }
        else
        {
            payload["note"] = "summarized: more than 64 points; read with full native detail";
        }

        ReadOnlyMemory<byte> raw = canonical;
        return new SceneNativeState(target, UnreferencedPointsKind, PayloadVersion, payload.ToJsonString(),
            Location(inputs, Redguard3DcModelCoverage.FramePointsElement(0), file.FrameTable[0].PointOffset,
                (long)file.PointCount * file.PointLength(0)),
            full ? raw : (ReadOnlyMemory<byte>?)null);
    }

    /// <summary>
    ///     The unreferenced points decoded back from their canonical bytes, one object per point: <c>keyframe</c> frame 0's
    ///     value and <c>later</c> frames 1 to N-1, each an int32 triple when its block stores 12 bytes a point (the key
    ///     frame, every wide frame) and an int16 delta triple otherwise.
    /// </summary>
    private static JsonArray UnreferencedPointValues(byte[] canonical, Redguard3DcFile file)
    {
        var points = new JsonArray();
        var span = canonical.AsSpan();
        var cursor = 0;
        while (cursor < span.Length)
        {
            var point = BinaryPrimitives.ReadInt32LittleEndian(span[cursor..]);
            cursor += 4;
            JsonNode? first = null;
            var later = new JsonArray();
            for (var frame = 0; frame < file.FrameCount; frame++)
            {
                var length = file.PointLength(frame);
                var value = length == Redguard3DcFile.WidePointLength
                    ? XnGineModelNativeState.Integers([
                        BinaryPrimitives.ReadInt32LittleEndian(span[cursor..]),
                        BinaryPrimitives.ReadInt32LittleEndian(span[(cursor + 4)..]),
                        BinaryPrimitives.ReadInt32LittleEndian(span[(cursor + 8)..])
                    ])
                    : XnGineModelNativeState.Integers([
                        BinaryPrimitives.ReadInt16LittleEndian(span[cursor..]),
                        BinaryPrimitives.ReadInt16LittleEndian(span[(cursor + 2)..]),
                        BinaryPrimitives.ReadInt16LittleEndian(span[(cursor + 4)..])
                    ]);
                cursor += length;
                if (frame == 0)
                {
                    first = value;
                }
                else
                {
                    later.Add((JsonNode)value);
                }
            }

            points.Add((JsonNode)new JsonObject { ["point"] = point, ["keyframe"] = first, ["later"] = later });
        }

        return points;
    }

    /// <summary>The header row: every header field, the offsets note, the frame layout, the game and the file digest.</summary>
    private static JsonObject Header(Inputs inputs)
    {
        var bytes = inputs.Bytes.AsSpan();
        var file = inputs.File;
        var plus24 = BinaryPrimitives.ReadInt32LittleEndian(bytes[24..]);
        var plus48 = BinaryPrimitives.ReadInt32LittleEndian(bytes[48..]);
        var plus52 = BinaryPrimitives.ReadInt32LittleEndian(bytes[52..]);
        var frameOne = file.FrameCount > 1 ? file.FrameTable[1] : (Redguard3DcFrameTableRecord?)null;
        return new JsonObject
        {
            ["tag"] = inputs.Mesh.VersionTag,
            ["pointCount"] = file.PointCount,
            ["planeCount"] = file.PlaneCount,
            ["radius"] = inputs.Mesh.Radius,
            ["frameCount"] = file.FrameCount,
            ["frameBlockOffset"] = file.FrameBlockOffset,
            ["plus24"] = plus24,
            ["plus28"] = BinaryPrimitives.ReadInt32LittleEndian(bytes[28..]),
            ["plus32"] = BinaryPrimitives.ReadInt32LittleEndian(bytes[32..]),
            ["plus36"] = BinaryPrimitives.ReadUInt32LittleEndian(bytes[36..]),
            ["plus40"] = BinaryPrimitives.ReadUInt32LittleEndian(bytes[40..]),
            ["plus44"] = file.CompiledFlag,
            ["compiledNote"] = "header +44 bit 0 marks a compiled .3DC (C1: 0x36CF05 sets it, 0x3668ED loads by it)",
            ["plus48"] = plus48,
            ["plus52"] = plus52,
            ["plus56"] = BinaryPrimitives.ReadUInt32LittleEndian(bytes[56..]),
            ["planeListOffset"] = file.PlaneListOffset,
            ["planeListEnd"] = file.PlaneListEnd,
            ["recordLength"] = bytes.Length,
            ["sha256"] = inputs.Sha256,
            ["width"] = file.WideFrames ? "wide" : "narrow",
            ["frameRecordDwords"] = file.FrameRecordDwords,
            ["headerOffsetsAreFrameOne"] = frameOne is { } one && plus24 == one.PlaneDataOffset &&
                                           plus48 == one.PointOffset && plus52 == one.NormalOffset,
            ["headerOffsetsNote"] = HeaderOffsetsNote,
            ["layout"] = XnGineMeshLayout.Daggerfall.ToString(),
            ["planeHeaderLength"] = XnGineContentFacts.DaggerfallPlaneHeaderLength,
            ["uvHandling"] = inputs.Mesh.UvHandling.ToString(),
            ["game"] = "Redguard",
            ["gameEvidence"] = inputs.GameEvidence
        };
    }

    /// <summary>The preamble row: the six frame-block dwords and every field C1 names.</summary>
    private static JsonObject Preamble(Redguard3DcFile file)
    {
        return new JsonObject
        {
            ["dwords"] = XnGineModelNativeState.Integers(file.Preamble),
            ["frameTableOffset"] = file.FrameTableOffset,
            ["cellIndexLength"] = file.CellIndexLength,
            ["fields"] = new JsonObject
            {
                ["planeListLength"] = file.Preamble[1],
                ["flags"] = file.PreambleFlags,
                ["narrow"] = !file.WideFrames,
                ["rangeClass"] = file.RangeClass,
                ["keyFrame"] = file.KeyFrame,
                ["keyFrameApplied"] = file.KeyFrameIndex,
                ["storedMaximum"] = file.StoredMaximum,
                ["compressedByte"] = (file.Preamble[5] >> 16) & 0xFF,
                ["deltaShift"] = file.DeltaShift,
                ["lowWord5"] = file.Preamble[5] & 0xFFFF
            },
            ["note"] = "C1: +0 table offset, +4 plane-list length, +8 cell-index length, word +0xC flags (bit 0 narrow, " +
                       "bit 1 uncompressed, 0x10 written as .3dc, 0x1000..0x8000 range class), word +0xE key frame, " +
                       "+0x10 the largest |P_f - P_0| (0x36D2CA), byte +0x16 6 when compressed, byte +0x17 the delta " +
                       "shift; the key frame and the shift apply to a narrow file only; the low word of dword 5 is " +
                       "undecoded"
        };
    }

    /// <summary>The frames row: the layout, then every frame inline up to the bound (or with full detail), else summarized.</summary>
    private static string Frames(Redguard3DcFile file, IReadOnlyList<Redguard3DcFrameBlocks> blocks, bool full)
    {
        var payload = new JsonObject
        {
            ["width"] = file.WideFrames ? "wide" : "narrow",
            ["recordDwords"] = file.FrameRecordDwords,
            ["frameCount"] = file.FrameCount,
            ["keyFrame"] = file.KeyFrameIndex,
            ["keyframePointBytes"] = file.PointCount * Redguard3DcFile.WidePointLength,
            ["laterPointBytes"] = file.PointCount *
                                  (file.WideFrames ? Redguard3DcFile.WidePointLength : Redguard3DcFile.NarrowPointLength),
            ["normalBlockBytes"] = file.PlaneCount *
                                   (file.WideFrames ? Redguard3DcFile.WideNormalLength : Redguard3DcFile.NarrowNormalLength),
            ["planeDataBlockBytes"] = file.PlaneCount * (file.WideFrames
                ? Redguard3DcFile.WidePlaneDataLength
                : Redguard3DcFile.NarrowPlaneDataLength),
            ["normalsNote"] = file.WideFrames
                ? "per-pose plane normals, int32 triples verbatim (R3); the morphing geometry is Flat"
                : "per-pose plane normals, one u32 a plane of three 10-bit fields, x bits 20..29, y 10..19, z 0..9, " +
                  "sign extended (R3, 0x365D35); the morphing geometry is Flat",
            ["planeDataNote"] = file.WideFrames
                ? "per-pose u and v gradients, six int32 a plane verbatim (R3, the builder 0x348363's output)"
                : "per-pose u and v gradients, six int16 a plane, each shifted left 16 (R3, 0x365D35)",
            ["fourthDwordNote"] = "a wide record's fourth dword is stale (C4): no reader named reads it"
        };
        if (full || file.FrameCount <= XnGineModelNativeState.MaximumInlineElements)
        {
            var frames = new JsonArray();
            for (var frame = 0; frame < file.FrameCount; frame++)
            {
                var record = file.FrameTable[frame];
                frames.Add((JsonNode)new JsonObject
                {
                    ["frame"] = frame,
                    ["pointOffset"] = record.PointOffset,
                    ["normalOffset"] = record.NormalOffset,
                    ["planeDataOffset"] = record.PlaneDataOffset,
                    ["fourthDword"] = record.FourthDword is { } fourth ? JsonValue.Create(fourth) : null,
                    ["normalsSha256"] = Convert.ToHexStringLower(SHA256.HashData(blocks[frame].NormalBytes.Span)),
                    ["planeDataSha256"] = Convert.ToHexStringLower(SHA256.HashData(blocks[frame].PlaneDataBytes.Span))
                });
            }

            payload["frames"] = frames;
            var text = payload.ToJsonString();
            if (text.Length <= SceneNativeState.MaximumPayloadCharacters)
            {
                return text;
            }

            payload.Remove("frames");
            payload["note"] = "summarized: the full list exceeds one row's payload budget";
        }

        payload["frames"] = new JsonObject
        {
            ["count"] = file.FrameCount,
            ["sha256"] = FramesDigest(file),
            ["hashOf"] = FramesCanonicalEncoding
        };
        return payload.ToJsonString();
    }

    /// <summary>A raw block row (full detail only): its frame, range and digest, with the bytes.</summary>
    private static SceneNativeState Range(Inputs inputs, SceneElementRef target, string kind, ByteArea area, int frame)
    {
        var payload = RangePayload(inputs, area);
        payload["frame"] = frame;
        ReadOnlyMemory<byte> raw = inputs.Bytes.AsMemory(area.Start, area.Length);
        return new SceneNativeState(target, kind, PayloadVersion, payload.ToJsonString(),
            Location(inputs, area.Name, area.Start, area.Length), raw);
    }

    /// <summary>A byte range's offset, end, length and digest.</summary>
    private static JsonObject RangePayload(Inputs inputs, ByteArea area)
    {
        return new JsonObject
        {
            ["start"] = area.Start,
            ["end"] = area.End,
            ["length"] = area.Length,
            ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(inputs.Bytes.AsSpan(area.Start, area.Length)))
        };
    }

    /// <summary>A source location inside the parsed file.</summary>
    private static SceneSourceLocation Location(Inputs inputs, string element, long offset, long? length)
    {
        var reference = inputs.Item.Reference;
        return new SceneSourceLocation(reference.SourceId, element, offset, length, reference);
    }
}
