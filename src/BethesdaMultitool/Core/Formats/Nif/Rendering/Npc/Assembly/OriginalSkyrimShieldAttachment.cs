using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Original TESV's Prn-admitted rigid Shield attachment; no FO3 forearm heuristic.</summary>
internal static class OriginalSkyrimShieldAttachment
{
    internal static void Add(GlbScene scene, byte[] bytes, NifInfo info,
        NifExportExtractor.ExtractedScene extracted, string path, EquippedItem source,
        IReadOnlyDictionary<string, int> bones)
    {
        if ((source.BipedFlags & (1u << 9)) == 0 || source.SkyrimArmature is not { IsSkin: false })
        {
            throw new NotSupportedException($"Original Skyrim rigid armature has no prepared Shield binding: {path}");
        }
        var roots = extracted.Nodes.Where(node => node.ParentBlockIndex is null).ToArray();
        if (roots.Length != 1 || string.IsNullOrWhiteSpace(NifBlockParsers.ReadParentNodeExtraData(
                bytes, info.Blocks[roots[0].BlockIndex], info)))
        {
            throw new NotSupportedException($"Original Skyrim Shield source has no unambiguous authored Prn root: {path}");
        }
        if (!bones.TryGetValue("Shield", out var parent))
        {
            throw new NotSupportedException("Original Skyrim skeleton has no exact Shield node.");
        }
        // AttachToParent 004998F9/00499B26 selects Shield after Prn admission. NiNode::AttachChild
        // changes only the parent; NiAVObject then composes authored local * parent world.
        foreach (var node in extracted.Nodes)
        {
            ValidateFlags(bytes, info, node.BlockIndex);
        }
        foreach (var part in extracted.MeshParts)
        {
            var block = part.Submesh.SourceBlockIndex;
            if (block < 0 || block >= info.Blocks.Count)
            {
                throw new InvalidDataException("Shield mesh has no original shape identity.");
            }
            ValidateFlags(bytes, info, block);
        }
        foreach (var part in extracted.MeshParts)
        {
            var mesh = NpcExportSceneBuilder.CloneSubmesh(part.Submesh);
            mesh.SourceNifPath = path;
            var local = part.ShapeWorldTransform;
            var node = scene.AddNode($"Shield_{scene.MeshParts.Count}", parent, local,
                local * scene.Nodes[parent].WorldTransform, GlbNodeKind.Attachment);
            scene.MeshParts.Add(new GlbMeshPart { Name = part.Name, NodeIndex = node, Submesh = mesh });
        }
    }

    private static void ValidateFlags(byte[] data, NifInfo info, int index)
    {
        var block = info.Blocks[index];
        var offset = block.DataOffset;
        var end = block.DataOffset + block.Size;
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref offset, end, false, info.HasInlineStrings, info.BinaryVersion) ||
            offset + 4 > end)
        {
            throw new InvalidDataException("Invalid original Skyrim attachment transform header.");
        }
        if ((BinaryUtils.ReadUInt32(data, offset, false) & 0x200) != 0)
        {
            throw new NotSupportedException("Original Skyrim attachment uses the alternate parent-transform flag.");
        }
    }
}
