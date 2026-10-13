using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The Shadowkey tagger (plan section 5.3): the gate-2 cover vocabulary of <c>tools/scripts/gate2/shadowkey_probe.py</c>
///     (<c>slot_cells</c> and <c>zone_cells</c>). A mesh record's cell dimensions are <c>cell:frames=</c>,
///     <c>cell:sequences=</c>, <c>cell:skins=</c> and <c>cell:texture=</c>, a zone's <c>cell:fog=</c>, <c>cell:grid=</c>,
///     <c>cell:palette-key=</c> and <c>cell:sky=</c>; the script's cell string is the <c>name=value</c> pairs sorted by name
///     and joined with <c>|</c>. The tags come from the header, sequence, fog, path, lock, <c>.sta</c> and placement rows,
///     the diagnostics, the zone palette and the typed UVs, faces and point owners.
/// </summary>
internal static class ShadowkeyCensusTags
{
    /// <summary>The script's probe prefix: a record longer than this is read past a Tentative probe.</summary>
    public const int ProbeBytes = 64 * 1024;

    /// <summary>The script's <c>HUMANOID_TABLE</c>: the (start, end, rate) sequence table of the humanoid records.</summary>
    public static readonly IReadOnlyList<(long Start, long End, long Rate)> HumanoidTable =
    [
        (0, 1, 10), (1, 22, 10), (22, 31, 10), (31, 42, 10), (42, 66, 10), (66, 98, 10), (98, 106, 10), (106, 116, 3),
        (116, 127, 3), (127, 138, 10), (138, 144, 10)
    ];

    /// <summary>Tags one mesh-record read.</summary>
    /// <param name="document">The read's document.</param>
    /// <param name="size">The record's byte length, or null when unknown.</param>
    /// <returns>The tags and undecidable families.</returns>
    public static MeshCensusTagSet TagMesh(ModelDocument document, long? size)
    {
        ArgumentNullException.ThrowIfNull(document);
        var tags = new MeshCensusTagSet();
        var header = MeshCensusJson.FirstRow(document, ShadowkeyModelNativeState.MeshHeaderKind);
        var sequences = Sequences(MeshCensusJson.FirstRow(document, ShadowkeyModelNativeState.MeshSequencesKind));
        if (header is null || sequences is null)
        {
            tags.MarkUndecidable("cell:frames", "cell:sequences", "cell:skins", "cell:texture");
            return tags;
        }

        var frames = MeshCensusJson.Int64(header, "frames") ?? 0;
        var skins = MeshCensusJson.Int64(header, "skins") ?? 0;
        var width = MeshCensusJson.Int64(header, "width") ?? 0;
        var height = MeshCensusJson.Int64(header, "height") ?? 0;
        tags.Add("cell:frames=" + FramesClass(frames));
        tags.Add("cell:sequences=" + CountClass(sequences.Count));
        tags.Add("cell:skins=" + CountClass(skins));
        tags.Add(string.Create(CultureInfo.InvariantCulture, $"cell:texture={width}x{height}"));

        // The color key: a skin with a displayed 0x0F0F texel (the header row's keyedTexels). On retail the 44 records
        // with a stored 0x0F0F are exactly the 44 with a displayed one, so the probe's stored-texel tag agrees.
        if (header["keyedTexels"] is JsonArray keyed &&
            keyed.Any(static count => MeshCensusJson.TryGetInt64(count, out var value) && value > 0))
        {
            tags.Add("magenta");
        }

        if ((MeshCensusJson.Int64(header, "unusedVertices") ?? 0) > 0)
        {
            tags.Add("unused-vertices");
        }

        var closed = MeshCensusJson.Boolean(header, "closed") ?? false;
        if (closed)
        {
            tags.Add("closed");
            if ((MeshCensusJson.Int64(header, "signedVolumeX6") ?? 0) < 0)
            {
                tags.Add("closed-negative-volume");
            }
        }

        SequenceTags(tags, sequences, frames);
        if (size is { } bytes && bytes > ProbeBytes)
        {
            tags.Add("probe-tentative");
        }
        else if (size is null)
        {
            tags.MarkUndecidable("probe-tentative");
        }

        if (width != height)
        {
            tags.Add("non-square-texture");
        }

        GeometryTags(tags, document);
        return tags;
    }

