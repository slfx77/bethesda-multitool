using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     Locks the per-game <see cref="WaterProfile" /> mapping + the FNV constants that were hoisted out of
///     <c>WaterRenderer12</c>. A game reaches a recovered shader only on evidence — its own disassembled
///     program, its own fixed-function path, or a documented shared one; absent that it draws
///     <see cref="WaterProfile.Flat" />. The constants are asserted byte-for-byte so profile routing
///     cannot perturb FNV/FO3.
/// </summary>
public class WaterProfileTests
{
    [Fact]
    public void FalloutNewVegas_UsesTheCanonicalFnvProfile()
    {
        Assert.Same(WaterProfile.Fnv, WaterProfile.ForGame(BethesdaGame.FalloutNewVegas));
        Assert.Equal(WaterShaderVariant.FnvWater000, WaterProfile.ForGame(BethesdaGame.FalloutNewVegas).ShaderVariant);
    }

    [Fact]
    public void Fallout3_MapsToTheFnvProfile_IdenticalShaderpackageWaterSet()
    {
        // FO3's shaderpackage019.sdp is the identical water set to FNV, so FO3 shares the FNV variant.
        Assert.Same(WaterProfile.Fnv, WaterProfile.ForGame(BethesdaGame.Fallout3));
    }

    [Fact]
    public void Skyrim_UsesItsOpaqueSnapshotOutputVariantOverTheSharedColorCore()
    {
        // Skyrim's BSWaterShader shares the recovered FNV-family body/Fresnel/specular core, but
        // retail samples refraction in RGB and writes opaque alpha. Its profile therefore selects a
        // dedicated macro permutation/PSO rather than claiming the destination-blended RT-free output.
        var profile = WaterProfile.ForGame(BethesdaGame.Skyrim);
        Assert.Same(WaterProfile.Skyrim, profile);
        Assert.Equal(WaterShaderVariant.SkyrimWater, profile.ShaderVariant);
        Assert.Equal("water_fnv.frag.hlsl", profile.PixelShaderFile);
        Assert.Equal(WaterProfile.Fnv.DefaultShallow, profile.DefaultShallow);
        Assert.Equal(WaterProfile.Fnv.DefaultDeep, profile.DefaultDeep);
        Assert.Equal(WaterProfile.Fnv.DefaultReflection, profile.DefaultReflection);
    }

    [Fact]
    public void UnknownGamesWithNoRecoveredOrSourceBackedShader_DrawTheFlatTintedPlane()
    {
        // These have no disassembled water shader of their own and no evidence they share one, so
        // they get the flat tinted plane instead of FNV's engine math applied to foreign records.
        // Routing them back onto WATER000 would be exactly the guess the binary-RE-only policy bars.
        var profile = WaterProfile.ForGame(BethesdaGame.Unknown);
        Assert.Same(WaterProfile.Flat, profile);
        Assert.Equal(WaterShaderVariant.FlatTinted, profile.ShaderVariant);
        Assert.Equal("water_flat.frag.hlsl", profile.PixelShaderFile);
    }

    [Fact]
    public void Starfield_UsesItsDedicatedSourceBackedApproximation()
    {
        var profile = WaterProfile.ForGame(BethesdaGame.Starfield);

        Assert.Same(WaterProfile.Starfield, profile);
        Assert.Equal(WaterShaderVariant.StarfieldWaterApprox, profile.ShaderVariant);
        Assert.Equal("water_starfield.frag.hlsl", profile.PixelShaderFile);
        Assert.Equal(WaterProfile.Flat.DefaultShallow, profile.DefaultShallow);
        Assert.Equal(WaterProfile.Flat.SurfaceAlpha, profile.SurfaceAlpha);
    }

    [Fact]
    public void FlatProfile_IsTransparentAndTintedByItsOwnDefaultBlue()
    {
        var profile = WaterProfile.Flat;

        // Transparent by construction: an un-recovered game's water must not hide the scene under it.
        Assert.Equal(0.6f, profile.SurfaceAlpha);
        Assert.True(profile.SurfaceAlpha is > 0f and < 1f);
        // Its own tint, NOT FNV's: FNV's DefaultShallow is authored to be lit and then composited
        // with a reflection and a specular lobe, so on an unlit flat plane it reads near-black.
        Assert.Equal(new Vector3(0.10f, 0.28f, 0.42f), profile.DefaultShallow);
        Assert.NotEqual(WaterProfile.Fnv.DefaultShallow, profile.DefaultShallow);
        // The flat shader animates nothing — no legacy frame cycle can reach it.
        Assert.Equal(0f, profile.SurfaceFrameFps);
        Assert.Equal(LegacySurfaceFrameRole.None, profile.LegacyFrames);
    }

