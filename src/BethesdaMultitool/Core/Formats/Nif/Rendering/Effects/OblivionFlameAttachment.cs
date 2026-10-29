using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;

/// <summary>Whether a reference's flames are attached (REFR header bit 7 clear) or detached (set).</summary>
internal enum OblivionFlameMode : byte
{
    Attach,
    Detach
}

/// <summary>One FlameNode that receives a flame.</summary>
/// <param name="NodeBlock">The FlameNode's block.</param>
/// <param name="NodeName">Its name as stored.</param>
/// <param name="Ordinal">The attachment's position in the walk's visiting order (0, 1, ...).</param>
/// <param name="FormId">The flame STAT FormID character 9 selected.</param>
/// <param name="ModelPath">That STAT's normalized model path.</param>
/// <param name="NodeModelSpace">The FlameNode's model-space transform from the host's own walk (F).</param>
internal readonly record struct OblivionFlameAttachmentSite(
    int NodeBlock,
    string NodeName,
    int Ordinal,
    uint FormId,
    string ModelPath,
    Matrix4x4 NodeModelSpace);

/// <summary>What Load3D's flame walk does to one host model.</summary>
/// <param name="Mode">Attach or detach.</param>
/// <param name="Attachments">The FlameNodes that receive a flame, in visiting order.</param>
/// <param name="DroppedShapeBlocks">Host shape blocks the walk detaches or hides.</param>
/// <param name="FlameNodesReached">Every FlameNode the walk reached, with or without a flame model.</param>
/// <param name="Diagnostics">FlameNodes reached that attach nothing, with the reason.</param>
internal sealed record OblivionFlameAttachmentPlan(
    OblivionFlameMode Mode,
    IReadOnlyList<OblivionFlameAttachmentSite> Attachments,
    IReadOnlySet<int> DroppedShapeBlocks,
    int FlameNodesReached,
    IReadOnlyList<string> Diagnostics)
{
    /// <summary>True when applying the plan changes the host.</summary>
    public bool HasWork => Attachments.Count > 0 || DroppedShapeBlocks.Count > 0;
}

/// <summary>A flame NIF decoded once for attachment (shared, never mutated by an attachment).</summary>
/// <param name="Model">The flame's extraction with the world view's options.</param>
/// <param name="RootLocalTransform">The flame root's own stored transform (R0), which its walk composed.</param>
/// <param name="RootIsBillboard">True when the root is an NiBillboardNode (its walk dropped R0's rotation).</param>
/// <param name="FlipbooksByShapeBlock">The flame's played flipbooks, keyed by its own shape blocks.</param>
internal sealed record OblivionFlameModel(
    NifRenderableModel Model,
    Matrix4x4 RootLocalTransform,
    bool RootIsBillboard,
    IReadOnlyDictionary<int, NifFlipbook> FlipbooksByShapeBlock)
{
    /// <summary>Wraps a flame NIF's extraction with the root transform and flipbooks attachment needs.</summary>
    /// <param name="data">The flame NIF bytes (little-endian).</param>
    /// <param name="nif">Its header and block table.</param>
    /// <param name="model">Its extraction, or null.</param>
    /// <returns>The flame model, or null when the extraction or the root is missing.</returns>
    public static OblivionFlameModel? FromExtracted(byte[] data, NifInfo nif, NifRenderableModel? model)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        if (model is null || OblivionFlameAttachment.FindRootNode(data, nif, out _) is not { } root)
        {
            return null;
        }

        var block = nif.Blocks[root];
        return new OblivionFlameModel(
            model,
            NifBlockParsers.ParseNiAVObjectTransform(
                data, block, nif.BsVersion, nif.BinaryVersion, nif.IsBigEndian, nif.HasInlineStrings),
            block.TypeName == "NiBillboardNode",
            NifFlipbookReader.ReadAll(data, nif, out _));
    }
}

/// <summary>One attached flame submesh, carried into the host's model space.</summary>
/// <param name="Submesh">The carried copy; its <see cref="RenderableSubmesh.SourceBlockIndex" /> is -1.</param>
/// <param name="Ordinal">The attachment ordinal (the per-reference phase key, R6).</param>
/// <param name="FormId">The flame STAT FormID.</param>
/// <param name="FlameShapeBlock">The shape block in the flame NIF it came from (diagnostics only).</param>
/// <param name="Flipbook">The flame shape's played flipbook, or null.</param>
internal sealed record OblivionAttachedFlame(
    RenderableSubmesh Submesh,
    int Ordinal,
    uint FormId,
    int FlameShapeBlock,
    NifFlipbook? Flipbook);

