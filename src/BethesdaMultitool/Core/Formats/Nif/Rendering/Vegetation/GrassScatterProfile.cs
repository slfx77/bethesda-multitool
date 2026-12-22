using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;

internal enum GrassPositionQuantization
{
    None,
    FloorWorldUnits,
    HalfRelativeToTwelveCellBlock
}

/// <summary>
///     Engine-family grass scatter constants. The candidate formula and defaults are recovered from
///     FNV's MemDebug XEX/PDB, retail Skyrim 1.9.32's executable/MAP, and Fallout 4's official PDB.
/// </summary>
internal readonly record struct GrassScatterProfile(
    bool Supported,
    float MinGrassSize,
    int EvalRadius,
    int MaxGrassEntriesPerTexture,
    float TexturePercentageThreshold,
    GrassPositionQuantization PositionQuantization,
    TerrainTriangleTopology? TerrainTopology,
    bool FloorSampledHeight,
    GrassDistanceEnvelope DistanceEnvelope,
    TerrainGridLineOwner GridLineOwner)
{
    internal static GrassScatterProfile ForGame(BethesdaGame game)
    {
        return game switch
        {
            // Oblivion.exe 1.2.0416, read and emulated, verified (OB-GRASS; see
            // docs/formats/oblivion-grass-creategrass-20261028.md). The [Grass] values the image holds:
            // iMinGrassSize 80 (0x00B09B20), iGrassDensityEvalSize 2 (0x00B08B64), iMaxGrassTypesPerTexure 2
            // (0x00B08B5C; the GNAM loop's `jg` takes three), fTexturePctThreshold 0x3E99999A = 0.3 (0x00B08B6C, read
            // only at 0x004C0689; not in Oblivion_default.ini), fGrassStartFadeDistance 2000 and fGrassEndDistance
            // 3000 (0x00B09B10, 0x00B09B18: an END distance, so the range is 1000). The placement runs through
            // Tes4GrassPlacementRules, which this arm configures (minimum size, eval size, entries, threshold);
            // PositionQuantization, TerrainTopology and FloorSampledHeight document what that path does: X and Y
            // floored (0x004EAC1A..0x004EAC84), the height the plane of 0x004C3030's checkerboard triangle (a lattice
            // line goes to the PREVIOUS square, GridLineOwner; Tes4GrassLand applies it), floored after the water gate
            // (0x004EADD5..0x004EAE05).
            BethesdaGame.Oblivion => new GrassScatterProfile(
                true, 80f, 2, 3, 0.3f, GrassPositionQuantization.FloorWorldUnits,
                TerrainTriangleTopology.AlternatingCheckerboard, true,
                new GrassDistanceEnvelope(2000f, 1000f), TerrainGridLineOwner.PreviousSquare),

            // Shipped iMinGrassSize=80 and iGrassDensityEvalSize=2. The INI's
            // iMaxGrassTypesPerTexture=2 is an inclusive zero-based index: the engine loop uses <=,
            // so up to three GNAM entries are consumed. CreateGrass floors jittered XY, queries
            // TESObjectLAND's checkerboard triangle planes, then floors the returned Z.
            // FO3 parity 2026-08-10: FO3 ships a byte-identical [Grass] INI block and quality ladder
            // (VeryHigh fade 7000+1000), and its retail x86 implements the same CreateGrass floor
            // quantization + floored height (0x007B3420) and GetCoordData checkerboard (0x007220D0) —
            // TestOutput/fo3-parity-2026-08/census/fo3-decompile-spotchecks.md. Retail Fallout3.esm
            // authors 9 GRAS records (all flags 0x06); before this arm FO3 rendered ZERO grass.
            // A grid line keeps the square AFTER it here (SA-3 in docs/formats/landscape-triangulation-20261027.md,
            // section 6; owner call OC-4: later, after measuring the New Vegas grass re-pins). GetCoordData gives it
            // the square before in both games' builds read (ev-15), and whether their CreateGrass slope reads that
            // triangle's normal is not in the note.
            BethesdaGame.FalloutNewVegas or BethesdaGame.Fallout3 => new GrassScatterProfile(
                true, 80f, 2, 3, 0f, GrassPositionQuantization.FloorWorldUnits,
                TerrainTriangleTopology.AlternatingCheckerboard, true,
                new GrassDistanceEnvelope(7000f, 1000f), TerrainGridLineOwner.NextSquare),

            // TESV.exe 1.9.32 dynamic initializers: 20, 2 (inclusive => three entries), and 0.
            // Terrain, read in the TESV.map image (FileVersion 1.1.21.0; the shipped 1.9.32's grass path is not read
            // and is Inferred to match): CreateGrass (0x0048E970) asks GetCoordData (0x0048ED4B), then GetLandData
            // (0x0050D0E0, called at 0x0048ED7A). The height is the plane of the checkerboard triangle GetCoordData
            // chose; the slope gate (0x0048EF47..0x0048EF69) and fit to slope read that triangle's unit face normal,
            // which CreateGrass copies over GetLandData's first output, a stored vertex normal
            // (0x0048EF35..0x0048EF42). That plane and normal are what TrySampleTriangle returns with
            // GridLineOwner PreviousSquare: GetCoordData gives an interior grid line and the one-unit band after it to
            // the square before (ev-15; docs/formats/landscape-triangulation-20261027.md, section 2), so a blade there
            // stands on that square's plane (extrapolated in the band) and its slope gate and fit to slope read that
            // square's face normal (until 2026-11-20 BMT took the square after the line, SA-3). One stated
            // approximation (SA-4 in the note's section 6): a candidate whose truncated world X and Y are both
            // multiples of 128 may take the stored vertex normal instead, through a compare against stack bytes an
            // earlier call left (Read and Emulated; in play Open); BMT always takes the face normal.
            BethesdaGame.Skyrim => new GrassScatterProfile(
                true, 20f, 2, 3, 0f, GrassPositionQuantization.HalfRelativeToTwelveCellBlock,
                TerrainTriangleTopology.AlternatingCheckerboard, false,
                // TESV 1.9.32 retail defaults: fGrassStartFadeDistance=3500 and
                // fGrassFadeRange=1000. Like the recovered FNV path, the shader's fade signal is an
                // endpoint gate rather than a gradual opacity fade.
                new GrassDistanceEnvelope(3500f, 1000f),
                TerrainGridLineOwner.PreviousSquare),

            // Fallout4_Default.ini ships iMinGrassSize=20; the PDB-backed manager uses eval radius 2
            // and the same inclusive maximum-entry loop.
            BethesdaGame.Fallout4 => new GrassScatterProfile(
                true, 20f, 2, 3, 0f, GrassPositionQuantization.HalfRelativeToTwelveCellBlock,
                null, false, default, TerrainGridLineOwner.NextSquare),
            _ => default
        };
    }
}

