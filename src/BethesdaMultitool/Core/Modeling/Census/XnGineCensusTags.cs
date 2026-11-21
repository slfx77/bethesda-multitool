using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The XnGine <c>.3D</c> and Redguard <c>.3DC</c> tagger (plan section 5.3): the cut-1c cover vocabulary's
///     <c>tag=&lt;v2.5|v2.6|v2.7&gt;</c>, <c>game=&lt;Daggerfall|Battlespire|Redguard|Unknown&gt;</c> and
///     <c>container=&lt;arch3d-bsa|xngine-bsa|rob|loose&gt;</c>, and the census facts <c>planeheader=8|10</c>,
///     <c>omitted-planes=N</c>, <c>unreferenced-points=N</c>, <c>unfold=applied|undetermined|none</c>,
///     <c>repeated-point-faces</c> and <c>folded-triangles</c> (<c>.3D</c>), <c>frames=N</c>, <c>frame-records=3|4</c> and
///     <c>unaccounted</c> (<c>.3DC</c>), from the readers' header, container, UV-rule and point rows and diagnostics.
/// </summary>
internal static class XnGineCensusTags
{
    /// <summary>The <c>.3D</c> header row kind.</summary>
    public const string HeaderKind = XnGineModelNativeState.HeaderKind;

    /// <summary>The container row kind (an archive entry's facts; absent for a loose file).</summary>
    public const string ContainerKind = XnGineModelNativeState.ContainerKind;

    /// <summary>The <c>.3D</c> UV and triangulation rule row kind.</summary>
    public const string UvRuleKind = XnGineModelNativeState.UvRuleKind;

    /// <summary>The <c>.3D</c> unreferenced-point row kind.</summary>
    public const string UnreferencedPointsKind = XnGineModelNativeState.UnreferencedPointsKind;

    /// <summary>The <c>.3DC</c> header row kind.</summary>
    public const string RedguardHeaderKind = Redguard3DcModelNativeState.HeaderKind;

    /// <summary>
    ///     The <c>.3DC</c> row kind behind the cover vocabulary's <c>unaccounted</c> tag: the cell-index row (the region the
    ///     tiling leaves is the face query's cell index, RG-3DC C5; the tag keeps the manifest's spelling).
    /// </summary>
    public const string RedguardUnaccountedKind = Redguard3DcModelNativeState.CellIndexKind;

    /// <summary>The <c>.3DC</c> unreferenced-point row kind.</summary>
    public const string RedguardUnreferencedPointsKind = Redguard3DcModelNativeState.UnreferencedPointsKind;

    /// <summary>The cut-1c manifest's spelling of a loose file's container.</summary>
    public const string LooseContainer = "loose";

