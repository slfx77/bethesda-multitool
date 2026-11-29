using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     Which materials of a composed Shadowkey zone the world view declares for Shared's display-encoded blend, and the
///     clear every composed zone draws (docs/formats/reference/shadowkey.md, BILLBOARDS).
/// </summary>
/// <remarks>
///     <para>
///         <b>Which documents.</b> A composed Shadowkey zone is a document whose source identity starts with
///         <see cref="ShadowkeyWorldIds.ZonePrefix" /> (the world composer gives a composition its entry id).
///         <see cref="FrameClear" /> and <see cref="Select" /> both use <see cref="IsZoneComposition" />, so they never
///         disagree about which documents are zones.
///     </para>
///     <para>
///         <b>Clear.</b> Every composed zone clears to linear black, the zone's frame clear
///         (<see cref="ShadowkeyWorldSceneBuilder.FrameClear" />): a zone with a drawn effect declares no screen
///         background, because Shared mixes on display-encoded values only over an ordinary clear, and a zone without
///         effects draws its black screen background over the same black.
///     </para>
///     <para>
///         <b>Selection.</b> Shared mixes the display-encoded colors of a declared stock Blend material by its ordinary
///         alpha. It refuses a declared material that is not a stock Blend material without transmission and without a
///         view-depth offset (Shared's NativeSceneDisplayBlends constructor, lines 44 to 45 of
///         src/Slfx77.Multitool.WinUI.Direct3D12/Scenes/NativeSceneDisplayBlends.cs at decfa7f3, restated by
///         <see cref="IsStockBlend" />), and one that no primitive of the selected scene uses (its ValidatePose, lines 108
///         to 121, over the pose's instances). So the selection takes the effect materials
///         (<see cref="ShadowkeyBillboardDocuments.IsEffectMaterial" />) that a mesh primitive of a node the scene reaches
///         uses: from each root of the scene, every child once (a visited flag per node), each reached node's mesh, each
///         primitive's material, in O(nodes + children + primitives), the instance set ScenePoseEvaluator builds
///         (every primitive of every mesh node under a root, visibility not considered). A reached effect material that
///         is not a stock Blend material is left out and reported in
///         <see cref="ShadowkeyDisplayBlendSelection.NotDeclared" />; from <see cref="ShadowkeyBillboardDocuments.Material" />
///         that is exactly an opaque effect (<see cref="IsDeclared" />), drawn opaque and not mixed.
///     </para>
///     <para>
///         <b>Failure.</b> The selection runs inside the view's scene preparation. An index outside its domain throws, and
///         the view then refuses the whole scene ("WorldScene.Failed"): intended, there is no silent fallback to an
///         undeclared blend.
///     </para>
///     <para>
///         The mix is not the game's: the game's mixes are sums of shifted and masked 4-bit color codes, each channel
///         floored (<see cref="ShadowkeyBillboardRules" />); Shared mixes 8-bit encoded values
///         (<see cref="ShadowkeyBillboardDocuments.MixApproximation" />).
///     </para>
/// </remarks>
internal static class ShadowkeyDisplayBlends
{
    /// <summary>The Inspection row that counts the drawn effects not declared for the display-encoded mix.</summary>
    public const string NotDeclaredRow = "Effects not mixed";

