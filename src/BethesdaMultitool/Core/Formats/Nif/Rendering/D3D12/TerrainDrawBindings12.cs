#if WINDOWS_GUI
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The per-draw bindings the near terrain (<see cref="TerrainRenderer12" />) and the Fallout 76 distant terrain
///     (FO76-TERRLOD, <c>TerrainLodRenderer12</c>) share, so both draw a grid and a texture set the same way. Moved out
///     of <see cref="TerrainRenderer12" /> without change (FO76-TERRLOD 4.12); the slot resolution now takes the
///     resolver it used to read from its own field.
/// </summary>
internal static class TerrainDrawBindings12
{
    /// <summary>
    ///     Hands the cell's grid to the vertex shader as root constants at <c>b4</c>. Mandatory on
    ///     EVERY terrain draw, in every pass: <see cref="TerrainVertex" /> carries no X or Y, so a
    ///     draw that skipped this would place the cell on whatever grid the previous draw left in the
    ///     root arguments: silently, and most visibly as two cells stacked on the same ground.
    /// </summary>
    internal static void BindCellGrid(ID3D12GraphicsCommandList cmd, CachedCellMesh12 entry)
    {
        Span<uint> constants =
        [
            BitConverter.SingleToUInt32Bits(entry.Grid.OriginX),
            BitConverter.SingleToUInt32Bits(entry.Grid.OriginY),
            BitConverter.SingleToUInt32Bits(entry.Grid.Spacing),
            (uint)entry.Grid.GridSize,
            (uint)entry.Grid.SquareQuads
        ];
        cmd.SetGraphicsRoot32BitConstants(GpuRootSignature12.Slots.TerrainCellGridConstants, constants, 0);
    }

    /// <summary>
    ///     Resolve the cell-wide diffuse and normal bindless texture indices the terrain shader
    ///     samples. The engine-default sentinel routes to DirtWasteland01 and its paired normal.
    ///     Missing authored normals use uint.MaxValue, which the shader maps to an exact flat normal.
    ///     Non-FNV games fill only that sentinel and remain on their old geometric-normal path.
    /// </summary>
    internal static TerrainMaterial12[] ResolveMaterials(TerrainTextureResolver12 resolver, CellTerrainTextureSet? set)
    {
        var materials = new TerrainMaterial12[set?.BindingCount ?? 1];
        for (var binding = 0; binding < materials.Length; binding++)
        {
            var slots = set is null ? ReadOnlySpan<uint>.Empty : set.TextureIds(binding);
            var indices = ResolveSlotTextureIndices(resolver, slots, out var diffuse, out var normals);
            materials[binding] = new TerrainMaterial12(indices, diffuse, normals);
        }
        return materials;
    }

    private static TerrainTextureIndices ResolveSlotTextureIndices(
        TerrainTextureResolver12 textureResolver,
        ReadOnlySpan<uint> slots,
        out GpuTextureCache12.Entry[] diffuseTextureEntries,
        out GpuTextureCache12.Entry?[]? normalTextureEntries)
    {
        var active = slots.Length;
        var indices = new TerrainTextureIndices();
        // Unused padded slots still receive valid descriptors, but their zero weights do not
        // make the default texture current demand. A textureless cell uses default slot zero.
        diffuseTextureEntries = new GpuTextureCache12.Entry[Math.Max(1, active)];
        normalTextureEntries = textureResolver.LandscapeNormalMappingEnabled
            ? new GpuTextureCache12.Entry?[CellTerrainTextureSet.MaxSlots]
            : null;
        unsafe
        {
            for (var slot = 0; slot < CellTerrainTextureSet.MaxSlots; slot++)
            {
                var hasAuthoredLayer = slot < active &&
                    slots[slot] != CellLayerWeightTable.EngineDefaultSentinelFormId;
                var entry = hasAuthoredLayer
                    ? textureResolver.Resolve(slots[slot])
                    : textureResolver.EngineDefault;
                indices.Index[slot] = entry.BindlessIndex;
                if (slot < diffuseTextureEntries.Length) diffuseTextureEntries[slot] = entry;

                if (!textureResolver.LandscapeNormalMappingEnabled)
                {
                    indices.NormalIndex[slot] = uint.MaxValue;
                    continue;
                }

                var normalEntry = hasAuthoredLayer
                    ? textureResolver.ResolveLandscapeNormal(slots[slot])
                    : textureResolver.EngineDefaultNormal;
                indices.NormalIndex[slot] = normalEntry?.BindlessIndex ?? uint.MaxValue;
                normalTextureEntries![slot] = normalEntry;
            }
        }
        return indices;
    }

    internal static uint BuildNormalBc5Mask(GpuTextureCache12.Entry?[]? normalTextureEntries)
    {
        if (normalTextureEntries is null)
        {
            return 0;
        }

        uint mask = 0;
        var count = Math.Min(normalTextureEntries.Length, CellTerrainTextureSet.MaxSlots);
        for (var slot = 0; slot < count; slot++)
        {
            if (normalTextureEntries[slot]?.NormalDecodeMode == GpuNormalDecodeMode.Bc5ReconstructZ ||
                normalTextureEntries[slot]?.NormalDecodeMode == GpuNormalDecodeMode.Bc5SignedReconstructZ)
            {
                mask |= 1u << slot;
            }
        }

        return mask;
    }

    internal static uint BuildNormalBc5SignedMask(GpuTextureCache12.Entry?[]? normalTextureEntries)
    {
        if (normalTextureEntries is null)
        {
            return 0;
        }

        uint mask = 0;
        var count = Math.Min(normalTextureEntries.Length, CellTerrainTextureSet.MaxSlots);
        for (var slot = 0; slot < count; slot++)
        {
            if (normalTextureEntries[slot]?.NormalDecodeMode == GpuNormalDecodeMode.Bc5SignedReconstructZ)
            {
                mask |= 1u << slot;
            }
        }

        return mask;
    }
}
#endif
