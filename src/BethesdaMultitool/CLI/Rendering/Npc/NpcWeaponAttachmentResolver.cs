using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>
///     Weapon and equipment attachment node resolution, holster pose loading,
///     and attachment transform computation.
/// </summary>
internal static class NpcWeaponAttachmentResolver
{
    /// <summary>The hand-to-hand Holster animation, relative to the skeleton's folder.</summary>
    internal const string HandToHandHolsterKf = "h2hholster.kf";

    private static readonly Logger Log = Logger.Instance;

    internal static bool TryResolveWeaponAttachmentNode(
        WeaponVisual weaponVisual,
        out string attachmentNodeName,
        out string? omitReason)
    {
        if (!string.IsNullOrWhiteSpace(weaponVisual.EmbeddedWeaponNode))
        {
            attachmentNodeName = weaponVisual.EmbeddedWeaponNode.Trim();
            omitReason = null;
            return true;
        }

        if (weaponVisual.IsEmbeddedWeapon)
        {
            attachmentNodeName = "";
            omitReason =
                $"embedded weapon '{weaponVisual.EditorId ?? weaponVisual.MeshPath ?? "?"}' has no attachment node";
            return false;
        }

        attachmentNodeName = "Weapon";
        omitReason = null;
        return true;
    }

    /// <summary>
    ///     <paramref name="attachmentNodeName" /> describes the mount for logs; <paramref name="followBoneName" /> is the
    ///     skeleton node the placement was computed from, which the weapon follows during an idle.
    /// </summary>
    internal static bool TryResolveEquippedWeaponAttachmentTransform(
        WeaponVisual weaponVisual,
        Dictionary<string, Matrix4x4> idleBoneTransforms,
        string? skeletonNifPath,
        MeshArchiveSet meshArchives,
        out string attachmentNodeName,
        out string followBoneName,
        out Matrix4x4 attachmentTransform,
        out string? omitReason)
    {
        if (weaponVisual.WeaponType == WeaponType.HandToHandMelee &&
            TryResolveHandToHandHolsterAttachmentTransform(
                idleBoneTransforms,
                skeletonNifPath,
                meshArchives,
                out attachmentNodeName,
                out followBoneName,
                out attachmentTransform,
                out omitReason))
        {
            return true;
        }

        var resolved = TryResolveEquippedWeaponAttachmentTransform(
            weaponVisual,
            idleBoneTransforms,
            out attachmentNodeName,
            out attachmentTransform,
            out omitReason);
        followBoneName = attachmentNodeName;
        return resolved;
    }

    internal static bool TryResolveEquippedWeaponAttachmentTransform(
        WeaponVisual weaponVisual,
        Dictionary<string, Matrix4x4> idleBoneTransforms,
        out string attachmentNodeName,
        out Matrix4x4 attachmentTransform,
        out string? omitReason)
    {
        attachmentNodeName = string.Empty;
        attachmentTransform = default;

        if (weaponVisual.IsEmbeddedWeapon && string.IsNullOrWhiteSpace(weaponVisual.EmbeddedWeaponNode))
        {
            omitReason =
                $"embedded weapon '{weaponVisual.EditorId ?? weaponVisual.MeshPath ?? "?"}' has no attachment node";
            return false;
        }

        var candidates = new List<string>(4);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddCandidate(string? candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return;
            }

            var trimmed = candidate.Trim();
            if (seen.Add(trimmed))
            {
                candidates.Add(trimmed);
            }
        }

        AddCandidate(weaponVisual.EmbeddedWeaponNode);
        AddCandidate("Weapon");
        AddCandidate("Bip01 R Hand");
        AddCandidate("Bip01 R ForeTwist");

        foreach (var candidate in candidates)
        {
            if (idleBoneTransforms.TryGetValue(candidate, out attachmentTransform))
            {
                attachmentNodeName = candidate;
                omitReason = null;
                return true;
            }
        }

