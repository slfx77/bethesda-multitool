using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Formats.Nif.Skinning;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>The third-person occupied-model table used by original TESV HideShowSkinParts.</summary>
internal sealed class OriginalSkyrimBipedState
{
    private readonly EquippedItem?[] _occupied = new EquippedItem?[32];
    private readonly TextureSetRecord?[] _textures = new TextureSetRecord?[32];

    internal OriginalSkyrimBipedState(IEnumerable<EquippedItem> sources)
    {
        foreach (var source in sources)
        {
            var part = source.SkyrimArmature;
            if (part is null)
            {
                continue;
            }
            for (var slot = 0; slot < 32; slot++)
            {
                var flag = 1u << slot;
                if ((part.Slots & flag) == 0)
                {
                    continue;
                }
                var previous = _occupied[slot];
                if (previous?.SkyrimArmature is { } old)
                {
                    // SetBipedPart 0049C1D8–0049C31B: an ARMA-owned extension slot can
                    // retain a higher priority. Equal-priority zero-model-count conflicts keep
                    // the previous armature; otherwise authored later admission replaces it.
                    // Slot object +8 is ARMA only when the owning ARMO does not fill this slot
                    // (0049C31B–0049C378); a skin item's BipedFlags instead describes ARMA coverage.
                    var oldIsAddonSlot = (old.OwningArmorFlags & flag) == 0;
                    if (oldIsAddonSlot && old.Priority > part.Priority)
                    {
                        continue;
                    }
                    if (old.AddonFormId != part.AddonFormId && old.Priority == part.Priority && old.ModelCount == 0)
                    {
                        continue;
                    }
                }
                _occupied[slot] = source;
                // SetBipedPart 0049C38C keeps the prior skin TXST when clothing supplies null.
                if (part.TextureSet is not null)
                {
                    _textures[slot] = part.TextureSet;
                }
            }
        }
    }

    /// <summary>Enumerates ARMO-owned occupied slots in native slot order, without deduplicating addon identities.</summary>
    /// <remarks>SetBipedPart stores ARMO and ARMA separately only where the owning ARMO fills the slot.</remarks>
    internal IEnumerable<(int Slot, OriginalSkyrimArmature Armature)> WeaponAdjustmentSlots()
    {
        for (var slot = 0; slot < _occupied.Length; slot++)
        {
            if (_occupied[slot]?.SkyrimArmature is { } part && (part.OwningArmorFlags & (1u << slot)) != 0)
            {
                yield return (slot, part);
            }
        }
    }

    internal bool IsModelSelected(EquippedItem source) => source.SkyrimArmature is { } part &&
        _occupied.Any(selected => string.Equals(selected?.SkyrimArmature?.AuthoredModelPath,
            part.AuthoredModelPath, StringComparison.OrdinalIgnoreCase));

    internal bool IsVisible(EquippedItem source, int rawBodyPart)
    {
        var slot = NormalizeBodyPart(rawBodyPart) - 30;
        if (slot is < 0 or >= 32)
        {
            throw new NotSupportedException($"Unsupported original Skyrim body partition {rawBodyPart}.");
        }
        var selected = _occupied[slot]?.SkyrimArmature?.AuthoredModelPath;
        return selected is not null && source.SkyrimArmature is { } part &&
               string.Equals(selected, part.AuthoredModelPath, StringComparison.OrdinalIgnoreCase);
    }

    internal static int NormalizeBodyPart(int rawBodyPart) => rawBodyPart switch
    {
        >= 130 and <= 161 => rawBodyPart - 100,
        >= 230 and <= 261 => rawBodyPart - 200,
        _ => rawBodyPart
    };

    internal TextureSetRecord? MaterialAt(int rawBodyPart)
    {
        var slot = NormalizeBodyPart(rawBodyPart) - 30;
        return slot is >= 0 and < 32 ? _textures[slot] : null;
    }

