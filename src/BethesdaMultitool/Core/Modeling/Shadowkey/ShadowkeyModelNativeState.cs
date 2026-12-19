using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>
///     The native-state rows of the Shadowkey mesh and zone documents (cut-2 plan sections 3.7 and 4.6), each on the
///     document unless stated, at payload version <see cref="PayloadVersion" /> except the zone cells, prototypes,
///     surfaces and terrain rows, at <see cref="ZoneReadPayloadVersion" />. Raw bytes are retained only with
///     <see cref="ModelNativeDetail.Full" />.
/// </summary>
/// <remarks>
///     <para>
///         Mesh: <see cref="MeshHeaderKind" /> (the seven header words, the texture header, the section walk, the byte
///         length and SHA-256, the unused-vertex count, and which texels the skin images hold and how they are keyed:
///         <c>texelSampling</c>, <c>colorKey</c> and the per-skin <c>keyedTexels</c>), <see cref="MeshSequencesKind" /> (every <c>(start, end, rate)</c>
///         and how the clips read them) and <see cref="MeshFramesKind" /> on primitive (0, 0) (frame and vertex counts, the
///         position block's SHA-256, the indices of the record vertices no face names; the raw block with Full), then,
///         when the record has such vertices, <see cref="MeshUnusedPositionsKind" /> rows on primitive (0, 0) with their
///         per-frame positions at every detail (cut-2 review finding 3: the UV vertex domain carries none of them, so
///         without these rows their coordinates existed only in the Full raw block), and, for a skin taller than wide,
///         <see cref="MeshUnshownRowsKind" /> rows per skin with the displayed texels the game never shows (its
///         rasterizers mask v with the width's mask, so the image holds min(w, h) rows; 2026-10-27).
///     </para>
///     <para>
///         Zone: header, cells (with each cell's prototype index), prototypes (every field, the corner heights included,
///         since the terrain draws only the prototypes an interior cell, or a border cell beside one, uses; cut-2 review
///         finding 4), surfaces, fog, triggers, paths, locks, the
///         <c>.sta</c> records, the placements and the terrain (<see cref="ZoneTerrainKind" />: the rules it was built by,
///         its faces and triangles per node and kind, the folds and the light variants). The prototype and placement rows
///         split by record range
///         (<see cref="PrototypesPerRow" />, <see cref="PlacementsPerRow" />); placement rows also split at the
///         serialized character budget so variable-length script state stays within
///         <see cref="SceneNativeState.MaximumPayloadCharacters" /> (azra's 11,828 prototypes are about 0.8 M characters in
///         one piece).
///     </para>
///     <para>
///         Version 2 (2026-10-26) is the cells, prototypes and surfaces rows with the fields read from <c>6R51.APP</c>
///         (<c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>) and the new terrain row; BMT reads no row back,
///         so the version only tells a consumer which field names to expect. The mesh rows stay at version 1.
///     </para>
/// </remarks>
internal static class ShadowkeyModelNativeState
{
    /// <summary>The payload schema version of every kind but the four of <see cref="ZoneReadPayloadVersion" />.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The payload schema version of the zone cells, prototypes, surfaces and terrain rows (2026-10-26).</summary>
    public const int ZoneReadPayloadVersion = 2;

    /// <summary>
    ///     The payload schema version of the zone placements rows (review D-15: their own constant). Version 2
    ///     (2026-10-28) adds each record's script state (<c>created</c>, <c>scriptStatus</c>, <c>scriptPath</c>,
    ///     <c>init</c> and <c>effective</c>); a row of a document read without scripts (the world view's zone instance)
    ///     carries none of them and stays version 1.
    /// </summary>
    public const int ZonePlacementsPayloadVersion = 2;

    /// <summary>The mesh header row kind.</summary>
    public const string MeshHeaderKind = "bmt.shadowkey.mesh.header";

    /// <summary>The mesh sequence row kind.</summary>
    public const string MeshSequencesKind = "bmt.shadowkey.mesh.sequences";

    /// <summary>The mesh frame row kind (on primitive 0 of mesh 0).</summary>
    public const string MeshFramesKind = "bmt.shadowkey.mesh.frames";

    /// <summary>The kind of the rows holding the unused record vertices' per-frame positions (on primitive 0 of mesh 0).</summary>
    public const string MeshUnusedPositionsKind = "bmt.shadowkey.mesh.unused-positions";

    /// <summary>
    ///     The kind of the rows holding a skin's displayed texels past its width's rows, which the game never shows (bounded
    ///     whole-row chunks per skin, only when the skin is taller than wide; retail startooth and urn).
    /// </summary>
    public const string MeshUnshownRowsKind = "bmt.shadowkey.mesh.unshown-rows";

    /// <summary>Maximum values per unused-position or unshown-texel row, below the payload character limit.</summary>
    public const int UnusedValuesPerRow = 120_000;

    /// <summary>The value layout the <see cref="MeshUnusedPositionsKind" /> rows share.</summary>
    public const string UnusedPositionsLayout =
        "one stream split into rows at 'first': for each frame, for each unused vertex in index order, i16 x, y, z " +
        "(the second component up), exact integers";

    /// <summary>The zone header row kind.</summary>
    public const string ZoneHeaderKind = "bmt.shadowkey.zone.header";

    /// <summary>The zone cell row kind.</summary>
    public const string ZoneCellsKind = "bmt.shadowkey.zone.cells";

    /// <summary>The zone prototype row kind.</summary>
    public const string ZonePrototypesKind = "bmt.shadowkey.zone.prototypes";

    /// <summary>The zone surface row kind.</summary>
    public const string ZoneSurfacesKind = "bmt.shadowkey.zone.surfaces";

    /// <summary>The zone fog row kind.</summary>
    public const string ZoneFogKind = "bmt.shadowkey.zone.fog";

