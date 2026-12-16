using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Schema;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Applies original TESV armature texture swaps to geometry ordinals in the authored scene graph.</summary>
internal static class OriginalSkyrimAlternateTexturePolicy
{
    /// <summary>Replaces complete texture sets on owned parts before the later armature skin-material selection.</summary>
    /// <param name="data">Borrowed original NIF bytes, including its footer; never patched or retained.</param>
    /// <param name="info">Parsed metadata for those same bytes.</param>
    /// <param name="extracted">Borrowed extraction, possibly already weight-morphed and omitting hidden geometry.</param>
    /// <param name="overrides">Ordered authored entries paired with their selected TXST; zero is skipped and built-in FormID 0x28 pairs with null to hide geometry.</param>
    /// <returns>The input scene for an empty or wire-zero-only list; otherwise a new scene owning its collections, geometry and skin buffers.</returns>
    /// <exception cref="ArgumentNullException">A required input is null.</exception>
    /// <exception cref="InvalidDataException">A source extent, hierarchy, ordinal, selected texture identity or extracted shape identity is invalid.</exception>
    /// <exception cref="NotSupportedException">The source revision, hierarchy classification or selected material needs an unqualified route.</exception>
    /// <remarks>TESV 0047C330 counts every NiGeometry in child-array depth-first order, including hidden geometry;
    /// names are audit data only. CreateShaderTextureSet 0056B1B0 replaces nine slots without changing shader flags.
    /// Costs linear time in source blocks, child references, entries and copied geometry; storage is linear in the
    /// traversed hierarchy and returned buffers. No archive, decoder cache or input object is modified.</remarks>
    internal static NifExportExtractor.ExtractedScene Apply(byte[] data, NifInfo info,
        NifExportExtractor.ExtractedScene extracted,
        IReadOnlyList<KeyValuePair<AlternateTextureEntry, TextureSetRecord?>> overrides)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(extracted);
        ArgumentNullException.ThrowIfNull(overrides);
        if (overrides.Count == 0 || overrides.All(pair => pair.Key.TextureSetFormId == 0)) return extracted;
        var geometry = GeometryOrder(data, info);
        var byBlock = new Dictionary<int, TextureSetRecord?>();
        foreach (var (entry, texture) in overrides)
        {
            // UnpackTextureSwapChunkData skips wire zero before AddTexSwap. The built-in
            // null texture set instead has FormID 0x28 (CreateNullTextureSet 0056B737).
            if (entry.TextureSetFormId == 0) continue;
            if ((uint)entry.Index >= (uint)geometry.Count)
                throw new InvalidDataException("Skyrim alternate texture index is outside the authored geometry order.");
            if (entry.TextureSetFormId == 0x28 ? texture is not null : texture?.FormId != entry.TextureSetFormId)
                throw new InvalidDataException("Skyrim alternate texture has no corresponding selected TXST identity.");
            byBlock[geometry[entry.Index]] = texture;
        }
        var geometrySet = geometry.ToHashSet();
        var extractedBlocks = new HashSet<int>();
        var parts = new List<NifExportExtractor.ExtractedMeshPart>(extracted.MeshParts.Count);
        foreach (var part in extracted.MeshParts)
        {
            var block = part.Submesh.SourceBlockIndex;
            if (!geometrySet.Contains(block) || !extractedBlocks.Add(block))
                throw new InvalidDataException("Skyrim alternate textures require unique extracted source geometry identities.");
            var selected = byBlock.TryGetValue(block, out var texture);
            if (selected && texture is null) continue;
            var mesh = selected ? Replace(part.Submesh, texture!) : RenderableSubmeshCloner.DeepClone(part.Submesh);
            parts.Add(new NifExportExtractor.ExtractedMeshPart
            {
                Name = part.Name, Submesh = mesh, Skin = CopySkin(part.Skin),
                ShapeLocalTransform = part.ShapeLocalTransform, ShapeWorldTransform = part.ShapeWorldTransform,
                ParentNodeBlockIndex = part.ParentNodeBlockIndex
            });
        }
        return new NifExportExtractor.ExtractedScene
        {
            Nodes = [.. extracted.Nodes], MeshParts = parts,
            NamedNodeWorldTransforms = new(extracted.NamedNodeWorldTransforms, extracted.NamedNodeWorldTransforms.Comparer)
        };
    }

    /// <summary>Reads one original root and counts classified geometry without consulting extracted visibility.</summary>
    /// <param name="data">Borrowed original source bytes.</param>
    /// <param name="info">Matching parsed block metadata.</param>
    /// <returns>An owned geometry block list in native traversal order.</returns>
    /// <exception cref="InvalidDataException">A block, footer or child reference is malformed, repeated or cyclic.</exception>
    /// <exception cref="NotSupportedException">The revision, root count or runtime class cannot be qualified.</exception>
    /// <remarks>Iterative traversal uses linear time and storage in blocks and child references, with no recursive stack growth.</remarks>
    internal static List<int> GeometryOrder(byte[] data, NifInfo info)
    {
        if (info.IsBigEndian || info.BinaryVersion != 0x14020007 || info.UserVersion != 12 || info.BsVersion is not (83 or 100))
            throw new NotSupportedException("Skyrim alternate textures require a Skyrim NIF for the PC.");
        // Special Edition's shapes are BSTriShape blocks; they take the place of the NiGeometry ones and are counted alike.
        var special = info.BsVersion == 100;
        var end = 0;
        foreach (var block in info.Blocks)
        {
            if (block.DataOffset < 0 || block.Size < 0 || block.DataOffset > data.Length || block.Size > data.Length - block.DataOffset)
                throw new InvalidDataException("Skyrim alternate texture source has an invalid block extent.");
            end = Math.Max(end, block.DataOffset + block.Size);
        }
        var roots = NifFooterReader.Read(data, false, end, info.Blocks.Count).Roots;
        if (roots.Count != 1) throw new NotSupportedException("Skyrim alternate textures require one authored model root.");
        var schema = NifSchema.LoadEmbedded();
        var pending = new Stack<int>();
        var visited = new HashSet<int>();
        var geometry = new List<int>();
        pending.Push(roots[0]);
        while (pending.TryPop(out var index))
        {
            if ((uint)index >= (uint)info.Blocks.Count || !visited.Add(index))
                throw new InvalidDataException("Skyrim alternate texture hierarchy has an invalid, repeated or cyclic reference.");
            var block = info.Blocks[index];
            var triShape = schema.Objects.ContainsKey(block.TypeName) && schema.Inherits(block.TypeName, "BSTriShape");
            if (!schema.Objects.ContainsKey(block.TypeName) || triShape && !special || schema.Inherits(block.TypeName, "BSGeometry"))
                throw new NotSupportedException($"Skyrim alternate texture hierarchy class {block.TypeName} is unqualified.");
            if (schema.Inherits(block.TypeName, "NiNode"))
            {
                var children = NifSceneGraphBlockReader.ParseNodeChildren(data, block, info.BsVersion,
                    info.BinaryVersion, false, info.HasInlineStrings, preserveNullSlots: true)
                    ?? throw new InvalidDataException("Skyrim alternate texture source has an invalid child array.");
                for (var child = children.Count - 1; child >= 0; child--)
                {
                    if (children[child] < -1 || children[child] >= info.Blocks.Count)
                        throw new InvalidDataException("Skyrim alternate texture source has an invalid child reference.");
                    if (children[child] != -1) pending.Push(children[child]);
                }
            }
            else if (triShape || schema.Inherits(block.TypeName, "NiGeometry")) geometry.Add(index);
            else if (!schema.Inherits(block.TypeName, "NiAVObject"))
                throw new NotSupportedException("Skyrim alternate texture hierarchy child is not an authored scene object.");
        }
        return geometry;
    }

    /// <summary>Copies one part and snapshots the native TX00–TX07 to NIF slot permutation, clearing absent slots.</summary>
    /// <param name="source">Borrowed submesh before skin selection.</param>
    /// <param name="texture">Borrowed selected texture record; its DNAM flags do not replace shader flags.</param>
    /// <returns>An independently mutable geometry copy with an immutable replacement texture descriptor.</returns>
    /// <exception cref="NotSupportedException">The selected shape is not an original lighting material before skin selection.</exception>
    /// <remarks>Costs linear time and storage in source geometry and the fixed nine-slot list.</remarks>
    private static RenderableSubmesh Replace(RenderableSubmesh source, TextureSetRecord texture)
    {
        var shader = source.ShaderMetadata;
        if (shader?.PropertyType != "BSLightingShaderProperty" || shader.ShaderFlags is null ||
            shader.ShaderFlags2 is null || source.OriginalSkyrimSkin is not null)
            throw new NotSupportedException("Skyrim alternate textures require an authored lighting shape before skin selection.");
        static string? Path(string? path) => string.IsNullOrWhiteSpace(path) ? null : NifTexturePathUtility.Normalize(path);
        string?[] slots = [Path(texture.DiffuseTexture), Path(texture.NormalTexture), Path(texture.GlowTexture),
            Path(texture.ParallaxTexture), Path(texture.EnvironmentMapTexture), Path(texture.EnvironmentTexture),
            Path(texture.Texture06), Path(texture.Texture07), null];
        var mesh = RenderableSubmeshCloner.DeepCloneWithShaderMetadata(source, shader.WithTextureSlots(slots));
        mesh.DiffuseTexturePath = slots[0];
        mesh.NormalMapTexturePath = (shader.ShaderFlags.Value & (1u << 12)) != 0 ? null : slots[1];
        return mesh;
    }

    /// <summary>Copies every mutable skin-binding array, retaining only immutable strings and matrix values.</summary>
    /// <param name="skin">Borrowed optional skin binding.</param>
    /// <returns>An owned binding, or null for rigid geometry.</returns>
    /// <remarks>Costs linear time and storage in bone and vertex-influence counts.</remarks>
    private static NifExportExtractor.ExtractedSkinBinding? CopySkin(NifExportExtractor.ExtractedSkinBinding? skin) => skin is null ? null : new()
    {
        BoneBlockIndices = (int[])skin.BoneBlockIndices.Clone(), BoneNames = (string[])skin.BoneNames.Clone(),
        InverseBindMatrices = (System.Numerics.Matrix4x4[])skin.InverseBindMatrices.Clone(),
        PerVertexInfluences = skin.PerVertexInfluences.Select(influences => ((int BoneIdx, float Weight)[])influences.Clone()).ToArray(),
        SourcePartitionBlockIndex = skin.SourcePartitionBlockIndex,
        SourcePartitions = skin.SourcePartitions?.Select(partition => partition.Snapshot()).ToArray(),
        SourceBodyParts = skin.SourceBodyParts?.ToArray()
    };
}