/// <summary>
///     Viewer grass-distance envelope in horizontal world units. The viewer keeps an authoritative CPU
///     hard end and does not invent alpha, RGB, or mip fading.
///     <para>
///         Retail behavior is NOT uniform across games, so do not re-generalize this: for FNV and
///         Skyrim the engine supplies the configured start/range to a transformed-origin shader
///         metric and turns the result into only a zero/nonzero endpoint gate — not smooth opacity
///         (see <c>docs/research/grass_placement_pipeline.md</c>). OBLIVION differs: its
///         <c>GRASS2020.vso</c> (retail <c>Shaders\shaderpackage019.sdp</c>, disassembled 2026-07-25)
///         computes a genuine LINEAR opacity ramp —
///         <c>oT5.w = saturate((d - AlphaParam.x) / AlphaParam.y) * (1 - saturate((d - AlphaParam.z) / AlphaParam.w))</c>
///         — which its pixel shader multiplies straight into a blended output with no binarization.
///         That ramp IS implemented for TES4 (2026-08-10) in
///         <c>reference_grass_oblivion.{vert,frag}.hlsl</c>, driven by this profile's shipped
///         envelope values; the CPU hard end (2000 → 3000) is KEPT underneath it — a fully faded
///         blade must still be culled for draw count, the ramp only hides the boundary. Since OB-GRASS the
///         ramp's d is the engine's own, GRASS2020's four-component clip-space length (about sqrt(2) x depth
///         at screen center; the engine's clip z taken as w, stated approximation SA-6), over the fill
///         (0, 0, 2000, 1000) Oblivion.exe writes from fGrassStartFadeDistance and fGrassEndDistance
///         (0x004EBDA0); the CPU hard end stays this horizontal 3000. The blend
///         it relies on is the restored path: the 2026-07-25 cutout/A2C reroute was reverted
///         2026-07-26 after retail in-game oracles showed soft blade silhouettes.
///     </para>
/// </summary>
internal readonly record struct GrassDistanceEnvelope(float FadeStart, float FadeRange)
{
    internal bool Enabled =>
        float.IsFinite(FadeStart) && FadeStart >= 0f &&
        float.IsFinite(FadeRange) && FadeRange >= 0f &&
        float.IsFinite(FadeStart + FadeRange) &&
        FadeStart + FadeRange > 0f;

    internal float HardEnd => Enabled ? FadeStart + FadeRange : float.PositiveInfinity;

    /// <summary>The grass hard end cannot extend beyond the active horizontal render radius.</summary>
    internal float EffectiveHardEnd(float activeRenderDistance)
    {
        if (!Enabled) return float.PositiveInfinity;
        if (!float.IsFinite(activeRenderDistance)) return HardEnd;
        return MathF.Min(HardEnd, MathF.Max(0f, activeRenderDistance));
    }
}

