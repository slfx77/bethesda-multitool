using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>
///     Places an Oblivion actor's weapon as the game's standing actor shows it: SHEATHED (read in Oblivion.exe
///     1.2.0416 and checked by a second reader; every process starts with the weapon not drawn, 0064B521..0064B527).
///     <list type="number">
///         <item>
///             The weapon setter resets the cloned model's root first, at every process level: rotation the identity,
///             translation the zero vector at 00B3F9A8, scale never written (004799AA..004799D2, again in 00479450).
///         </item>
///         <item>
///             The weapon slot then goes through the shield's attach routine 00479140 (called at 00479A07): the model
///             hangs from the skeleton node its root's "Prn" NiStringExtraData names (the extra data found by exact
///             name, the node name compared case-sensitively), and the object named "Scb" is taken out of the model
///             and hung as the node's second child with its own local transform (0047928A..004792AB).
///         </item>
///         <item>
///             For a high or middle-high process 00656270 then turns child 0 of the TYPE's sheath node (006508D0:
///             types 0 and 2 SideWeapon, 1, 3, 4 and 5 BackWeapon): a sheathed staff half a turn about X, a sheathed
///             bow 0.116465814 rad about X with translation (0, 26.726, 0). Ours: the Actors tab shows an actor as
///             the game shows one loaded and near the player (a high process), so both turns are applied; a
///             low-process actor keeps the identity (read, not drawn). INFERRED: a model whose Prn names another
///             node is not that child, so it is reset only (no shipped staff or bow is: all have Prn BackWeapon).
///         </item>
///         <item>
///             No Prn, a Prn that is not a string, or a Prn parent the skeleton lacks: the game warns and hangs the
///             whole model, scabbard included, from the slot's node, "Weapon" ("Torch" for a bow), else the actor root
///             (00479A21..00479AB3). INFERRED for a near actor, by composing two read statements (not read as a
///             branch of its own): with the drawn flag false 00656270 moves child 0 of the HAND node back to the
///             sheath node, and that whole model is child 0. So the whole model is placed on the type's sheath node,
///             reset and turned there; "Weapon" ("Torch") only when the skeleton lacks the sheath node, then the
///             actor root. One shipped model takes this branch (forkofhorripilation.nif, no Prn).
///         </item>
///     </list>
///     A skinned weapon model is never attached (004799E4).
/// </summary>
internal static class OblivionSheathedWeaponAttachment
{
    /// <summary>The object the attach routine takes out of the model (0047928A; compared case-sensitively).</summary>
    internal const string ScabbardName = "Scb";

    /// <summary>The slot node of a weapon whose model has no usable Prn parent (name table 00B06550, slot 9).</summary>
    internal const string WeaponFallbackNodeName = "Weapon";

    /// <summary>The slot node of a bow whose model has no usable Prn parent (slot 14 for WEAP type 5).</summary>
    internal const string BowFallbackNodeName = "Torch";

    /// <summary>The sheath node of WEAP types 0 and 2 (006508D0).</summary>
    internal const string SideSheathNodeName = "SideWeapon";

    /// <summary>The sheath node of WEAP types 1, 3, 4 and 5 (006508D0).</summary>
    internal const string BackSheathNodeName = "BackWeapon";

    /// <summary>A sheathed staff's X turn (00A449C0).</summary>
    internal const float StaffSheathedXTurnRadians = 3.14159274f;

    /// <summary>A sheathed bow's X turn (00A72D4C = 3DEE85A1).</summary>
    internal const float BowSheathedXTurnRadians = 0.116465814f;

    /// <summary>A sheathed bow's translation along Y (00A72D48).</summary>
    internal const float BowSheathedYOffset = 26.726f;

    private static readonly Logger Log = Logger.Instance;

    /// <summary>Whether a game's actor weapon takes this route: Oblivion only.</summary>
    internal static bool AppliesTo(BethesdaGame game) => game == BethesdaGame.Oblivion;

    /// <summary>Loads the weapon model and plans its sheathed placement on the posed skeleton.</summary>
    internal static NpcWeaponCompositionPlan CreatePlan(WeaponVisual weapon,
        IReadOnlyDictionary<string, Matrix4x4> bones, MeshArchiveSet meshArchives)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(bones);
        ArgumentNullException.ThrowIfNull(meshArchives);
        if (weapon.MeshPath is not { } meshPath)
        {
            return Omitted(weapon, "missing weapon mesh");
        }