    /// <summary>Tags one <c>.3D</c> read.</summary>
    /// <param name="document">The read's document.</param>
    /// <returns>The tags and undecidable families.</returns>
    public static MeshCensusTagSet TagStatic(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var tags = new MeshCensusTagSet();
        var header = MeshCensusJson.FirstRow(document, HeaderKind);
        Header(tags, header);
        if (MeshCensusJson.Int64(header, "planeHeaderLength") is { } planeHeader)
        {
            tags.Add("planeheader=" + planeHeader.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            tags.MarkUndecidable("planeheader");
        }

        Container(tags, document);
        var rule = MeshCensusJson.FirstRow(document, UvRuleKind);
        Count(tags, "omitted-planes", MeshCensusJson.Int64(rule, "omittedPlanes"));
        Count(tags, "unreferenced-points",
            MeshCensusJson.Int64(MeshCensusJson.FirstRow(document, UnreferencedPointsKind), "count") ?? 0);
        var codes = document.Diagnostics.Select(static d => d.Code).ToHashSet(StringComparer.Ordinal);
        tags.Add("unfold=" + (codes.Contains(XnGineModelDiagnostics.UnfoldApplied) ? "applied"
            : codes.Contains(XnGineModelDiagnostics.UnfoldUndetermined) ? "undetermined"
            : "none"));
        if (codes.Contains(XnGineModelDiagnostics.RepeatedPointFaces))
        {
            tags.Add("repeated-point-faces");
        }

        if (codes.Contains(XnGineModelDiagnostics.FoldedTriangles))
        {
            tags.Add("folded-triangles");
        }

        return tags;
    }

    /// <summary>Tags one <c>.3DC</c> read.</summary>
    /// <param name="document">The read's document.</param>
    /// <returns>The tags and undecidable families.</returns>
    public static MeshCensusTagSet TagAnimated(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var tags = new MeshCensusTagSet();
        var header = MeshCensusJson.FirstRow(document, RedguardHeaderKind);
        Header(tags, header);
        Container(tags, document);
        if (MeshCensusJson.Int64(header, "frameCount") is { } frames)
        {
            tags.Add("frames=" + frames.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            tags.MarkUndecidable("frames");
        }

        if (MeshCensusJson.Int64(header, "frameRecordDwords") is { } dwords)
        {
            tags.Add("frame-records=" + dwords.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            tags.MarkUndecidable("frame-records");
        }

        Count(tags, "unreferenced-points",
            MeshCensusJson.Int64(MeshCensusJson.FirstRow(document, RedguardUnreferencedPointsKind), "count") ?? 0);
        if (MeshCensusJson.FirstRow(document, RedguardUnaccountedKind) is not null)
        {
            tags.Add("unaccounted");
        }

        return tags;
    }

    /// <summary>
    ///     The cut-1c manifest's container spelling for a container row's kind: a numbered XnGine BSA is
    ///     <c>arch3d-bsa</c>, a named one <c>xngine-bsa</c>, a Redguard ROB <c>rob</c>, the 1995 Daggerfall demos'
    ///     Arena-form ARCH3D.BSA <c>arch3d-arena</c> (DF95-RDB-MODELS); no row is <c>loose</c>.
    /// </summary>
    /// <param name="kind">The container row's <c>kind</c>, or null when the document has no container row.</param>
    /// <returns>The container spelling, or null for an unknown kind.</returns>
    public static string? ContainerName(string? kind)
    {
        return kind switch
        {
            null => LooseContainer,
            nameof(ClassicContainerKind.NumberedXnGineBsa) => "arch3d-bsa",
            nameof(ClassicContainerKind.NamedXnGineBsa) => "xngine-bsa",
            nameof(ClassicContainerKind.RedguardRob) => "rob",
            nameof(ClassicContainerKind.ArenaFormArch3D) => "arch3d-arena",
            _ => null
        };
    }

    /// <summary><c>tag=</c> and <c>game=</c> from a header row.</summary>
    private static void Header(MeshCensusTagSet tags, JsonObject? header)
    {
        if (MeshCensusJson.String(header, "tag") is { } tag)
        {
            tags.Add("tag=" + tag);
        }
        else
        {
            tags.MarkUndecidable("tag");
        }

        if (MeshCensusJson.String(header, "game") is { } game)
        {
            tags.Add("game=" + game);
        }
        else
        {
            tags.MarkUndecidable("game");
        }
    }

    /// <summary><c>container=</c> from the container row (none: a loose file).</summary>
    private static void Container(MeshCensusTagSet tags, ModelDocument document)
    {
        var row = MeshCensusJson.FirstRow(document, ContainerKind);
        if (ContainerName(row is null ? null : MeshCensusJson.String(row, "kind") ?? "?") is { } name)
        {
            tags.Add("container=" + name);
        }
        else
        {
            tags.MarkUndecidable("container");
        }
    }

    /// <summary><c>name=N</c> for a positive count; nothing for zero; undecidable when the count is unknown.</summary>
    private static void Count(MeshCensusTagSet tags, string name, long? count)
    {
        if (count is not { } value)
        {
            tags.MarkUndecidable(name);
        }
        else if (value > 0)
        {
            tags.Add(name + "=" + value.ToString(CultureInfo.InvariantCulture));
        }
    }
}