    [Fact]
    public void EveryGameResolvesToADeclaredProfile_AndNewGamesDefaultToFlat()
    {
        // ForGame's default arm is Flat, so a game added to BethesdaGame later renders a labelled
        // plane rather than silently inheriting FNV's recovered shader. Enumerating the enum keeps
        // that promise honest as the enum grows.
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            var profile = WaterProfile.ForGame(game);
            Assert.Contains(profile, (WaterProfile[])
            [
                WaterProfile.Fnv, WaterProfile.Skyrim, WaterProfile.Oblivion, WaterProfile.Fallout4,
                WaterProfile.Fallout76, WaterProfile.Morrowind, WaterProfile.Starfield,
                WaterProfile.Flat
            ]);
        }

        // The games explicitly kept on a recovered shader; everything else is Flat by default.
        Assert.NotSame(WaterProfile.Flat, WaterProfile.ForGame(BethesdaGame.Fallout3));
        Assert.NotSame(WaterProfile.Flat, WaterProfile.ForGame(BethesdaGame.FalloutNewVegas));
        Assert.NotSame(WaterProfile.Flat, WaterProfile.ForGame(BethesdaGame.Skyrim));
    }

    [Fact]
    public void Oblivion_UsesItsOwnDecompiledShaderVariant()
    {
        // Oblivion's WATER000.pso genuinely diverges from the shared RT-free math (view-angle body,
        // single sun specular — see oblivion_water_pixel_shader_decompiled.txt), so it is the one
        // game with its own variant. Renderer-side tuning stays the FNV set (Oblivion has no NNAM).
        var profile = WaterProfile.ForGame(BethesdaGame.Oblivion);
        Assert.Same(WaterProfile.Oblivion, profile);
        Assert.Equal(WaterShaderVariant.OblivionWater000, profile.ShaderVariant);
        Assert.Equal(WaterProfile.Fnv.NoiseTilingWorldUnits, profile.NoiseTilingWorldUnits);
        Assert.Equal(WaterProfile.Fnv.DepthTieBiasWorldUnits, profile.DepthTieBiasWorldUnits);
        Assert.Equal(12f, profile.SurfaceFrameFps);
    }

    [Fact]
    public void Fallout4_UsesItsOwnDecompiledShaderVariant()
    {
        // FO4's BSWaterShader was disassembled from the shipped D3D11 bytecode (Shaders011.fxp group 5;
        // fo4_water_pixel_shader_decompiled.txt) and genuinely diverges (Oren-Nayar diffuse, normalized
        // Kelemen/Schlick specular, depth-LUT body) — its own variant. FO76 is verified independently
        // in the test below rather than assumed identical.
        var profile = WaterProfile.ForGame(BethesdaGame.Fallout4);
        Assert.Same(WaterProfile.Fallout4, profile);
        Assert.Equal(WaterShaderVariant.Fo4Water, profile.ShaderVariant);
        Assert.Equal(WaterProfile.Fnv.NoiseTilingWorldUnits, profile.NoiseTilingWorldUnits);
        Assert.Equal(WaterProfile.Fnv.DepthTieBiasWorldUnits, profile.DepthTieBiasWorldUnits);
    }

    [Fact]
    public void Fallout76_UsesVerifiedCreationWaterArchitecture()
    {
        var profile = WaterProfile.ForGame(BethesdaGame.Fallout76);

        Assert.Same(WaterProfile.Fallout76, profile);
        Assert.Equal(WaterShaderVariant.Fo4Water, profile.ShaderVariant);
        Assert.Equal(WaterProfile.Fallout4.NoiseTilingWorldUnits, profile.NoiseTilingWorldUnits);
        Assert.Equal(WaterProfile.Fallout4.DepthTieBiasWorldUnits, profile.DepthTieBiasWorldUnits);
    }

    [Fact]
    public void Morrowind_UsesTheFixedFunctionAnimatedSurfaceVariant()
    {
        // Morrowind's plain sea has no water pixel shader: its surface is a water00-31 frame on the tile lattice of
        // 0x51e240, whose period comes from the ini and frame 00 (MorrowindSeaLattice), so the profile carries no
        // tile size (near miss: the old 819 = 8192 / SurfaceTileCount reading). The plain path draws with no depth
        // bias (0x51d790, 0x6b82a0; near miss: the inherited FNV 1-unit lift that drew the sea at Z 0 on the no-SRV
        // paths). Until the install's ini applies, the rate is the engine's SurfaceFPS default 15 (0x51bb30; near
        // miss: the shipped ini's 12) and the alpha the shipped World Alpha.
        var profile = WaterProfile.ForGame(BethesdaGame.Morrowind);
        Assert.Same(WaterProfile.Morrowind, profile);
        Assert.Equal(WaterShaderVariant.MorrowindWater, profile.ShaderVariant);
        Assert.Equal(15f, profile.SurfaceFrameFps);
        Assert.Equal(0.75f, profile.SurfaceAlpha);
        Assert.Equal(0u, profile.NoiseTilingWorldUnits);
        Assert.Equal(0f, profile.DepthTieBiasWorldUnits);
        Assert.Equal(LegacySurfaceFrameRole.Diffuse, profile.LegacyFrames);
    }

    [Fact]
    public void Morrowind_TakesSurfaceFpsAndWorldAlphaFromTheInstallsIni()
    {
        // The shipped Morrowind.ini: SurfaceFPS=12, World Alpha=0.75, Map Alpha=0.4. Near miss: Map Alpha, which the
        // game writes only while it renders its own local map (0x420db0).
        var shipped = MorrowindWaterIni.ReadFromIniText(
            "[Water]\nMap Alpha=0.4\nWorld Alpha=0.75\nSurfaceFPS=12\nSurfaceTileCount=10\n");
        var profile = WaterProfile.ForMorrowind(shipped);
        Assert.Equal(12f, profile.SurfaceFrameFps);
        Assert.Equal(0.75f, profile.SurfaceAlpha);

        var edited = WaterProfile.ForMorrowind(
            MorrowindWaterIni.ReadFromIniText("[Water]\nWorld Alpha=0.5\nSurfaceFPS=20\n"));
        Assert.Equal(20f, edited.SurfaceFrameFps);
        Assert.Equal(0.5f, edited.SurfaceAlpha);
        Assert.Equal(WaterShaderVariant.MorrowindWater, edited.ShaderVariant);
        Assert.Equal(0f, edited.DepthTieBiasWorldUnits);
    }

    [Fact]
    public void FnvProfile_ConstantsMatchTheHoistedWaterRenderer12Literals()
    {
        // These are the exact constants formerly hardcoded in WaterRenderer12. Asserting them pins the
        // Phase-1 hoist as byte-identical: any drift here would change the FNV/FO3 water render.
        var p = WaterProfile.Fnv;
        // Base-octave tile shrunk 2048→512 so the shader's 3 octaves yield fine ripple detail (~110 units).
        Assert.Equal(512u, p.NoiseTilingWorldUnits);
        // DepthTieBias was deliberately shrunk 8→1 world units: the original 8 over-drew water across floating
        // props near the surface (Skyrim ice floes z-fighting / hidden under water). Sub-unit shoreline depth
        // noise is still absorbed at 1, so the coplanar-shoreline anti-flicker fix (3D-2) is preserved.
        Assert.Equal(1f, p.DepthTieBiasWorldUnits);
        Assert.Equal(new Vector3(0.12f, 0.24f, 0.32f), p.DefaultShallow);
        Assert.Equal(new Vector3(0.03f, 0.09f, 0.16f), p.DefaultDeep);
        Assert.Equal(new Vector3(0.22f, 0.32f, 0.40f), p.DefaultReflection);
    }

    /// <summary>
    ///     Pins the legacy water00–31.dds binding roles the viewer's frame resolution keys on:
    ///     Morrowind samples the frames as its fixed-function diffuse, Oblivion as WATER000's global
    ///     NormalMap, and only Oblivion samples WATR TNAM as a per-water detail diffuse. Every other
    ///     game has no frame cycle (shader-variant water).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Morrowind, LegacySurfaceFrameRole.Diffuse, false)]
    [InlineData(BethesdaGame.Oblivion, LegacySurfaceFrameRole.GlobalNormal, true)]
    [InlineData(BethesdaGame.Fallout3, LegacySurfaceFrameRole.None, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, LegacySurfaceFrameRole.None, false)]
    [InlineData(BethesdaGame.Skyrim, LegacySurfaceFrameRole.None, false)]
    [InlineData(BethesdaGame.Fallout4, LegacySurfaceFrameRole.None, false)]
    [InlineData(BethesdaGame.Fallout76, LegacySurfaceFrameRole.None, false)]
    [InlineData(BethesdaGame.Starfield, LegacySurfaceFrameRole.None, false)]
    [InlineData(BethesdaGame.Unknown, LegacySurfaceFrameRole.None, false)]
    public void LegacyFrameRoles_PinPerGameBindings(
        BethesdaGame game, LegacySurfaceFrameRole frames, bool usesWatrDetail)
    {
        var profile = WaterProfile.ForGame(game);
        Assert.Equal(frames, profile.LegacyFrames);
        Assert.Equal(usesWatrDetail, profile.UsesWatrDetailTexture);
    }
}