using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Prepares original Skyrim's sheathed Prn hierarchy, rigid scabbards and independently skinned bows.</summary>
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
    /// <exception cref="NotSupportedException">The subtype has no prepared sheathed attachment policy.</exception>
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

    /// <summary>Loads the selected original NIF, retaining rigid or private-skin source transforms and identities.</summary>
    /// <exception cref="InvalidDataException">A source or hierarchy is missing or malformed.</exception>
    /// <exception cref="NotSupportedException">The NIF revision, skin ownership, parent metadata or transform semantics are unsupported.</exception>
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

    /// <summary>Attaches a validated rigid or private-skinned hierarchy and reparents a rigid Scb to its authored mount.</summary>
    /// <exception cref="InvalidDataException">The extracted hierarchy or source identity is invalid.</exception>
    /// <exception cref="NotSupportedException">Skin ownership, an alternate parent transform or the authored mount is unqualified.</exception>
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
        var privateRig = type == OriginalSkyrimWeaponType.Bow;
        if (extracted.MeshParts.Count == 0 || extracted.MeshParts.Any(part => privateRig ? part.Skin is null : part.Skin is not null))
        {
            throw new NotSupportedException($"Original Skyrim weapon requires complete {(privateRig ? "private skinned" : "rigid")} geometry: {path}");
        }
        if (privateRig) _ = ReadPrivateProject(data, info, roots[0].BlockIndex);
        if (extracted.Nodes.Count(node => IsScabbard(node.Name)) +
            extracted.MeshParts.Count(part => IsScabbard(part.Name)) > (privateRig ? 0 : 1))
        {
            throw new NotSupportedException("Original Skyrim weapon contains ambiguous Scb objects.");
        }
        foreach (var node in extracted.Nodes)
        {
            ValidateFlags(data, info, node.BlockIndex, privateRig);
        }
        foreach (var part in extracted.MeshParts)
        {
            ValidateFlags(data, info, part.Submesh.SourceBlockIndex, privateRig);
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

        var privateBones = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (privateRig)
        {
            var names = ordered.Select(node => node.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (names.Count != ordered.Count || extracted.MeshParts.Any(part =>
                part.Skin!.BoneNames.Any(name => !names.Contains(name))))
                throw new InvalidDataException("The bow skin must resolve uniquely within its own NIF hierarchy.");
        }
        var sceneIndices = new Dictionary<int, int>(ordered.Count);
        foreach (var node in ordered)
        {
            var parent = node.ParentBlockIndex is { } parentBlock && !IsScabbard(node.Name)
                ? sceneIndices[parentBlock] : attachment;
            sceneIndices.Add(node.BlockIndex, scene.AddNode(node.Name, parent, node.LocalTransform,
                node.LocalTransform * scene.Nodes[parent].WorldTransform, GlbNodeKind.Attachment,
                lookupName: privateRig ? node.Name : null, sourceBlockIndex: node.BlockIndex));
            if (privateRig) privateBones.Add(node.Name, sceneIndices[node.BlockIndex]);
        }
        foreach (var part in extracted.MeshParts)
        {
            if (privateRig)
            {
                NpcExportSceneBuilder.AddSkinnedPart(scene, part, privateBones, path);
                continue;
            }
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

    /// <summary>Resolves the selected bow's own authored project through its root BGED metadata.</summary>
    /// <param name="plan">Borrowed equipment selection identifying the original bow model.</param>
    /// <param name="archives">Borrowed source owner used to resolve the selected model without conversion.</param>
    /// <returns>The normalized authored private-project path; no source lease is transferred.</returns>
    /// <exception cref="InvalidDataException">The model, unique source root or linked behavior metadata cannot be resolved.</exception>
    /// <exception cref="NotSupportedException">The weapon or source metadata is outside the qualified private-bow profile.</exception>
    /// <remarks>Loads through the existing archive owner and extracts the model to identify its root,
    /// so work and temporary storage scale with the full model, not just its extra-data count.
    /// Source loading and extraction failures propagate; this method retains neither the model nor the archive owner.</remarks>
    internal static string ResolvePrivateProject(NpcWeaponCompositionPlan plan, MeshArchiveSet archives)
    {
        if (plan.WeaponVisual.SkyrimWeaponType != OriginalSkyrimWeaponType.Bow)
            throw new NotSupportedException("Only the original sheathed bow has a qualified private character route.");
        var path = plan.WeaponVisual.MeshPath ?? throw new InvalidDataException("The bow has no source model.");
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(path, archives, skipConversion: true)
            ?? throw new InvalidDataException("The selected bow model is unavailable.");
        var roots = NifExportExtractor.Extract(raw.Data, raw.Info).Nodes.Where(node => node.ParentBlockIndex is null).ToArray();
        if (roots.Length != 1) throw new InvalidDataException("The bow has no unique source root.");
        return ReadPrivateProject(raw.Data, raw.Info, roots[0].BlockIndex);
    }

    /// <summary>Reads the original LE nine-byte BSBehaviorGraphExtraData linked from the exact NIF root.</summary>
    /// <param name="data">Borrowed original NIF bytes corresponding to the parsed block metadata.</param>
    /// <param name="info">Borrowed validated NIF header, blocks and string table.</param>
    /// <param name="rootBlock">Exact selected model-root block index.</param>
    /// <returns>The normalized private-project path; input bytes and metadata are not modified or retained.</returns>
    /// <exception cref="InvalidDataException">The root's extra-data extent, references, identity or path is invalid.</exception>
    /// <exception cref="NotSupportedException">The revision, root, BGED ownership or controller requires an unqualified route.</exception>
    /// <exception cref="OverflowException">The parsed root extent cannot be represented as an integer offset.</exception>
    /// <remarks>BGED with ControlsBaseSkeleton=false selects the weapon's private character, not the actor rig.
    /// Visits at most 100 root extra-data references and normalizes one path; work is linear in those references
    /// and path length, with only path-sized additional storage.</remarks>
    internal static string ReadPrivateProject(byte[] data, NifInfo info, int rootBlock)
    {
        if (info.IsBigEndian || info.BinaryVersion != 0x14020007 || info.UserVersion != 12 || info.BsVersion != 83 ||
            (uint)rootBlock >= (uint)info.Blocks.Count)
            throw new NotSupportedException("Private bow metadata requires an original Skyrim LE source root.");
        var root = info.Blocks[rootBlock];
        var offset = root.DataOffset;
        var end = checked(offset + root.Size);
        if (!NifBinaryCursor.SkipName(data, ref offset, end, false, info.HasInlineStrings) || offset + 4 > end)
            throw new InvalidDataException("Invalid bow root extra-data header.");
        var count = BinaryUtils.ReadUInt32(data, offset, false);
        offset += 4;
        if (count > 100 || offset + (long)count * 4 + 4 > end)
            throw new InvalidDataException("Invalid bow root extra-data extent.");
        string? project = null;
        for (var index = 0; index < count; index++, offset += 4)
        {
            var reference = BinaryUtils.ReadInt32(data, offset, false);
            if ((uint)reference >= (uint)info.Blocks.Count)
                throw new InvalidDataException("The bow root has an unresolved extra-data reference.");
            var extra = info.Blocks[reference];
            if (extra.TypeName != "BSBehaviorGraphExtraData") continue;
            if (project is not null || extra.Size != 9 || data[extra.DataOffset + 8] != 0)
                throw new NotSupportedException("The bow requires one private behavior project without base-skeleton control.");
            var nameIndex = BinaryUtils.ReadInt32(data, extra.DataOffset, false);
            var pathIndex = BinaryUtils.ReadInt32(data, extra.DataOffset + 4, false);
            if ((uint)nameIndex >= (uint)info.Strings.Count || info.Strings[nameIndex] != "BGED" ||
                (uint)pathIndex >= (uint)info.Strings.Count)
                throw new InvalidDataException("Invalid bow behavior identity or path.");
            project = Havok2010CharacterProjectResolver.ReferencePath("meshes/", info.Strings[pathIndex]);
        }
        if (BinaryUtils.ReadInt32(data, offset, false) != -1)
            throw new NotSupportedException("A bow root NIF controller requires separate animation ownership.");
        return project ?? throw new NotSupportedException("The bow has no authored private behavior project.");
    }

    /// <summary>Matches the original engine's authored scabbard object name.</summary>
    private static bool IsScabbard(string name) => string.Equals(name, "Scb", StringComparison.Ordinal);

    /// <summary>Rejects missing source objects and alternate parent-transform semantics before scene mutation.</summary>
    private static void ValidateFlags(byte[] data, NifInfo info, int index, bool requireNoController = false)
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
        if (requireNoController && BinaryUtils.ReadInt32(data, offset - 4, false) != -1)
            throw new NotSupportedException("Private bow NIF controllers require separate animation ownership.");
        if ((BinaryUtils.ReadUInt32(data, offset, false) & 0x200) != 0)
        {
            throw new NotSupportedException("Original Skyrim weapon uses the alternate parent-transform flag.");
        }
    }
}
