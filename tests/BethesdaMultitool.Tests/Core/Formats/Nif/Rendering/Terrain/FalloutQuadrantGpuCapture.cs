using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>Builds the Fallout cell and records its per-quadrant indexed draws.</summary>
internal static class FalloutQuadrantGpuCapture
{
    internal static byte[] Capture(TerrainPipelineGpuFixture fixture, byte hidden)
    {
        var heights = new float[33, 33];
        for (var j = 0; j < 33; j++)
            for (var i = 0; i < 33; i++)
                heights[j, i] = 0.5f;
        var layers = new LandVisualData();
        for (byte quadrant = 0; quadrant < 4; quadrant++)
            layers.TextureLayers.Add(new LandTextureLayer
            {
                Kind = LandTextureLayerKind.Base, Quadrant = quadrant, TextureFormId = (uint)quadrant + 1
            });
        var cell = new CellRecord
        {
            GridX = 0, GridY = 0, FormId = 1,
            Heightmap = new LandHeightmap { HeightDeltas = [], ExactHeights = heights },
            HiddenLandQuadrants = hidden, LandVisualData = layers
        };
        const TerrainTriangleTopology topology = TerrainTriangleTopology.FalloutLandQuadrants;
        var cpu = TerrainCellCpuBuilder.BuildCellCpu((0, 0), cell, null, null, 33, topology, 0);
        var indices = TerrainMeshBuilder.BuildSharedIndexBufferData(33, topology);
        var vb = fixture.Upload<TerrainVertex>(cpu.Vertices!);
        var ib = fixture.Upload<ushort>(indices);
        var weights = fixture.Upload<ushort>(cpu.BlendWeights!);
        var mode = fixture.Upload<Vector4>([new Vector4(1, 1, 0, 0)], 256);
        var perQuadrant = new ID3D12Resource[LandQuadrants.Count];
        var commands = fixture.BeginTexturedFrame();
        for (var q = 0; q < perQuadrant.Length; q++)
        {
            var id = cpu.TextureSet!.TextureIds(q)[0];
            byte[] color = id switch
            {
                1 => [255, 0, 0, 255], 2 => [0, 255, 0, 255], 3 => [0, 0, 255, 255],
                4 => [255, 255, 0, 255], _ => throw new InvalidOperationException("Unknown test LAND texture.")
            };
            fixture.UploadColorTexture(q, 1, color);
            // The first uint at b1 selects diffuse slot zero. Upload clears the rest of the CBV.
            perQuadrant[q] = fixture.Upload<uint>([(uint)q], 256);
        }

        fixture.BindColorTarget(cpu.BlendQuadCount);
        commands.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerModeCbv, mode.GPUVirtualAddress);
        uint[] grid = [BitConverter.SingleToUInt32Bits(-0.5f), BitConverter.SingleToUInt32Bits(-0.5f),
            BitConverter.SingleToUInt32Bits(1f / 32f), 33, (uint)cpu.Grid.SquareQuads];
        commands.SetGraphicsRoot32BitConstants(GpuRootSignature12.Slots.TerrainCellGridConstants, grid, 0);
        commands.IASetVertexBuffers(0, new VertexBufferView(vb.GPUVirtualAddress,
            (uint)(cpu.Vertices!.Length * TerrainVertex.SizeInBytes), TerrainVertex.SizeInBytes));
        commands.IASetVertexBuffers(1, new VertexBufferView(weights.GPUVirtualAddress,
            (uint)(cpu.BlendWeights!.Length * sizeof(ushort)), TerrainVertexLayout.BlendWeightStrideFor(cpu.BlendQuadCount)));
        commands.IASetIndexBuffer(new IndexBufferView(ib.GPUVirtualAddress, (uint)(indices.Length * sizeof(ushort)),
            Format.R16_UInt));
        var indicesPerQuadrant = (uint)(indices.Length / LandQuadrants.Count);
        for (var q = 0; q < perQuadrant.Length; q++)
        {
            if (LandQuadrants.IsHidden(cpu.HiddenQuadrants, q)) continue;
            commands.SetGraphicsRootConstantBufferView(GpuRootSignature12.Slots.PerDrawCbv, perQuadrant[q].GPUVirtualAddress);
            commands.DrawIndexedInstanced(indicesPerQuadrant, 1, (uint)q * indicesPerQuadrant, 0, 0);
        }
        return fixture.ReadColorTarget();
    }
}
