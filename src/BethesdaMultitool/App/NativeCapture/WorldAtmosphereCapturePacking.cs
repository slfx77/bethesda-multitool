// SPDX-License-Identifier: 0BSD
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>
///     The packing half of <see cref="WorldAtmosphereCaptureContext" /> (CORE-SPLIT): the record compiles in the
///     platform-neutral library, while <see cref="AtmosphereConstants12" /> is Windows-only, so the method that was the
///     record's <c>#if WINDOWS_GUI</c> member is this extension in the Windows executable. Its call site,
///     <c>atmosphere?.Pack(display, camera.Eye)</c> in WorldTerrainNativeCapture12, reads as before.
/// </summary>
internal static class WorldAtmosphereCapturePacking
{
    /// <summary>
    ///     Packs the b3 constants the viewer's BindAtmosphereConstants would upload for this hour and weather, for an
    ///     orthographic, absolute-world frame: lighting on, sky, fog and placed lights off, no shadow constants, the
    ///     camera origin at zero and the shading camera at the orthographic eye (as the viewer's ortho path passes
    ///     its eye), the game profile's ambient scale, the grade's EmissiveMult, sunlight and grass scales, and the
    ///     neutral clip plane (0, 0, 0, 1) the viewer sets after <see cref="AtmosphereConstants12.From" />.
    /// </summary>
    /// <param name="context">The capture's atmosphere at its hour.</param>
    /// <param name="imageSpace">The capture's resolved display grade.</param>
    /// <param name="eye">The capture camera's world-space eye.</param>
    /// <returns>The constants to bind in place of the neutral ones.</returns>
    internal static AtmosphereConstants12 Pack(this WorldAtmosphereCaptureContext context,
        WorldTerrainImageSpace imageSpace, Vector3 eye)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(imageSpace);
        const bool hdrActive = WorldAtmosphereCaptureContext.HdrActive;
        var game = context.Game;
        var sky = GpuTonemapSettings.ResolveSceneSkyColorTransform(imageSpace.Settings, game, hdrActive,
            isInterior: false);
        var resolved = AtmosphereState.ApplySkyColorTransform(context.Resolve(), sky.Scale, sky.Bias);
        var constants = AtmosphereConstants12.From(
            resolved, game, context.GameHour, eye, lightingEnabled: 1f, skyEnabled: 0f, fogEnabled: 0f,
            placedLightCount: 0f, cameraOrigin: Vector3.Zero,
            ambientScale: GameProfiles.For(game).AmbientLightScale,
            emissiveMult: imageSpace.Settings.EmissiveMult, hdrActive: hdrActive,
            sunlightScale: context.ResolveSunlightScale(imageSpace),
            grassScale: GpuTonemapSettings.ResolveSceneGrassScale(imageSpace.Settings, game, hdrActive,
                isInterior: false));
        constants.ClipPlane = new Vector4(0f, 0f, 0f, 1f);
        return constants;
    }
}
