using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     Assembles the document both object mesh readers return (BoS level plan, slice S8): node 0 is the mesh root (named
///     after the entry) and holds one node per submesh, <c>submesh:&lt;k&gt;</c>, each with its own mesh of one primitive
///     when it keeps a triangle; every primitive uses the one untextured material; a submesh hidden by default is a member
///     of the default-off layer set <see cref="HiddenLayerId" />.
/// </summary>
internal static class BosMeshModelDocument
{
    /// <summary>The material every primitive uses.</summary>
    public const string UntexturedMaterialName = "untextured";

    /// <summary>The default-off layer set of the submeshes the u64 at <c>+0x08</c> hides.</summary>
    public const string HiddenLayerId = "bmt.bos.mesh.hidden-submeshes";

    /// <summary>The layer set's source kind.</summary>
    public const string HiddenLayerKind = "bmt.bos.mesh.hidden-submesh";

    /// <summary>The name of a submesh's node, mesh and primitive.</summary>
    public static string SubmeshName(int index)
    {
        return "submesh:" + index.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The document's node index of submesh <paramref name="index" /> (node 0 is the root).</summary>
    public static int SubmeshNode(int index)
    {
        return index + 1;
    }

    /// <summary>Builds the document (see the type summary).</summary>
    /// <param name="formatId">The reader's format id.</param>
    /// <param name="name">The document and root node name.</param>
    /// <param name="sourceIdentity">The item's reference text.</param>
    /// <param name="parts">The submesh arrays, in submesh order.</param>
    /// <param name="nativeStates">The reader's native rows.</param>
    /// <param name="diagnostics">The reader's diagnostics.</param>
    /// <param name="provenance">The entry path and the section's SHA-256.</param>
    /// <returns>The document.</returns>
    public static ModelDocument Build(string formatId, string name, string sourceIdentity,
        IReadOnlyList<BosMeshPart> parts, IEnumerable<SceneNativeState> nativeStates,
        IEnumerable<SceneDiagnostic> diagnostics, SceneSourceProvenance provenance)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var nodes = new List<SceneNode>(parts.Count + 1) { new(name, Matrix4x4.Identity) };
        var meshes = new List<SceneMesh>();
        var hidden = new List<int>();
        foreach (var part in parts)
        {
            var partName = SubmeshName(part.Index);
            int? meshIndex = null;
            if (part.Triangles > 0)
            {
                meshes.Add(new SceneMesh(partName, [
                    new ScenePrimitive(partName, part.Vertices, part.Indices, 0)
                    {
                        NormalProvenance = part.NormalProvenance
                    }
                ]));
                meshIndex = meshes.Count - 1;
            }

            if (!part.VisibleByDefault)
            {
                hidden.Add(nodes.Count);
            }

            nodes.Add(new SceneNode(partName, Matrix4x4.Identity, meshIndex: meshIndex) { Role = SceneNodeRole.Transform });
        }

        nodes[0] = new SceneNode(name, Matrix4x4.Identity, Enumerable.Range(1, parts.Count))
        {
            Role = SceneNodeRole.Transform
        };
        var layerSets = hidden.Count == 0
            ? Array.Empty<SceneLayerSet>()
            : new[] { new SceneLayerSet(HiddenLayerId, "Submeshes hidden by default", hidden, false, HiddenLayerKind) };
        var material = new SceneMaterial(UntexturedMaterialName, Vector4.One, null, SceneAlphaMode.Opaque, 0.5f,
            doubleSided: true, unlit: false)
        {
            LightingModel = SceneLightingModel.MetallicRoughness,
            MetallicFactor = 0f,
            RoughnessFactor = 1f
        };
        return new ModelDocument(formatId, name, [new SceneDefinition(name, [0])], nodes, meshes, [material],
            sourceIdentity: sourceIdentity, diagnostics: diagnostics, units: BosMeshModelFormat.Units,
            sourceBasis: BosMeshModelFormat.Basis, nativeStates: nativeStates, layerSets: layerSets)
        {
            SourceProvenance = provenance
        };
    }

    /// <summary>The counts of every part, summed.</summary>
    public static BosMeshGeometryCounts Total(IReadOnlyList<BosMeshPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        var total = new BosMeshGeometryCounts();
        foreach (var part in parts)
        {
            total.Add(part.Counts);
        }

        return total;
    }
}
