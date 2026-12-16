using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Attaches original Skyrim's rigid ammunition hierarchy under its authored QUIVER mount.</summary>
internal static class OriginalSkyrimAmmunitionAttachment
{
    /// <summary>Loads the selected original model and prepares its swaps, count visibility and rigid attachment.</summary>
    /// <param name="scene">Borrowed destination, changed only after preparation succeeds.</param>
    /// <param name="visual">Borrowed selected ammunition and its actual inventory count.</param>
    /// <param name="archives">Borrowed source owner; no archive lease is transferred.</param>
    /// <param name="bones">Borrowed actor node index containing the exact QUIVER mount.</param>
    /// <exception cref="ArgumentNullException">A required input is null.</exception>
    /// <exception cref="InvalidDataException">The selected model or its source identity is unavailable or invalid.</exception>
    /// <exception cref="NotSupportedException">The model requires an unqualified attachment, controller or skin route.</exception>
    /// <remarks>Reads and decodes one full source model. Time and temporary storage scale with the model and output
    /// geometry; preparation retains no raw bytes and never edits archives or existing scene objects.</remarks>
    internal static void Add(GlbScene scene, OriginalSkyrimAmmunitionVisual visual, MeshArchiveSet archives,
        IReadOnlyDictionary<string, int> bones)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(visual);
        ArgumentNullException.ThrowIfNull(archives);
        ArgumentNullException.ThrowIfNull(bones);
        var raw = NpcMeshHelpers.LoadNifRawFromBsa(visual.MeshPath, archives)
            ?? throw new InvalidDataException($"Original Skyrim ammunition model is unavailable: {visual.MeshPath}");
        Add(scene, visual, raw.Data, raw.Info, bones);
    }

    /// <summary>Prepares a borrowed original NIF completely before appending owned nodes and rigid geometry.</summary>
    /// <param name="scene">Destination scene; failures leave its collections and existing objects unchanged.</param>
    /// <param name="visual">Selected positive-count AMMO and its ordered model swaps.</param>
    /// <param name="data">Borrowed original bytes, never patched or retained.</param>
    /// <param name="info">Parsed metadata for those same bytes.</param>
    /// <param name="bones">Actor mount lookup; no attachment names are added to it.</param>
    /// <exception cref="ArgumentNullException">A required input is null.</exception>
    /// <exception cref="InvalidDataException">An identity, hierarchy, transform, swap or geometry source is malformed.</exception>
    /// <exception cref="NotSupportedException">The original profile, Prn mount, rigid ownership or controller state is unqualified.</exception>
    /// <remarks>Native LoadAndAttachAddOn resets only the model root TRS after texture swaps; AdjustArrowsInQuiver
    /// changes visibility afterwards. This method preserves all child locals and copies every geometry buffer.
    /// Time and storage are linear in source objects, swap entries and decoded geometry; nothing is published until ready.</remarks>
    internal static void Add(GlbScene scene, OriginalSkyrimAmmunitionVisual visual, byte[] data, NifInfo info,
        IReadOnlyDictionary<string, int> bones)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(visual);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(bones);
        if (visual.FormId == 0 || visual.Count <= 0 || string.IsNullOrWhiteSpace(visual.MeshPath))
            throw new InvalidDataException("Original Skyrim ammunition requires a selected identity, model and positive count.");
        if (!bones.TryGetValue("QUIVER", out var mount) || (uint)mount >= (uint)scene.Nodes.Count ||
            !string.Equals(scene.Nodes[mount].LookupName ?? scene.Nodes[mount].Name, "QUIVER", StringComparison.Ordinal))
            throw new NotSupportedException("Original Skyrim skeleton has no exact QUIVER mount.");
        RequireFinite(scene.Nodes[mount].WorldTransform);
        var geometry = OriginalSkyrimAlternateTexturePolicy.GeometryOrder(data, info);
        if (geometry.Count == 0) throw new InvalidDataException("Original Skyrim ammunition has no authored geometry.");
        ValidateSource(data, info, geometry);

        var swaps = new Dictionary<int, KeyValuePair<AlternateTextureEntry, TextureSetRecord?>>();
        foreach (var pair in visual.AlternateTextures)
        {
            if (pair.Key.TextureSetFormId == 0) continue;
            if ((uint)pair.Key.Index >= (uint)geometry.Count ||
                (pair.Key.TextureSetFormId == 0x28 ? pair.Value is not null : pair.Value?.FormId != pair.Key.TextureSetFormId))
                throw new InvalidDataException("Original Skyrim ammunition has an unresolved geometry texture swap.");
            swaps[pair.Key.Index] = pair;
        }
        var initialVisibility = swaps.Where(pair => pair.Value.Value is null)
            .ToDictionary(pair => geometry[pair.Key], _ => false);
        var visibility = OriginalSkyrimQuiverVisibility.ReadVisibility(data, info, visual.Count, initialVisibility);
        var extracted = NifExportExtractor.Extract(data, info, sourceShapeVisibilityOverrides: visibility);
        // A null-set sentinel changes only visibility. If the later count write restores that
        // exact arrow, it retains its source textures; applying the sentinel again would be wrong.
        extracted = OriginalSkyrimAlternateTexturePolicy.Apply(data, info, extracted,
            swaps.Values.Where(pair => pair.Value is not null).ToArray());
        var roots = extracted.Nodes.Where(node => node.ParentBlockIndex is null).ToArray();
        if (roots.Length != 1 || !HasQuiverParent(data, info, roots[0].BlockIndex))
            throw new NotSupportedException("Original Skyrim ammunition requires one authored Prn QUIVER model root.");
        var root = roots[0].BlockIndex;
        var byBlock = extracted.Nodes.ToDictionary(node => node.BlockIndex);
        var children = extracted.Nodes.Where(node => node.ParentBlockIndex is not null).ToLookup(node => node.ParentBlockIndex!.Value);
        var ready = new Queue<NifExportExtractor.ExtractedNode>(roots);
        var ordered = new List<NifExportExtractor.ExtractedNode>(extracted.Nodes.Count);
        var visited = new HashSet<int>();
        while (ready.TryDequeue(out var node))
        {
            if (!visited.Add(node.BlockIndex)) throw new InvalidDataException("Original Skyrim ammunition hierarchy repeats a node.");
            ordered.Add(node);
            foreach (var child in children[node.BlockIndex]) ready.Enqueue(child);
        }
        if (ordered.Count != extracted.Nodes.Count || extracted.MeshParts.Any(part => part.Skin is not null ||
            part.ParentNodeBlockIndex is not { } parent || !byBlock.ContainsKey(parent)))
            throw new NotSupportedException("Original Skyrim ammunition requires a complete rigid hierarchy.");
        var partsByBlock = extracted.MeshParts.Select(part => part.Submesh.SourceBlockIndex).ToHashSet();
        if (visibility.Any(pair => pair.Value && !partsByBlock.Contains(pair.Key)))
            throw new InvalidDataException("Original Skyrim ammunition lost visible source geometry during extraction.");

        var additions = new List<GlbNode>();
        var parts = new List<GlbMeshPart>();
        var indices = new Dictionary<int, int>();
        var worlds = new Dictionary<int, Matrix4x4>();
        foreach (var node in ordered)
        {
            var parent = node.BlockIndex == root ? mount : indices[node.ParentBlockIndex!.Value];
            var parentWorld = node.BlockIndex == root ? scene.Nodes[mount].WorldTransform : worlds[node.ParentBlockIndex!.Value];
            var local = node.BlockIndex == root ? Matrix4x4.Identity : node.LocalTransform;
            var world = local * parentWorld;
            RequireFinite(local); RequireFinite(world);
            indices.Add(node.BlockIndex, scene.Nodes.Count + additions.Count);
            worlds.Add(node.BlockIndex, world);
            additions.Add(new GlbNode { Name = node.Name, ParentIndex = parent, LocalTransform = local,
                WorldTransform = world, Kind = GlbNodeKind.Attachment, SourceBlockIndex = node.BlockIndex });
        }
        foreach (var part in extracted.MeshParts)
        {
            var sourceParent = part.ParentNodeBlockIndex!.Value;
            var local = part.ShapeLocalTransform;
            var world = local * worlds[sourceParent];
            RequireFinite(local); RequireFinite(world);
            var mesh = NpcExportSceneBuilder.CloneSubmesh(part.Submesh);
            if (mesh.Positions.Any(value => !float.IsFinite(value)))
                throw new InvalidDataException("Original Skyrim ammunition has nonfinite vertex positions.");
            mesh.SourceNifPath = visual.MeshPath;
            var index = scene.Nodes.Count + additions.Count;
            additions.Add(new GlbNode { Name = part.Name, ParentIndex = indices[sourceParent], LocalTransform = local,
                WorldTransform = world, Kind = GlbNodeKind.Attachment, SourceBlockIndex = mesh.SourceBlockIndex });
            parts.Add(new GlbMeshPart { Name = part.Name, NodeIndex = index, Submesh = mesh });
        }
        scene.Nodes.AddRange(additions);
        scene.MeshParts.AddRange(parts);
    }

    /// <summary>Rejects skin, controllers and alternate transform ownership even on source-hidden objects.</summary>
    /// <param name="data">Borrowed bytes whose extents were validated by the geometry-order reader.</param>
    /// <param name="info">Matching original block metadata.</param>
    /// <param name="geometry">All authored geometry identities, including hidden shapes.</param>
    /// <exception cref="InvalidDataException">An object header or transform is malformed.</exception>
    /// <exception cref="NotSupportedException">A controller, skin or unsupported geometry class is authored.</exception>
    /// <remarks>Linear in source blocks, with no mutation or retained buffers.</remarks>
    private static void ValidateSource(byte[] data, NifInfo info, IReadOnlyList<int> geometry)
    {
        var schema = NifSchema.LoadEmbedded();
        foreach (var block in info.Blocks)
        {
            if (!schema.Inherits(block.TypeName, "NiObjectNET")) continue;
            var offset = block.DataOffset + (block.TypeName == "BSLightingShaderProperty" ? 4 : 0);
            var end = block.DataOffset + block.Size;
            var extraOffset = offset;
            if (!NifBinaryCursor.SkipName(data, ref extraOffset, end, false, info.HasInlineStrings) || extraOffset > end - 4 ||
                BinaryUtils.ReadUInt32(data, extraOffset, false) > 100)
                throw new InvalidDataException("Invalid original Skyrim ammunition extra-data header.");
            if (!NifBinaryCursor.SkipNiObjectNET(data, ref offset, end, false, info.HasInlineStrings, info.BinaryVersion))
                throw new InvalidDataException("Invalid original Skyrim ammunition object header.");
            if (BinaryUtils.ReadInt32(data, offset - 4, false) != -1)
                throw new NotSupportedException("Original Skyrim ammunition NIF controllers require a separate prepared route.");
            if (!schema.Inherits(block.TypeName, "NiAVObject")) continue;
            if (offset > end - 60) throw new InvalidDataException("Truncated original Skyrim ammunition transform.");
            if ((BinaryUtils.ReadUInt32(data, offset, false) & 0x200) != 0)
                throw new NotSupportedException("Original Skyrim ammunition uses alternate parent-transform ownership.");
            RequireFinite(NifObjectBlockReader.ParseNiAVObjectTransform(data, block, info.BsVersion, info.BinaryVersion, false));
        }
        foreach (var index in geometry)
        {
            var block = info.Blocks[index];
            var special = info.BsVersion == 100 && block.TypeName == "BSTriShape";
            if (!special && block.TypeName is not ("NiTriShape" or "NiTriStrips" or "BSLODTriShape"))
                throw new NotSupportedException("Original Skyrim ammunition requires ordinary rigid geometry.");
            var skin = special
                ? NifSceneGraphBlockReader.ParseBsTriShapeHeader(data, block, info.BsVersion, info.BinaryVersion, false)?.SkinRef
                : NifSceneGraphBlockReader.ParseShapeSkinInstanceRef(data, block, info.BsVersion, info.BinaryVersion, false);
            if (skin != -1)
                throw new NotSupportedException("Original Skyrim ammunition skin ownership is not prepared.");
        }
    }

    /// <summary>Requires one root-linked Prn string naming the original QUIVER mount.</summary>
    /// <param name="data">Borrowed original bytes with validated block extents.</param>
    /// <param name="info">Matching block and string tables.</param>
    /// <param name="root">Exact extracted model-root block.</param>
    /// <returns>Whether the unique authored parent is QUIVER.</returns>
    /// <exception cref="InvalidDataException">An extra-data list, reference or string is malformed.</exception>
    /// <remarks>Linear in the bounded root extra-data list; no strings or bytes are changed.</remarks>
    private static bool HasQuiverParent(byte[] data, NifInfo info, int root)
    {
        var block = info.Blocks[root];
        var offset = block.DataOffset;
        var end = offset + block.Size;
        if (!NifBinaryCursor.SkipName(data, ref offset, end, false, info.HasInlineStrings) || offset > end - 4)
            throw new InvalidDataException("Invalid ammunition root extra-data header.");
        var count = BinaryUtils.ReadUInt32(data, offset, false);
        offset += 4;
        if (count > 100 || offset + (long)count * 4 > end) throw new InvalidDataException("Invalid ammunition root extra-data extent.");
        string? parent = null;
        for (var index = 0; index < count; index++, offset += 4)
        {
            var reference = BinaryUtils.ReadInt32(data, offset, false);
            if ((uint)reference >= (uint)info.Blocks.Count) throw new InvalidDataException("Invalid ammunition root extra-data reference.");
            var extra = info.Blocks[reference];
            if (extra.TypeName != "NiStringExtraData") continue;
            if (extra.Size != 8) throw new InvalidDataException("Invalid ammunition root string extra data.");
            var name = BinaryUtils.ReadInt32(data, extra.DataOffset, false);
            var value = BinaryUtils.ReadInt32(data, extra.DataOffset + 4, false);
            if ((uint)name >= (uint)info.Strings.Count || (uint)value >= (uint)info.Strings.Count)
                throw new InvalidDataException("Invalid ammunition parent string identity.");
            if (info.Strings[name] != "Prn") continue;
            if (parent is not null) throw new InvalidDataException("Ammunition root has ambiguous Prn strings.");
            parent = info.Strings[value];
        }
        return string.Equals(parent, "QUIVER", StringComparison.Ordinal);
    }

    /// <summary>Rejects nonfinite transforms before any destination node is appended.</summary>
    /// <param name="value">Borrowed value-type local or composed world matrix.</param>
    /// <exception cref="InvalidDataException">A matrix component is nonfinite.</exception>
    /// <remarks>Constant time and no allocation.</remarks>
    private static void RequireFinite(Matrix4x4 value)
    {
        if (!float.IsFinite(value.M11) || !float.IsFinite(value.M12) || !float.IsFinite(value.M13) || !float.IsFinite(value.M14) ||
            !float.IsFinite(value.M21) || !float.IsFinite(value.M22) || !float.IsFinite(value.M23) || !float.IsFinite(value.M24) ||
            !float.IsFinite(value.M31) || !float.IsFinite(value.M32) || !float.IsFinite(value.M33) || !float.IsFinite(value.M34) ||
            !float.IsFinite(value.M41) || !float.IsFinite(value.M42) || !float.IsFinite(value.M43) || !float.IsFinite(value.M44))
            throw new InvalidDataException("Original Skyrim ammunition has a nonfinite local or world transform.");
    }
}
