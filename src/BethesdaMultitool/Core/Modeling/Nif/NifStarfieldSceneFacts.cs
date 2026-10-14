using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The document diagnostic for the Starfield scene content the model reader places but does not draw (cut-2 package
///     K10): a BSWeakReferenceNode is placed as a node (an NiNode subclass,
///     <see cref="NifModelCoverage.OtherNodeReason" />), but its references name other meshes by resource ID (a
///     BSResourceID of directory, file and extension hashes) with per-instance transforms and material overrides, and
///     its water references a water form; neither the hashes nor the instancing have a carrier, so the instanced copies
///     are not drawn and every reference stays in the block's native row. Retail, at the three admitted keys: 18,707
///     placed nodes, one in each of 18,707 files and the root of 12,432 (every BS 172 file among them), holding 552,112
///     references, 3,761,006 transforms, 294,952 material overrides and 2,689 water references (the census records,
///     <c>TestOutput/cut2-k10-starfield-nif-reader-20261013/receipts/k10-census-records.jsonl.gz</c>; the 447 BS 174
///     files hold one more node each).
/// </summary>
internal static class NifStarfieldSceneFacts
{
    /// <summary>The weak-reference node type.</summary>
    public const string WeakReferenceNodeType = "BSWeakReferenceNode";

    /// <summary>Diagnostic code for placed weak references that are not drawn.</summary>
    public const string WeakReferenceDiagnostic = "bmt.nif.starfield-weak-references";

    /// <summary>One diagnostic summarizing the placed BSWeakReferenceNode blocks of a Starfield file; none without
    /// them.</summary> <param name="state">The read state.</param> <param name="graph">The walked hierarchy.</param>
    public static IReadOnlyList<SceneDiagnostic> Diagnostics(NifModelReadState state, NifModelNodeGraph graph)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(graph);
        if (!NifStarfieldShaderMaterial.IsStarfield(state))
        {
            return [];
        }

        var nodes = 0;
        long references = 0;
        long transforms = 0;
        long materials = 0;
        long water = 0;
        for (var block = 0; block < state.Blocks.Count; block++)
        {
            var decoded = state.Blocks[block];
            if (graph.OccurrencesByBlock[block].Count == 0 ||
                !string.Equals(decoded.Type, WeakReferenceNodeType, StringComparison.Ordinal))
            {
                continue;
            }

            nodes++;
            water += Count(decoded.Root, "Num Water Refs");
            if (!decoded.Root.TryGet("Ref", out var value) || value is not NifArrayValue refs)
            {
                continue;
            }

            references += refs.Count;
            foreach (var item in refs.Items)
            {
                if (item is NifStructValue reference)
                {
                    transforms += Count(reference, "Num Transforms");
                    materials += Count(reference, "Num Materials");
                }
            }
        }

        if (nodes == 0)
        {
            return [];
        }

        return
        [
            new SceneDiagnostic(WeakReferenceDiagnostic, DocumentText.Raw(string.Create(CultureInfo.InvariantCulture,
                $"{nodes} BSWeakReferenceNode block(s) are placed as nodes; their {references} reference(s) " +
                $"({transforms} transform(s), {materials} material override(s)) name other meshes by resource ID and " +
                $"their {water} water reference(s) a water form, which no carrier holds: the instanced copies are not " +
                $"drawn, and every reference stays in its block's native row.")))
        ];
    }

    private static long Count(NifStructValue owner, string field)
    {
        return owner.TryGet(field, out var value) && value is NifIntegerValue integer ? integer.Value : 0;
    }
}