/// <summary>The outcome of applying a plan to a host model.</summary>
/// <param name="Flames">The attached flame submeshes, kept apart from the host's own list.</param>
/// <param name="DroppedHostSubmeshes">Host submeshes removed (BASE* children, detached children, a hidden cap).</param>
/// <param name="Diagnostics">Attachments that could not be made, with the reason.</param>
internal sealed record OblivionFlameAttachmentResult(
    IReadOnlyList<OblivionAttachedFlame> Flames,
    int DroppedHostSubmeshes,
    IReadOnlyList<string> Diagnostics);

/// <summary>
///     Oblivion's FlameNode attachment as TESObjectREFR::Load3D (0x004E4080, vtable 0x00A46C44 slot +0x14C) performs it
///     when a reference's 3D loads (design OB-FIRE2 rules R1 to R5; docs/formats/oblivion-flame-attachment-20261028.md).
///     <list type="bullet">
///         <item>
///             R1 gate (stated approximation A-3, verifier F5 agreed part): the root's extra data named exactly
///             <c>BSX</c> (0x006FF9C0, string 0x00A7D0EC, matched by name before type) has value bit 4 (0x10); then the
///             REFR header bit 7 (0x80, Turn Off Fire) clear attaches (0x004E26F0) and set detaches (0x004DE1C0). No
///             LIGH field is read and base types are not distinguished.
///         </item>
///         <item>
///             R2 walk (A-1, F6): pre-order from the root (examined whatever its type), recursing only into children
///             whose block type is exactly NiNode (<c>cmp 0x00B3FAB0</c> at 0x004E28B3). Attach: a FlameNode first
///             detaches its children named <c>BASE*</c> (case-sensitive), then attaches the flame and takes the next
///             ordinal; detach: a FlameNode whose character 9 names a form with a model drops all its authored
///             children. A node failing the prefix and named FlameCap is shown on attach and hidden on detach.
///         </item>
///         <item>
///             R4 transform (F3 CONFIRMED): the clone's root is reset to the identity (0x004B3BEC) and AttachChild
///             (0x0070AF00 -> 0x007074B0) writes no transform, so the flame takes the FlameNode's world, scale
///             included. BMT's flame decode composed the flame root's R0 (the stripped S(R0) under an NiBillboardNode
///             root), so vertices are carried by S(R0)^-1 x F and billboard node frames by R0^-1 x F (row vectors,
///             v' = v x C). A billboard root whose rotation is not the identity is refused: its walk discarded that
///             rotation, so it cannot be undone (design review DR-03; the ten retail flame roots are identity).
///         </item>
///         <item>
///             R5 contents: only the flame's render submeshes are carried, each with
///             <see cref="RenderableSubmesh.SourceBlockIndex" /> -1 and kept apart from the host's list, so no host
///             skin, sway, rigid track or MODS shape override can bind to it (design review DR-04); its Havok and rigid
///             tracks are not merged and the decoder keeps it out of the visual-soup collision fallback. Particle
///             clouds and leaf cards are not carried (FIRE-3).
///         </item>
///     </list>
///     <para>
///         Stated approximations: property inheritance from the host chain into the flame is not applied (the flame is
///         decoded on its own); the attached-node flags write (flags &amp; ~0x10) | 2 (0x004E28EA) is not modeled; a
///         FlameCap stored hidden stays drawn as BMT draws hidden nodes' shapes; off-by-default and underwater LIGH
///         hosts get their flames as a fresh Load3D gives them (F8: 0x004B1600 runs inside the LIGH clone before the
///         walk); the point light stays at the reference origin (F7 hangs it from AttachLight; owner call 7.3).
///     </para>
/// </summary>
internal static class OblivionFlameAttachment
{
    /// <summary>The name of the extra data Load3D reads the gate from.</summary>
    public const string BsxExtraDataName = "BSX";

    /// <summary>The BSX bit that enables flame attachment.</summary>
    public const uint FlameBsxBit = 0x10;

    private const float IdentityTolerance = 1e-5f;