        omitReason =
            $"no equipped attachment node in base pose for {weaponVisual.MeshPath ?? weaponVisual.EditorId ?? "?"}";
        return false;
    }

    /// <summary>
    ///     Resolves a rigid equipment parent. TES4 uses the single model root's authored Prn;
    ///     missing metadata or a missing named node is an omission, never a guessed wrist.
    ///     Returns only the parent world transform: callers retain the model-local transform.
    /// </summary>
    internal static bool TryResolveEquipmentAttachmentTransform(
        EquippedItem item,
        byte[] data,
        NifInfo info,
        IReadOnlyDictionary<string, Matrix4x4> idleBoneTransforms,
        out string attachmentNodeName,
        out Matrix4x4 attachmentTransform,
        out string? omitReason)
    {
        if (item.AttachmentMode != EquipmentAttachmentMode.AuthoredParentRigid)
        {
            return TryResolveEquipmentAttachmentTransform(item, idleBoneTransforms,
                out attachmentNodeName, out attachmentTransform, out omitReason);
        }

        attachmentNodeName = string.Empty;
        attachmentTransform = default;
        var objects = info.Blocks.Where(block => NifSceneGraphWalker.NodeTypes.Contains(block.TypeName) ||
            NifSceneGraphWalker.ShapeTypes.Contains(block.TypeName)).ToArray();
        var referencedChildren = new HashSet<int>();
        foreach (var node in objects.Where(block => NifSceneGraphWalker.NodeTypes.Contains(block.TypeName)))
        {
            var children = NifSceneGraphBlockReader.ParseNodeChildren(data, node, info.BsVersion,
                info.BinaryVersion, info.IsBigEndian, info.HasInlineStrings, preserveNullSlots: true);
            if (children == null)
            {
                omitReason = $"malformed authored equipment hierarchy for {item.MeshPath}";
                return false;
            }

            foreach (var child in children)
            {
                if (child < -1 || child >= info.Blocks.Count || child == node.Index)
                {
                    omitReason = $"invalid authored equipment child reference for {item.MeshPath}";
                    return false;
                }

                if (child >= 0)
                {
                    referencedChildren.Add(child);
                }
            }
        }

        var roots = objects.Where(node => !referencedChildren.Contains(node.Index)).ToArray();
        if (roots.Length != 1)
        {
            omitReason = $"no unambiguous authored equipment root for {item.MeshPath}";
            return false;
        }

        var parent = NifBlockParsers.ReadParentNodeExtraData(data, roots[0], info);
        if (string.IsNullOrWhiteSpace(parent))
        {
            omitReason = $"missing or malformed authored Prn for {item.MeshPath}";
            return false;
        }

        // NiNode name lookup (0070AC00 -> 007073F0) compares bytes case-sensitively.
        // Other consumers use a case-insensitive dictionary, so do not use its comparer here.
        foreach (var (name, transform) in idleBoneTransforms)
        {
            if (!string.Equals(name, parent, StringComparison.Ordinal))
            {
                continue;
            }

            // Oblivion 00479288 calls NiNode slot +84 (0070AF00); its parent setter
            // 007074B0 changes only the parent pointer. Do not cancel/reapply root rotation.
            attachmentNodeName = parent;
            attachmentTransform = transform;
            omitReason = null;
            return true;
        }

        omitReason = $"authored parent '{parent}' is absent from the base pose for {item.MeshPath}";
        return false;
    }

    internal static bool TryResolveEquipmentAttachmentTransform(
        EquippedItem item,
        IReadOnlyDictionary<string, Matrix4x4> idleBoneTransforms,
        out string attachmentNodeName,
        out Matrix4x4 attachmentTransform,
        out string? omitReason)
    {
        attachmentNodeName = string.Empty;
        attachmentTransform = default;

        string[] candidates = item.AttachmentMode switch
        {
            EquipmentAttachmentMode.LeftWristRigid => ["Bip01 L ForeTwist", "Bip01 L Forearm", "Bip01 L Hand"],
            EquipmentAttachmentMode.RightWristRigid => ["Bip01 R ForeTwist", "Bip01 R Forearm", "Bip01 R Hand"],
            _ => []
        };

        foreach (var candidate in candidates)
        {
            if (!idleBoneTransforms.TryGetValue(candidate, out attachmentTransform))
            {
                continue;
            }

            attachmentNodeName = candidate;
            omitReason = null;
            return true;
        }

        omitReason = $"no wrist attachment node in base pose for {item.MeshPath}";
        return false;
    }

    /// <summary>
    ///     The engine's hand-to-hand mount (New Vegas X360 2010-08-22, Read): MiddleHighProcess::ReparentWeapon 0x827337C8
    ///     plays the Holster group for a holstered weapon (Equip when drawn) and moves the skeleton's Weapon node under the
    ///     bone named by that animation's "prn:" text key (TESAnimGroup::LoadAnimGroup 0x82430808); the animation's Weapon
    ///     track then poses it. BipedAnim::LoadAndAttachAddOn 0x822FA918 resets the weapon model root's rotation and
    ///     translation, so the model sits in the Weapon node's frame. Every _male hand-to-hand KF names Bip01 R ForeTwist
    ///     and puts Weapon at (29.29, 0, -6.499) with no turn; the fists are authored for that frame (PowerFistRigid:0 at
    ///     (-29.293, 0, 6.499)). An NPC out of combat is holstered, so this reads h2hholster.kf at its last key.
    /// </summary>
    internal static bool TryResolveHandToHandHolsterAttachmentTransform(
        IReadOnlyDictionary<string, Matrix4x4> idleBoneTransforms,
        string? skeletonNifPath,
        MeshArchiveSet meshArchives,
        out string attachmentNodeName,
        out string followBoneName,
        out Matrix4x4 attachmentTransform,
        out string? omitReason)
    {
        attachmentNodeName = string.Empty;
        followBoneName = string.Empty;
        attachmentTransform = default;
        if (skeletonNifPath == null)
        {
            omitReason = "missing skeleton for hand-to-hand attachment";
            return false;
        }

        var skelRaw = NpcMeshHelpers.LoadNifRawFromBsa(skeletonNifPath, meshArchives);
        if (skelRaw == null)
        {
            omitReason = $"failed to load skeleton '{skeletonNifPath}' for hand-to-hand attachment";
            return false;
        }

        var parentBone = NpcSkeletonLoader.TryLoadSequenceParentBoneName(skeletonNifPath, meshArchives,
            HandToHandHolsterKf);
        var holsterOverrides = NpcSkeletonLoader.LoadNamedAnimationOverrides(skeletonNifPath, meshArchives,
            HandToHandHolsterKf, true);
        if (string.IsNullOrWhiteSpace(parentBone) ||
            holsterOverrides == null ||
            !holsterOverrides.TryGetValue("Weapon", out var weaponPose) ||
            !idleBoneTransforms.TryGetValue(parentBone, out var parentWorldTransform) ||
            !NpcSkeletonLoader.TryReadNodeLocalTransform(skelRaw.Value.Data, skelRaw.Value.Info, "Weapon",
                out var bindLocalWeaponTransform))
        {
            omitReason = $"no {HandToHandHolsterKf} prn: bone with a Weapon pose for skeleton '{skeletonNifPath}'";
            return false;
        }

        attachmentTransform = NpcSkeletonLoader.ApplyPoseOverride(bindLocalWeaponTransform, weaponPose) *
                              parentWorldTransform;
        attachmentNodeName = $"Weapon via {parentBone} ({HandToHandHolsterKf})";
        followBoneName = parentBone;
        omitReason = null;
        return true;
    }

    /// <summary>
    ///     Loads the weapon holster animation KF and computes skeleton bone transforms with it
    ///     layered over the base idle animation.
    /// </summary>
    internal static WeaponHolsterPose? LoadWeaponHolsterPose(
        string? skeletonNifPath,
        MeshArchiveSet meshArchives,
        string holsterProfileKey,
        bool usePowerArmorHolster,
        string? attachmentPoseKfPath = null)
    {
        var kfRelPath = attachmentPoseKfPath ??
                        BuildHolsterKfRelPath(holsterProfileKey, usePowerArmorHolster);
        return LoadWeaponAttachmentPose(
            skeletonNifPath,
            meshArchives,
            kfRelPath,
            false,
            attachmentPoseKfPath == null ? "holster" : "game-native attachment");
    }

    internal static WeaponHolsterPose? LoadWeaponAttachmentPose(
        string? skeletonNifPath,
        MeshArchiveSet meshArchives,
        string kfRelPath,
        bool sampleLastKeyframe,
        string poseLabel)
    {
        if (skeletonNifPath == null)
            return null;

        var skelDir = NpcSkeletonLoader.ResolveSkeletonDirectory(skeletonNifPath);
        var kfPath = skelDir + kfRelPath;

        var kfRaw = NpcMeshHelpers.LoadNifRawFromBsa(kfPath, meshArchives, true);

        // Female-to-male fallback (same pattern as base idle loading)
        if (kfRaw == null && skelDir.Contains("_female", StringComparison.OrdinalIgnoreCase))
        {
            var malePath = skelDir.Replace("_female", "_male", StringComparison.OrdinalIgnoreCase) + kfRelPath;
            kfRaw = NpcMeshHelpers.LoadNifRawFromBsa(malePath, meshArchives, true);
        }

        if (kfRaw == null)
            return null;

        var attachmentOverrides = NifAnimationParser.ParseIdlePoseOverrides(
            kfRaw.Value.Data,
            kfRaw.Value.Info,
            sampleLastKeyframe);
        if (attachmentOverrides == null || attachmentOverrides.Count == 0)
            return null;

        // Load skeleton and base idle overrides, then layer holster overrides on top.
        var skelRaw = NpcMeshHelpers.LoadNifRawFromBsa(skeletonNifPath, meshArchives);
        if (skelRaw == null)
            return null;

        var baseIdle = NpcSkeletonLoader.LoadIdleAnimationOverrides(skeletonNifPath, meshArchives, skelRaw);
        var merged = NpcSkeletonLoader.MergePoseOverrides(baseIdle, attachmentOverrides);

        Log.Debug("Weapon {0} KF '{1}': {2} overrides ({3} base + {4} anim)",
            poseLabel, kfRelPath, merged.Count, baseIdle?.Count ?? 0, attachmentOverrides.Count);
        var parentOverrideBone = NpcSkeletonLoader.TryParseSequenceParentBoneName(kfRaw.Value.Info);
        if (parentOverrideBone != null)
        {
            Log.Debug("Weapon {0} KF '{1}': parent override '{2}'", poseLabel, kfRelPath, parentOverrideBone);
        }

        return new WeaponHolsterPose(
            NifGeometryExtractor.ExtractNamedBoneTransforms(
                skelRaw.Value.Data,
                skelRaw.Value.Info,
                merged),
            attachmentOverrides,
            skelRaw.Value.Data,
            skelRaw.Value.Info,
            parentOverrideBone);
    }

    internal static Matrix4x4? ResolveWeaponHolsterAttachmentTransform(
        IReadOnlyDictionary<string, Matrix4x4> worldTransforms,
        IReadOnlyDictionary<string, NifAnimationParser.AnimPoseOverride> holsterOverrides,
        byte[] skeletonData,
        NifInfo skeletonInfo,
        string attachmentNodeName,
        string? parentOverrideBone,
        IReadOnlyDictionary<string, Matrix4x4>? parentWorldTransforms = null)
    {
        worldTransforms.TryGetValue(attachmentNodeName, out var defaultWorldTransform);

        if (string.IsNullOrWhiteSpace(parentOverrideBone) ||
            !holsterOverrides.TryGetValue(attachmentNodeName, out var attachmentOverride) ||
            !NpcSkeletonLoader.TryReadNodeLocalTransform(skeletonData, skeletonInfo, attachmentNodeName,
                out var bindLocalTransform))
        {
            return worldTransforms.ContainsKey(attachmentNodeName)
                ? defaultWorldTransform
                : null;
        }

        var parentTransforms = parentWorldTransforms ?? worldTransforms;
        if (!parentTransforms.TryGetValue(parentOverrideBone, out var parentWorldTransform))
        {
            return worldTransforms.ContainsKey(attachmentNodeName)
                ? defaultWorldTransform
                : null;
        }

        return NpcSkeletonLoader.ApplyPoseOverride(bindLocalTransform, attachmentOverride) * parentWorldTransform;
    }

    internal static Matrix4x4? ResolveWeaponHolsterAttachmentTransform(
        WeaponHolsterPose holsterPose,
        string attachmentNodeName)
    {
        return ResolveWeaponHolsterAttachmentTransform(
            holsterPose.WorldTransforms,
            holsterPose.HolsterOverrides,
            holsterPose.SkeletonData,
            holsterPose.SkeletonInfo,
            attachmentNodeName,
            holsterPose.ParentOverrideBone);
    }

    /// <summary>
    ///     The bone a holstered or mounted rigid weapon follows: the holster KF's prn: bone when that KF overrides the
    ///     attachment node (as ResolveWeaponHolsterAttachmentTransform places it), else the node.
    /// </summary>
    internal static string? ResolveHolsterFollowBoneName(string? parentOverrideBone,
        IReadOnlyDictionary<string, NifAnimationParser.AnimPoseOverride>? holsterOverrides,
        string? attachmentNodeName)
    {
        if (string.IsNullOrWhiteSpace(attachmentNodeName))
        {
            return null;
        }

        return !string.IsNullOrWhiteSpace(parentOverrideBone) &&
               holsterOverrides?.ContainsKey(attachmentNodeName) == true
            ? parentOverrideBone
            : attachmentNodeName;
    }

    internal static string BuildHolsterKfRelPath(string holsterProfileKey, bool usePowerArmorHolster)
    {
        return usePowerArmorHolster
            ? $"PA{holsterProfileKey}Holster.kf"
            : $"{holsterProfileKey}Holster.kf";
    }

    internal static bool HasPowerArmorTorso(IEnumerable<EquippedItem>? equippedItems)
    {
        if (equippedItems == null)
        {
            return false;
        }

        foreach (var item in equippedItems)
        {
            if ((item.BipedFlags & 0x04) != 0 && item.IsPowerArmor)
            {
                return true;
            }
        }

        return false;
    }

    internal sealed record WeaponHolsterPose(
        Dictionary<string, Matrix4x4> WorldTransforms,
        Dictionary<string, NifAnimationParser.AnimPoseOverride> HolsterOverrides,
        byte[] SkeletonData,
        NifInfo SkeletonInfo,
        string? ParentOverrideBone);
}
