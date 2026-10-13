using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The placed objects' native rows (BoS level plan, slices S9 and S9b), added after the S4/S5 rows only when the level
///     has a placement of a drawn-class record: <see cref="ObjectsKind" />, every such placement with its record's fields, its
///     outcome and its helper node, paged; <see cref="DocumentsKind" />, every distinct (mesh, texture) pair with where its
///     sections were found, what was drawn of it, its composed image and its texture's alpha decision (OBJ-ALPHA: the
///     mesh's class and blending, the uploaded texels by band, the mode, the placements without a depth write). Node and
///     image indices are the composed document's. No raw bytes: the mesh and texture sections stay addressable through the
///     <c>.CLP</c> archive and the S8 mesh readers (<c>mesh info --entry '#XXXXXXXX'</c>), whose rows keep their skin weights, variants and tables.
/// </summary>
internal static class BosLevelSceneObjectNativeState
{
    /// <summary>The object rows: every placement of a class 0, 1, 2, 3 or 13 record, paged.</summary>
    public const string ObjectsKind = "bmt.bos.level.objects";

    /// <summary>The object document row: every distinct (mesh tag, texture tag) pair.</summary>
    public const string DocumentsKind = "bmt.bos.level.object-documents";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>Placements per object row.</summary>
    public const int Page = 512;

    private static readonly string[] ObjectColumns =
    [
        "placement", "name", "class", "record", "recordIndex", "outcome", "node", "document", "angle", "phiDegrees",
        "position", "storedScale", "scale", "jitter", "flags", "meshTag", "textureTag", "itemType", "anomaly", "reason"
    ];

    private static readonly string[] DocumentColumns =
    [
        "document", "name", "outcome", "meshTag", "meshClump", "meshOffset", "meshSize", "meshHomes", "submeshes",
        "hiddenMask", "drawnMask", "triangles", "vertices", "agreed", "flipped", "zeroArea", "zeroNormalSum",
        "perpendicular", "zeroNormals", "shortNormals", "repairedNormals", "fallbackNormals", "textureTag",
        "textureClump", "textureOffset", "textureSize", "width", "height", "image", "palette", "placements",
        "untexturedReason", "problem", "alphaClass", "alpha1", "alpha2Fix", "meshFlags", "alphaClassSource",
        "blendedTags", "unblendedTags", "unblended", "additiveTexture", "alphaTexels", "alphaLow", "alphaGraded",
        "alphaHoles", "alphaMode", "alphaRule", "alphaMeaning", "noDepthWritePlacements"
    ];

    /// <summary>The rows, or none when the level has no placement of a drawn-class record.</summary>
    /// <param name="objects">The placed objects.</param>
    /// <param name="composed">The composition (its maps give the composed indices).</param>
    /// <returns>The rows.</returns>
    public static List<SceneNativeState> All(BosLevelSceneObjectsResult objects, ModelCompositionResult composed)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(composed);
        var rows = new List<SceneNativeState>();
        if (objects.IsEmpty)
        {
            return rows;
        }