    /// <summary>Plans Load3D's flame walk over a host NIF, or null when the stream or the BSX gate admits none.</summary>
    /// <param name="data">The host NIF bytes (little-endian).</param>
    /// <param name="nif">Its header and block table.</param>
    /// <param name="forms">The flame STAT table.</param>
    /// <param name="mode">Attach (REFR bit 7 clear) or detach (set).</param>
    /// <returns>
    ///     The plan, or null for a stream that is not TES4-era, a model that names no FlameNode or FlameCap node (a cheap
    ///     pre-check: such a walk changes nothing), or a root without BSX bit 4.
    /// </returns>
    public static OblivionFlameAttachmentPlan? Plan(byte[] data, NifInfo nif, OblivionFlameForms forms, OblivionFlameMode mode)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        ArgumentNullException.ThrowIfNull(forms);
        if (!NifVersions.IsTes4Era(nif.BinaryVersion) || nif.Blocks.Count == 0 || !NamesAFlameNode(data, nif) ||
            FindRootNode(data, nif, out var nodeChildren) is not { } root ||
            ReadBsxValue(data, nif, root) is not { } bsx || (bsx & FlameBsxBit) == 0)
        {
            return null;
        }

        // F is taken from the same walk that bakes the host's geometry (the extractor's treatRootsAsIdentity and
        // collectBillboards inputs; TES4 composes the root's own transform).
        var world = new Dictionary<int, Matrix4x4>();
        NifSceneGraphWalker.ComputeWorldTransforms(
            data, nif, nodeChildren, world, treatRootsAsIdentity: true,
            billboardShapes: new Dictionary<int, NifBillboardMode>());

        var attachments = new List<OblivionFlameAttachmentSite>();
        var dropped = new HashSet<int>();
        var diagnostics = new List<string>();
        var visited = new HashSet<int>();
        var reached = 0;
        var pending = new Stack<int>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var block = pending.Pop();
            if (!visited.Add(block))
            {
                continue;
            }

            var name = NifBlockParsers.ReadBlockName(data, nif.Blocks[block], nif);
            var children = nodeChildren.GetValueOrDefault(block) ?? [];
            var skipped = new HashSet<int>();
            if (OblivionFlameNodeName.IsFlameNode(name))
            {
                reached++;
                string? modelPath = null;
                var formId = OblivionFlameNodeName.FormIdOf(name!);
                var hasModel = formId is { } id && forms.TryGetModel(id, out modelPath);
                if (mode == OblivionFlameMode.Attach)
                {
                    foreach (var child in children)
                    {
                        if (IsBlock(nif, child) &&
                            OblivionFlameNodeName.IsBaseChild(NifBlockParsers.ReadBlockName(data, nif.Blocks[child], nif)))
                        {
                            CollectShapes(nif, nodeChildren, child, dropped);
                            skipped.Add(child);
                        }
                    }

                    if (hasModel)
                    {
                        attachments.Add(new OblivionFlameAttachmentSite(
                            block, name!, attachments.Count, formId.GetValueOrDefault(), modelPath!,
                            world.GetValueOrDefault(block, Matrix4x4.Identity)));
                    }
                }
                else if (hasModel)
                {
                    foreach (var child in children)
                    {
                        CollectShapes(nif, nodeChildren, child, dropped);
                        skipped.Add(child);
                    }
                }

                if (!hasModel)
                {
                    diagnostics.Add(formId is { } missing
                        ? $"FlameNode '{name}' (block {block}): FormID 0x{missing:X2} has no flame model"
                        : $"FlameNode '{name}' (block {block}): character 9 names no form");
                }
            }
            else if (mode == OblivionFlameMode.Detach && OblivionFlameNodeName.IsFlameCap(name))
            {
                CollectShapes(nif, nodeChildren, block, dropped);
            }

