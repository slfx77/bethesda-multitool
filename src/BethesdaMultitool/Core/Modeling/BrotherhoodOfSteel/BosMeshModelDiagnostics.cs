using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     The document diagnostics of the two object mesh readers (BoS level plan, slice S8: every Assumed rule and every
///     approximation is a diagnostic), each code at most once per document. Every message is raw text.
/// </summary>
internal static class BosMeshModelDiagnostics
{
    /// <summary>
    ///     The unit is an Assumed inch and the handedness is not established; positions are stored / 16 (spec 15.4, 16).
    /// </summary>
    public const string Frame = "bmt.bos.mesh.frame";

    /// <summary>No texture is bound; UVs are texel units (PS2) or pow2 fractions (Xbox).</summary>
    public const string Untextured = "bmt.bos.mesh.untextured";

    /// <summary>The orientation counts (<see cref="BosMeshModelFormat.OrientationRuleId" />).</summary>
    public const string Orientation = "bmt.bos.mesh.orientation";

    /// <summary>Repaired stored normals (<see cref="BosMeshModelFormat.NormalRepairRuleId" />, Assumed).</summary>
    public const string Normals = "bmt.bos.mesh.normals";

    /// <summary>Skin weights are not bound (no skeleton in the section).</summary>
    public const string Skin = "bmt.bos.mesh.skin";

    /// <summary>Submeshes hidden by default are in the default-off layer set.</summary>
    public const string HiddenSubmeshes = "bmt.bos.mesh.hidden-submeshes";

    /// <summary>The PS2 variant table is not applied.</summary>
    public const string Variants = "bmt.bos.mesh.variants";

    /// <summary>The shell or halo pass, the PS2 environment pass and the alpha state are not applied.</summary>
    public const string Passes = "bmt.bos.mesh.passes";

    /// <summary>A PS2 batch's weight walk is not exact (0 on retail).</summary>
    public const string WeightWalk = "bmt.bos.mesh.weight-walk";

    /// <summary>A PS2 batch leaves a slot undefined or copies from one (0 on retail).</summary>
    public const string Strip = "bmt.bos.mesh.strip";

    /// <summary>Submeshes that keep no triangle have a node and no mesh.</summary>
    public const string EmptySubmeshes = "bmt.bos.mesh.empty-submeshes";

    /// <summary>The Xbox second batch is drawn in bind pose (its bone rebinding is not applied).</summary>
    public const string SecondBatch = "bmt.bos.mesh.second-batch";

    /// <summary>Non-degenerate Xbox triangles across a segment seam of a merged draw (0 on retail).</summary>
    public const string Seams = "bmt.bos.mesh.seams";

    /// <summary>Indices between T(N) and T(N+1), which no batch draws (0 on retail).</summary>
    public const string UndrawnIndices = "bmt.bos.mesh.undrawn-indices";

    /// <summary>The PS2 diagnostics.</summary>
    public static List<SceneDiagnostic> Ps2(BosPs2Mesh mesh, IReadOnlyList<BosMeshPart> parts)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(parts);
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = Common(parts, "PS2 UVs are texel units (U / 16, V / 16) of an unknown texture size");
        var batches = mesh.Submeshes.SelectMany(static submesh => submesh.Batches).ToList();
        var weighted = batches.Count(static batch => batch.Batch.Weights.Count > 0);
        if (weighted > 0)
        {
            diagnostics.Add(Create(Skin, string.Create(culture,
                $"{weighted} of {batches.Count} batch(es) carry skin weights; drawn in bind pose, the weights not bound " +
                $"(no skeleton is in the section): {BosMeshModelFormat.SkinRule}")));
        }

        var inexact = batches.Where(static batch => !batch.Skin.IsExact).ToList();
        if (inexact.Count > 0)
        {
            diagnostics.Add(Create(WeightWalk, string.Create(culture,
                $"{inexact.Count} batch(es) whose weight walk is not exact (every retail batch is); the first: " +
                $"{inexact[0].Skin.Problem}")));
        }

        var unfilled = batches.Count(static batch => !batch.Strip.FillsEverySlot);
        if (unfilled > 0)
        {
            diagnostics.Add(Create(Strip, string.Create(culture,
                $"{unfilled} batch(es) leave a slot undefined, copy from one or name a slot past NLOOP (every retail " +
                $"batch fills every slot); their triangles touching undefined slots are not drawn")));
        }

        if (mesh.HasVariants)
        {
            var live = mesh.Variants.Count(static variant => variant.Show != 0 || variant.Hide != 0);
            diagnostics.Add(Create(Variants, string.Create(culture,
                $"a variant table of {BosPs2Mesh.VariantCount} entries ({live} non-zero) is kept in " +
                $"{BosMeshModelNativeState.Ps2HeaderKind} and not applied; the default visibility is drawn")));
        }

        var passes = new List<string>();
        if (mesh.HasShellNormals)
        {
            passes.Add("the shell-normal set of every batch (flag 0x20) feeds a pass that is not drawn");
        }

        if (mesh.HasSecondPass)
        {
            passes.Add("the program-68 environment pass (flag 0x10) is not drawn");
        }

        passes.Add(string.Create(culture,
            $"ALPHA_1 0x{mesh.Alpha1:X} and ALPHA_2 FIX {mesh.Alpha2Fix} are not applied (spec 17.2, V-ALPHA); the material is opaque"));
        diagnostics.Add(Create(Passes, string.Join("; ", passes)));
        return diagnostics;
    }

    /// <summary>The Xbox diagnostics.</summary>
    public static List<SceneDiagnostic> Xbox(BosXboxMesh mesh, IReadOnlyList<BosMeshPart> parts)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(parts);
        var culture = CultureInfo.InvariantCulture;
        var diagnostics = Common(parts,
            "Xbox UVs are the stored NORMSHORT2 over 32767, a fraction of the power-of-two texture the engine creates");
        if (mesh.IsSkinned)
        {
            diagnostics.Add(Create(Skin, string.Create(culture,
                $"{mesh.Vertices.Count} vertices carry FLOAT4 skinning lanes over a {mesh.BonePalette.Count}-bone palette; " +
                $"drawn in bind pose, the weights not bound (no skeleton is in the section): {BosMeshModelFormat.SkinRule}")));
        }

        if (mesh.IsSecondBatchDrawn)
        {
            diagnostics.Add(Create(SecondBatch, string.Create(culture,
                $"batch 2 ({mesh.SecondBatchIndexCount} indices) is drawn by the engine after rebinding the bones whose " +
                $"second-table entry differs from the first; in bind pose the rebinding moves nothing, so its triangles join " +
                $"their segments' submeshes")));
        }

        var seams = parts.Sum(static part => part.Counts.SeamTriangles);
        if (seams > 0)
        {
            diagnostics.Add(Create(Seams, string.Create(culture,
                $"{seams} kept triangle(s) span a seam between two adjacent visible segments of one draw (none on " +
                $"retail); each belongs to the segment holding its last index")));
        }

        if (mesh.GapIndexCount > 0)
        {
            diagnostics.Add(Create(UndrawnIndices, string.Create(culture,
                $"{mesh.GapIndexCount} indices between T(N) and T(N+1) are drawn by neither batch (spec 15.3; none on retail)")));
        }

        diagnostics.Add(Create(Passes, mesh.HasSmoothNormal
            ? "the 38-byte halo vector (the PS2 shell normals) feeds a pass that is not drawn; the render flags' other " +
              "bits are not applied (spec 17.2, V-ALPHA); the material is opaque"
            : "the render flags' state bits are not applied (spec 17.2, V-ALPHA); the material is opaque"));
        return diagnostics;
    }

    /// <summary>A raw-text diagnostic.</summary>
    public static SceneDiagnostic Create(string code, string message)
    {
        return new SceneDiagnostic(code, DocumentText.Raw(message));
    }

    /// <summary>The diagnostics both readers raise: frame, texture, orientation, normals, visibility, empty submeshes.</summary>
    private static List<SceneDiagnostic> Common(IReadOnlyList<BosMeshPart> parts, string uvNote)
    {
        var culture = CultureInfo.InvariantCulture;
        var total = BosMeshModelDocument.Total(parts);
        var diagnostics = new List<SceneDiagnostic>
        {
            new SceneDiagnostic(Frame,
                DocumentText.Raw("positions are the stored integers / 16, the BoS world unit (spec 15.4), one inch, Assumed (the " +
                          "drawn sizes fit people only at the inch, the gravity constant 1 g at the half inch; the " +
                          "format's unit evidence states both); the handedness is not established here: +Z up, " +
                          "handedness Unknown"), SceneDiagnosticSeverity.Information),
            Create(Untextured, "no texture is bound: " + BosMeshModelFormat.UntexturedRule + "; " + uvNote),
            new SceneDiagnostic(Orientation, DocumentText.Raw(string.Create(culture,
                $"{total.Agreed} triangle(s) kept their strip order, {total.Flipped} were flipped to agree with their " +
                $"vertex normals, {total.ZeroArea} have zero area, {total.ZeroNormalSum} a zero normal sum and " +
                $"{total.Perpendicular} are perpendicular ({BosMeshModelFormat.OrientationRuleId}); every material is " +
                $"double-sided")), SceneDiagnosticSeverity.Information)
        };
        if (total.RepairedNormals + total.FallbackNormals > 0)
        {
            diagnostics.Add(Create(Normals, string.Create(culture,
                $"{total.ZeroNormals} zero and {total.ShortNormals} short stored normal(s): {total.RepairedNormals} " +
                $"recomputed from their incident triangles, {total.FallbackNormals} set to +Z; Assumed rule " +
                $"{BosMeshModelFormat.NormalRepairRuleId}")));
        }

        var hidden = parts.Where(static part => !part.VisibleByDefault).Select(static part => part.Index).ToList();
        if (hidden.Count > 0)
        {
            diagnostics.Add(new SceneDiagnostic(HiddenSubmeshes, DocumentText.Raw(string.Create(culture,
                $"submesh(es) {string.Join(", ", hidden)} are hidden by default (the u64 at +0x08) and are members of " +
                $"the default-off layer set {BosMeshModelDocument.HiddenLayerId}")),
                SceneDiagnosticSeverity.Information));
        }

        var empty = parts.Where(static part => part.Triangles == 0).Select(static part => part.Index).ToList();
        if (empty.Count > 0)
        {
            diagnostics.Add(Create(EmptySubmeshes, string.Create(culture,
                $"submesh(es) {string.Join(", ", empty)} keep no triangle and have a node without a mesh")));
        }

        return diagnostics;
    }
}