    /// <summary>The zone trigger row kind.</summary>
    public const string ZoneTriggersKind = "bmt.shadowkey.zone.triggers";

    /// <summary>The zone path row kind.</summary>
    public const string ZonePathsKind = "bmt.shadowkey.zone.paths";

    /// <summary>The zone lock row kind.</summary>
    public const string ZoneLocksKind = "bmt.shadowkey.zone.locks";

    /// <summary>The zone <c>.sta</c> row kind.</summary>
    public const string ZoneStaKind = "bmt.shadowkey.zone.sta";

    /// <summary>The zone placement row kind.</summary>
    public const string ZonePlacementsKind = "bmt.shadowkey.zone.placements";

    /// <summary>The zone terrain row kind.</summary>
    public const string ZoneTerrainKind = "bmt.shadowkey.zone.terrain";

    /// <summary>Prototype records per row.</summary>
    public const int PrototypesPerRow = 2048;

    /// <summary>Maximum placements per row; script state can require smaller rows.</summary>
    public const int PlacementsPerRow = 1024;

    /// <summary>
    ///     The texel rule a pack record's header states (<c>texelSampling</c>): the skin images hold the DISPLAYED texels, the
    ///     stored ones one word later. It names the shift so nobody "fixes" it back.
    /// </summary>
    public const string DisplayedTexelSampling =
        "displayed: texel (u, v) of skin s is the u16 at record word T + 4 + s x w x h + v x w + u, T the texture " +
        "header's skin-count word, i.e. the stored texel one word later (a row's last texel shows the next row's first, a " +
        "skin's last the next skin's first, the final skin's last the sequence-count word); the game's own one-word shift, " +
        "reproduced on purpose: 6R51.APP mesh drawer 0x10056EB0 adds 4 words at 0x10056F88 and the skin offset at " +
        "0x10056F8C and passes the pointer at 0x100577E4 (reverse-engineered and independently verified 2026-10-12); " +
        "point sampled (no blend), u and v masked by the WIDTH's mask (0x1005116C): a skin shows min(w, h) rows " +
        "(2026-10-27)";

    /// <summary>
    ///     The texel rule a counted sky's header states (<c>texelSampling</c>): the image is the sky drawer's window, the
    ///     stored texels one word later. It names the shift so nobody "fixes" it back.
    /// </summary>
    public const string SkyCountedTexelSampling =
        "sky window: always 256 x 256, texel (u, v) is the u16 at record word T + 4 + 256 v + u, T the texture header's " +
        "first word, whatever the header's count, width and height say; on this counted header shown texel n is stored " +
        "texel n + 1 (the last one the sequence-count word); the game's own offset, reproduced on purpose: 6R51.APP sky " +
        "drawer 0x10057890 adds 4 words at 0x10057938, passes the pointer at 0x10058170 and 0x10056EA0, and the span " +
        "loop addresses it with a fixed 256 stride at 0x10056288..0x100562A8 (reverse-engineered and independently " +
        "verified 2026-10-12); point sampled (0x10056288)";

    /// <summary>
    ///     The texel rule an uncounted sky's header states (<c>texelSampling</c>): the image is the sky drawer's window, the
    ///     stored texels two words later.
    /// </summary>
    public const string SkyUncountedTexelSampling =
        "sky window: always 256 x 256, texel (u, v) is the u16 at record word T + 4 + 256 v + u, T the texture header's " +
        "first word, whatever the header's width and height say; on this uncounted header shown texel n is stored texel " +
        "n + 2 for n up to 65,533, n = 65,534 the sequence-count word and n = 65,535 the first sequence's start word; the " +
        "game's own offset, reproduced on purpose: 6R51.APP sky drawer 0x10057890 adds 4 words at 0x10057938, passes the " +
        "pointer at 0x10058170 and 0x10056EA0, and the span loop addresses it with a fixed 256 stride at " +
        "0x10056288..0x100562A8 (reverse-engineered and independently verified 2026-10-12); point sampled (0x10056288)";

    /// <summary>The key rule a pack record's header states (<c>colorKey</c>).</summary>
    public const string MeshColorKey =
        "a displayed texel equal to 0x0F0F on all 16 bits is a cutout: alpha 0, MASK material, never a blend; the 10 " +
        "mesh span rasterizers compare the fetched texel with 0x0F0F before lighting and tint and skip the pixel (color " +
        "and depth); near misses such as 0x0F0E and 0x1F0F are drawn (reverse-engineered 2026-10-12)";

    /// <summary>The key rule a sky's header states.</summary>
    public const string SkyColorKey =
        "none: the sky span loop 0x10055F38 stores every texel with no compare (0x100562B0); 0x0F0F is drawn as a color";

    /// <summary>
    ///     The texel rule a sky's header states for its texture header: <see cref="SkyCountedTexelSampling" /> or
    ///     <see cref="SkyUncountedTexelSampling" />.
    /// </summary>
    public static string SkyTexelSampling(ShadowkeyTextureHeader header)
    {
        return header == ShadowkeyTextureHeader.Counted ? SkyCountedTexelSampling : SkyUncountedTexelSampling;
    }

    /// <summary>The UV-domain rule the mesh header states.</summary>
    public const string UvDomainRule =
        "one vertex per UV index in stored order; its position is the owning record vertex's (every face corner using " +
        "the UV names that vertex); triangles are the stored UV index triples; the point indices name the owners";

