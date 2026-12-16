using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Prepares original Skyrim's sheathed Prn hierarchy, rigid scabbards, private-skinned bows and culled staffs.</summary>
internal static class OriginalSkyrimWeaponAttachment
{
    /// <summary>Resolves the original TESV subtype mount without loading a Fallout holster animation.</summary>
    /// <remarks>A weapon without a place at rest, such as a crossbow, gives a plan that says why it is left out.</remarks>
    internal static NpcWeaponCompositionPlan CreatePlan(WeaponVisual weapon, NpcSkeletonComposition? skeleton)
    {
        if (weapon.AttachmentMode != WeaponAttachmentMode.HolsterPose)
        {
            return new NpcWeaponCompositionPlan { WeaponVisual = weapon, AttachmentOmitReason = "A drawn weapon is not prepared." };
        }
        if (weapon.SkyrimWeaponType == OriginalSkyrimWeaponType.Staff)
        {
            // TESV AttachToParent 0049993A..00499981 culls slot39 while sheathed,
            // including when the runtime Weapon node is absent. Source validation still runs in Add.
            return new NpcWeaponCompositionPlan
            {
                WeaponVisual = weapon,
                AttachmentSourceLabel = " (original Skyrim staff intentionally hidden while sheathed)"
            };
        }
        if (SheathedNode(weapon.SkyrimWeaponType) is not { } mount)
        {
            return new NpcWeaponCompositionPlan
            {
                WeaponVisual = weapon,
                AttachmentOmitReason = $"A weapon of the type '{weapon.SkyrimWeaponType}' is not prepared at rest."
            };
        }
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

    /// <summary>Returns a visible sheathed mount; intentionally hidden staffs have no required mount, and drawn/crossbow policies remain unqualified.</summary>
    /// <exception cref="NotSupportedException">The subtype has no prepared sheathed attachment policy.</exception>
    internal static string ResolveSheathedNode(OriginalSkyrimWeaponType? type) => SheathedNode(type) ??
        throw new NotSupportedException($"Original Skyrim sheathed weapon subtype '{type}' is not prepared.");

    /// <summary>The skeleton node a resting weapon of this type hangs from, or null for a type without one.</summary>
    private static string? SheathedNode(OriginalSkyrimWeaponType? type) => type switch
    {
        // TESV WeaponUtils::GetWeaponBoneName 004ED890 and FixedStrings 004A53FC..004A545C.
        OriginalSkyrimWeaponType.OneHandSword => "WeaponSword",
        OriginalSkyrimWeaponType.OneHandDagger => "WeaponDagger",
        OriginalSkyrimWeaponType.OneHandAxe => "WeaponAxe",
        OriginalSkyrimWeaponType.OneHandMace => "WeaponMace",
        OriginalSkyrimWeaponType.TwoHandSword or OriginalSkyrimWeaponType.TwoHandAxe => "WeaponBack",
        OriginalSkyrimWeaponType.Bow => "WeaponBow",
        _ => null
    };

    /// <summary>Loads the selected original NIF, retaining its source identity even when a sheathed staff is intentionally hidden.</summary>
    /// <exception cref="InvalidDataException">A source or hierarchy is missing or malformed.</exception>
    /// <exception cref="NotSupportedException">The NIF revision, skin ownership, parent metadata or transform semantics are unsupported.</exception>
    internal static void Add(GlbScene scene, NpcWeaponCompositionPlan plan, MeshArchiveSet archives,
        IReadOnlyDictionary<string, int> bones,
        SkyrimActorSourceProfile sourceProfile = SkyrimActorSourceProfile.OriginalSkyrim)
    {
        if (plan.AttachmentOmitReason is { } reason)
        {
            throw new NotSupportedException(reason);
        }
        var path = plan.WeaponVisual.MeshPath
            ?? throw new InvalidDataException("Original Skyrim weapon has no model path.");
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(path, archives)
            ?? throw new InvalidDataException($"Original Skyrim weapon model is unavailable: {path}");
        var info = raw.Info;
        SkyrimActorSource.Require(info, path, sourceProfile);
        if (plan.WeaponVisual.SkyrimWeaponType == OriginalSkyrimWeaponType.Staff)
        {
            // A staff at rest is hidden in both editions; the check of its model knows the first edition's shapes only.
            if (sourceProfile == SkyrimActorSourceProfile.OriginalSkyrim) ValidateHiddenStaff(raw.Data, info);
            return;
        }
        var extracted = NifExportExtractor.Extract(raw.Data, info);
        Add(scene, raw.Data, info, extracted, path, plan.WeaponVisual.SkyrimWeaponType, bones);
    }

    /// <summary>Attaches qualified rigid/private hierarchies, or validates then omits the native sheathed staff.</summary>
    /// <exception cref="InvalidDataException">The extracted hierarchy or source identity is invalid.</exception>
    /// <exception cref="NotSupportedException">Skin ownership, an alternate parent transform or the authored mount is unqualified.</exception>
    internal static void Add(GlbScene scene, byte[] data, NifInfo info,
        NifExportExtractor.ExtractedScene extracted, string path, OriginalSkyrimWeaponType? type,
        IReadOnlyDictionary<string, int> bones)
    {
        if (type == OriginalSkyrimWeaponType.Staff)
        {
            ValidateHiddenStaff(data, info);
            return;
        }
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

    /// <summary>Validates a complete original rigid staff before honoring native sheathed root culling.</summary>
    /// <param name="data">Borrowed selected source bytes, never changed or retained.</param>
    /// <param name="info">Metadata for those same original LE bytes.</param>
    /// <exception cref="InvalidDataException">Source hierarchy, extra-data, transforms or geometry are incomplete or malformed.</exception>
    /// <exception cref="NotSupportedException">The model needs an unqualified controller, skin, special child or parent route.</exception>
    /// <remarks>TESV slot39 overrides a valid Prn with Weapon, then sets APP_CULLED even if that parent is absent.
    /// Hidden geometry is still decoded and validated here; no destination object is published. Work and temporary
    /// storage scale with the selected model. This does not admit casting, drawn staffs or private animation graphs.</remarks>
    private static void ValidateHiddenStaff(byte[] data, NifInfo info)
    {
        var geometry = OriginalSkyrimAlternateTexturePolicy.GeometryOrder(data, info);
        if (info.HasInlineStrings || geometry.Count == 0)
            throw new NotSupportedException("Original staff culling requires a complete LE rigid model.");
        var schema = NifSchema.LoadEmbedded();
        var sourceNodes = new HashSet<int>();
        for (var index = 0; index < info.Blocks.Count; index++)
        {
            var block = info.Blocks[index];
            if (schema.Inherits(block.TypeName, "NiTimeController") || block.TypeName == "BSBehaviorGraphExtraData")
                throw new NotSupportedException("Original staff controllers and private behavior require separate qualification.");
            if (!schema.Inherits(block.TypeName, "NiObjectNET")) continue;
            var offset = block.DataOffset + (block.TypeName == "BSLightingShaderProperty" ? 4 : 0);
            var end = block.DataOffset + block.Size;
            if (offset > end - 8) throw new InvalidDataException("Truncated original staff object header.");
            var name = BinaryUtils.ReadInt32(data, offset, false);
            if (name < -1 || name >= info.Strings.Count)
                throw new InvalidDataException("Invalid original staff object name.");
            if (BinaryUtils.ReadUInt32(data, offset + 4, false) > 100 ||
                !NifBinaryCursor.SkipNiObjectNET(data, ref offset, end, false, false, info.BinaryVersion))
                throw new InvalidDataException("Invalid original staff extra-data header.");
            if (BinaryUtils.ReadInt32(data, offset - 4, false) != -1)
                throw new NotSupportedException("Original staff NIF controllers require separate qualification.");
            if (!schema.Inherits(block.TypeName, "NiAVObject")) continue;
            var objectName = name < 0 ? null : info.Strings[name];
            if (IsScabbard(objectName) || objectName is "##NifRound" or "##LightOn")
                throw new NotSupportedException("Original staff scabbards and special visibility children are unqualified.");
            if (offset > end - 60) throw new InvalidDataException("Truncated original staff transform.");
            if ((BinaryUtils.ReadUInt32(data, offset, false) & 0x200) != 0)
                throw new NotSupportedException("Original staff alternate parent transforms are unqualified.");
            for (var component = 4; component < 56; component += 4)
                if (!float.IsFinite(BinaryUtils.ReadFloat(data, offset + component, false)))
                    throw new InvalidDataException("Original staff has a nonfinite source transform.");
            if (block.TypeName is "NiNode" or "BSFadeNode")
            {
                sourceNodes.Add(index);
                var childrenOffset = offset + 60;
                if (childrenOffset > end - 4) throw new InvalidDataException("Truncated staff node children.");
                var children = BinaryUtils.ReadUInt32(data, childrenOffset, false);
                var effectsOffset = childrenOffset + 4L + children * 4L;
                if (effectsOffset > end - 4 || BinaryUtils.ReadUInt32(data, (int)effectsOffset, false) != 0)
                    throw new NotSupportedException("Original staff node effects are unqualified.");
            }
            else if (block.TypeName is not ("NiTriShape" or "NiTriStrips" or "BSLODTriShape"))
                throw new NotSupportedException("Original staff requires ordinary rigid nodes and geometry.");
        }
        foreach (var index in geometry)
            if (NifSceneGraphBlockReader.ParseShapeSkinInstanceRef(data, info.Blocks[index], info.BsVersion,
                    info.BinaryVersion, false) != -1)
                throw new NotSupportedException("Original staff skin ownership is unqualified.");

        var extracted = NifExportExtractor.Extract(data, info,
            sourceShapeVisibilityOverrides: geometry.ToDictionary(index => index, _ => true));
        var roots = extracted.Nodes.Where(node => node.ParentBlockIndex is null).ToArray();
        if (roots.Length != 1 || !sourceNodes.SetEquals(extracted.Nodes.Select(node => node.BlockIndex)) ||
            extracted.Nodes.Select(node => node.BlockIndex).Distinct().Count() != extracted.Nodes.Count ||
            extracted.MeshParts.Count != geometry.Count ||
            !geometry.ToHashSet().SetEquals(extracted.MeshParts.Select(part => part.Submesh.SourceBlockIndex)) ||
            extracted.MeshParts.Any(part => part.Skin is not null || part.ParentNodeBlockIndex is not { } parent ||
                !sourceNodes.Contains(parent) || part.Submesh.Positions.Length == 0 || part.Submesh.Triangles.Length == 0 ||
                part.Submesh.Positions.Any(value => !float.IsFinite(value))))
            throw new InvalidDataException("Original staff extraction lost part of its authored rigid hierarchy.");
        ValidateStaffParent(data, info, roots[0].BlockIndex);
    }

    /// <summary>Requires the unique valid root Prn that enters the native slot39 branch, without inventing its mount.</summary>
    /// <param name="data">Borrowed original source bytes whose block extents and object headers have been validated.</param>
    /// <param name="info">Matching original LE block and string metadata.</param>
    /// <param name="root">The unique validated root node block index.</param>
    /// <exception cref="InvalidDataException">An extra-data reference, name or Prn string value is malformed.</exception>
    /// <exception cref="NotSupportedException">The root has no unique string Prn and cannot enter the qualified native staff branch.</exception>
    /// <remarks>Linear in the bounded root extra-data list. A missing, nonstring or ambiguous Prn stays unsupported.</remarks>
    private static void ValidateStaffParent(byte[] data, NifInfo info, int root)
    {
        var block = info.Blocks[root];
        var offset = block.DataOffset + 4;
        var count = BinaryUtils.ReadUInt32(data, offset, false);
        offset += 4;
        var seen = new HashSet<int>();
        string? parent = null;
        for (var index = 0; index < count; index++, offset += 4)
        {
            var reference = BinaryUtils.ReadInt32(data, offset, false);
            if ((uint)reference >= (uint)info.Blocks.Count || !seen.Add(reference))
                throw new InvalidDataException("Original staff root has an invalid or repeated extra-data reference.");
            var extra = info.Blocks[reference];
            if (extra.Size < 4) throw new InvalidDataException("Invalid original staff root extra data.");
            var name = BinaryUtils.ReadInt32(data, extra.DataOffset, false);
            if (name < -1 || name >= info.Strings.Count)
                throw new InvalidDataException("Invalid original staff extra-data name.");
            if (name < 0 || info.Strings[name] != "Prn") continue;
            if (parent is not null || extra.TypeName != "NiStringExtraData" || extra.Size != 8)
                throw new NotSupportedException("Original staff requires a unique string Prn.");
            var value = BinaryUtils.ReadInt32(data, extra.DataOffset + 4, false);
            if ((uint)value >= (uint)info.Strings.Count || string.IsNullOrWhiteSpace(info.Strings[value]))
                throw new InvalidDataException("Invalid original staff Prn value.");
            parent = info.Strings[value];
        }
        if (parent is null) throw new NotSupportedException("Original staff has no authored string Prn.");
    }

    /// <summary>Resolves the selected bow's own authored project through its root BGED metadata.</summary>
    /// <param name="plan">Borrowed equipment selection identifying the original bow model.</param>
    /// <param name="archives">Borrowed source owner used to resolve the selected model.</param>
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
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(path, archives)
            ?? throw new InvalidDataException("The selected bow model is unavailable.");
        var roots = NifExportExtractor.Extract(raw.Data, raw.Info).Nodes.Where(node => node.ParentBlockIndex is null).ToArray();
        if (roots.Length != 1) throw new InvalidDataException("The bow has no unique source root.");
        return ReadPrivateProject(raw.Data, raw.Info, roots[0].BlockIndex);
    }

    /// <summary>Reads the nine-byte BSBehaviorGraphExtraData linked from the exact NIF root, alike in both editions.</summary>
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
        if (info.IsBigEndian || info.BinaryVersion != 0x14020007 || info.UserVersion != 12 ||
            info.BsVersion is not (83 or 100) || (uint)rootBlock >= (uint)info.Blocks.Count)
            throw new NotSupportedException("Private bow metadata requires the root of a Skyrim model for the PC.");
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
    private static bool IsScabbard(string? name) => string.Equals(name, "Scb", StringComparison.Ordinal);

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