    internal IReadOnlyList<PartitionSelection> SelectPartitions(byte[] data, NifInfo nif, RenderableSubmesh mesh, EquippedItem source,
        NifExportExtractor.ExtractedSkinBinding? sourceSkin = null)
    {
        var shape = mesh.SourceBlockIndex is { } index && index >= 0 && index < nif.Blocks.Count
            ? nif.Blocks[index] : throw new InvalidDataException("Skyrim mesh has no original shape identity.");
        if (!nif.IsBigEndian && nif.BinaryVersion == 0x14020007 && nif.UserVersion == 12 && nif.BsVersion == 100)
        {
            return SelectSkyrimSePartitions(mesh, source, sourceSkin);
        }
        var skinIndex = NifBlockParsers.ParseShapeSkinInstanceRef(data, shape, nif.BsVersion,
            nif.BinaryVersion, nif.IsBigEndian, nif.HasInlineStrings);
        if (skinIndex < 0 || skinIndex >= nif.Blocks.Count ||
            nif.Blocks[skinIndex].TypeName != "BSDismemberSkinInstance")
        {
            var materials = Enumerable.Range(0, 32).Where(slot => _occupied[slot]?.SkyrimArmature is { } selected &&
                source.SkyrimArmature is { } current && string.Equals(selected.AuthoredModelPath,
                    current.AuthoredModelPath, StringComparison.OrdinalIgnoreCase))
                .Select(slot => _textures[slot]).DistinctBy(value => value?.FormId).ToArray();
            if (materials.Length == 0)
            {
                return [];
            }
            if (materials.Length > 1)
            {
                throw new NotSupportedException("Original Skyrim material selection requires explicit dismember partition identities.");
            }
            return [new PartitionSelection(mesh.Triangles, materials[0])];
        }
        var skinBlock = nif.Blocks[skinIndex];
        var ids = NifBlockParsers.ParseDismemberPartitions(data, skinBlock, nif.IsBigEndian)
            ?? throw new InvalidDataException("Invalid Skyrim dismember partition identities.");
        var skin = NifSkinBlockParser.ParseNiSkinInstance(data, skinBlock, nif.IsBigEndian, nif.BinaryVersion)
            ?? throw new InvalidDataException("Invalid Skyrim skin instance.");
        if (skin.SkinPartitionRef < 0 || skin.SkinPartitionRef >= nif.Blocks.Count ||
            nif.Blocks[skin.SkinPartitionRef].TypeName != "NiSkinPartition")
        {
            throw new InvalidDataException("Skyrim dismember source has no corresponding NiSkinPartition.");
        }
        var block = nif.Blocks[skin.SkinPartitionRef];
        var partitions = NifSkinPartitionParser.ExtractTrianglePartitions(data, block.DataOffset,
            block.Size, nif.IsBigEndian, nif.BsVersion);
        if (partitions is null || partitions.Length != ids.Length)
        {
            throw new InvalidDataException("Skyrim body identities and triangle partitions do not correspond.");
        }
        // Prove the complete source topology before omitting any group. A selected model can
        // carry different inherited skin materials in different occupied slots, so emit exact
        // partition/material groups rather than picking one texture by shape name or first slot.
        _ = SelectTriangles(mesh.Triangles, mesh.Positions.Length / 3, partitions, new bool[ids.Length]);
        var selectedMaterials = ids.Where(id => IsVisible(source, id)).Select(MaterialAt)
            .DistinctBy(value => value?.FormId).ToArray();
        var result = new List<PartitionSelection>(selectedMaterials.Length);
        foreach (var material in selectedMaterials)
        {
            var visible = ids.Select(id => IsVisible(source, id) && MaterialAt(id)?.FormId == material?.FormId).ToArray();
            var triangles = SelectTriangles(mesh.Triangles, mesh.Positions.Length / 3, partitions, visible);
            if (triangles.Length != 0)
            {
                result.Add(new PartitionSelection(triangles, material));
            }
        }
        return result;
    }