    /// <summary>The mesh rows.</summary>
    /// <param name="source">The record's source (for the locations).</param>
    /// <param name="bytes">The whole record.</param>
    /// <param name="sha256">The record's SHA-256.</param>
    /// <param name="mesh">The parse.</param>
    /// <param name="unusedVertices">The record vertices no face names, in index order.</param>
    /// <param name="winding">The frame-0 closed-surface test and signed volume.</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <param name="displayed">
    ///     True for a pack record, whose skin images hold the displayed texels through the color key; false for a sky,
    ///     whose one image is its drawer's window, unkeyed (<see cref="SkyTexelSampling" />).
    /// </param>
    public static IReadOnlyList<SceneNativeState> Mesh(ShadowkeyMeshDocumentSource source, ReadOnlySpan<byte> bytes, string sha256,
        ShadowkeyMesh mesh, IReadOnlyList<int> unusedVertices, ShadowkeyMeshWinding winding, ModelNativeDetail detail,
        bool displayed)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(unusedVertices);
        var sections = new JsonArray();
        foreach (var section in mesh.Sections)
        {
            sections.Add((JsonNode)new JsonObject
            {
                ["name"] = section.Name, ["offset"] = section.Offset, ["length"] = section.Length
            });
        }

        var header = new JsonObject
        {
            ["tag"] = ShadowkeyMesh.FormatTag,
            ["frames"] = mesh.FrameCount,
            ["vertices"] = mesh.VertexCount,
            ["uvCount"] = mesh.Uvs.Count,
            ["faceCount"] = mesh.Faces.Count,
            ["coordinates"] = 3 * mesh.VertexCount,
            ["trailer"] = ShadowkeyMesh.HeaderTrailer,
            ["textureHeader"] = mesh.TextureHeader.ToString(),
            ["skins"] = mesh.Textures.Skins.Count,
            ["width"] = mesh.Textures.Width,
            ["height"] = mesh.Textures.Height,
            ["sections"] = sections,
            ["byteLength"] = bytes.Length,
            ["sha256"] = sha256,
            ["unusedVertices"] = unusedVertices.Count,
            ["uvDomain"] = UvDomainRule,
            ["closed"] = winding.Closed,
            ["signedVolumeX6"] = winding.SignedVolumeX6,
            ["sidedness"] = ShadowkeyMeshDocumentBuilder.SidednessEvidence,
            ["handedness"] = ShadowkeyRecordHandedness.Evidence,
            ["shownRows"] = displayed
                ? ShadowkeyMeshTexelFetch.ShownRows(mesh.Textures.Width, mesh.Textures.Height)
                : ShadowkeyMesh.SkySide,
            ["texelSampling"] = displayed ? DisplayedTexelSampling : SkyTexelSampling(mesh.TextureHeader),
            ["colorKey"] = displayed ? MeshColorKey : SkyColorKey,
            ["keyedTexels"] = displayed
                ? new JsonArray(Enumerable.Range(0, mesh.Textures.Skins.Count)
                    .Select(skin => (JsonNode?)JsonValue.Create(mesh.KeyedTexelCount(skin))).ToArray())
                : null
        };
        var sequences = new JsonArray();
        foreach (var sequence in mesh.Sequences)
        {
            sequences.Add((JsonNode)new JsonObject
            {
                ["start"] = sequence.Start, ["end"] = sequence.EndExclusive, ["rate"] = sequence.Rate,
                ["length"] = sequence.Length
            });
        }

        var sequenceRow = new JsonObject
        {
            ["sequences"] = sequences,
            ["rateUnit"] = ShadowkeyMeshModelAnimation.RawRateUnit,
            ["clips"] = mesh.FrameCount > 1
                ? "one clip seqNN per sequence (frames per second = the game's speed / 256, Step, a derived final key)"
                : "none: one frame, nothing moves",
            ["evidence"] = ShadowkeyMeshModelAnimation.RateEvidence
        };
        var positions = mesh.Section("positions");
        var block = bytes.Slice(positions.Offset, positions.Length);
        var unusedRows = UnusedPositions(source, mesh, unusedVertices, positions);
        var frames = new JsonObject
        {
            ["frames"] = mesh.FrameCount,
            ["vertices"] = mesh.VertexCount,
            ["positionsSha256"] = Convert.ToHexStringLower(SHA256.HashData(block)),
            ["layout"] = "frames x vertices x (i16 x, i16 y, i16 z), frame-major keyframes, the second component up",
            ["unusedVertices"] = new JsonArray(unusedVertices
                .Select(static vertex => (JsonNode?)JsonValue.Create(vertex)).ToArray()),
            ["unusedPositionRows"] = unusedRows.Count
        };
        var rows = new List<SceneNativeState>
        {
            new(new SceneElementRef(SceneElementKind.Document), MeshHeaderKind, PayloadVersion,
                header.ToJsonString(), source.Locate("record", 0, bytes.Length)),
            new(new SceneElementRef(SceneElementKind.Document), MeshSequencesKind, PayloadVersion,
                sequenceRow.ToJsonString(), Locate(source, "sequences", mesh.Section("sequences"))),
            new(new SceneElementRef(SceneElementKind.Primitive, 0, 0), MeshFramesKind, PayloadVersion,
                frames.ToJsonString(), Locate(source, "positions", positions),
                detail == ModelNativeDetail.Full ? (ReadOnlyMemory<byte>?)block.ToArray() : null)
        };
        rows.AddRange(unusedRows);
        if (displayed)
        {
            rows.AddRange(UnshownRows(source, bytes, mesh, detail));
        }