            // Pre-order: push in reverse so the first child is visited first.
            for (var i = children.Count - 1; i >= 0; i--)
            {
                var child = children[i];
                if (IsBlock(nif, child) && !skipped.Contains(child) && nif.Blocks[child].TypeName == "NiNode")
                {
                    pending.Push(child);
                }
            }
        }

        return new OblivionFlameAttachmentPlan(mode, attachments, dropped, reached, diagnostics);
    }

    /// <summary>Applies a plan: removes the dropped host shapes and carries each attached flame into model space.</summary>
    /// <param name="host">The host's extraction; dropped submeshes are removed from it.</param>
    /// <param name="plan">The plan from <see cref="Plan" />.</param>
    /// <param name="loadFlame">Returns the decoded flame model of a normalized path (shared; deep-copied here).</param>
    /// <returns>The flames, kept apart from <paramref name="host" />'s submeshes, and the diagnostics.</returns>
    public static OblivionFlameAttachmentResult Apply(
        NifRenderableModel host,
        OblivionFlameAttachmentPlan plan,
        Func<string, OblivionFlameModel?> loadFlame)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(loadFlame);
        var removed = plan.DroppedShapeBlocks.Count == 0
            ? 0
            : host.Submeshes.RemoveAll(sub => plan.DroppedShapeBlocks.Contains(sub.SourceBlockIndex));
        var flames = new List<OblivionAttachedFlame>();
        var diagnostics = new List<string>(plan.Diagnostics);
        foreach (var site in plan.Attachments)
        {
            if (loadFlame(site.ModelPath) is not { } flame)
            {
                diagnostics.Add($"FlameNode '{site.NodeName}': flame model '{site.ModelPath}' is missing or unreadable");
                continue;
            }

            if (!TryResolveCarriers(flame, site.NodeModelSpace, out var vertexCarrier, out var frameCarrier,
                    out var refusal))
            {
                diagnostics.Add($"FlameNode '{site.NodeName}': {refusal}");
                continue;
            }

            foreach (var source in flame.Model.Submeshes)
            {
                if (source.IsParticleCloud || source.IsLeafBillboard)
                {
                    diagnostics.Add($"FlameNode '{site.NodeName}': flame shape {source.SourceBlockIndex} is a particle " +
                                    "cloud or leaf card and is not carried");
                    continue;
                }

                var carried = CloneTransformed(source, vertexCarrier, frameCarrier);
                carried.SourceBlockIndex = -1;
                host.ExpandBounds(carried.Positions);
                flames.Add(new OblivionAttachedFlame(
                    carried,
                    site.Ordinal,
                    site.FormId,
                    source.SourceBlockIndex,
                    flame.FlipbooksByShapeBlock.GetValueOrDefault(source.SourceBlockIndex)));
            }
        }

        return new OblivionFlameAttachmentResult(flames, removed, diagnostics);
    }

    /// <summary>
    ///     R4's carriers: vertices by S(R0)^-1 x F (S = rotation stripped, uniform scale and translation kept, as
    ///     the walk bakes a billboard root) and billboard node frames by R0^-1 x F.
    /// </summary>
    /// <param name="flame">The decoded flame.</param>
    /// <param name="nodeModelSpace">The FlameNode's model-space transform F.</param>
    /// <param name="vertexCarrier">The carrier of positions, normals, tangents and bounds.</param>
    /// <param name="frameCarrier">The carrier of billboard node frames.</param>
    /// <param name="refusal">Why the flame is refused.</param>
    /// <returns>False for a billboard root with a non-identity rotation or a singular root transform.</returns>
    internal static bool TryResolveCarriers(
        OblivionFlameModel flame,
        Matrix4x4 nodeModelSpace,
        out Matrix4x4 vertexCarrier,
        out Matrix4x4 frameCarrier,
        out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(flame);
        vertexCarrier = Matrix4x4.Identity;
        frameCarrier = Matrix4x4.Identity;
        refusal = null;
        var rootLocal = flame.RootLocalTransform;
        var baked = rootLocal;
        if (flame.RootIsBillboard)
        {
            var scale = new Vector3(rootLocal.M11, rootLocal.M12, rootLocal.M13).Length();
            if (!float.IsFinite(scale) || scale <= float.Epsilon || !IsIdentityRotation(rootLocal, scale))
            {
                refusal = "flame root is a billboard with a non-identity rotation";
                return false;
            }

            baked = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateTranslation(rootLocal.Translation);
        }

        if (!Matrix4x4.Invert(baked, out var bakedInverse) || !Matrix4x4.Invert(rootLocal, out var rootInverse))
        {
            refusal = "flame root transform is singular";
            return false;
        }

        vertexCarrier = bakedInverse * nodeModelSpace;
        frameCarrier = rootInverse * nodeModelSpace;
        return true;
    }

    /// <summary>A deep copy of <paramref name="source" /> with its geometry carried by the two transforms.</summary>
    /// <param name="source">The shared flame submesh; never modified.</param>
    /// <param name="vertexCarrier">Carries positions, bind-pose positions, normals, tangents, bitangents, bounds.</param>
    /// <param name="frameCarrier">Carries the billboard node frame.</param>
    /// <returns>An independent submesh.</returns>
    internal static RenderableSubmesh CloneTransformed(
        RenderableSubmesh source, Matrix4x4 vertexCarrier, Matrix4x4 frameCarrier)
    {
        ArgumentNullException.ThrowIfNull(source);
        var clone = RenderableSubmeshCloner.DeepClone(source);
        CopyInto(NifGeometryTransformUtils.TransformPositions(clone.Positions, vertexCarrier), clone.Positions);
        if (clone.Normals is { } normals)
        {
            CopyInto(NifGeometryTransformUtils.TransformNormals(normals, vertexCarrier), normals);
        }

        if (clone.Tangents is { } tangents)
        {
            clone.Tangents = NifGeometryTransformUtils.TransformNormals(tangents, vertexCarrier);
        }

        if (clone.Bitangents is { } bitangents)
        {
            clone.Bitangents = NifGeometryTransformUtils.TransformNormals(bitangents, vertexCarrier);
        }

        if (clone.BindPosePositions is { } bindPose)
        {
            clone.BindPosePositions = NifGeometryTransformUtils.TransformPositions(bindPose, vertexCarrier);
        }

        clone.LocalBounds = NifLocalBoundsResolver.TransformAuthored(
            source.LocalBounds, vertexCarrier, clone.Positions, sourceDeformed: false);
        if (source.BillboardNodeFrame is { } frame)
        {
            clone.BillboardNodeFrame = frame * frameCarrier;
        }

        return clone;
    }

    /// <summary>
    ///     The NIF's root node (the first node no other node lists as a child, the 3D Load3D walks), with the
    ///     node-children map the walk uses.
    /// </summary>
    /// <param name="data">The NIF bytes.</param>
    /// <param name="nif">Its header and block table.</param>
    /// <param name="nodeChildren">Node block to its child refs, from the shared classifier.</param>
    /// <returns>The root block, or null when the NIF has no node.</returns>
    internal static int? FindRootNode(byte[] data, NifInfo nif, out Dictionary<int, List<int>> nodeChildren)
    {
        nodeChildren = new Dictionary<int, List<int>>();
        var shapeDataMap = new Dictionary<int, int>();
        NifSceneGraphWalker.ClassifyBlocks(data, nif, nodeChildren, shapeDataMap);
        var children = new HashSet<int>();
        foreach (var list in nodeChildren.Values)
        {
            children.UnionWith(list);
        }

        for (var i = 0; i < nif.Blocks.Count; i++)
        {
            if (NifSceneGraphWalker.NodeTypes.Contains(nif.Blocks[i].TypeName) && !children.Contains(i))
            {
                return i;
            }
        }

        return null;
    }

    /// <summary>
    ///     The integer value of the extra data named exactly <c>BSX</c> on <paramref name="block" />'s Extra Data List:
    ///     the first entry with that name (0x006FF9C0 matches by name, then reads +0xC, the integer); null when no entry
    ///     has the name or the named entry is not an integer extra data (BSXFlags or NiIntegerExtraData).
    /// </summary>
    /// <param name="data">The NIF bytes.</param>
    /// <param name="nif">Its header and block table.</param>
    /// <param name="block">The object whose extra data is read (the root).</param>
    /// <returns>The value, or null.</returns>
    internal static uint? ReadBsxValue(byte[] data, NifInfo nif, int block)
    {
        if (!IsBlock(nif, block) || !NifVersions.HasExtraDataList(nif.BinaryVersion))
        {
            return null;
        }

        var be = nif.IsBigEndian;
        var info = nif.Blocks[block];
        var pos = info.DataOffset;
        var end = info.DataOffset + info.Size;
        if (!NifBinaryCursor.SkipName(data, ref pos, end, be, nif.HasInlineStrings) || pos + 4 > end)
        {
            return null;
        }

        var count = BinaryUtils.ReadUInt32(data, pos, be);
        pos += 4;
        if (count > 100 || pos + (long)count * 4 > end)
        {
            return null;
        }

        for (var i = 0; i < count; i++)
        {
            var extraRef = BinaryUtils.ReadInt32(data, pos + i * 4, be);
            if (!IsBlock(nif, extraRef))
            {
                continue;
            }

            var extra = nif.Blocks[extraRef];
            var extraPos = extra.DataOffset;
            var extraEnd = extra.DataOffset + extra.Size;
            string? extraName;
            if (nif.HasInlineStrings)
            {
                extraName = NifBinaryCursor.ReadSizedString(data, ref extraPos, extraEnd, be);
            }
            else
            {
                if (extraPos + 4 > extraEnd)
                {
                    continue;
                }

                var index = BinaryUtils.ReadInt32(data, extraPos, be);
                extraPos += 4;
                extraName = index >= 0 && index < nif.Strings.Count ? nif.Strings[index] : null;
            }

            if (!string.Equals(extraName, BsxExtraDataName, StringComparison.Ordinal))
            {
                continue;
            }

            return extra.TypeName is "BSXFlags" or "NiIntegerExtraData" && extraPos + 4 <= extraEnd
                ? BinaryUtils.ReadUInt32(data, extraPos, be)
                : null;
        }

        return null;
    }

    /// <summary>Checks node names before performing the more expensive attachment walk.</summary>
    /// <param name="data">The NIF bytes.</param>
    /// <param name="nif">The parsed header and block table.</param>
    /// <returns>True when any recognized node names a FlameNode or FlameCap, irrespective of reachability.</returns>
    private static bool NamesAFlameNode(byte[] data, NifInfo nif)
    {
        foreach (var block in nif.Blocks)
        {
            if (NifSceneGraphWalker.NodeTypes.Contains(block.TypeName) &&
                NifBlockParsers.ReadBlockName(data, block, nif) is { } name &&
                (OblivionFlameNodeName.IsFlameNode(name) || OblivionFlameNodeName.IsFlameCap(name)))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Tests the root's rotation after removing its positive uniform scale, within the attachment tolerance.</summary>
    /// <param name="transform">The stored flame-root transform; translation is ignored.</param>
    /// <param name="scale">The finite positive uniform scale already validated by the caller.</param>
    /// <returns>True when the normalized upper-left matrix is the identity within tolerance.</returns>
    private static bool IsIdentityRotation(Matrix4x4 transform, float scale)
    {
        return MathF.Abs(transform.M11 / scale - 1f) <= IdentityTolerance &&
               MathF.Abs(transform.M12 / scale) <= IdentityTolerance &&
               MathF.Abs(transform.M13 / scale) <= IdentityTolerance &&
               MathF.Abs(transform.M21 / scale) <= IdentityTolerance &&
               MathF.Abs(transform.M22 / scale - 1f) <= IdentityTolerance &&
               MathF.Abs(transform.M23 / scale) <= IdentityTolerance &&
               MathF.Abs(transform.M31 / scale) <= IdentityTolerance &&
               MathF.Abs(transform.M32 / scale) <= IdentityTolerance &&
               MathF.Abs(transform.M33 / scale - 1f) <= IdentityTolerance;
    }

    /// <summary>Adds all recognized shapes reachable from a subtree root without revisiting cycles.</summary>
    /// <param name="nif">The parsed block table used to classify nodes and shapes.</param>
    /// <param name="nodeChildren">The classifier's node-to-child references.</param>
    /// <param name="block">The subtree root; an invalid reference contributes no shapes.</param>
    /// <param name="shapes">The existing set to extend with shape block indices.</param>
    private static void CollectShapes(NifInfo nif, Dictionary<int, List<int>> nodeChildren, int block, HashSet<int> shapes)
    {
        var pending = new Stack<int>();
        var visited = new HashSet<int>();
        pending.Push(block);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (!IsBlock(nif, current) || !visited.Add(current))
            {
                continue;
            }

            if (NifSceneGraphWalker.ShapeTypes.Contains(nif.Blocks[current].TypeName))
            {
                shapes.Add(current);
            }

            if (nodeChildren.TryGetValue(current, out var children))
            {
                foreach (var child in children)
                {
                    pending.Push(child);
                }
            }
        }
    }

    /// <summary>Copies transformed values into an existing geometry array while preserving that array's identity.</summary>
    /// <param name="source">The transformed values, with at least as many entries as the destination.</param>
    /// <param name="destination">The existing array to fill; sharing the source array is a no-op.</param>
    private static void CopyInto(float[] source, float[] destination)
    {
        if (!ReferenceEquals(source, destination))
        {
            Array.Copy(source, destination, destination.Length);
        }
    }

    /// <summary>Checks whether a block reference indexes the parsed block table.</summary>
    /// <param name="nif">The parsed block table.</param>
    /// <param name="block">The reference to validate, including negative null references.</param>
    /// <returns>True only for an in-range block index.</returns>
    private static bool IsBlock(NifInfo nif, int block)
    {
        return block >= 0 && block < nif.Blocks.Count;
    }
}