    /// <summary>Tags one zone read.</summary>
    /// <param name="document">The read's document.</param>
    /// <returns>The tags and undecidable families.</returns>
    public static MeshCensusTagSet TagZone(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var tags = new MeshCensusTagSet();
        var header = MeshCensusJson.FirstRow(document, ShadowkeyModelNativeState.ZoneHeaderKind);
        var fog = MeshCensusJson.FirstRow(document, ShadowkeyModelNativeState.ZoneFogKind);
        if (fog?["fogRgb444"] is JsonArray rgb && rgb.Count == 3)
        {
            var black = rgb.All(static c => MeshCensusJson.TryGetInt64(c, out var value) && value == 0);
            tags.Add("cell:fog=" + (black ? "black" : "colored"));
        }
        else
        {
            tags.MarkUndecidable("cell:fog");
        }

        if (MeshCensusJson.Int64(header, "width") is { } width && MeshCensusJson.Int64(header, "height") is { } height)
        {
            tags.Add(string.Create(CultureInfo.InvariantCulture, $"cell:grid={width}x{height}"));
        }
        else
        {
            tags.MarkUndecidable("cell:grid");
        }

        var stem = MeshCensusJson.String(header, "stem");
        var palette = stem is null
            ? null
            : document.Palettes.FirstOrDefault(p => string.Equals(p.Name, stem + ".pal", StringComparison.Ordinal));
        if (palette is null)
        {
            tags.MarkUndecidable("cell:palette-key");
        }
        else
        {
            var magenta = palette.Entries.Any(static e => e is { R: 255, G: 0, B: 255 });
            tags.Add("cell:palette-key=" + (magenta ? "magenta" : "none"));
        }

        var uncounted = document.Diagnostics.Any(static d =>
            string.Equals(d.Code, ShadowkeyModelDiagnostics.SkyTextureHeader, StringComparison.Ordinal));
        tags.Add("cell:sky=" + (uncounted ? "uncounted" : "counted"));

        if (MeshCensusJson.FirstRow(document, ShadowkeyModelNativeState.ZoneStaKind) is not null)
        {
            tags.Add("sta");
        }

        if (ArrayCount(MeshCensusJson.FirstRow(document, ShadowkeyModelNativeState.ZonePathsKind), "paths") > 0)
        {
            tags.Add("paths");
        }

        if (ArrayCount(MeshCensusJson.FirstRow(document, ShadowkeyModelNativeState.ZoneLocksKind), "locks") > 0)
        {
            tags.Add("locks");
        }

        if (MeshCensusJson.String(header, "author") is { } author)
        {
            if (!string.Equals(author, "No Auth", StringComparison.Ordinal))
            {
                tags.Add("author-not-default");
            }
        }
        else
        {
            tags.MarkUndecidable("author-not-default");
        }

        if (MeshCensusJson.String(header, "description") is { } description)
        {
            if (!string.Equals(description, "Nondescript", StringComparison.Ordinal))
            {
                tags.Add("description-not-default");
            }
        }
        else
        {
            tags.MarkUndecidable("description-not-default");
        }

        foreach (var row in MeshCensusJson.Rows(document, ShadowkeyModelNativeState.ZonePlacementsKind))
        {
            if (row["records"] is not JsonArray records)
            {
                tags.MarkUndecidable("pitch-roll-angles");
                continue;
            }

            foreach (var record in records)
            {
                if (record?["angles"] is JsonArray angles && angles.Count == 3 &&
                    ((MeshCensusJson.TryGetInt64(angles[0], out var angle0) && angle0 != 0) ||
                     (MeshCensusJson.TryGetInt64(angles[1], out var angle1) && angle1 != 0)))
                {
                    tags.Add("pitch-roll-angles");
                }
            }
        }

        return tags;
    }

    /// <summary>The script's <c>frames_class</c>.</summary>
    /// <param name="frames">The frame count.</param>
    /// <returns>The class name.</returns>
    public static string FramesClass(long frames)
    {
        return frames == 1 ? "1" : frames < 16 ? "2-15" : frames < 128 ? "16-127" : "128+";
    }

    /// <summary>The script's <c>count_class</c> (0 falls in <c>2-4</c>, as the script's comparison puts it).</summary>
    /// <param name="count">The count.</param>
    /// <returns>The class name.</returns>
    public static string CountClass(long count)
    {
        return count == 1 ? "1" : count <= 4 ? "2-4" : "5+";
    }

