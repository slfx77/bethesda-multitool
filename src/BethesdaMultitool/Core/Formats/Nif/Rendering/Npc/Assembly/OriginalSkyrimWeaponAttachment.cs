using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Prepares original Skyrim's rigid, sheathed Prn weapon hierarchy and independently parented scabbard.</summary>
internal static class OriginalSkyrimWeaponAttachment
{
    /// <summary>Resolves the original TESV subtype mount without loading a Fallout holster animation.</summary>
    /// <exception cref="NotSupportedException">The subtype or attachment mode has no supported sheathed presentation.</exception>
    internal static NpcWeaponCompositionPlan CreatePlan(WeaponVisual weapon, NpcSkeletonComposition? skeleton)
    {
        if (weapon.AttachmentMode != WeaponAttachmentMode.HolsterPose)
        {
            throw new NotSupportedException("Original Skyrim weapon preparation requires the sheathed preview state.");
        }
        var mount = ResolveSheathedNode(weapon.SkyrimWeaponType);
        var found = skeleton?.WeaponAttachmentBones?.TryGetValue(mount, out _) == true;
        return new NpcWeaponCompositionPlan
        {
            WeaponVisual = weapon,
            AttachmentNodeName = mount,
            AttachmentSourceLabel = " (original Skyrim authored sheathed mount)",
            MainAttachmentTransform = found ? skeleton!.WeaponAttachmentBones![mount] : null,
            AttachmentOmitReason = found ? null : $"Original Skyrim skeleton has no exact '{mount}' mount."
        };
    }

    /// <summary>Returns the subtype's original sheathed mount; drawn, staff, crossbow and unrecognized policies remain explicit gaps.</summary>
    /// <exception cref="NotSupportedException">The subtype has no prepared sheathed rigid policy.</exception>
    internal static string ResolveSheathedNode(OriginalSkyrimWeaponType? type) => type switch
    {
        // TESV WeaponUtils::GetWeaponBoneName 004ED890 and FixedStrings 004A53FC..004A545C.
        OriginalSkyrimWeaponType.OneHandSword => "WeaponSword",
        OriginalSkyrimWeaponType.OneHandDagger => "WeaponDagger",
        OriginalSkyrimWeaponType.OneHandAxe => "WeaponAxe",
        OriginalSkyrimWeaponType.OneHandMace => "WeaponMace",
        OriginalSkyrimWeaponType.TwoHandSword or OriginalSkyrimWeaponType.TwoHandAxe => "WeaponBack",
        OriginalSkyrimWeaponType.Bow => "WeaponBow",
        _ => throw new NotSupportedException($"Original Skyrim sheathed weapon subtype '{type}' is not prepared.")
    };

    /// <summary>Loads and validates the selected original NIF, preserving authored transforms and source shape identities.</summary>
    /// <exception cref="InvalidDataException">A source or hierarchy is missing or malformed.</exception>
    /// <exception cref="NotSupportedException">The NIF revision, skin, parent metadata or transform semantics are unsupported.</exception>
    internal static void Add(GlbScene scene, NpcWeaponCompositionPlan plan, MeshArchiveSet archives,
        IReadOnlyDictionary<string, int> bones)
    {
        if (plan.AttachmentOmitReason is { } reason)
        {
            throw new NotSupportedException(reason);
        }
        var path = plan.WeaponVisual.MeshPath
            ?? throw new InvalidDataException("Original Skyrim weapon has no model path.");
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(path, archives, skipConversion: true)
            ?? throw new InvalidDataException($"Original Skyrim weapon model is unavailable: {path}");
        var info = raw.Info;
        if (info.IsBigEndian || info.BinaryVersion != 0x14020007 || info.UserVersion != 12 || info.BsVersion != 83)
        {
            throw new NotSupportedException("Weapon model is not the supported original Skyrim LE NIF profile.");
        }
        var extracted = NifExportExtractor.Extract(raw.Data, info);
        Add(scene, raw.Data, info, extracted, path, plan.WeaponVisual.SkyrimWeaponType, bones);
    }