        var maps = composed.Placements.ToDictionary(static map => map.Placement.Identity, StringComparer.Ordinal);
        var outcomes = objects.Outcomes;
        for (var first = 0; first < outcomes.Count; first += Page)
        {
            var entries = new JsonArray();
            var last = Math.Min(outcomes.Count, first + Page);
            for (var i = first; i < last; i++)
            {
                entries.Add((JsonNode)ObjectRow(outcomes[i], maps));
            }

            rows.Add(Row(ObjectsKind, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = outcomes.Count,
                ["columns"] = Columns(ObjectColumns),
                ["rule"] = BosLevelSceneFormat.ObjectMatrixRule,
                ["markerClasses"] = MarkerClasses(objects),
                ["objects"] = entries
            }));
        }

        var documents = new JsonArray();
        foreach (var document in objects.Documents)
        {
            documents.Add((JsonNode)DocumentRow(document, objects, maps));
        }

        rows.Add(Row(DocumentsKind, new JsonObject
        {
            ["residentClumps"] = new JsonArray(objects.ResidentClumps.Select(static path => (JsonNode?)path).ToArray()),
            ["levelVertices"] = objects.Vertices,
            ["levelTexels"] = objects.Texels,
            ["texturesDecoded"] = objects.TexturesDecoded,
            ["note"] = string.Create(CultureInfo.InvariantCulture,
                $"levelVertices and levelTexels are the world's and the drawn object documents' together, charged to " +
                $"the level's budgets ({BosLevelSceneFormat.MaximumVertices} vertices, " +
                $"{BosLevelSceneFormat.MaximumTexels} texels)"),
            ["columns"] = Columns(DocumentColumns),
            ["alphaRules"] = new JsonArray(BosLevelSceneFormat.ObjectAlphaRuleId,
                BosLevelSceneFormat.ObjectXboxAlphaRuleId, BosLevelSceneFormat.ObjectAlphaStateRuleId),
            ["alphaBasis"] = BosLevelSceneFormat.ObjectAlphaBasis,
            ["alphaState"] = BosLevelSceneFormat.ObjectAlphaStateRule,
            ["documents"] = documents
        }));
        return rows;
    }

    /// <summary>The composed helper node of a placed object (named after its identity), or null.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <param name="maps">The composition maps by placement identity.</param>
    /// <returns>The node index, or null when the placement is not composed.</returns>
    public static int? HelperNode(BosLevelSceneObjectOutcome outcome,
        IReadOnlyDictionary<string, ModelCompositionMap> maps)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        ArgumentNullException.ThrowIfNull(maps);
        return outcome.IsPlaced && maps.TryGetValue(outcome.Identity, out var map)
            ? map.NodeOffset + map.Placement.Model.Nodes.Count
            : null;
    }

    private static JsonArray ObjectRow(BosLevelSceneObjectOutcome outcome,
        IReadOnlyDictionary<string, ModelCompositionMap> maps)
    {
        var placement = outcome.Placement;
        var record = outcome.Record;
        var phi = BosLevelSceneObjectMatrix.Phi(placement.Angle) * 180.0 / Math.PI;
        return new JsonArray(
            placement.Index,
            placement.Name,
            placement.Record?.Type,
            placement.Record is { } stored ? Hex(stored.Hash) : null,
            placement.Record?.Index,
            outcome.Kind.ToString(),
            HelperNode(outcome, maps),
            outcome.Document?.Index,
            (int)placement.Angle,
            Math.Round(phi, 6),
            new JsonArray(placement.X, placement.Y, placement.Z),
            record?.StoredScale,
            record?.Scale,
            record?.Jitter,
            record is null ? null : Hex(record.Flags),
            record is null ? null : Hex(record.MeshTag),
            record is null ? null : Hex(record.TextureTag),
            record?.ItemType,
            outcome.Anomaly?.Pattern,
            outcome.Reason);
    }

    private static JsonArray DocumentRow(BosLevelSceneObjectDocument document, BosLevelSceneObjectsResult objects,
        Dictionary<string, ModelCompositionMap> maps)
    {
        var first = objects.Outcomes.FirstOrDefault(outcome =>
            outcome.IsPlaced && ReferenceEquals(outcome.Document, document));
        ModelCompositionMap? map = null;
        if (first is not null)
        {
            maps.TryGetValue(first.Identity, out map);
        }

        var counts = document.Counts;
        var texture = document.Texture;
        var alpha = texture?.Alpha;
        var context = alpha?.Context;
        BosObjectAlphaCounts? counted = alpha is { Counted: true } ? alpha.Counts : null;
        return new JsonArray(
            document.Index,
            BosLevelSceneObjects.DocumentName(document.MeshTag, document.TextureTag),
            document.Kind.ToString(),
            Hex(document.MeshTag),
            document.MeshHome?.ClumpPath,
            document.MeshHome?.Section.Offset,
            document.MeshHome?.Section.Size,
            document.MeshHome?.Homes,
            document.Submeshes,
            Hex(document.HiddenMask),
            Hex(document.DrawnMask),
            document.Triangles,
            document.Vertices,
            counts.Agreed,
            counts.Flipped,
            counts.ZeroArea,
            counts.ZeroNormalSum,
            counts.Perpendicular,
            counts.ZeroNormals,
            counts.ShortNormals,
            counts.RepairedNormals,
            counts.FallbackNormals,
            document.TextureTag == 0 ? null : Hex(document.TextureTag),
            document.TextureHome?.ClumpPath,
            document.TextureHome?.Section.Offset,
            document.TextureHome?.Section.Size,
            texture?.Width,
            texture?.Height,
            texture?.IsBound == true && map is not null ? map.ImageOffset : (int?)null,
            texture?.Palette is not null && map is not null ? map.PaletteOffset : (int?)null,
            document.Placements,
            texture?.UntexturedReason,
            document.Problem,
            context?.Class.ToString(),
            context?.Alpha1 is { } alpha1 ? Hex(alpha1) : null,
            context?.Alpha2Fix,
            context?.MeshFlags,
            context?.ClassSource,
            context?.BlendedTags,
            context?.UnblendedTags,
            context?.Unblended,
            alpha?.AdditiveTexture,
            counted?.Texels,
            counted?.Low,
            counted?.Graded,
            counted?.Holes,
            alpha?.Mode.ToString(),
            alpha is null ? null : BosLevelSceneFormat.ObjectAlphaRuleId,
            context is null ? null : BosLevelSceneFormat.ObjectAlphaMeaning(context.Class),
            document.NoDepthWritePlacements);
    }

    private static JsonObject MarkerClasses(BosLevelSceneObjectsResult objects)
    {
        var classes = new JsonObject();
        foreach (var (type, count) in objects.MarkerClasses)
        {
            classes[type.ToString(CultureInfo.InvariantCulture)] = count;
        }

        return classes;
    }

    private static SceneNativeState Row(string kind, JsonObject payload)
    {
        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), kind, PayloadVersion,
            payload.ToJsonString());
    }

    private static JsonArray Columns(string[] names)
    {
        return new JsonArray(names.Select(static name => (JsonNode?)name).ToArray());
    }

    private static string Hex(uint value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}");
    }

    private static string Hex(ulong value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X16}");
    }
}