    /// <summary>
    ///     The sequence tags: <c>rate-equals-length</c>, <c>rate1-multi-frame</c> (a sequence of two or more frames whose
    ///     rate is its length, or 1), <c>static-rate-10</c> (one frame, first rate 10), <c>frames-outside-sequences</c> and
    ///     <c>humanoid-table</c> (the first nine or more entries of the humanoid table, exactly).
    /// </summary>
    private static void SequenceTags(MeshCensusTagSet tags, IReadOnlyList<(long Start, long End, long Rate)> sequences,
        long frames)
    {
        var covered = new HashSet<long>();
        foreach (var (start, end, rate) in sequences)
        {
            var length = end - start;
            if (length > 1 && rate == length)
            {
                tags.Add("rate-equals-length");
            }

            if (length > 1 && rate == 1)
            {
                tags.Add("rate1-multi-frame");
            }

            var stop = Math.Min(end, frames);
            for (var frame = Math.Max(start, 0); frame < stop; frame++)
            {
                covered.Add(frame);
            }
        }

        if (frames == 1 && sequences.Count > 0 && sequences[0].Rate == 10)
        {
            tags.Add("static-rate-10");
        }

        if (frames - covered.Count > 0)
        {
            tags.Add("frames-outside-sequences");
        }

        if (sequences.Count >= 9 && sequences.Count <= HumanoidTable.Count &&
            sequences.SequenceEqual(HumanoidTable.Take(sequences.Count)))
        {
            tags.Add("humanoid-table");
        }
    }

    /// <summary>
    ///     The typed-geometry tags over the record's faces as the primitive stores them (one triangle per face, each
    ///     corner the face's UV index, every UV a vertex whose point index is its owning record vertex):
    ///     <c>repeated-index-triangle</c> (a face naming a record vertex twice), <c>repeated-position-triangle</c> (three
    ///     distinct vertices, two at one frame-0 position), <c>duplicate-triangle</c> (two faces over the same vertex set)
    ///     and <c>uv-beyond-texture</c> (a UV past the texture, which reads above 1 after the reader's exact division).
    /// </summary>
    private static void GeometryTags(MeshCensusTagSet tags, ModelDocument document)
    {
        var primitive = document.Meshes.Count > 0 && document.Meshes[0].Primitives.Count > 0
            ? document.Meshes[0].Primitives[0]
            : null;
        if (primitive?.PointIndices is not { } points || points.Values.Count != primitive.Vertices.Count)
        {
            tags.MarkUndecidable("repeated-index-triangle", "repeated-position-triangle", "duplicate-triangle",
                "uv-beyond-texture");
            return;
        }

        var owners = points.Values;
        var seen = new HashSet<(int, int, int)>();
        var indices = primitive.Indices;
        for (var face = 0; face + 2 < indices.Count; face += 3)
        {
            int t0 = indices[face], t1 = indices[face + 1], t2 = indices[face + 2];
            int a = owners[t0], b = owners[t1], c = owners[t2];
            if (a == b || b == c || a == c)
            {
                tags.Add("repeated-index-triangle");
            }
            else
            {
                var p = primitive.Vertices[t0].Position;
                var q = primitive.Vertices[t1].Position;
                var r = primitive.Vertices[t2].Position;
                if (p == q || q == r || p == r)
                {
                    tags.Add("repeated-position-triangle");
                }
            }

            if (!seen.Add(Sorted(a, b, c)))
            {
                tags.Add("duplicate-triangle");
            }
        }

        if (primitive.Vertices.Any(static v => v.TexCoord.X > 1f || v.TexCoord.Y > 1f))
        {
            tags.Add("uv-beyond-texture");
        }
    }

    /// <summary>Three vertex indices in ascending order (the script's <c>tuple(sorted((a, b, c)))</c>).</summary>
    private static (int, int, int) Sorted(int a, int b, int c)
    {
        if (a > b)
        {
            (a, b) = (b, a);
        }

        if (b > c)
        {
            (b, c) = (c, b);
        }

        if (a > b)
        {
            (a, b) = (b, a);
        }

        return (a, b, c);
    }

    /// <summary>The sequence row's (start, end, rate) entries, or null when the row is missing or malformed.</summary>
    private static List<(long Start, long End, long Rate)>? Sequences(JsonObject? row)
    {
        if (row?["sequences"] is not JsonArray entries)
        {
            return null;
        }

        var list = new List<(long, long, long)>(entries.Count);
        foreach (var entry in entries)
        {
            if (MeshCensusJson.Int64(entry, "start") is not { } start || MeshCensusJson.Int64(entry, "end") is not { } end ||
                MeshCensusJson.Int64(entry, "rate") is not { } rate)
            {
                return null;
            }

            list.Add((start, end, rate));
        }

        return list;
    }

    /// <summary>The length of an array member of a row (0 when the row or the member is missing).</summary>
    private static int ArrayCount(JsonObject? row, string name)
    {
        return row?[name] is JsonArray array ? array.Count : 0;
    }
}
