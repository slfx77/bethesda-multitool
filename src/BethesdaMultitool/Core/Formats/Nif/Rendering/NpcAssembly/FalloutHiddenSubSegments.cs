// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Leaves sub-segments of a Fallout 4 or 76 shape out of view, as the game switches them off.</summary>
internal static class FalloutHiddenSubSegments
{
    private const uint HeadCap = 100;
    private const uint CrippleCaps = 102;

    /// <summary>
    ///     The worn shape without its caps: the head cap, the body cap and the cripple caps (user indices 100, 101 and
    ///     102) that close a cut limb. Fallout 4 switches them off on every skinned shape it dresses an actor in
    ///     (BipedAnim::AttachSkinnedObject calls BipedAnim::HideShowSkinParts, 0x1401C3520, which disables each
    ///     sub-segment whose user index less 100 is at most 2); only dismemberment shows them. Fallout 76's models mark
    ///     their caps with the same numbers. Null when nothing else is left.
    /// </summary>
    internal static RenderableSubmesh? WithoutCaps(RenderableSubmesh mesh, IReadOnlyList<NifSubIndexSegment> segments) =>
        Without(mesh, [.. segments.Where(static segment => segment.UserIndex is >= HeadCap and <= CrippleCaps)]);

    /// <summary>The shape without the triangles of the given sub-segments; null when none are left.</summary>
    internal static RenderableSubmesh? Without(RenderableSubmesh mesh, IReadOnlyList<NifSubIndexSegment> hidden)
    {
        if (hidden.Count == 0)
        {
            return mesh;
        }
        var left = new List<ushort>(mesh.Triangles.Length);
        for (var index = 0; index < mesh.Triangles.Length; index++)
        {
            if (!hidden.Any(segment => index >= segment.FirstIndex &&
                                       index < segment.FirstIndex + segment.TriangleCount * 3))
            {
                left.Add(mesh.Triangles[index]);
            }
        }
        return left.Count == 0 ? null : RenderableSubmeshCloner.DeepCloneWithTriangles(mesh, [.. left]);
    }
}
