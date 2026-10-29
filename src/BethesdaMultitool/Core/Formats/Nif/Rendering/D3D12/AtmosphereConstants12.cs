#if WINDOWS_GUI
using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

// CPU mirror of the b3 `cbuffer Atmosphere` the lighting/sky/water shaders declare. 10 float4
// = 160 bytes before the shadow constants (CB-aligned by the ring buffer). When a flag is 0 the shader falls back to its
// pre-atmosphere behavior, so a disabled toggle keeps that aspect of the scene looking flat.
// (Shaders that don't apply fog — e.g. skybox — declare only the leading float4s they use, which
// is layout-safe since later fields are appended at the end.)
// Moved verbatim out of WorldView3DControl.Frame.cs (FNV-DAYLIGHT slice C) so the windowless world capture
// (`render world --hour`) packs the very same constants the 3D view uploads; the view's BindAtmosphereConstants
// still builds and binds it.
[StructLayout(LayoutKind.Sequential)]
internal struct AtmosphereConstants12
{
    public Vector4 SunDirIntensity; // xyz = sun world dir (toward sun), w = intensity
    public Vector4 SunColorLighting; // rgb = sun color, w = lightingEnabled (0/1)
    public Vector4 AmbientColor; // rgb = ambient, w = spare
    public Vector4 SkyTopSkyEnabled; // rgb = sky-top color, w = skyEnabled (0/1)
    public Vector4 SkyHorizon; // rgb = sky-horizon color, w = effective HDR active (0/1)
    public Vector4 FogColorFogEnabled; // rgb = fog color, w = fogEnabled (0/1)
    public Vector4 Params; // x = gameHour, y = fogNear, z = fogFar, w = placed-light count
    public Vector4 CameraPosFogPower; // xyz = camera world pos (0 in camera-relative mode), w = fog power

    public Vector4 FogFarColorMax; // rgb = far-fog color, w = maximum powered fog amount

    // Camera-relative render origin the scene VS subtract from each world vertex before
    // projection (0 when camera-relative is off). The PS shaders that read this CB
    // declare only the prefix they use, so fields appended after their prefix are layout-safe.
    public Vector4 CameraOrigin; // xyz = render origin (= camera world pos),

    // w = IMGS EmissiveMult (explicit 1 when inactive)
    // Sun shadow CASCADES (appended after CameraOrigin — same append-safe contract). Each
    // matrix maps origin-relative world positions (the PS's vWorldPos space) into that
    // cascade's shadow clip; each params float4 packs (enabled, texel UV size, normalized
    // depth bias, bindless SRV slot). The PS picks the smallest containing cascade; all
    // params.x == 0 short-circuits ShadowFactor to 1.0, keeping the scene pixel-identical.
    public Matrix4x4 ShadowMatrix0;
    public Matrix4x4 ShadowMatrix1;
    public Matrix4x4 ShadowMatrix2;
    public Matrix4x4 ShadowMatrix3;
    public Vector4 ShadowParams0;
    public Vector4 ShadowParams1;
    public Vector4 ShadowParams2;

    public Vector4 ShadowParams3;

    // Full WTHR DALC directional-ambient cube. PositiveX.w is the explicit presence flag;
    // legacy weather keeps all six zero and shaders use AmbientColor.rgb unchanged.
    public Vector4 AmbientPositiveX;
    public Vector4 AmbientNegativeX;
    public Vector4 AmbientPositiveY;
    public Vector4 AmbientNegativeY;
    public Vector4 AmbientPositiveZ;
    public Vector4 AmbientNegativeZ;

    /// <summary>
    ///     Classic FO3/FNV grass sun term: rgb = the sun colour WITHOUT the imagespace
    ///     SunlightDimmer (retail's TallGrassShader copies NiLight m_kDiffuseColor raw; only
    ///     BSShaderLightingProperty applies the dimmer, i.e. to statics/actors/LAND), w = the
    ///     imagespace GrassDimmer the engine writes into the grass VS AddlParams.x. w == 0 marks
    ///     the lane unset so consumers fall back to today's behaviour.
    /// </summary>
    public Vector4 GrassSunColorScale;

    /// <summary>
    ///     Half-space clip plane in origin-relative <c>vWorldPos</c> space, consumed by the
    ///     terrain + reference PS entry (<c>clip(dot(p, xyz) + w)</c>). The neutral default
    ///     (0,0,0,1) clips nothing; the water-reflection mirror pass binds (0,0,1,−h′) so
    ///     below-plane geometry never enters the mirror.
    /// </summary>
    public Vector4 ClipPlane;

    // Skyrim's retail BSLightingShader consumes a row-major float3x4, not the six raw cube
    // faces. Kept after the shared cube so Fallout 76 and every manual neutral b3 writer retain
    // their existing offsets. DirectionalAmbientMode.x == 1 selects these rows in the shader.
    public Vector4 SkyrimDirectionalAmbientRow0;
    public Vector4 SkyrimDirectionalAmbientRow1;
    public Vector4 SkyrimDirectionalAmbientRow2;
    public Vector4 DirectionalAmbientMode;

    public const uint ByteSize = AtmosphereConstantBufferLayout.ByteSize;

