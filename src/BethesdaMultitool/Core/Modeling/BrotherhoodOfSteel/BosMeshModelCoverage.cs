using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     The source censuses of the two object mesh readers (BoS level plan, slice S8), taken from each section's own
///     structure. Typed: what the document draws (the header that lays it out, every submesh span or segment, the index and
///     vertex buffers). NativeOnly, with the row that keeps it: what it does not interpret (skin weights and lanes, shell
///     normals and halo vectors, the variant table, the bone tables, the bytes between the header tables and the
///     geometry). Nothing is Dropped.
/// </summary>
internal static class BosMeshModelCoverage
{
    /// <summary>The kind of every PS2 census element.</summary>
    public const string Ps2ElementKind = "bos.mesh.ps2.region";

    /// <summary>The kind of every Xbox census element.</summary>
    public const string XboxElementKind = "bos.mesh.xbox.region";

    /// <summary>The PS2 census evidence.</summary>
    public const string Ps2Evidence =
        "The section's own layout (spec 15.2): the header, the bytes between the offset table and the first span " +
        "when there are any, the variant table when flag 0x02 is set, and per submesh its span, its skin weights and, " +
        "with flag 0x20, its shell normals.";

    /// <summary>The Xbox census evidence.</summary>
    public const string XboxEvidence =
        "The section's own layout (spec 15.3): the header with its segment table, the two bone tables, the bytes " +
        "between the segment table and the index buffer when there are any, the index buffer, the vertex positions, " +
        "normals and UVs, and the vertex skinning lanes (with the halo vector at stride 38).";

    /// <summary>The PS2 census.</summary>
    public static ModelSourceCoverage Ps2(AssetReference reference, BosPs2Mesh mesh, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var rows = new List<(string Identity, string? Reason)> { ("header", null) };
        if (mesh.SubmeshOffsets[0] > mesh.TableEnd)
        {
            rows.Add(("header-tables",
                "the bytes between the offset table and the first span (the variant and hardpoint tables among them) " +
                "are not decoded; kept in " + BosMeshModelNativeState.Ps2HeaderKind + " (headerTables)"));
        }

        if (mesh.HasVariants)
        {
            rows.Add(("variants",
                "the variants are not applied (the default visibility is drawn); kept in " +
                BosMeshModelNativeState.Ps2HeaderKind + " (variants)"));
        }

        foreach (var submesh in mesh.Submeshes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var k = submesh.Index.ToString(CultureInfo.InvariantCulture);
            rows.Add(("submesh:" + k, null));
            if (submesh.Batches.Count == 0)
            {
                continue;
            }

            rows.Add(("skin:" + k,
                "the skin weights are not bound (no skeleton is in the section); kept in " +
                BosMeshModelNativeState.Ps2SubmeshKind + " (batches[].weights, weightWalk)"));
            if (mesh.HasShellNormals)
            {
                rows.Add(("shell-normals:" + k,
                    "the shell pass is not drawn; the shell normals are kept in " + BosMeshModelNativeState.Ps2SubmeshKind +
                    " (batches[].shellNormals)"));
            }
        }

        return Coverage(reference, Ps2Evidence, Ps2ElementKind, rows, cancellationToken);
    }

    /// <summary>The Xbox census.</summary>
    public static ModelSourceCoverage Xbox(AssetReference reference, BosXboxMesh mesh,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var rows = new List<(string Identity, string? Reason)>
        {
            ("header", null),
            ("bone-tables",
                "the bone tables are not bound (no skeleton is in the section); kept in " +
                BosMeshModelNativeState.XboxHeaderKind + " (boneTable, secondBoneTable)")
        };
        if (mesh.IndexBufferOffset > mesh.SegmentTableEnd)
        {
            rows.Add(("before-index-buffer",
                "the bytes between the segment table and the index buffer (the shadow volume when there is one) are not " +
                "decoded; kept in " + BosMeshModelNativeState.XboxHeaderKind + " (beforeIndexBuffer)"));
        }

        rows.Add(("index-buffer", null));
        rows.Add(("vertex-attributes", null));
        if (mesh.IsSkinned)
        {
            rows.Add(("vertex-lanes",
                "the skinning lanes (and at stride 38 the halo vector) are not bound; kept in " +
                BosMeshModelNativeState.XboxVerticesKind + " (lanes)"));
        }

        return Coverage(reference, XboxEvidence, XboxElementKind, rows, cancellationToken);
    }

    private static ModelSourceCoverage Coverage(AssetReference reference, string evidence, string kind,
        List<(string Identity, string? Reason)> rows, CancellationToken cancellationToken)
    {
        var elements = new List<ModelSourceElement>(rows.Count);
        var classifications = new List<ModelSourceClassification>(rows.Count);
        foreach (var (identity, reason) in rows)
        {
            elements.Add(new ModelSourceElement(identity, kind));
            classifications.Add(reason is null
                ? new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed)
                : new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly, reason));
        }

        return new ModelSourceCoverage(reference, evidence, elements, classifications, cancellationToken);
    }
}
