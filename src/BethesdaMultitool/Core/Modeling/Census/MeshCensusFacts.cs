using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Redguard;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using BethesdaMultitool.Core.Modeling.Starfield;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The reader-agnostic facts of one item (plan section 4): the version key, the catalog variants it matches, the
///     block-type census, the coverage counts, the native and summarized row counts, and the SHA-256 and byte length the
///     reader read. The key of a NIF is the probe's spelling <c>&lt;version&gt;/uv&lt;user&gt;/bs&lt;bs&gt;/&lt;LE|BE&gt;</c>,
///     from the header row when the file was read and from the probe evidence otherwise; every other reader's key is the
///     catalog variant its rows select (its own <c>DescribeVariant</c> text), so a key is never a re-spelling.
/// </summary>
internal static class MeshCensusFacts
{
    private const string NifEvidencePrefix = "NIF ";

    /// <summary>
    ///     The NIF key from a probe evidence description (<c>NIF 20.2.0.7, user 11, BS 34, little-endian</c>, with or
    ///     without the <c>.kf</c> suffix), or null when the description is not that shape.
    /// </summary>
    /// <param name="evidence">The probe evidence description.</param>
    /// <returns>The key, or null.</returns>
    public static string? NifKeyFromEvidence(string? evidence)
    {
        if (evidence is null || !evidence.StartsWith(NifEvidencePrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var parts = evidence[NifEvidencePrefix.Length..].Split(", ");
        if (parts.Length < 4 || !parts[1].StartsWith("user ", StringComparison.Ordinal) ||
            !parts[2].StartsWith("BS ", StringComparison.Ordinal) || !IsVersion(parts[0]) ||
            !uint.TryParse(parts[1].AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var user) ||
            !uint.TryParse(parts[2].AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out var bs))
        {
            return null;
        }

        var endian = parts[3] switch
        {
            "little-endian" => "LE",
            "big-endian" => "BE",
            _ => null
        };
        if (endian is null || (parts.Length > 4 && !(parts.Length == 5 && parts[4] == ".kf animation stream")))
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{parts[0]}/uv{user}/bs{bs}/{endian}");
    }

    /// <summary>The NIF key from a <c>bmt.nif.header</c> row, or null when a member is missing.</summary>
    /// <param name="header">The header row payload.</param>
    /// <returns>The key, or null.</returns>
    public static string? NifKeyFromHeader(JsonObject? header)
    {
        var version = MeshCensusJson.String(header, "version");
        var user = MeshCensusJson.Int64(header, "userVersion");
        var bs = MeshCensusJson.Int64(header, "bsVersion");
        var order = MeshCensusJson.String(header, "byteOrder");
        if (version is null || user is null || bs is null || order is not ("little-endian" or "big-endian"))
        {
            return null;
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{version}/uv{user}/bs{bs}/{(order == "big-endian" ? "BE" : "LE")}");
    }

    /// <summary>
    ///     The key of an item no reader row describes (declined, failed): the NIF evidence key, or the reader's format
    ///     id for every other reader.
    /// </summary>
    /// <param name="formatId">The recognizing reader.</param>
    /// <param name="evidence">The probe evidence description, or null.</param>
    /// <returns>The key.</returns>
    public static string KeyWithoutRows(string formatId, string? evidence)
    {
        ArgumentNullException.ThrowIfNull(formatId);
        return string.Equals(formatId, MeshCensusVocabulary.NifFormatId, StringComparison.Ordinal)
            ? NifKeyFromEvidence(evidence) ?? "unknown"
            : formatId;
    }

    /// <summary>The key and catalog variants of a read (see the type summary).</summary>
    /// <param name="formatId">The reader.</param>
    /// <param name="document">The read's document.</param>
    /// <param name="evidence">The probe evidence description.</param>
    /// <returns>The key and the variants, in catalog order.</returns>
    public static (string Key, IReadOnlyList<string> Variants) KeyAndVariants(string formatId, ModelDocument document,
        string? evidence)
    {
        ArgumentNullException.ThrowIfNull(formatId);
        ArgumentNullException.ThrowIfNull(document);
        switch (formatId)
        {
            case MeshCensusVocabulary.NifFormatId:
            {
                var key = NifKeyFromHeader(MeshCensusJson.FirstRow(document, NifCensusFile.HeaderKind)) ??
                          KeyWithoutRows(formatId, evidence);
                IReadOnlyList<string> variants = evidence is null ? [] : [evidence];
                return (key, variants);
            }
            case MeshCensusVocabulary.StarfieldFormatId:
            {
                var header = MeshCensusJson.FirstRow(document, StarfieldCensusTags.HeaderKind);
                var variant = (MeshCensusJson.Int64(header, "version"), MeshCensusJson.Boolean(header, "meshletTail")) switch
                {
                    (0, _) => StarfieldMeshModelFormatMetadata.Version0Variant,
                    (1, _) => StarfieldMeshModelFormatMetadata.Version1Variant,
                    (_, true) => StarfieldMeshModelFormatMetadata.TailVariant,
                    _ => StarfieldMeshModelFormatMetadata.TaillessVariant
                };
                return (variant, new[] { variant });
            }
            case MeshCensusVocabulary.XnGineFormatId:
            {
                var header = MeshCensusJson.FirstRow(document, XnGineCensusTags.HeaderKind);
                var variant = XnGineModelFormatMetadata.DescribeVariant(MeshCensusJson.String(header, "tag") ?? "?",
                    (int)(MeshCensusJson.Int64(header, "planeHeaderLength") ?? 0));
                return (variant, new[] { variant });
            }
            case MeshCensusVocabulary.RedguardFormatId:
            {
                var header = MeshCensusJson.FirstRow(document, XnGineCensusTags.RedguardHeaderKind);
                var variant = Redguard3DcModelFormatMetadata.DescribeVariant(MeshCensusJson.String(header, "tag") ?? "?",
                    (int)(MeshCensusJson.Int64(header, "frameRecordDwords") ?? 0));
                return (variant, new[] { variant });
            }
            case MeshCensusVocabulary.ShadowkeyMeshFormatId:
            {
                var header = MeshCensusJson.FirstRow(document, ShadowkeyModelNativeState.MeshHeaderKind);
                var variant = (MeshCensusJson.Int64(header, "frames") ?? 1) > 1
                    ? ShadowkeyModelFormatMetadata.AnimatedVariant
                    : ShadowkeyModelFormatMetadata.StaticVariant;
                return (variant, (MeshCensusJson.Int64(header, "skins") ?? 1) > 1
                    ? new[] { variant, ShadowkeyModelFormatMetadata.MultiSkinVariant }
                    : new[] { variant });
            }
            case MeshCensusVocabulary.ShadowkeyZoneFormatId:
            {
                var variant = document.Diagnostics.Any(static d =>
                    string.Equals(d.Code, ShadowkeyModelDiagnostics.SkyTextureHeader, StringComparison.Ordinal))
                    ? ShadowkeyModelFormatMetadata.UncountedSkyVariant
                    : ShadowkeyModelFormatMetadata.CountedSkyVariant;
                return (variant, new[] { variant });
            }
            default:
                return (formatId, Array.Empty<string>());
        }
    }

    /// <summary>
    ///     The block-type census of a read: for a NIF, the coverage census's element kinds (one per header block, its
    ///     type); for every other reader, its coverage element identities with their numeric segments folded
    ///     (<c>plane:12</c> counts as <c>plane</c>, <c>frame:3:points</c> as <c>frame:points</c>), so the table is a census
    ///     of the reader's own element kinds.
    /// </summary>
    /// <param name="formatId">The reader.</param>
    /// <param name="coverage">The read's coverage.</param>
    /// <returns>The census in ordinal order.</returns>
    public static IReadOnlyDictionary<string, int> BlockTypes(string formatId, ModelSourceCoverage coverage)
    {
        ArgumentNullException.ThrowIfNull(formatId);
        ArgumentNullException.ThrowIfNull(coverage);
        var nif = string.Equals(formatId, MeshCensusVocabulary.NifFormatId, StringComparison.Ordinal);
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var element in coverage.Elements)
        {
            var name = nif ? element.Kind : FoldIdentity(element.Identity);
            counts[name] = counts.GetValueOrDefault(name) + 1;
        }

        return counts;
    }

    /// <summary>An element identity with every numeric segment (<c>12</c>, <c>100-200</c>) removed.</summary>
    /// <param name="identity">The coverage element identity.</param>
    /// <returns>The folded identity.</returns>
    public static string FoldIdentity(string identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var kept = identity.Split(':').Where(static segment => !IsOrdinal(segment)).ToList();
        return kept.Count == 0 ? identity : string.Join(":", kept);
    }

    /// <summary>The coverage counts of a read.</summary>
    /// <param name="coverage">The read's coverage.</param>
    /// <returns>The counts.</returns>
    public static MeshCensusCoverageCounts Coverage(ModelSourceCoverage coverage)
    {
        ArgumentNullException.ThrowIfNull(coverage);
        return new MeshCensusCoverageCounts(coverage.TotalCount, coverage.TypedCount, coverage.NativeOnlyCount,
            coverage.DroppedCount);
    }

    /// <summary>
    ///     The native rows carrying a summarization marker (plan section 4.2): a NIF block row cut by the document budget
    ///     (<c>summarized</c>), whose fields were summarized (<c>fields.summarized</c>) or whose decode stopped short; any
    ///     other row with a <c>summarized</c> member that is true or a note.
    /// </summary>
    /// <param name="document">The read's document.</param>
    /// <returns>The count.</returns>
    public static int SummarizedRows(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var count = 0;
        foreach (var row in document.NativeStates)
        {
            if (JsonNode.Parse(row.PayloadJson) is not JsonObject payload)
            {
                continue;
            }

            if (string.Equals(row.Kind, NifCensusFile.BlockKind, StringComparison.Ordinal))
            {
                if (NifCensusBlock.FromRow(payload) is { IsOpaque: true })
                {
                    count++;
                }

                continue;
            }

            if (payload.TryGetPropertyValue("summarized", out var marker) &&
                !(MeshCensusJson.TryGetBoolean(marker, out var flag) && !flag))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>
    ///     The digest the reader computed over the bytes it read: the document's source provenance, else a header row's
    ///     <c>sha256</c>; null when neither carries one.
    /// </summary>
    /// <param name="document">The read's document.</param>
    /// <returns>The lowercase SHA-256, or null.</returns>
    public static string? ReadSha256(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.SourceProvenance?.Sha256 is { Length: 64 } provenance)
        {
            return provenance.ToLowerInvariant();
        }

        foreach (var kind in new[]
                 {
                     NifCensusFile.HeaderKind, StarfieldCensusTags.HeaderKind, XnGineCensusTags.HeaderKind,
                     XnGineCensusTags.RedguardHeaderKind, ShadowkeyModelNativeState.MeshHeaderKind
                 })
        {
            if (MeshCensusJson.String(MeshCensusJson.FirstRow(document, kind), "sha256") is { Length: 64 } digest)
            {
                return digest.ToLowerInvariant();
            }
        }

        return null;
    }

    /// <summary>A dotted four-part version (<c>20.2.0.7</c>).</summary>
    private static bool IsVersion(string text)
    {
        var parts = text.Split('.');
        return parts.Length == 4 && parts.All(static part =>
            part.Length > 0 && byte.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out _));
    }

    /// <summary>A numeric identity segment: digits, or two digit runs joined by a hyphen.</summary>
    private static bool IsOrdinal(string segment)
    {
        if (segment.Length == 0)
        {
            return false;
        }

        var hyphen = segment.IndexOf('-');
        return hyphen < 0
            ? segment.All(char.IsAsciiDigit)
            : hyphen > 0 && hyphen < segment.Length - 1 && segment[..hyphen].All(char.IsAsciiDigit) &&
              segment[(hyphen + 1)..].All(char.IsAsciiDigit);
    }
}