    /// <summary>Whether a document is a composed Shadowkey zone: its source identity starts with the zone prefix.</summary>
    /// <param name="document">The document.</param>
    /// <returns>True for a composed zone.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    public static bool IsZoneComposition(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.SourceIdentity?.StartsWith(ShadowkeyWorldIds.ZonePrefix, StringComparison.Ordinal) == true;
    }

    /// <summary>The ordinary clear of a composed zone: linear black; null for any other document.</summary>
    /// <param name="composed">The composed world document; its source identity is the entry id.</param>
    /// <returns>Linear black, or null to keep the view's own clear.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    public static Vector3? FrameClear(ModelDocument composed)
    {
        return IsZoneComposition(composed) ? Vector3.Zero : null;
    }

    /// <summary>
    ///     Whether a material is one Shared's display-encoded blend admits: Blend, no transmission, no view-depth offset
    ///     (the constructor's rule, src/Slfx77.Multitool.WinUI.Direct3D12/Scenes/NativeSceneDisplayBlends.cs lines 44 to 45
    ///     at decfa7f3).
    /// </summary>
    /// <param name="material">The material.</param>
    /// <returns>True for a stock Blend material.</returns>
    /// <exception cref="ArgumentNullException">The material is null.</exception>
    public static bool IsStockBlend(SceneMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        return material.AlphaMode == SceneAlphaMode.Blend && !(material.TransmissionFactor > 0) &&
               material.TransmissionTexture is null && material.RenderState?.ViewDepthOffset is null;
    }

    /// <summary>
    ///     Whether an effect of this blend is declared: true for the three blended levels, whose material is a stock Blend
    ///     material; false for an opaque effect, whose material is opaque or masked (<see cref="ShadowkeyBillboardDocuments.Material" />).
    /// </summary>
    /// <param name="blend">The effect's blend.</param>
    /// <returns>True when the effect's material is declared.</returns>
    public static bool IsDeclared(ShadowkeyBillboardBlend blend)
    {
        return blend is ShadowkeyBillboardBlend.Quarter or ShadowkeyBillboardBlend.Half or
            ShadowkeyBillboardBlend.ThreeQuarters;
    }

    /// <summary>
    ///     The Inspection's words for the drawn effects not declared for the display-encoded mix, or null when every drawn
    ///     effect is declared (every retail zone).
    /// </summary>
    /// <param name="billboards">The zone's effects.</param>
    /// <returns>The words, or null.</returns>
    /// <exception cref="ArgumentNullException">The list is null.</exception>
    public static string? NotDeclaredText(IReadOnlyList<ShadowkeyBillboardPlacement> billboards)
    {
        ArgumentNullException.ThrowIfNull(billboards);
        var drawn = billboards.Count(static billboard => billboard.IsDrawn);
        var opaque = billboards.Count(static billboard => billboard.IsDrawn && !IsDeclared(billboard.Blend));
        if (opaque == 0)
        {
            return null;
        }

        return opaque.ToString(CultureInfo.InvariantCulture) + " of the " + drawn.ToString(CultureInfo.InvariantCulture) +
               " drawn effects are opaque (mode 0, or a mode-1 level the game draws unmixed): their material is " +
               "opaque or masked, not a Blend material, so it is not declared for the display-encoded mix and is " +
               "drawn as it is";
    }

    /// <summary>The effect materials of one scene to declare (see the type remarks).</summary>
    /// <param name="document">The composed document.</param>
    /// <param name="sceneIndex">The scene the view prepares (the document's default scene).</param>
    /// <returns>The distinct ordinals, ascending, and the reached effect materials left out; none for a non-zone document.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scene index is outside the document's scenes.</exception>
    /// <exception cref="InvalidDataException">A node, mesh or material index is outside its domain.</exception>
    public static ShadowkeyDisplayBlendSelection Select(ModelDocument document, int sceneIndex)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentOutOfRangeException.ThrowIfNegative(sceneIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sceneIndex, document.Scenes.Count);
        if (!IsZoneComposition(document))
        {
            return ShadowkeyDisplayBlendSelection.None;
        }

        var materials = document.Materials;
        var effect = new bool[materials.Count];
        var anyEffect = false;
        for (var index = 0; index < materials.Count; index++)
        {
            effect[index] = ShadowkeyBillboardDocuments.IsEffectMaterial(materials[index]);
            anyEffect |= effect[index];
        }

        if (!anyEffect)
        {
            return ShadowkeyDisplayBlendSelection.None;
        }

        var nodeCount = document.Nodes.Count;
        var visited = new bool[nodeCount];
        var pending = new Stack<int>();
        var declared = new SortedSet<int>();
        var notDeclared = new SortedSet<int>();
        foreach (var root in document.Scenes[sceneIndex].RootNodeIndices)
        {
            Visit(root);
        }

        while (pending.Count > 0)
        {
            var node = document.Nodes[pending.Pop()];
            foreach (var child in node.Children)
            {
                Visit(child);
            }

            if (node.MeshIndex is not { } meshIndex)
            {
                continue;
            }

            if ((uint)meshIndex >= (uint)document.Meshes.Count)
            {
                throw new InvalidDataException("A node's mesh is outside the document's mesh domain.");
            }

            foreach (var primitive in document.Meshes[meshIndex].Primitives)
            {
                if (primitive.MaterialIndex is not { } materialIndex)
                {
                    continue;
                }

                if ((uint)materialIndex >= (uint)materials.Count)
                {
                    throw new InvalidDataException("A primitive's material is outside the document's material domain.");
                }

                if (!effect[materialIndex])
                {
                    continue;
                }

                if (IsStockBlend(materials[materialIndex]))
                {
                    declared.Add(materialIndex);
                }
                else
                {
                    notDeclared.Add(materialIndex);
                }
            }
        }

        return new ShadowkeyDisplayBlendSelection([.. declared], [.. notDeclared]);

        void Visit(int node)
        {
            if ((uint)node >= (uint)nodeCount)
            {
                throw new InvalidDataException("A scene root or child is outside the document's node domain.");
            }

            if (!visited[node])
            {
                visited[node] = true;
                pending.Push(node);
            }
        }
    }
}