        var raw = NpcMeshHelpers.LoadNifRawFromBsa(meshPath, meshArchives);
        return raw == null
            ? Omitted(weapon, $"failed to load weapon '{meshPath}'")
            : CreatePlan(weapon, bones, raw.Value.Data, raw.Value.Info);
    }

    /// <summary>
    ///     Plans the sheathed placement from the model's bytes. The transforms apply to geometry the extractor returns
    ///     in model space (a TES4-era model's root transform included), so each starts with the inverse of the root.
    /// </summary>
    internal static NpcWeaponCompositionPlan CreatePlan(WeaponVisual weapon,
        IReadOnlyDictionary<string, Matrix4x4> bones, byte[] data, NifInfo info)
    {
        ArgumentNullException.ThrowIfNull(weapon);
        ArgumentNullException.ThrowIfNull(bones);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(info);
        var meshPath = weapon.MeshPath ?? weapon.EditorId ?? "?";
        if (!TryReadHierarchy(data, info, out var root, out var children, out var hierarchyReason))
        {
            // Ours: a model whose one root BMT cannot read is omitted with the reason.
            return Omitted(weapon, $"{hierarchyReason} for {meshPath}");
        }

        if (HasSkinnedShape(data, info))
        {
            return Omitted(weapon, $"the game never attaches a skinned weapon model (004799E4): {meshPath}");
        }

        var rootLocal = LocalTransform(data, info, root);
        if (!Matrix4x4.Invert(rootLocal, out var inverseRoot))
        {
            return Omitted(weapon, $"the weapon root's transform cannot be inverted for {meshPath}");
        }

        var rootScale = new Vector3(rootLocal.M11, rootLocal.M12, rootLocal.M13).Length();
        var parent = NifBlockParsers.ReadParentNodeExtraData(data, info.Blocks[root], info);
        if (!string.IsNullOrWhiteSpace(parent) && TryFindExact(bones, parent, out var parentWorld))
        {
            return CreateSheathedPlan(weapon, data, info, root, children, inverseRoot, rootScale, parent,
                parentWorld, ResolveStorage(weapon.WeaponType, parent, parentWorld, rootScale, bones));
        }

        // INFERRED (see the class summary): the type's sheath node first, then the slot's node, then the actor root.
        var fallback = SheathNodeName(weapon.WeaponType);
        string? follow = fallback;
        if (!TryFindExact(bones, fallback, out var fallbackWorld))
        {
            fallback = weapon.WeaponType == WeaponType.TwoHandRifle ? BowFallbackNodeName : WeaponFallbackNodeName;
            follow = fallback;
            if (!TryFindExact(bones, fallback, out fallbackWorld))
            {
                if (!bones.TryGetValue(NifGeometryExtractor.RootTransformKey, out fallbackWorld))
                {
                    return Omitted(weapon,
                        $"no Prn parent '{parent ?? "(none)"}', no sheath or '{fallback}' node and no actor root " +
                        $"for {meshPath}");
                }

                fallback = NifGeometryExtractor.RootTransformKey;
                follow = null;
            }
        }

        Log.Warn("Oblivion weapon '{0}': no usable Prn parent '{1}'; the whole model hangs from '{2}'", meshPath,
            parent ?? "(none)", fallback);
        var storage = ResolveStorage(weapon.WeaponType, fallback, fallbackWorld, rootScale, bones);
        return new NpcWeaponCompositionPlan
        {
            WeaponVisual = weapon,
            MainAttachmentTransform =
                inverseRoot * ResolveRootLocalOn(fallback, weapon.WeaponType, rootScale) * fallbackWorld,
            AttachmentNodeName = fallback,
            AttachmentSourceLabel = " (Oblivion: no usable Prn parent, the whole model on the fallback node)",
            FollowBoneName = follow,
            OblivionWeaponStorage = storage,
            UnsplitScabbardShapes = storage is not null && TryFindScabbard(data, info, root, children, out var scb, out _)
                ? CollectShapes(info, scb, children)
                : null,
            IsOblivionSheathed = true
        };
    }

    /// <summary>The sheath node 00656270 works on for a type: SideWeapon for one-hand types, else BackWeapon.</summary>
    /// <param name="oblivionWeaponType">The scanner's Oblivion type (OneHandMelee is WEAP types 0 and 2).</param>
    internal static string SheathNodeName(WeaponType oblivionWeaponType) =>
        oblivionWeaponType == WeaponType.OneHandMelee ? SideSheathNodeName : BackSheathNodeName;

    /// <summary>
    ///     The root's local transform on <paramref name="node" />: the sheathed turns only on the type's sheath node
    ///     (INFERRED, see the class summary), else the reset alone (the root's own scale).
    /// </summary>
    /// <param name="node">The node the model hangs on.</param>
    /// <param name="oblivionWeaponType">The scanner's Oblivion type.</param>
    /// <param name="rootScale">The model root's authored uniform scale.</param>
    internal static Matrix4x4 ResolveRootLocalOn(string node, WeaponType oblivionWeaponType, float rootScale) =>
        string.Equals(node, SheathNodeName(oblivionWeaponType), StringComparison.Ordinal)
            ? ResolveSheathedRootLocal(oblivionWeaponType, rootScale)
            : Matrix4x4.CreateScale(rootScale);

    /// <summary>
    ///     The weapon root's local transform on its sheath node: the root's own scale (the setter's reset writes
    ///     rotation and translation only), then for a staff a half turn about X, for a bow a turn of 0.116465814 rad
    ///     about X and the translation (0, 26.726, 0); every other type keeps the identity and zero translation.
    /// </summary>
    /// <param name="oblivionWeaponType">The scanner's Oblivion type: TwoHandHandle a staff, TwoHandRifle a bow.</param>
    /// <param name="rootScale">The model root's authored uniform scale.</param>
    internal static Matrix4x4 ResolveSheathedRootLocal(WeaponType oblivionWeaponType, float rootScale)
    {
        var scale = Matrix4x4.CreateScale(rootScale);
        return oblivionWeaponType switch
        {
            WeaponType.TwoHandHandle => scale * GamebryoXTurn(StaffSheathedXTurnRadians),
            WeaponType.TwoHandRifle => scale * GamebryoXTurn(BowSheathedXTurnRadians) *
                                       Matrix4x4.CreateTranslation(0f, BowSheathedYOffset, 0f),
            _ => scale
        };
    }

    /// <summary>
    ///     Extracts the placed blade (the model less its scabbard) and the placed scabbard; either is null when it has
    ///     no geometry or the plan places none.
    /// </summary>
    internal static (NifRenderableModel? Blade, NifRenderableModel? Scabbard) ExtractPlacedModels(
        NpcWeaponCompositionPlan plan, byte[] data, NifInfo info, NifTextureResolver textureResolver)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(textureResolver);
        if (plan.MainAttachmentTransform is not { } bladeTransform)
        {
            return (null, null);
        }

        var blade = NifGeometryExtractor.Extract(data, info, textureResolver,
            excludeBlockIndices: plan.MainWeaponExcludedShapes);
        if (blade is { HasGeometry: true })
        {
            NpcRenderHelpers.TransformModel(blade, bladeTransform);
        }
        else
        {
            blade = null;
        }

        if (plan.ScabbardShapeIndices is not { Count: > 0 } scabbardShapes ||
            plan.ScabbardAttachmentTransform is not { } scabbardTransform)
        {
            return (blade, null);
        }

        var otherShapes = NpcSkinningResolver.FindShapeBlockIndices(data, info);
        otherShapes.ExceptWith(scabbardShapes);
        var scabbard = NifGeometryExtractor.Extract(data, info, textureResolver, excludeBlockIndices: otherShapes);
        if (scabbard is not { HasGeometry: true })
        {
            return (blade, null);
        }

        NpcRenderHelpers.TransformModel(scabbard, scabbardTransform);
        return (blade, scabbard);
    }

    private static NpcWeaponCompositionPlan CreateSheathedPlan(WeaponVisual weapon, byte[] data, NifInfo info,
        int root, Dictionary<int, List<int>> children, Matrix4x4 inverseRoot, float rootScale, string parent,
        Matrix4x4 parentWorld, OblivionWeaponStorageBinding? storage)
    {
        var bladeTransform = inverseRoot * ResolveRootLocalOn(parent, weapon.WeaponType, rootScale) * parentWorld;
        HashSet<int>? scabbardShapes = null;
        Matrix4x4? scabbardTransform = null;
        if (TryFindScabbard(data, info, root, children, out var scabbard, out var scabbardModelWorld))
        {
            scabbardShapes = CollectShapes(info, scabbard, children);
            // AttachChild (0070AF00 -> 007074B0) detaches the scabbard from the model and changes only its parent:
            // its local transform, relative to its old parent in the model, is now relative to the Prn node.
            if (scabbardShapes.Count > 0 && Matrix4x4.Invert(scabbardModelWorld, out var inverseScabbard))
            {
                scabbardTransform = inverseScabbard * LocalTransform(data, info, scabbard) * parentWorld;
            }
        }

        var split = scabbardShapes is { Count: > 0 } ? scabbardShapes : null;
        return new NpcWeaponCompositionPlan
        {
            WeaponVisual = weapon,
            MainAttachmentTransform = bladeTransform,
            AttachmentNodeName = parent,
            AttachmentSourceLabel = " (Oblivion: sheathed on the model's Prn node)",
            MainWeaponExcludedShapes = split,
            ScabbardShapeIndices = split,
            ScabbardAttachmentTransform = scabbardTransform,
            OblivionWeaponStorage = storage,
            FollowBoneName = parent,
            IsOblivionSheathed = true
        };
    }

    /// <summary>00656270 moves the type's sheath child to the hand, clearing the stored bow/staff adjustment.</summary>
    private static OblivionWeaponStorageBinding? ResolveStorage(WeaponType type, string parent, Matrix4x4 parentWorld,
        float rootScale, IReadOnlyDictionary<string, Matrix4x4> bones)
    {
        var hand = type == WeaponType.TwoHandRifle ? BowFallbackNodeName : WeaponFallbackNodeName;
        if (!string.Equals(parent, SheathNodeName(type), StringComparison.Ordinal) || !TryFindExact(bones, hand, out _))
        {
            return null;
        }

        // ExtractPlacedModels already replaced the authored root with this stored world. Drawing restores only its scale.
        var storedRoot = ResolveSheathedRootLocal(type, rootScale) * parentWorld;
        return Matrix4x4.Invert(storedRoot, out var toRoot)
            ? new OblivionWeaponStorageBinding(hand, toRoot * Matrix4x4.CreateScale(rootScale))
            : null;
    }

    /// <summary>Whether any shape of the model has a skin instance.</summary>
    private static bool HasSkinnedShape(byte[] data, NifInfo info)
    {
        foreach (var block in info.Blocks)
        {
            if (NifSceneGraphWalker.ShapeTypes.Contains(block.TypeName) &&
                NifSceneGraphBlockReader.ParseShapeSkinInstanceRef(data, block, info.BsVersion, info.BinaryVersion,
                    info.IsBigEndian, info.HasInlineStrings) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Reads every node's child list and the model's one root (an object no node lists), as the shield's route
    ///     does: a malformed list, an invalid child reference or more than one root is refused.
    /// </summary>
    private static bool TryReadHierarchy(byte[] data, NifInfo info, out int root,
        out Dictionary<int, List<int>> children, out string reason)
    {
        root = -1;
        children = new Dictionary<int, List<int>>();
        var objects = info.Blocks.Where(static block => NifSceneGraphWalker.NodeTypes.Contains(block.TypeName) ||
                                                        NifSceneGraphWalker.ShapeTypes.Contains(block.TypeName))
            .ToArray();
        var referenced = new HashSet<int>();
        foreach (var node in objects.Where(static block => NifSceneGraphWalker.NodeTypes.Contains(block.TypeName)))
        {
            var list = NifSceneGraphBlockReader.ParseNodeChildren(data, node, info.BsVersion, info.BinaryVersion,
                info.IsBigEndian, info.HasInlineStrings, preserveNullSlots: true);
            if (list == null)
            {
                reason = "malformed weapon hierarchy";
                return false;
            }

            var kept = new List<int>(list.Count);
            foreach (var child in list)
            {
                if (child < -1 || child >= info.Blocks.Count || child == node.Index)
                {
                    reason = "invalid weapon child reference";
                    return false;
                }

                if (child >= 0)
                {
                    referenced.Add(child);
                    kept.Add(child);
                }
            }

            children[node.Index] = kept;
        }

        var roots = objects.Where(block => !referenced.Contains(block.Index)).ToArray();
        if (roots.Length != 1)
        {
            reason = "no unambiguous weapon root";
            return false;
        }

        root = roots[0].Index;
        reason = string.Empty;
        return true;
    }

    /// <summary>
    ///     The first object named exactly "Scb" below the root, depth first with each node's children in order (the
    ///     order of the NiNode name lookup 0070AC00), and its world transform inside the model. The root itself is
    ///     never the scabbard.
    /// </summary>
    private static bool TryFindScabbard(byte[] data, NifInfo info, int root, Dictionary<int, List<int>> children,
        out int scabbard, out Matrix4x4 modelWorld)
    {
        var visited = new HashSet<int> { root };
        var stack = new Stack<(int Block, Matrix4x4 World)>();
        stack.Push((root, LocalTransform(data, info, root)));
        while (stack.Count > 0)
        {
            var (block, world) = stack.Pop();
            if (block != root &&
                string.Equals(NifBlockParsers.ReadBlockName(data, info.Blocks[block], info), ScabbardName,
                    StringComparison.Ordinal))
            {
                scabbard = block;
                modelWorld = world;
                return true;
            }

            if (!children.TryGetValue(block, out var list))
            {
                continue;
            }

            // Pushed in reverse so the first child is visited first (pre-order, children in stored order).
            for (var index = list.Count - 1; index >= 0; index--)
            {
                var child = list[index];
                if (IsObject(info, child) && visited.Add(child))
                {
                    stack.Push((child, LocalTransform(data, info, child) * world));
                }
            }
        }

        scabbard = -1;
        modelWorld = Matrix4x4.Identity;
        return false;
    }

    private static HashSet<int> CollectShapes(NifInfo info, int top, Dictionary<int, List<int>> children)
    {
        var shapes = new HashSet<int>();
        var visited = new HashSet<int>();
        var pending = new Stack<int>();
        pending.Push(top);
        while (pending.Count > 0)
        {
            var block = pending.Pop();
            if (!visited.Add(block))
            {
                continue;
            }

            if (NifSceneGraphWalker.ShapeTypes.Contains(info.Blocks[block].TypeName))
            {
                shapes.Add(block);
            }

            if (children.TryGetValue(block, out var list))
            {
                foreach (var child in list)
                {
                    pending.Push(child);
                }
            }
        }

        return shapes;
    }

    private static bool IsObject(NifInfo info, int block) =>
        NifSceneGraphWalker.NodeTypes.Contains(info.Blocks[block].TypeName) ||
        NifSceneGraphWalker.ShapeTypes.Contains(info.Blocks[block].TypeName);

    private static Matrix4x4 LocalTransform(byte[] data, NifInfo info, int block) =>
        NifBlockParsers.ParseNiAVObjectTransform(data, info.Blocks[block], info.BsVersion, info.BinaryVersion,
            info.IsBigEndian, info.HasInlineStrings);

    /// <summary>The skeleton node of exactly this name (the game's lookup is case-sensitive).</summary>
    private static bool TryFindExact(IReadOnlyDictionary<string, Matrix4x4> bones, string name, out Matrix4x4 world)
    {
        foreach (var (candidate, transform) in bones)
        {
            if (string.Equals(candidate, name, StringComparison.Ordinal))
            {
                world = transform;
                return true;
            }
        }

        world = default;
        return false;
    }

    /// <summary>
    ///     0070FD30's X turn, rows (1 0 0 / 0 c s / 0 -s c), stored transposed as ParseNiAVObjectTransform stores a
    ///     NiMatrix3 for the row-vector convention.
    /// </summary>
    private static Matrix4x4 GamebryoXTurn(float radians)
    {
        var cosine = MathF.Cos(radians);
        var sine = MathF.Sin(radians);
        return new Matrix4x4(
            1f, 0f, 0f, 0f,
            0f, cosine, -sine, 0f,
            0f, sine, cosine, 0f,
            0f, 0f, 0f, 1f);
    }

    private static NpcWeaponCompositionPlan Omitted(WeaponVisual weapon, string reason) => new()
    {
        WeaponVisual = weapon,
        AttachmentOmitReason = reason,
        IsOblivionSheathed = true
    };
}