        return rows.AsReadOnly();
    }

    /// <summary>
    ///     The <see cref="MeshUnshownRowsKind" /> rows: per skin of a record taller than wide, the displayed texels of rows
    ///     width..height-1 (the game masks v with the width's mask, 0x1005116C, so it never shows them and the image holds
    ///     the first rows only). Chunks end at whole texture rows and hold at most <see cref="UnusedValuesPerRow" />
    ///     texels, with each chunk's exact source extent; none for a square or wide skin.
    /// </summary>
    private static List<SceneNativeState> UnshownRows(ShadowkeyMeshDocumentSource source, ReadOnlySpan<byte> bytes,
        ShadowkeyMesh mesh, ModelNativeDetail detail)
    {
        var rows = new List<SceneNativeState>();
        var width = mesh.Textures.Width;
        var height = mesh.Textures.Height;
        if (height <= width)
        {
            return rows;
        }

        // The document builder has required positive u16 sides, so at least one whole row fits the value budget.
        var rowsPerPayload = UnusedValuesPerRow / width;
        for (var skin = 0; skin < mesh.Textures.Skins.Count; skin++)
        {
            var (offset, _) = mesh.DisplayedSkinTexelBlock(skin);
            var texels = mesh.DisplayedSkinTexels(skin);
            for (var firstRow = width; firstRow < height; firstRow += rowsPerPayload)
            {
                var rowCount = Math.Min(rowsPerPayload, height - firstRow);
                var first = firstRow * width;
                var count = rowCount * width;
                var values = new JsonNode?[count];
                for (var index = 0; index < count; index++)
                {
                    values[index] = JsonValue.Create(texels[first + index]);
                }

                var byteOffset = offset + 2 * first;
                var byteLength = 2 * count;
                var block = bytes.Slice(byteOffset, byteLength);
                var payload = new JsonObject
                {
                    ["skin"] = skin,
                    ["width"] = width,
                    ["height"] = height,
                    ["firstRow"] = firstRow,
                    ["rows"] = rowCount,
                    ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(block)),
                    ["texels"] = new JsonArray(values),
                    ["rule"] = ShadowkeyMeshTexelFetch.Evidence
                };
                rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Document), MeshUnshownRowsKind,
                    PayloadVersion, payload.ToJsonString(),
                    source.Locate(ShadowkeyModelCoverage.UnshownRowsIdentity(skin), byteOffset, byteLength),
                    detail == ModelNativeDetail.Full ? (ReadOnlyMemory<byte>?)block.ToArray() : null));
            }
        }

        return rows;
    }

    /// <summary>
    ///     The <see cref="MeshUnusedPositionsKind" /> rows: the per-frame positions of the unused record vertices as one
    ///     value stream (<see cref="UnusedPositionsLayout" />) split every <see cref="UnusedValuesPerRow" /> values; none
    ///     when every vertex is used. Retail: umbra 22 vertices x 157 frames (10,362 values, one row).
    /// </summary>
    private static List<SceneNativeState> UnusedPositions(ShadowkeyMeshDocumentSource source, ShadowkeyMesh mesh,
        IReadOnlyList<int> unused, ShadowkeyMeshSection positions)
    {
        var rows = new List<SceneNativeState>();
        if (unused.Count == 0)
        {
            return rows;
        }

        var perFrame = 3L * unused.Count;
        var total = perFrame * mesh.FrameCount;
        for (long first = 0; first < total; first += UnusedValuesPerRow)
        {
            var count = (int)Math.Min(UnusedValuesPerRow, total - first);
            var values = new JsonNode?[count];
            for (var k = 0; k < count; k++)
            {
                var index = first + k;
                var frame = (int)(index / perFrame);
                var within = (int)(index % perFrame);
                var vertex = mesh.Vertices[frame * mesh.VertexCount + unused[within / 3]];
                values[k] = JsonValue.Create((within % 3) switch
                {
                    0 => vertex.X,
                    1 => vertex.Y,
                    _ => vertex.Z
                });
            }

            var payload = new JsonObject
            {
                ["first"] = first,
                ["count"] = count,
                ["layout"] = UnusedPositionsLayout,
                ["values"] = new JsonArray(values)
            };
            rows.Add(new SceneNativeState(new SceneElementRef(SceneElementKind.Primitive, 0, 0), MeshUnusedPositionsKind,
                PayloadVersion, payload.ToJsonString(), Locate(source, "positions", positions)));
        }

        return rows;
    }

    /// <summary>The zone rows (see the type remarks).</summary>
    /// <param name="zone">The zone set.</param>
    /// <param name="placements">Each placement's chain.</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <param name="terrain">The terrain document's result, for the terrain row.</param>
    /// <param name="terrainNodeOffset">The terrain placement's first node in the composed document.</param>
    public static IReadOnlyList<SceneNativeState> Zone(ShadowkeyZoneSet zone, IReadOnlyList<ShadowkeyZonePlacement> placements,
        ModelNativeDetail detail, ShadowkeyZoneTerrainResult terrain, int terrainNodeOffset)
    {
        return Zone(zone, placements, null, detail, terrain, terrainNodeOffset);
    }

    /// <summary>The zone rows with each placement's script state (see the type remarks).</summary>
    /// <param name="zone">The zone set.</param>
    /// <param name="placements">Each placement's chain.</param>
    /// <param name="states">Each placement's script state, or null for a read without scripts.</param>
    /// <param name="detail">Whether raw bytes are retained.</param>
    /// <param name="terrain">The terrain document's result, for the terrain row.</param>
    /// <param name="terrainNodeOffset">The terrain placement's first node in the composed document.</param>
    public static IReadOnlyList<SceneNativeState> Zone(ShadowkeyZoneSet zone, IReadOnlyList<ShadowkeyZonePlacement> placements,
        IReadOnlyList<ShadowkeyPlacementState>? states, ModelNativeDetail detail, ShadowkeyZoneTerrainResult terrain,
        int terrainNodeOffset)
    {
        ArgumentNullException.ThrowIfNull(zone);
        ArgumentNullException.ThrowIfNull(placements);
        ArgumentNullException.ThrowIfNull(terrain);
        var full = detail == ModelNativeDetail.Full;
        var document = new SceneElementRef(SceneElementKind.Document);
        var rows = new List<SceneNativeState>
        {
            new(document, ZoneHeaderKind, PayloadVersion, Header(zone).ToJsonString(),
                zone.Location(zone.Stem + ".zmp")),
            new(document, ZoneCellsKind, ZoneReadPayloadVersion, Cells(zone.Map).ToJsonString(),
                zone.Location(zone.Stem + ".zmp"),
                full ? (ReadOnlyMemory<byte>?)zone.Inflated(".zmp")[ShadowkeyZoneMap.HeaderLength..] : null)
        };
        for (var first = 0; first < zone.Prototypes.Count; first += PrototypesPerRow)
        {
            rows.Add(new SceneNativeState(document, ZonePrototypesKind, ZoneReadPayloadVersion,
                Prototypes(zone.Prototypes, first, Math.Min(PrototypesPerRow, zone.Prototypes.Count - first))
                    .ToJsonString(), zone.Location(zone.Stem + ".zcp")));
        }

        rows.Add(new SceneNativeState(document, ZoneSurfacesKind, ZoneReadPayloadVersion,
            Surfaces(zone.Surfaces).ToJsonString(), zone.Location(zone.Stem + ".sur")));
        rows.Add(new SceneNativeState(document, ZoneTerrainKind, ZoneReadPayloadVersion,
            Terrain(terrain, terrainNodeOffset).ToJsonString(), zone.Location(zone.Stem + ".zmp")));
        rows.Add(new SceneNativeState(document, ZoneFogKind, PayloadVersion, Fog(zone.Fog, zone.Inflated(".zfg"))
                .ToJsonString(), zone.Location(zone.Stem + ".zfg"),
            full ? (ReadOnlyMemory<byte>?)zone.Inflated(".zfg") : null));
        rows.Add(new SceneNativeState(document, ZoneTriggersKind, PayloadVersion, Triggers(zone.Triggers).ToJsonString(),
            zone.Location(zone.Stem + ".zon")));
        rows.Add(new SceneNativeState(document, ZonePathsKind, PayloadVersion, Paths(zone.Paths).ToJsonString(),
            zone.Location(zone.Stem + ".pth")));
        rows.Add(new SceneNativeState(document, ZoneLocksKind, PayloadVersion, Locks(zone.Locks).ToJsonString(),
            zone.Location(zone.Stem + ".stn")));
        if (zone.Sta is { } sta)
        {
            rows.Add(new SceneNativeState(document, ZoneStaKind, PayloadVersion,
                Entities(sta.Entities, 0, sta.Entities.Count, null, null).ToJsonString(), zone.Location(zone.Stem + ".sta")));
        }

        foreach (var payload in PlacementPayloads(zone.Placements.Entities, placements, states))
        {
            rows.Add(new SceneNativeState(document, ZonePlacementsKind,
                states is null ? PayloadVersion : ZonePlacementsPayloadVersion, payload,
                zone.Location(zone.Stem + ".ent")));
        }

        return rows.AsReadOnly();
    }

    private static JsonObject Header(ShadowkeyZoneSet zone)
    {
        var files = new JsonObject();
        foreach (var (name, facts) in zone.FileFacts)
        {
            files[name] = new JsonObject { ["size"] = facts.Size, ["sha256"] = facts.Sha256 };
        }

        return new JsonObject
        {
            ["stem"] = zone.Stem,
            ["name"] = zone.Map.ZoneName,
            ["author"] = zone.Map.Author,
            ["description"] = zone.Map.Description,
            ["width"] = zone.Map.Width,
            ["height"] = zone.Map.Height,
            ["files"] = files
        };
    }

    private static JsonObject Cells(ShadowkeyZoneMap map)
    {
        var flags = new JsonNode?[map.Cells.Count];
        var flags2 = new JsonNode?[map.Cells.Count];
        var raw = new JsonNode?[map.Cells.Count];
        var prototype = new JsonNode?[map.Cells.Count];
        for (var i = 0; i < map.Cells.Count; i++)
        {
            var cell = map.Cells[i];
            flags[i] = JsonValue.Create(cell.Flags);
            flags2[i] = JsonValue.Create(cell.Flags2);
            raw[i] = JsonValue.Create(cell.Raw);
            prototype[i] = JsonValue.Create(cell.PrototypeIndex);
        }

        return new JsonObject
        {
            ["width"] = map.Width,
            ["height"] = map.Height,
            ["blocked"] = map.BlockedCellCount,
            ["blockedFlag"] = ShadowkeyMapCell.BlockedFlag,
            ["flags"] = new JsonArray(flags),
            ["flags2"] = new JsonArray(flags2),
            ["raw"] = new JsonArray(raw),
            ["prototype"] = new JsonArray(prototype),
            ["note"] = "row-major, x fastest; raw is the cell's 8.8 light, the light of grid corner (x, y) (calc_lights " +
                       "0x1000F130 reproduces it on 331,776 of 331,776 retail cells); flags 0x01 light source, 0x02 " +
                       "blocked, 0x04 floor drawn from below, 0x08 see-through (camera-side tests skipped), 0x10 and 0x20 " +
                       "the light-row offset k, 0x40 ceiling reference = ceiling corner 3 (6R51.APP, read and emulated " +
                       "2026-10-26); flag 0x80 and flags2 are not read by the zone draw path; prototype indexes the .zcp"
        };
    }

    private static JsonObject Prototypes(IReadOnlyList<ShadowkeyCellPrototype> records, int first, int count)
    {
        var ambientLight = new JsonNode?[count];
        var padding = new JsonNode?[count];
        var referenceFloor = new JsonNode?[count];
        var referenceCeiling = new JsonNode?[count];
        var floorCorners = new JsonNode?[count];
        var ceilingCorners = new JsonNode?[count];
        var wallSlots = new JsonNode?[count];
        var undersideSurface = new JsonNode?[count];
        var topSurface = new JsonNode?[count];
        var floorSurface = new JsonNode?[count];
        var byte33 = new JsonNode?[count];
        var byte34 = new JsonNode?[count];
        var nudge = new JsonNode?[count];
        for (var i = 0; i < count; i++)
        {
            var record = records[first + i];
            ambientLight[i] = JsonValue.Create(record.AmbientLight);
            padding[i] = JsonValue.Create(record.Padding);
            referenceFloor[i] = JsonValue.Create(record.ReferenceFloor);
            referenceCeiling[i] = JsonValue.Create(record.ReferenceCeiling);
            floorCorners[i] = Shorts(record.FloorCorners);
            ceilingCorners[i] = Shorts(record.CeilingCorners);
            wallSlots[i] = new JsonArray(record.SurfaceSlots.Select(static value => (JsonNode?)JsonValue.Create(value)).ToArray());
            undersideSurface[i] = JsonValue.Create(record.UndersideSurface);
            topSurface[i] = JsonValue.Create(record.TopSurface);
            floorSurface[i] = JsonValue.Create(record.FloorSurface);
            byte33[i] = JsonValue.Create(record.Byte33);
            byte34[i] = JsonValue.Create(record.Byte34);
            nudge[i] = JsonValue.Create(record.Nudge);
        }

        return new JsonObject
        {
            ["first"] = first,
            ["count"] = count,
            ["ambientLight"] = new JsonArray(ambientLight),
            ["padding"] = new JsonArray(padding),
            ["referenceFloor"] = new JsonArray(referenceFloor),
            ["referenceCeiling"] = new JsonArray(referenceCeiling),
            ["floorCorners"] = new JsonArray(floorCorners),
            ["ceilingCorners"] = new JsonArray(ceilingCorners),
            ["wallSlots"] = new JsonArray(wallSlots),
            ["undersideSurface"] = new JsonArray(undersideSurface),
            ["topSurface"] = new JsonArray(topSurface),
            ["floorSurface"] = new JsonArray(floorSurface),
            ["byte33"] = new JsonArray(byte33),
            ["byte34"] = new JsonArray(byte34),
            ["nudge"] = new JsonArray(nudge),
            ["note"] = "byte 0 the ambient light calc_lights adds shifted left 8; +2/+4 the eye-height references of the " +
                       "floor and ceiling; corner heights raw 8.8 in slot order (slot 0 = (x, y+1), 1 = (x+1, y+1), " +
                       "2 = (x+1, y), 3 = (x, y)); wallSlots bytes 22..25 the downstand and 26..29 the riser surfaces of " +
                       "the -x, +x, -row, +row sides (a neighbor drawing a wall toward the cell paints it with them); " +
                       "30 underside, 31 top, 32 floor surfaces; 33 and 34 not read by the zone draw path; 35 the corner " +
                       "nudge (6R51.APP, read and emulated 2026-10-26); the terrain draws the heights only of prototypes " +
                       "an interior cell, or a border cell beside one, uses, so every record keeps them here"
        };
    }

    /// <summary>A JSON array of 16-bit values.</summary>
    private static JsonArray Shorts(IReadOnlyList<short> values)
    {
        return new JsonArray(values.Select(static value => (JsonNode?)JsonValue.Create(value)).ToArray());
    }

    private static JsonObject Surfaces(IReadOnlyList<ShadowkeySurface> surfaces)
    {
        var rows = new JsonArray();
        foreach (var surface in surfaces)
        {
            rows.Add((JsonNode)new JsonObject
            {
                ["log2U"] = surface.Log2U, ["log2V"] = surface.Log2V, ["offsetU"] = surface.OffsetU,
                ["offsetV"] = surface.OffsetV, ["flags"] = surface.Flags, ["texture"] = surface.TextureIndex,
                ["drawnTexture"] = surface.DrawnTextureIndex
            });
        }

        return new JsonObject
        {
            ["surfaces"] = rows,
            ["note"] = "log2U and log2V are the u and v SHIFTS (2^s texels per tile), offsetU and offsetV are added " +
                       "before them in 1/256 tile; flags 0x01 negate v, 0x02 negate u (and swap the x-edge wall modes), " +
                       "0x20 not drawn, 0x40 and 0x80 scroll u and v by 4/256 tile per rendered frame (not drawn); " +
                       "drawnTexture is byte 7 loaded signed and clamped to 0 (6R51.APP 0x1005D7B4..0x1005D800, read " +
                       "and emulated 2026-10-26)"
        };
    }

    private static JsonObject Terrain(ShadowkeyZoneTerrainResult terrain, int nodeOffset)
    {
        var census = terrain.Census;
        JsonObject PerKind(Func<ShadowkeyTerrainNode, ShadowkeyTileQuadKind, int> count, ShadowkeyTerrainNode node)
        {
            var row = new JsonObject();
            foreach (var kind in ShadowkeyZoneTerrain.Kinds)
            {
                if (count(node, kind) is var value and > 0)
                {
                    row[ShadowkeyZoneTerrain.KindName(kind)] = value;
                }
            }

            return row;
        }

        var faces = new JsonObject();
        var triangles = new JsonObject();
        var invertedKept = new JsonObject();
        foreach (var node in ShadowkeyZoneTerrain.Nodes)
        {
            faces[NodeKey(node)] = PerKind(census.Faces, node);
            triangles[NodeKey(node)] = PerKind(census.Triangles, node);
        }

        foreach (var kind in ShadowkeyZoneTerrain.Kinds)
        {
            if (census.InvertedKept(kind) is var kept and > 0)
            {
                invertedKept[ShadowkeyZoneTerrain.KindName(kind)] = kept;
            }
        }

        var variants = new JsonArray();
        for (var i = 0; i < census.Variants.Count; i++)
        {
            var (texture, row) = census.Variants[i];
            variants.Add((JsonNode)new JsonArray(texture, row, terrain.BaseImageCount + i, i));
        }

        var facts = new JsonObject
        {
            ["faceRule"] = ShadowkeyZoneShading.FaceRule,
            ["uvRule"] = ShadowkeyZoneShading.UvRule,
            ["lightRule"] = ShadowkeyZoneShading.LightRule,
            ["fogCurve"] = "not drawn: level min(15, ((z x W+0x5C8) >> 8) >> 12), W+0x5C8 = 0x10000 / 12 at the default " +
                           "zoom, so 4/3 of a level per tile of view depth and 15 from 11.25 tiles, through the .zfg",
            ["sourceQuad"] = "each game quad (v0..v3) is drawn as the drawer triangles (v0, v1, v2) and (v0, v2, v3), " +
                             "written (v2, v1, v0) and (v3, v2, v0) for the document frame; the two may take two " +
                             "materials, so no face list is stated",
            ["nodes"] = new JsonObject
            {
                ["main"] = nodeOffset,
                ["roofs"] = terrain.RoofsNode is { } roofs ? JsonValue.Create(nodeOffset + roofs) : null,
                ["skyLids"] = terrain.SkyLidsNode is { } lids ? JsonValue.Create(nodeOffset + lids) : null
            },
            ["faces"] = faces,
            ["triangles"] = triangles,
            ["kept"] = census.KeptTriangles,
            ["invertedDropped"] = census.InvertedDropped,
            ["invertedKept"] = invertedKept,
            ["edgeOn"] = census.EdgeOn,
            ["degenerate"] = census.Degenerate,
            ["variantFields"] = new JsonArray("texture", "row", "image", "material"),
            ["variants"] = variants
        };
        // A terrain drawn by a palette light program (the world view's attached sources) states it, and its light, fog and
        // quad facts follow the program drawn (a lit build makes no variant, so the variant list is left out); a request
        // Shared's rules refused states why; every other read keeps the row as it was.
        if (terrain.PaletteLight is { } lit)
        {
            var vertexLight = lit.Program == ShadowkeyZoneLightProgram.VertexLight;
            facts["lightRule"] = vertexLight ? ShadowkeyZonePaletteLight.VertexLightRule : ShadowkeyZoneShading.LightRule;
            if (vertexLight)
            {
                facts["fogCurve"] = string.Create(CultureInfo.InvariantCulture,
                    $"drawn per pixel by the palette light program: level min({ShadowkeyZonePaletteLight.FogLevelMaximum}, (floor(z) x {ShadowkeyZonePaletteLight.FogScale}) >> {ShadowkeyZonePaletteLight.FogLevelShift}), W+0x5C8 = 0x10000 / 12 as an integer (Inferred), so 15 from 2,881 mesh units (11.25 tiles), through the .zfg");
            }

            facts["sourceQuad"] = "each game quad (v0..v3) is drawn as the drawer triangles (v0, v1, v2) and (v0, v2, v3), " +
                                  "written (v2, v1, v0) and (v3, v2, v0) for the document frame; both land in their " +
                                  "texture's programmed primitive, whose triangle list is its face list (one face per " +
                                  "triangle)";
            facts.Remove("variantFields");
            facts.Remove("variants");
            facts["paletteLight"] = lit.Row();
        }
        else if (terrain.PaletteLightRefusal is { } refusal)
        {
            facts["paletteLight"] = new JsonObject
            {
                ["drawn"] = false,
                ["rule"] = ShadowkeyZonePaletteLight.RuleId,
                ["reason"] = refusal
            };
        }

        return facts;
    }

    /// <summary>The terrain row's name of a node.</summary>
    private static string NodeKey(ShadowkeyTerrainNode node)
    {
        return node switch
        {
            ShadowkeyTerrainNode.Main => "main",
            ShadowkeyTerrainNode.Roofs => "roofs",
            _ => "skyLids"
        };
    }

    private static JsonObject Fog(ShadowkeyFogTable fog, ReadOnlySpan<byte> inflated)
    {
        return new JsonObject
        {
            ["fogRgb444"] = new JsonArray(fog.FogRed, fog.FogGreen, fog.FogBlue),
            ["levelZeroIdentity"] = fog.IsLevelZeroIdentity,
            ["matchesBlendRecipe"] = fog.MatchesBlendRecipe,
            ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(inflated)),
            ["note"] = "u16[16][4096] 0x0RGB: every 4:4:4 color blended toward the fog color by level"
        };
    }

    private static JsonObject Triggers(IReadOnlyList<ShadowkeyTriggerZone> triggers)
    {
        var rows = new JsonArray();
        foreach (var trigger in triggers)
        {
            rows.Add((JsonNode)new JsonObject
            {
                ["x0"] = trigger.X0, ["y0"] = trigger.Y0, ["x1"] = trigger.X1, ["y1"] = trigger.Y1,
                ["name"] = trigger.Name
            });
        }

        return new JsonObject { ["triggers"] = rows, ["unit"] = "whole tiles, inclusive" };
    }

    private static JsonObject Paths(IReadOnlyList<ShadowkeyPath> paths)
    {
        var rows = new JsonArray();
        foreach (var path in paths)
        {
            var points = new JsonArray();
            foreach (var point in path.Points)
            {
                points.Add((JsonNode)new JsonArray(point.RawX, point.RawY));
            }

            rows.Add((JsonNode)new JsonObject { ["name"] = path.Name, ["points"] = points });
        }

        return new JsonObject { ["paths"] = rows, ["unit"] = "24.8 fixed-point tiles (mesh units)" };
    }

    private static JsonObject Locks(IReadOnlyList<ShadowkeyLockEntry> locks)
    {
        var rows = new JsonArray();
        foreach (var entry in locks)
        {
            rows.Add((JsonNode)new JsonObject { ["condition"] = entry.Condition, ["entity"] = entry.EntityName });
        }

        return new JsonObject { ["locks"] = rows };
    }

    private static JsonObject Entities(IReadOnlyList<ShadowkeyEntity> entities, int first, int count,
        IReadOnlyList<ShadowkeyZonePlacement>? placements, IReadOnlyList<ShadowkeyPlacementState>? states)
    {
        var rows = new JsonArray();
        for (var i = first; i < first + count; i++)
        {
            rows.Add(Entity(entities, i, placements, states));
        }

        return EntityPayload(first, count, rows);
    }

    /// <summary>Splits placements without truncating variable-length script expressions or notes.</summary>
    private static IEnumerable<string> PlacementPayloads(IReadOnlyList<ShadowkeyEntity> entities,
        IReadOnlyList<ShadowkeyZonePlacement> placements, IReadOnlyList<ShadowkeyPlacementState>? states)
    {
        var first = 0;
        while (first < entities.Count)
        {
            var records = new JsonArray();
            // Reserve the largest count field up front; the final count cannot make this envelope longer.
            var payload = EntityPayload(first, PlacementsPerRow, records);
            var characters = payload.ToJsonString().Length;
            while (first + records.Count < entities.Count && records.Count < PlacementsPerRow)
            {
                var index = first + records.Count;
                var record = Entity(entities, index, placements, states);
                // Serializing each record measures escaped JSON, not the shorter source strings. The complete
                // growing array is serialized only once, after the row is closed, avoiding quadratic work.
                var additional = record.ToJsonString().Length + (records.Count == 0 ? 0 : 1);
                if (additional > SceneNativeState.MaximumPayloadCharacters - characters)
                {
                    if (records.Count == 0)
                    {
                        throw new InvalidDataException($"Shadowkey placement {index} cannot fit its native-state payload budget.");
                    }

                    break;
                }

                records.Add(record);
                characters += additional;
            }

            payload["count"] = records.Count;
            yield return payload.ToJsonString();
            first += records.Count;
        }
    }

    private static JsonObject Entity(IReadOnlyList<ShadowkeyEntity> entities, int i,
        IReadOnlyList<ShadowkeyZonePlacement>? placements, IReadOnlyList<ShadowkeyPlacementState>? states)
    {
        var entity = entities[i];
        var row = new JsonObject
        {
            ["index"] = i,
            ["rawX"] = entity.RawX,
            ["rawY"] = entity.RawY,
            ["rawZ"] = entity.RawZ,
            ["angles"] = new JsonArray(entity.Angle0, entity.Angle1, entity.Angle2),
            ["rawScale"] = entity.RawScale,
            ["entity"] = entity.EntityId,
            ["name"] = entity.Name,
            ["script"] = entity.Script
        };
        if (placements is not null)
        {
            var placement = placements[i];
            row["slot"] = placement.Slot;
            row["resolved"] = placement.IsResolved;
            row["cameraStart"] = placement.IsCameraStart;
            row["composed"] = placement.IsComposed;
            row["drawnHeight"] = unchecked((short)entity.RawZ) - ShadowkeyModelUnits.PlacedOriginDrop;
            row["entityKind"] = placement.Definition?.Kind;
            row["entityName"] = placement.Definition?.Name;
        }

        if (states is not null)
        {
            AddState(row, states[i]);
        }

        return row;
    }

    private static JsonObject EntityPayload(int first, int count, JsonArray rows)
    {
        return new JsonObject
        {
            ["first"] = first,
            ["count"] = count,
            ["records"] = rows,
            ["note"] = "raw 24.8 positions (mesh units, z read as s16 by the drawer), s32 angles read as s16: Angle0 " +
                       "pitch, Angle1 roll, Angle2 yaw (65,536 a turn; E = Ry(Angle2 + 0x8000) Rx(Angle0) Rz(-Angle1), " +
                       "6r51.app 0x10073A70), u16 8.8 scale; the drawn origin is 64 below z (drawnHeight, 0x10057190); " +
                       "id-1 rows are the camera start (0x10025C64) and rows below 1 create nothing, neither composed; " +
                       "the alignment hole is 0xCCCC fill"
        };
    }

    /// <summary>A record's script state: what the row's Init sets and the state the zone draws (version 2).</summary>
    private static void AddState(JsonObject row, ShadowkeyPlacementState state)
    {
        row["created"] = state.IsCreated;
        row["scriptStatus"] = state.ScriptStatus.ToString();
        row["scriptPath"] = state.ScriptStatus == ShadowkeyScriptStatus.Loaded ? state.ScriptPath : null;
        if (state.Init is { } init)
        {
            row["init"] = new JsonObject
            {
                ["skin"] = init.Skin,
                ["scale"] = init.Scale,
                ["scaleExpression"] = init.ScaleExpression,
                ["model"] = init.Model,
                ["nameId"] = init.NameId,
                ["nameRefusal"] = init.NameRefusal,
                ["playAnimation"] = init.PlayAnimation,
                ["hidden"] = init.Hidden,
                ["notApplied"] = init.Notes.Count
            };
        }

        row["effective"] = new JsonObject
        {
            ["slot"] = state.Slot,
            ["skin"] = state.Skin,
            ["rawScale"] = state.RawScale,
            ["nameId"] = state.NameId,
            ["name"] = state.Name,
            ["frame"] = state.Frame,
            ["hidden"] = state.Hidden,
            ["notes"] = new JsonArray(state.Notes.Select(static note => (JsonNode?)JsonValue.Create(note)).ToArray())
        };
    }

    private static SceneSourceLocation? Locate(ShadowkeyMeshDocumentSource source, string element,
        ShadowkeyMeshSection section)
    {
        return source.Locate(element, section.Offset, section.Length);
    }
}