/// <summary>
///     Recovered FNV GRASS2000 phase and distance signals. The GRAS field is intentionally named a
///     multiplier: retail SetupGeometryConstants multiplies it directly by the default shader timer
///     divided by 3600, then multiplied by 2π. The available evidence does not establish the timer's
///     units and does not justify interpreting the multiplier as seconds or taking its reciprocal.
///     Wind displacement is fixed world +Y with a 5→125 setting interpolation, and vertex alpha is
///     squared.
/// </summary>
internal static class FnvTallGrassWind
{
    internal const float SpatialPhaseDivisor = 128f;

    // Retail defaults for the fGrassWindMagnitudeMin/Max settings. The shader lerps these
    // world-unit amplitudes with BSShaderManager::fWindMagnitude (weather wind byte / 255).
    internal const float GrassWindMagnitudeMinDefault = 5f;
    internal const float GrassWindMagnitudeMaxDefault = 125f;
    internal const double TimerUnitsPerCycleBase = 3600.0;
    internal const double TwoPi = Math.PI * 2.0;

    /// <summary>
    ///     The recovered GRASS2000 wind contract, shared by the classic Fallout pair. FO3 parity
    ///     2026-08-10: every GRASS shader entry in every package is byte-identical between FO3 and
    ///     FNV (76 entries, disassembly diff empty), FO3's TallGrassShader::SetupGeometryConstants
    ///     (0x00BAE9C0) computes the identical timer/3600·2π phase and 5/125 magnitude lerp, and
    ///     neither game ships a grass caster permutation. Keep this capability separate from the
    ///     grass-distance envelope: another game may acquire a distance policy without thereby
    ///     opting into these shader constants.
    /// </summary>
    internal static bool IsSupported(BethesdaGame game)
    {
        return game is BethesdaGame.FalloutNewVegas or BethesdaGame.Fallout3;
    }

    internal static float SanitizeWaveMultiplier(float value)
    {
        return float.IsFinite(value) && value > 0f ? value : 0f;
    }