    /// <summary>Attaches one validated rigid hierarchy and moves its optional Scb object directly to the authored mount.</summary>
    /// <exception cref="InvalidDataException">The extracted hierarchy or source identity is invalid.</exception>
    /// <exception cref="NotSupportedException">A skin, alternate parent transform or ambiguous authored mount is present.</exception>
    internal static void Add(GlbScene scene, byte[] data, NifInfo info,
        NifExportExtractor.ExtractedScene extracted, string path, OriginalSkyrimWeaponType? type,
        IReadOnlyDictionary<string, int> bones)
    {
        var mount = ResolveSheathedNode(type);
        if (!bones.TryGetValue(mount, out var attachment) || attachment < 0 || attachment >= scene.Nodes.Count)
        {
            throw new NotSupportedException($"Original Skyrim skeleton has no exact '{mount}' node.");
        }
        var roots = extracted.Nodes.Where(node => node.ParentBlockIndex is null).ToArray();
        if (roots.Length != 1 || !string.Equals(mount, NifBlockParsers.ReadParentNodeExtraData(
                data, info.Blocks[roots[0].BlockIndex], info), StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException($"Original Skyrim weapon requires an unambiguous authored Prn '{mount}' root: {path}");
        }
        if (extracted.MeshParts.Count == 0 || extracted.MeshParts.Any(part => part.Skin is not null))
        {
            throw new NotSupportedException($"Original Skyrim weapon requires visible rigid geometry: {path}");
        }
        if (extracted.Nodes.Count(node => IsScabbard(node.Name)) +
            extracted.MeshParts.Count(part => IsScabbard(part.Name)) > 1)
        {
            throw new NotSupportedException("Original Skyrim weapon contains ambiguous Scb objects.");
        }
        foreach (var node in extracted.Nodes)
        {
            ValidateFlags(data, info, node.BlockIndex);
        }
        foreach (var part in extracted.MeshParts)
        {
            ValidateFlags(data, info, part.Submesh.SourceBlockIndex);
        }

        var byBlock = extracted.Nodes.ToDictionary(node => node.BlockIndex);
        var children = extracted.Nodes.Where(node => node.ParentBlockIndex is not null && !IsScabbard(node.Name))
            .ToLookup(node => node.ParentBlockIndex!.Value);
        var ready = new Queue<NifExportExtractor.ExtractedNode>(extracted.Nodes.Where(node =>
            node.ParentBlockIndex is null || IsScabbard(node.Name)));
        var ordered = new List<NifExportExtractor.ExtractedNode>(extracted.Nodes.Count);
        var seen = new HashSet<int>();
        while (ready.TryDequeue(out var node))
        {
            if (!seen.Add(node.BlockIndex))
            {
                throw new InvalidDataException("Original Skyrim weapon hierarchy contains a cycle.");
            }
            ordered.Add(node);
            foreach (var child in children[node.BlockIndex])
            {
                ready.Enqueue(child);
            }
        }
        if (ordered.Count != extracted.Nodes.Count || extracted.MeshParts.Any(part =>
            part.ParentNodeBlockIndex is not { } parent || !byBlock.ContainsKey(parent)))
        {
            throw new InvalidDataException("Original Skyrim weapon hierarchy has an unresolved parent.");
        }

        var sceneIndices = new Dictionary<int, int>(ordered.Count);
        foreach (var node in ordered)
        {
            var parent = node.ParentBlockIndex is { } parentBlock && !IsScabbard(node.Name)
                ? sceneIndices[parentBlock] : attachment;
            sceneIndices.Add(node.BlockIndex, scene.AddNode(node.Name, parent, node.LocalTransform,
                node.LocalTransform * scene.Nodes[parent].WorldTransform, GlbNodeKind.Attachment,
                sourceBlockIndex: node.BlockIndex));
        }
        foreach (var part in extracted.MeshParts)
        {
            // AttachToParent 00499C25..00499C3E detaches Scb from the model and retains its local transform.
            // ReparentChildrenByName 00793620 likewise changes the parent without rebaking the local transform.
            var parent = IsScabbard(part.Name) ? attachment : sceneIndices[part.ParentNodeBlockIndex!.Value];
            var local = part.ShapeLocalTransform;
            var node = scene.AddNode(part.Name, parent, local, local * scene.Nodes[parent].WorldTransform,
                GlbNodeKind.Attachment, sourceBlockIndex: part.Submesh.SourceBlockIndex);
            var mesh = NpcExportSceneBuilder.CloneSubmesh(part.Submesh);
            mesh.SourceNifPath = path;
            scene.MeshParts.Add(new GlbMeshPart { Name = part.Name, NodeIndex = node, Submesh = mesh });
        }
    }

    /// <summary>Matches the original engine's authored scabbard object name.</summary>
    private static bool IsScabbard(string name) => string.Equals(name, "Scb", StringComparison.Ordinal);

    /// <summary>Rejects missing source objects and alternate parent-transform semantics before scene mutation.</summary>
    private static void ValidateFlags(byte[] data, NifInfo info, int index)
    {
        if (index < 0 || index >= info.Blocks.Count)
        {
            throw new InvalidDataException("Original Skyrim weapon object has no source block identity.");
        }
        var block = info.Blocks[index];
        var offset = block.DataOffset;
        var end = block.DataOffset + block.Size;
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref offset, end, false, info.HasInlineStrings, info.BinaryVersion) ||
            offset + 4 > end)
        {
            throw new InvalidDataException("Invalid original Skyrim weapon transform header.");
        }
        if ((BinaryUtils.ReadUInt32(data, offset, false) & 0x200) != 0)
        {
            throw new NotSupportedException("Original Skyrim weapon uses the alternate parent-transform flag.");
        }
    }
}