    static AtmosphereConstants12()
    {
        Debug.Assert(
            (uint)Marshal.SizeOf<AtmosphereConstants12>() == ByteSize,
            "AtmosphereConstants12 must remain byte-identical to atmosphere.hlsli.");
        Debug.Assert(
            Marshal.OffsetOf<AtmosphereConstants12>(nameof(ClipPlane)).ToInt32() ==
            AtmosphereConstantBufferLayout.ClipPlaneFloat4Slot * AtmosphereConstantBufferLayout.Float4ByteSize);
        Debug.Assert(
            Marshal.OffsetOf<AtmosphereConstants12>(
                nameof(SkyrimDirectionalAmbientRow0)).ToInt32() ==
            AtmosphereConstantBufferLayout.SkyrimDirectionalAmbientRow0Float4Slot *
            AtmosphereConstantBufferLayout.Float4ByteSize);
        Debug.Assert(
            Marshal.OffsetOf<AtmosphereConstants12>(
                nameof(DirectionalAmbientMode)).ToInt32() ==
            AtmosphereConstantBufferLayout.DirectionalAmbientModeFloat4Slot *
            AtmosphereConstantBufferLayout.Float4ByteSize);
    }

    public static AtmosphereConstants12 From(
        AtmosphereState.Resolved a,
        BethesdaGame game,
        float gameHour,
        Vector3 cameraPos,
        float lightingEnabled,
        float skyEnabled,
        float fogEnabled,
        float placedLightCount,
        Vector3 cameraOrigin,
        float ambientScale = 0.3f,
        ShadowMapRenderer12.ShadowSampleConstants shadow = default,
        float emissiveMult = 1f,
        bool hdrActive = true,
        float sunlightScale = 1f,
        float grassScale = 1f)
    {
        var directionalAmbient = AuthoredSkyArchitecture.SelectDirectionalAmbientForUpload(
            game, AuthoredSkyArchitecture.ExplicitOverride, a.DirectionalAmbient);
        var useSkyrimDirectionalAmbient = SkyrimDirectionalAmbientTransform.TryCreate(
            game, directionalAmbient, out var skyrimDirectionalAmbient);

        return new()
        {
            SunDirIntensity = new Vector4(a.SunWorldDirection, a.SunIntensity),
            SunColorLighting = new Vector4(a.SunColor * sunlightScale, lightingEnabled),
            // Grass takes the sun colour RAW plus its own dimmer — see the field doc above.
            GrassSunColorScale = new Vector4(a.SunColor, grassScale),
            // w carries the per-game ambient ("fill") scale read by the object/terrain shaders.
            AmbientColor = new Vector4(a.AmbientColor, ambientScale),
            SkyTopSkyEnabled = new Vector4(a.SkyTopColor, skyEnabled),
            // Spare w is the explicit HDR branch used only by classic Lighting30. This avoids
            // overloading EmissiveMult=0, which is valid authored IMGS data.
            SkyHorizon = new Vector4(a.SkyHorizonColor, hdrActive ? 1f : 0f),
            FogColorFogEnabled = new Vector4(a.FogColor, fogEnabled),
            Params = new Vector4(gameHour, a.FogNear, a.FogFar, placedLightCount),
            CameraPosFogPower = new Vector4(cameraPos, a.FogPower),
            FogFarColorMax = new Vector4(a.FogFarColor, a.FogMaxOpacity),
            // w = IMGS EmissiveMult (hdrData[3]); manual/headless CB writers likewise upload
            // an explicit neutral 1 when no imagespace is active.
            CameraOrigin = new Vector4(cameraOrigin, emissiveMult),
            ShadowMatrix0 = shadow.Matrix0,
            ShadowMatrix1 = shadow.Matrix1,
            ShadowMatrix2 = shadow.Matrix2,
            ShadowMatrix3 = shadow.Matrix3,
            ShadowParams0 = shadow.Params0,
            ShadowParams1 = shadow.Params1,
            ShadowParams2 = shadow.Params2,
            ShadowParams3 = shadow.Params3,
            AmbientPositiveX = directionalAmbient is { } cube
                ? new Vector4(cube.PositiveX, 1f)
                : Vector4.Zero,
            AmbientNegativeX = directionalAmbient is { } cubeNx
                ? new Vector4(cubeNx.NegativeX, 0f)
                : Vector4.Zero,
            AmbientPositiveY = directionalAmbient is { } cubePy
                ? new Vector4(cubePy.PositiveY, 0f)
                : Vector4.Zero,
            AmbientNegativeY = directionalAmbient is { } cubeNy
                ? new Vector4(cubeNy.NegativeY, 0f)
                : Vector4.Zero,
            AmbientPositiveZ = directionalAmbient is { } cubePz
                ? new Vector4(cubePz.PositiveZ, 0f)
                : Vector4.Zero,
            AmbientNegativeZ = directionalAmbient is { } cubeNz
                ? new Vector4(cubeNz.NegativeZ, 0f)
                : Vector4.Zero,
            SkyrimDirectionalAmbientRow0 = useSkyrimDirectionalAmbient
                ? skyrimDirectionalAmbient.Row0
                : Vector4.Zero,
            SkyrimDirectionalAmbientRow1 = useSkyrimDirectionalAmbient
                ? skyrimDirectionalAmbient.Row1
                : Vector4.Zero,
            SkyrimDirectionalAmbientRow2 = useSkyrimDirectionalAmbient
                ? skyrimDirectionalAmbient.Row2
                : Vector4.Zero,
            DirectionalAmbientMode = useSkyrimDirectionalAmbient
                ? new Vector4(1f, 0f, 0f, 0f)
                : Vector4.Zero
        };
    }

    /// <summary>
    ///     Copies exactly <see cref="ByteSize" /> bytes of this value, the upload a frame-constant writer that
    ///     has no typed ring pointer (BethesdaViewerFrameConstants12) hands to the GPU.
    /// </summary>
    /// <returns>The constant buffer bytes in the layout of atmosphere.hlsli.</returns>
    internal readonly byte[] ToBytes()
    {
        var copy = this;
        return MemoryMarshal.AsBytes(MemoryMarshal.CreateSpan(ref copy, 1)).ToArray();
    }
}
#endif