    internal static float ComputeWindMagnitude(float windMagnitudeFraction)
    {
        var fraction = float.IsFinite(windMagnitudeFraction)
            ? Math.Clamp(windMagnitudeFraction, 0f, 1f)
            : 0f;
        return GrassWindMagnitudeMinDefault +
               (GrassWindMagnitudeMaxDefault - GrassWindMagnitudeMinDefault) * fraction;
    }

    internal static float ComputeTimePhaseRadians(double timerValue, float grassWaveMultiplier)
    {
        var multiplier = SanitizeWaveMultiplier(grassWaveMultiplier);
#pragma warning disable S1244 // exact zero is the "wave disabled" sentinel produced by SanitizeWaveMultiplier
        if (!double.IsFinite(timerValue) || multiplier == 0f)
#pragma warning restore S1244
        {
            return 0f;
        }

        var phase = timerValue / TimerUnitsPerCycleBase * multiplier * TwoPi;
        phase %= TwoPi;
        if (phase < 0.0) phase += TwoPi;
        return (float)phase;
    }

    internal static Vector2 EvaluateWorldOffset(
        Vector2 absolutePlacement,
        float windMagnitude,
        double timerValue,
        float grassWaveMultiplier,
        float authoredVertexAlpha)
    {
#pragma warning disable S1244 // exact zero is the "wind disabled" sentinel; near-zero magnitudes still sway
        if (!float.IsFinite(windMagnitude) || windMagnitude == 0f)
#pragma warning restore S1244
        {
            return Vector2.Zero;
        }

        var weight = Math.Clamp(authoredVertexAlpha, 0f, 1f);
        var phase = (absolutePlacement.X + absolutePlacement.Y) / SpatialPhaseDivisor +
                    ComputeTimePhaseRadians(timerValue, grassWaveMultiplier);
        var amplitude = MathF.Sin(phase) * windMagnitude * weight * weight;
        return Vector2.UnitY * amplitude;
    }

    /// <summary>
    ///     Documents the configured 7000→8000 envelope using the viewer's horizontal culling metric.
    ///     Retail GRASS2000 evaluates its analogous signal from a transformed instance origin, then
    ///     turns the square into a binary output-alpha gate. This helper is therefore a culling-envelope
    ///     oracle, not an exact shader-space distance oracle and not a gradual-opacity or RGB fade.
    ///     Production visibility stays with the authoritative hard end.
    /// </summary>
    internal static float ComputeConfiguredEnvelopeSignal(
        float horizontalDistance,
        in GrassDistanceEnvelope envelope)
    {
        if (!envelope.Enabled) return 1f;
        if (!float.IsFinite(horizontalDistance)) return 0f;
        if (envelope.FadeRange <= 0f) return horizontalDistance < envelope.HardEnd ? 1f : 0f;
        return 1f - Math.Clamp(
            (MathF.Max(horizontalDistance, 0f) - envelope.FadeStart) / envelope.FadeRange,
            0f,
            1f);
    }
}

// REMOVED 2026-07-26: GrassCutoutPolicy / ReferenceRenderer12.IsGrassCutout. TES4 grass was rerouted
// from the sorted-blend path to the alpha-to-coverage cutout path on 2026-07-25, on the strength of a
// shaderpackage019 read claiming GRASS2002-2008.pso binarizes diffuse alpha. Retail IN-GAME oracles
// (user, 2026-07-26) show SOFT blade silhouettes, and the cutout made every card's texture boundary
// razor-sharp — with only 7-10 crossed cards per authored grass NIF (groundcovermediumgrass01 = 28
// verts / 14 tris, gclonggrass01 = 40 / 20) that exposed the individual quads the retail blend hides,
// which the user reported as "a couple triangles with harsh cutoffs". Reverted to the committed
// blend path. NOTE the shader claim was never persisted to an artifact and remains UNVERIFIED; the
// authored NiAlphaProperty (0x12ED = blend AND test @64-128) is consistent with the engine both
// testing and blending, which is exactly what the restored path does.