    /// <summary>Uses already-validated K5 source partition order and maps local indices back to shape indices once.</summary>
    /// <param name="mesh">Borrowed extracted SSE shape.</param>
    /// <param name="source">The actual selected armature and inherited texture owner.</param>
    /// <param name="skin">Strict source skin/partition association retained by extraction.</param>
    /// <returns>Owned visible triangle groups with their selected texture records.</returns>
    /// <exception cref="InvalidDataException">Source partitions, identities or topology are incomplete.</exception>
    /// <exception cref="NotSupportedException">A non-dismember source has conflicting selected materials.</exception>
    /// <remarks>The occupied-slot policy remains an explicit TESV-derived SSE compatibility assumption.
    /// Time and temporary storage are linear in source faces and partitions for each distinct material (at most 32).</remarks>
    private List<PartitionSelection> SelectSkyrimSePartitions(RenderableSubmesh mesh, EquippedItem source,
        NifExportExtractor.ExtractedSkinBinding? skin)
    {
        if (skin is not { SourcePartitionBlockIndex: >= 0, SourcePartitions: { } sourcePartitions })
        {
            throw new InvalidDataException("SSE actor mesh has no retained source partition association.");
        }
        var partitions = new ushort[sourcePartitions.Count][];
        for (var ordinal = 0; ordinal < sourcePartitions.Count; ordinal++)
        {
            var partition = sourcePartitions[ordinal];
            if (partition.Ordinal != ordinal || partition.VertexMap is not { } map || partition.Triangles is not { } faces)
            {
                throw new InvalidDataException("SSE actor partitions have incomplete ordered maps or faces.");
            }
            var mapped = new ushort[faces.Indices.Length];
            for (var index = 0; index < mapped.Length; index++)
            {
                if ((uint)faces.Indices[index] >= (uint)map.Count)
                {
                    throw new InvalidDataException("SSE actor partition has an invalid local triangle index.");
                }
                mapped[index] = map[faces.Indices[index]];
            }
            partitions[ordinal] = mapped;
        }
        _ = SelectTriangles(mesh.Triangles, mesh.VertexCount, partitions, new bool[partitions.Length]);
        if (skin.SourceBodyParts is not { } bodyParts)
        {
            var materials = Enumerable.Range(0, 32).Where(slot => _occupied[slot]?.SkyrimArmature is { } selected &&
                source.SkyrimArmature is { } current && string.Equals(selected.AuthoredModelPath,
                    current.AuthoredModelPath, StringComparison.OrdinalIgnoreCase))
                .Select(slot => _textures[slot]).DistinctBy(value => value?.FormId).ToArray();
            if (materials.Length > 1)
            {
                throw new NotSupportedException("SSE material selection requires explicit dismember partition identities.");
            }
            return materials.Length == 0 ? [] : [new PartitionSelection((ushort[])mesh.Triangles.Clone(), materials[0])];
        }
        if (bodyParts.Count != partitions.Length)
        {
            throw new InvalidDataException("SSE body identities and source partitions do not correspond.");
        }
        var ids = bodyParts.Select(part => (int)part.BodyPart).ToArray();
        var selectedMaterials = ids.Where(id => IsVisible(source, id)).Select(MaterialAt)
            .DistinctBy(value => value?.FormId).ToArray();
        var result = new List<PartitionSelection>(selectedMaterials.Length);
        foreach (var material in selectedMaterials)
        {
            var visible = ids.Select(id => IsVisible(source, id) && MaterialAt(id)?.FormId == material?.FormId).ToArray();
            var triangles = SelectTriangles(mesh.Triangles, mesh.VertexCount, partitions, visible);
            if (triangles.Length != 0)
            {
                result.Add(new PartitionSelection(triangles, material));
            }
        }
        return result;
    }

    /// <summary>Preserves source triangle order/winding and requires complete, exact partition coverage.</summary>
    internal static ushort[] SelectTriangles(ushort[] source, int vertexCount, IReadOnlyList<ushort[]> partitions,
        IReadOnlyList<bool> visible)
    {
        if (source.Length % 3 != 0 || partitions.Count != visible.Count)
        {
            throw new InvalidDataException("Invalid Skyrim partition topology shape.");
        }
        var membership = new Dictionary<(int, int, int), Queue<bool>>();
        for (var group = 0; group < partitions.Count; group++)
        {
            var faces = partitions[group];
            if (faces.Length % 3 != 0)
            {
                throw new InvalidDataException("Invalid Skyrim partition faces.");
            }
            for (var index = 0; index < faces.Length; index += 3)
            {
                var key = Triangle(faces[index], faces[index + 1], faces[index + 2]);
                if (!membership.TryGetValue(key, out var flags))
                {
                    membership.Add(key, flags = new Queue<bool>());
                }
                flags.Enqueue(visible[group]);
            }
        }
        var result = new List<ushort>(source.Length);
        for (var index = 0; index < source.Length; index += 3)
        {
            var a = source[index]; var b = source[index + 1]; var c = source[index + 2];
            if ((uint)a >= vertexCount || (uint)b >= vertexCount || (uint)c >= vertexCount ||
                !membership.TryGetValue(Triangle(a, b, c), out var flags) || flags.Count == 0)
            {
                throw new InvalidDataException("Skyrim partition topology does not cover the original mesh.");
            }
            if (flags.Dequeue()) { result.Add(a); result.Add(b); result.Add(c); }
        }
        if (membership.Values.Any(flags => flags.Count != 0))
        {
            throw new InvalidDataException("Skyrim partitions contain faces outside the original mesh.");
        }
        return [.. result];
    }

    internal sealed record PartitionSelection(ushort[] Triangles, TextureSetRecord? TextureSet);

    private static (int, int, int) Triangle(int a, int b, int c)
    {
        if (a <= b && a <= c)
        {
            return (a, b, c);
        }
        if (b <= c)
        {
            return (b, c, a);
        }
        return (c, a, b);
    }
}
