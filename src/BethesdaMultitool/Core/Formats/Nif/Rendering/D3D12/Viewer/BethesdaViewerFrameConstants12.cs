#if WINDOWS_GUI
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using Vortice.Direct3D12;

namespace BethesdaMultitool;

/// <summary>
///     Shared native frame constants for viewport and windowless presentation: neutral unless the caller supplies a
///     resolved atmosphere (the world capture's <c>--hour</c>).
/// </summary>
internal static class BethesdaViewerFrameConstants12
{
    // Keep the mandatory b3 upload aligned with NifHeadlessRenderer.BindFlatAtmosphere: ten base
    // vectors, four matrices, four shadow vectors, six directional-ambient vectors,
    // GrassSunColorScale, ClipPlane, then Skyrim's three matrix rows + mode. Zero lighting/fog fields select reference.frag's stable
    // 0.4 + 0.6*Lambert presentation light; the three non-zero W lanes retain HDR/emissive behavior
    // and disable clipping. A real contextual scene session may overwrite b3 after this baseline.
    private const int NeutralAtmosphereClipPlaneFloat4Slot = AtmosphereConstantBufferLayout.ClipPlaneFloat4Slot;
    private const int NeutralAtmosphereBytes = (int)AtmosphereConstantBufferLayout.ByteSize;
    private const int EmptyPointLightBytes = 4 * 16;
    private static readonly byte[] NeutralAtmosphereConstants = CreateNeutralAtmosphereConstants();
    private static readonly byte[] EmptyPointLightConstants = CreateEmptyPointLightConstants();

    /// <summary>Creates the live viewer neutral atmosphere, retaining emissive scale and a disabled clip plane.</summary>
    private static byte[] CreateNeutralAtmosphereConstants()
    {
        var constants = new float[NeutralAtmosphereBytes / sizeof(float)];
        constants[4 * 4 + 3] = 1f; // SkyHorizon.w: HDR/reference Lighting30 route active.
        constants[9 * 4 + 3] = 1f; // CameraOrigin.w: neutral emissive multiplier.
        constants[NeutralAtmosphereClipPlaneFloat4Slot * 4 + 3] = 1f; // clip(+1): neutral half-space.
        var bytes = new byte[NeutralAtmosphereBytes];
        Buffer.BlockCopy(constants, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    /// <summary>Creates one empty point-light tile and its required dimensions.</summary>
    private static byte[] CreateEmptyPointLightConstants()
    {
        var constants = new byte[EmptyPointLightBytes];
        BitConverter.TryWriteBytes(constants.AsSpan(0, sizeof(int)), 1);
        BitConverter.TryWriteBytes(constants.AsSpan(sizeof(int), sizeof(int)), 1);
        return constants;
    }

    /// <summary>Binds the same neutral atmosphere and point-light defaults for live and offscreen native frames.</summary>
    /// <param name="commandList">The current recording with the native viewer root signature already bound.</param>
    /// <param name="frameIndex">The retired frame slot whose ring storage can be reused.</param>
    /// <param name="ringBuffer">Frame-owned upload storage retained through GPU completion.</param>
    /// <param name="atmosphere">
    ///     A resolved atmosphere uploaded in place of the neutral bytes; null keeps the neutral constants byte for
    ///     byte. The empty point-light and tile allocations are the same either way.
    /// </param>
    internal static void Bind(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        Core.Formats.Nif.Rendering.Gpu.D3D12.GpuRingBuffer12 ringBuffer,
        Core.Formats.Nif.Rendering.D3D12.AtmosphereConstants12? atmosphere = null)
    {
        var atmosphereBytes = atmosphere?.ToBytes() ?? NeutralAtmosphereConstants;
        var allocation = ringBuffer.Allocate(frameIndex, NeutralAtmosphereBytes);
        Marshal.Copy(
            atmosphereBytes,
            0,
            allocation.CpuPtr,
            atmosphereBytes.Length);
        commandList.SetGraphicsRootConstantBufferView(
            Core.Formats.Nif.Rendering.Gpu.D3D12.GpuRootSignature12.Slots.AtmosphereCbv,
            allocation.GpuAddress);

        // Match NifHeadlessRenderer.BindFlatAtmosphere completely. With a zero atmosphere light
        // count the reference shader never dereferences t9. The same deterministic allocation can
        // carry t10's required 1x1 tile header plus an empty mask.
        var emptyLights = ringBuffer.Allocate(frameIndex, EmptyPointLightBytes, 16);
        Marshal.Copy(
            EmptyPointLightConstants,
            0,
            emptyLights.CpuPtr,
            EmptyPointLightConstants.Length);
        commandList.SetGraphicsRootShaderResourceView(
            Core.Formats.Nif.Rendering.Gpu.D3D12.GpuRootSignature12.Slots.PointLightsSrv,
            emptyLights.GpuAddress);
        commandList.SetGraphicsRootShaderResourceView(
            Core.Formats.Nif.Rendering.Gpu.D3D12.GpuRootSignature12.Slots.PointLightTilesSrv,
            emptyLights.GpuAddress);
    }

}
#endif