/// <summary>
///     Shared establishment/exact-cull predicate for the grass hard end. Establishment may pass the
///     cull-cache drift slack so its survivor list remains a superset; per-frame filtering passes zero
///     slack and therefore remains exact while a frozen batch is reused.
/// </summary>
internal static class GrassDistanceCullPolicy
{
    /// <summary>
    ///     Batch identity for the hard-end policy. Raw <c>IsGrass</c> is intentionally insufficient:
    ///     only game profiles with a recovered envelope split the established non-grass topology.
    /// </summary>
    internal static bool UsesEnvelope(bool isGrass, in GrassDistanceEnvelope envelope)
    {
        return isGrass && envelope.Enabled;
    }

    /// <summary>
    ///     Grass needs a per-instance copy even when generic tolerant/frustum refiltering is off.
    ///     In particular, disabling reference-frustum culling must not turn a widened 8512-unit
    ///     establishment survivor into a draw beyond the exact 8000-unit hard end.
    /// </summary>
    internal static bool RequiresExactPerInstanceFiltering(
        bool genericRefilter,
        bool usesGrassDistanceEnvelope)
    {
        return genericRefilter || usesGrassDistanceEnvelope;
    }

    internal static bool Passes(
        bool isGrass,
        in GrassDistanceEnvelope envelope,
        float horizontalDistanceSquared,
        float activeRenderDistance,
        float establishmentSlack = 0f)
    {
        if (!UsesEnvelope(isGrass, in envelope)) return true;
        if (!float.IsFinite(horizontalDistanceSquared) || horizontalDistanceSquared < 0f) return false;

        return horizontalDistanceSquared <= ReachSquared(in envelope, activeRenderDistance, establishmentSlack);
    }

    /// <summary>
    ///     The squared horizontal distance beyond which <see cref="Passes" /> rejects every grass placement; positive
    ///     infinity when the envelope is off. The drawn cull's broadphase compares a whole run of grass against it, so
    ///     both read the hard end from here.
    /// </summary>
    /// <param name="envelope">The game's grass distance envelope.</param>
    /// <param name="activeRenderDistance">Drawn radius in world units.</param>
    /// <param name="establishmentSlack">Straight-line slack added to the hard end; 0 for the exact rule.</param>
    /// <returns>The squared reach.</returns>
    internal static float ReachSquared(
        in GrassDistanceEnvelope envelope,
        float activeRenderDistance,
        float establishmentSlack = 0f)
    {
        var hardEnd = envelope.EffectiveHardEnd(activeRenderDistance);
        var slack = float.IsFinite(establishmentSlack) ? MathF.Max(0f, establishmentSlack) : 0f;
        var reach = hardEnd + slack;
        return reach * reach;
    }
}

internal static class GrassPositionQuantizer
{
    internal static void Quantize(
        ref float x,
        ref float y,
        int cellX,
        int cellY,
        float cellSize,
        GrassPositionQuantization quantization)
    {
        switch (quantization)
        {
            case GrassPositionQuantization.FloorWorldUnits:
                // FNV's CreateGrass explicitly floors both jittered world coordinates before the
                // terrain query. This matters for negative cells, where truncation would be wrong.
                x = MathF.Floor(x);
                y = MathF.Floor(y);
                break;
            case GrassPositionQuantization.HalfRelativeToTwelveCellBlock:
                // Skyrim/FO4 round-trip XY through binary16 relative to (cell / 12) * 12. The
                // recovered signed integer division truncates toward zero, so negative cells
                // -1..-11 deliberately use block origin zero rather than geometric floor(-1/12).
                var blockOriginX = cellX / 12 * 12 * cellSize;
                var blockOriginY = cellY / 12 * 12 * cellSize;
                x = blockOriginX + (float)(Half)(x - blockOriginX);
                y = blockOriginY + (float)(Half)(y - blockOriginY);
                break;
            case GrassPositionQuantization.None:
            default:
                break;
        }
    }
}
