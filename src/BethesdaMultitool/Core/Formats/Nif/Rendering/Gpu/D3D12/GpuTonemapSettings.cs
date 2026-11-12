using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>How the tonemap pass maps the float scene target to the 8-bit display.</summary>
internal enum GpuTonemapMode
{
    /// <summary>
    ///     Plain clamp in the display composite. The static <c>FALLOUT_VIEWER_HDR=0</c> kill-switch
    ///     additionally restores the legacy 8-bit scene target; a live GUI mode change leaves the
    ///     float target in place.
    /// </summary>
    LegacyClamp = 0,

    /// <summary>
    ///     Gamma-corrected ACES filmic: decode 2.2 → exposure → curve → encode 1/2.2. Stand-in for
    ///     Fallout 76 until its imagespace stage is ported (Fallout 4 draws <see cref="EngineFallout4" />), and a
    ///     diagnostic override for other games.
    ///     The decode/encode pair fixes the "washed out" look of running ACES directly on gamma-space
    ///     scene values.
    /// </summary>
    GammaAces = 1,

    /// <summary>
    ///     The FO3/FNV engine HDR stage (decompile-grounded, see
    ///     docs/research/fnv_engine_hdr_imagespace.md): steady-state eye-adapt exposure
    ///     <c>TargetLUM / max(sum(adaptedAvgColor), TargetLUM)</c> plus the BrightPassBlur bloom term
    ///     <c>bloom·(0.5/denom)</c>, followed by the IMGS cinematic transform (saturation → tint →
    ///     contrast/brightness). Operates on gamma-space values exactly like the recovered FNV path.
    ///     FO3 runs New Vegas's code here (FO3-IDENTITY, read in Fallout3.exe 1.7.0.4 against FNV PC 1.4):
    ///     ImageSpaceEffectHDR::UpdateParams 0xBBD210 = FNV 0xBAE560 and Render 0xBBC8E0 = FNV 0xBADB90 at the
    ///     call level, and the 42 ISHDR*/ISBPBLUR* shader programs are byte-identical (C1, C5). Oblivion shares
    ///     the classic architecture pending its own gate; it supplies WTHR HNAM parameters and a neutral
    ///     cinematic grade.
    /// </summary>
    EngineFo3Fnv = 2,

    /// <summary>
    ///     Default-off Fallout 76 increment (<c>FALLOUT_VIEWER_MODERN_IMAGESPACE</c>; Fallout 4 draws
    ///     <see cref="EngineFallout4" /> whatever it says). Authored auto exposure and cinematic values are active;
    ///     unrecovered filmic/LUT/bloom topology is deliberately identity/disabled.
    /// </summary>
    CreationModern = 3,

    /// <summary>
    ///     FO3/FNV's non-HDR standalone cinematic effect: clamp the scene to its LDR input first,
    ///     then apply the currently supported IMGS/IMAD saturation, tint, contrast, and brightness
    ///     grade. It deliberately performs no exposure, adaptation, bloom, or HDR scene scaling.
    /// </summary>
    CinematicFo3Fnv = 4,

    /// <summary>
    ///     The classic launcher's middle "Bloom" state (
    ///     <c>
    ///         !bDoHighDynamicRange &amp;&amp;
    ///         bUseBlurShader
    ///     </c>
    ///     ): SDR display + bloom. Retail's LDR <c>[BlurShader]</c> topology is
    ///     UNRECOVERED (the shipped section has no bright-pass parameters at all), so this is a
    ///     documented stand-in: the classic reduction/adapt/bright-pass chain still runs — the
    ///     bright pass needs the adapted average for its threshold — but the composite clamps the
    ///     scene at neutral exposure (no eye-adapt scaling, no HDR display operator) and adds the
    ///     bloom term over it, then applies the classic grade (neutral for Oblivion — no IMGS).
    /// </summary>
    ClassicSdrBloom = 5,

    /// <summary>
    ///     Oldrim's recovered <c>BSImagespaceShaderHDRTonemapBlendCinematic</c> display equation,
    ///     two-lane light adaptation, and separable bright-pass bloom. This is the Skyrim default;
    ///     the Special Edition imagespace implementation remains unverified.
    /// </summary>
    EngineSkyrim = 6,

    /// <summary>
    ///     Fallout 4's ImageSpaceEffectHDR (1.10.155 0x142869A50, Steam 1.11.240 0x14220A730; FO4-NIGHT): box-mean
    ///     luma reduction, powf adaptation, exposure clamped lower (HDR[5]) then upper (HDR[4]), Hable over 2c, the
    ///     grade pivoting on the adapted luminance (<see cref="Fallout4ImageSpaceReference" />); bloom, LUT and fades
    ///     not drawn. BMT's Fallout 4 scene is gamma-encoded, so the stage decodes it by 2.2 first and encodes its
    ///     output by 1/2.2 (docs/formats/fallout4-hdr-imagespace-20261029.md).
    /// </summary>
    EngineFallout4 = 7
}

/// <summary>
///     The viewer GUI's post-processing selector — the retail launcher's three-way radio
///     (None / Bloom / HDR; <c>OblivionLauncher</c>/<c>Fallout3Launcher</c>/<c>FalloutNVLauncher</c>
///     ship the identical block). Replaces the old two-ToggleSwitch approximation: retail has no
///     HDR-with-bloom-off launcher state, so bloom-under-HDR remains a diagnostic-only gate.
/// </summary>
internal enum GpuTonemapGuiMode
{
    /// <summary>The launcher's "None": SDR clamp (FO3/FNV keep their standalone cinematic grade).</summary>
    Sdr = 0,

    /// <summary>The launcher's "Bloom": SDR + classic bloom (<see cref="GpuTonemapMode.ClassicSdrBloom" />).</summary>
    SdrBloom = 1,

    /// <summary>The launcher's "HDR": each family's engine HDR operator.</summary>
    Hdr = 2
}

/// <summary>
///     Scene-side color operation applied to the sky shader family before imagespace composition.
///     The two lanes are explicit because Creation games do not agree on the meaning of the field
///     historically labelled <c>SkyScale</c>: Skyrim's recovered BSSky shader adds HNAM[7], while
///     the still-partial FO4-family route retains its existing multiplicative interpretation.
///     <see cref="CloudScale" /> multiplies cloud-layer RGB only (Oblivion's SKYTEX.pso
///     <c>mul r0.xyz, r0, c4.y</c> under HDR, OB-SKYHDR stated approximation A-1); <see cref="Apply" /> leaves it
///     out because the atmosphere rows do not take it. A <c>default</c> value carries 0, which the sky
///     renderer treats as neutral (it applies only a finite positive scale).
/// </summary>
internal readonly record struct SceneSkyColorTransform(float Scale, float Bias, float CloudScale = 1f)
{
    internal static SceneSkyColorTransform Identity { get; } = new(1f, 0f);

    internal Vector3 Apply(Vector3 color)
    {
        return color * Scale + new Vector3(Bias);
    }
}

/// <summary>
///     Pure execution traits shared by the D3D12 pass and profiler. The fullscreen composite always
///     runs; these flags describe only the optional work recorded before it.
/// </summary>
internal readonly record struct GpuTonemapModeTraits(
    bool IsHdrDisplayOperator,
    bool UsesClassicReduction,
    bool UsesAdaptation,
    bool AllowsClassicBloom)
{
    internal const int CompositeDrawCount = 1;

    internal static GpuTonemapModeTraits For(GpuTonemapMode mode, bool enabled)
    {
        if (!enabled) return default;
        return mode switch
        {
            GpuTonemapMode.GammaAces => new GpuTonemapModeTraits(true, false, false, false),
            GpuTonemapMode.EngineFo3Fnv => new GpuTonemapModeTraits(true, true, true, true),
            GpuTonemapMode.CreationModern => new GpuTonemapModeTraits(true, false, true, false),
            // Oldrim has its own recovered ceiling-/4 reduction and two-lane adaptation. Its blur
            // effect shares the same exact two-pass topology and IEEE weight rows as this classic
            // infrastructure; Special Edition remains unverified.
            GpuTonemapMode.EngineSkyrim => new GpuTonemapModeTraits(true, true, true, true),
            // Fallout 4's read reduction and one-lane adaptation (FO4-NIGHT). Its bloom chain is unread (SA-3), so
            // the classic bloom graph is never scheduled for it.
            GpuTonemapMode.EngineFallout4 => new GpuTonemapModeTraits(true, true, true, false),
            // The standalone cinematic effect is an LDR grade, not an HDR display operator.
            GpuTonemapMode.CinematicFo3Fnv => new GpuTonemapModeTraits(false, false, false, false),
            // SDR display, but the classic reduction + adaptation still run: the bloom
            // bright-pass thresholds against the adapted average (the mode-5 composite itself
            // never samples it, so adaptation cannot change the base image).
            GpuTonemapMode.ClassicSdrBloom => new GpuTonemapModeTraits(false, true, true, true),
            _ => default
        };
    }

    internal static bool IsBloomActive(
        GpuTonemapMode mode, bool enabled, bool bloomEnabled, float brightScale)
    {
        return For(mode, enabled).AllowsClassicBloom && bloomEnabled && brightScale > 0f;
    }
}

/// <summary>Pure scheduling decision for the optional draws before the fullscreen composite.</summary>
internal readonly record struct GpuTonemapExecutionPlan(
    bool EngineMode,
    bool AdaptiveMode,
    bool BloomActive)
{
    internal static GpuTonemapExecutionPlan Create(
        bool enabled, GpuTonemapMode mode, bool bloomEnabled, float brightScale)
    {
        var traits = GpuTonemapModeTraits.For(mode, enabled);
        return new GpuTonemapExecutionPlan(
            traits.UsesClassicReduction,
            traits.UsesAdaptation,
            traits.AllowsClassicBloom && bloomEnabled && brightScale > 0f);
    }
}

/// <summary>
///     Which operand the classic ADAPT pass weights by <c>k = EyeAdaptSpeed^clamp(15 dt, 0, 1)</c>. The shader always
///     computes <c>lerp(previous, current, AdaptFactor)</c>; this selects how
///     <see cref="GpuTonemapSettings.AdaptFactor" /> is derived from k.
/// </summary>
internal enum ClassicAdaptWeighting
{
    /// <summary>
    ///     FO3/FNV ISHDRADAPT: <c>lrp(1 - k, AvgLum, Src0)</c> with Src0 the current frame (FO3-IDENTITY C1/C3),
    ///     so k is the CURRENT average's weight and <c>AdaptFactor = k</c>.
    /// </summary>
    Current = 0,

    /// <summary>
    ///     TES4 HDR006 (Oblivion.exe 1.2.0416, OB-SKYHDR H1-H4 and B3, Read):
    ///     <c>lrp r2, 1-k, AvgLum(s1), Src0(s0)</c> = <c>k x s0 + (1 - k) x s1</c> with s0 the history (0x7BE67D) and
    ///     s1 this frame's 1x1 average (+0x118), so k is the HISTORY's weight and <c>AdaptFactor = 1 - k</c>.
    /// </summary>
    History = 1
}

/// <summary>
///     Per-frame tonemap parameters. Engine-mode fields mirror the FO3/FNV IMGS DNAM values that feed
///     the engine's ISHDR* shader chain; defaults are the shipped <c>DefaultImageSpaceExterior</c>
///     (0x161) / <c>DefaultImageSpaceInterior</c> (0x160) records from FalloutNV.esm.
/// </summary>
internal readonly record struct GpuTonemapSettings
{
    public GpuTonemapMode Mode { get; init; }

    /// <summary>Debug multiplier applied before the operator (FALLOUT_VIEWER_EXPOSURE; 1 = neutral).</summary>
    public float Exposure { get; init; }

    /// <summary>IMGS HDR: the luminance the eye adapts toward; exposure = TargetLum/max(L, TargetLum).</summary>
    public float TargetLum { get; init; }

    /// <summary>IMGS HDR: length clamp on the adapted average scene color.</summary>
    public float UpperLumClamp { get; init; }

    /// <summary>
    ///     Temporal eye-adaptation blend factor for THIS frame: the weight of the CURRENT scene
    ///     average in the shader's <c>lerp(previous, current, AdaptFactor)</c>. With
    ///     <c>k = EyeAdaptSpeed^clamp(15·dt, 0, 1)</c>, FO3/FNV's ISHDRADAPT gives k to the current average
    ///     (<see cref="ClassicAdaptWeighting.Current" />: AdaptFactor = k) and TES4's HDR006 gives k to the history
    ///     (<see cref="ClassicAdaptWeighting.History" />: AdaptFactor = 1 - k; OB-SKYHDR B3). Live and repeated
    ///     offscreen capture frames compute it from their actual frame delta plus <see cref="EyeAdaptSpeed" />;
    ///     the pass itself supplies a no-history sentinel on the first frame. It also stabilizes the modern
    ///     path's still-provisional sparse average against camera motion.
    ///     FO3 = FNV (FO3-IDENTITY C1-C3): dt is the engine's timer slot 1, 0 while its predicate 0x8FB8B0 (FNV
    ///     0x702360; meaning Open) holds, and a dt = 0 frame takes the current luminance (k = 1) in both games.
    /// </summary>
    public float AdaptFactor { get; init; }

    /// <summary>Which ADAPT operand k weights (<see cref="ClassicAdaptWeighting" />); FO3/FNV's by default.</summary>
    public ClassicAdaptWeighting AdaptWeighting { get; init; }

    /// <summary>
    ///     TES4: the effective WTHR HNAM+0x20 "LUM ramp no tex" value (authored &gt; 0, else the exe default 1.1 at
    ///     0xB2C73C; lerped across a transition), which SKYTEX.pso multiplies into cloud RGB under HDR as Params.y
    ///     (0x7BD6B6..0x7BD6ED; OB-SKYHDR stated approximation A-1). Other games leave it 0 and never read it.
    /// </summary>
    public float Tes4LumRampNoTex { get; init; }

    /// <summary>
    ///     Skyrim HDR's fast adapted-luminance factor for this frame. <see cref="AdaptFactor" /> carries
    ///     its slow factor in <see cref="GpuTonemapMode.EngineSkyrim" />; other modes ignore this lane.
    /// </summary>
    public float AdaptFactorFast { get; init; }

    /// <summary>
    ///     Stable identity of the explicit eye-adaptation clear generation. Routine classic CELL,
    ///     worldspace, image-space, weather, interior, and modifier changes deliberately keep the same
    ///     value, matching the recovered FNV <c>bClearAdaptedLight</c> contract. The GPU pass separately
    ///     invalidates history for adaptive-mode and render-target lifecycle changes.
    /// </summary>
    public ulong HistoryKey { get; init; }

    /// <summary>
    ///     IMGS HDR: eye adaptation speed (temporal blend base). The shipped IMGS 0x160/0x161 value is 0.9
    ///     (byte-identical records in Fallout3.esm and FalloutNV.esm); the exes' INI defaults are 0.7 exterior and
    ///     0.5 interior (FO3-IDENTITY C4), which no BMT route uses.
    /// </summary>
    public float EyeAdaptSpeed { get; init; }

    /// <summary>
    ///     IMGS HDR: Lighting30 material-emittance/glow brightness multiplier (hdrData[3]). The recovered
    ///     FNV engine reads it only from Lighting30Shader::SetupGeometryConstants_Emittance; NoLighting
    ///     effects do not consume it. The reference Lighting30 path reads it from the atmosphere CB.
    ///     Shipped FNV values are 1.0 interior / 1.2 exterior.
    /// </summary>
    public float EmissiveMult { get; init; }

    /// <summary>IMGS Cinematic: 0 = grayscale, 1 = full color.</summary>
    public float Saturation { get; init; }

    /// <summary>IMGS Cinematic: contrast pivot ("Avg Lum Value").</summary>
    public float ContrastAvgLum { get; init; }

    /// <summary>IMGS Cinematic: contrast multiplier.</summary>
    public float Contrast { get; init; }

    /// <summary>IMGS Cinematic: brightness multiplier.</summary>
    public float Brightness { get; init; }

    /// <summary>
    ///     FO3/FNV authored cinematic-enable mask retained from IMGS for lossless round-tripping and
    ///     telemetry. The recovered shipped HDR/cinematic pixel shaders do not consume these enables;
    ///     classic grading therefore applies all four authored values unconditionally.
    /// </summary>
    public ImageSpaceCinematicFlags CinematicFlags { get; init; }

    public float TintR { get; init; }

    public float TintG { get; init; }

    public float TintB { get; init; }

    /// <summary>IMGS Cinematic tint value: blend toward luma·tintColor (the FNV golden-tan filter ≈ 0.6).</summary>
    public float TintAmount { get; init; }

    /// <summary>
    ///     BrightPassBlur bloom stage on/off. Recovered for the classic FO3/FNV route and Oldrim;
    ///     FO4/FO76 remain disabled. Runtime-flippable with no pipeline rebuild — the pass is skipped.
    /// </summary>
    public bool BloomEnabled { get; init; }

    /// <summary>
    ///     Recovered classic bloom graph for this preset. TES4 owns a separate bright-pass and
    ///     cumulative blur loop; FO3/FNV and Oldrim retain their fused BrightPassBlur graph.
    /// </summary>
    public ClassicHdrBloomTopology ClassicBloomTopology { get; init; }

    /// <summary>
    ///     IMGS HDR: blur-row radius in bloom texels. The recovered FNV and Oldrim paths truncate the
    ///     authored float, then clamp to 1..7 to select the 3..15-tap shader family.
    /// </summary>
    public float BlurRadius { get; init; }

    /// <summary>
    ///     Authored IMGS/HNAM blur-pass scalar. TES4 truncates it to an integer, takes the absolute
    ///     value, and repeats its two-axis blur pair that many times. The later fused graph retains the
    ///     value as data but does not use it as a repeated-pass count.
    /// </summary>
    public float BlurPasses { get; init; }

    /// <summary>IMGS HDR: bright-pass gain applied per tap after the threshold subtract.</summary>
    public float BrightScale { get; init; }

    /// <summary>IMGS HDR: bright-pass threshold — per tap <c>max(src − BrightClamp, 0) · BrightScale</c>.</summary>
    public float BrightClamp { get; init; }

    public ImageSpaceModernFamily? ModernFamily { get; init; }
    public float TonemapE { get; init; }
    public float AutoExposureMin { get; init; }
    public float AutoExposureMax { get; init; }
    public float MiddleGray { get; init; }
    public float White { get; init; }
    public float EyeAdaptStrength { get; init; }
    public float ReceiveBloomThreshold { get; init; }

    /// <summary>
    ///     Scene directional-light multiplier. FO3/FNV source this from classic IMGS
    ///     <c>hdrData[11] SunlightDimmer</c>; Creation-era records call the corresponding field
    ///     SunlightScale. The recovered classic consumer is exterior HDR directional light only;
    ///     it is evaluated before the display imagespace pass and therefore remains active during
    ///     tonemap-operator A/Bs.
    /// </summary>
    public float SunlightScale { get; init; }

    /// <summary>
    ///     Scene GRASS multiplier — classic IMGS <c>hdrData[12] GrassDimmer</c>. This is not a
    ///     display term: FO3/FNV's <c>TallGrassShader::SetupGeometryConstants</c> writes it into the
    ///     grass vertex program's <c>AddlParams.x</c> (<c>c7.x</c>), which the shipped
    ///     <c>GRASS2000/2002.vso</c> apply as the whole sun-term multiplier
    ///     (<c>mul oT3.xyz, r1, c7.x</c>). It is deliberately separate from
    ///     <see cref="SunlightScale" />, which grass never receives — that one is applied inside
    ///     <c>BSShaderLightingProperty</c>, i.e. to statics/actors/LAND only.
    /// </summary>
    public float GrassScale { get; init; }

    public float SkyScale { get; init; }

    /// <summary>
    ///     Creation-era IMGS color tables (TX00) and their WeightedAdd weights in the game's four slot order
    ///     (FO4-IMGSPACE2 L6 to L8): one image space gives <see cref="Fallout4LutBlend.Single" />, the weather
    ///     evaluation fills the slots from its band contributions. Null means no table is named: the identity table with
    ///     weight 1. Names and weights only (value-compared), never loaded tables. Only Fallout 4's engine stage is to
    ///     draw them; Skyrim and Fallout 76 carry the value and nothing reads it.
    /// </summary>
    public Fallout4LutBlend? Fallout4Luts { get; init; }

    /// <summary>
    ///     Shipped FO3/FNV DefaultImageSpaceExterior (0x161; byte-identical in Fallout3.esm and FalloutNV.esm) with
    ///     neutral exposure. The tint literals are six-decimal roundings of the record's 154/255, 137/255 and 99/255
    ///     (7, 1 and 10 ulp away; an applied record carries its own floats).
    /// </summary>
    public static GpuTonemapSettings EngineExteriorDefaults { get; } = new()
    {
        Mode = GpuTonemapMode.EngineFo3Fnv,
        Exposure = 1f,
        EyeAdaptSpeed = 0.9f,
        EmissiveMult = 1.2f,
        TargetLum = 1.2f,
        UpperLumClamp = 1.0f,
        Saturation = 0.85f,
        ContrastAvgLum = 0.125f,
        Contrast = 1.2f,
        Brightness = 0.9f,
        // Retain the shipped exterior metadata. The shipped composite shader does not read this mask.
        CinematicFlags = ImageSpaceCinematicFlags.Saturation |
                         ImageSpaceCinematicFlags.Contrast |
                         ImageSpaceCinematicFlags.Tint,
        TintR = 0.603922f,
        TintG = 0.537255f,
        TintB = 0.388235f,
        TintAmount = 0.6f,
        BloomEnabled = true,
        BlurRadius = 8f,
        BlurPasses = 2f,
        BrightScale = 1.5f,
        BrightClamp = 0.35f,
        SunlightScale = 1.3f,
        GrassScale = 1.3f
    };

    /// <summary>
    ///     Shipped FO3/FNV DefaultImageSpaceInterior (0x160; byte-identical in Fallout3.esm and FalloutNV.esm):
    ///     neutral cinematic.
    /// </summary>
    public static GpuTonemapSettings EngineInteriorDefaults { get; } = new()
    {
        Mode = GpuTonemapMode.EngineFo3Fnv,
        Exposure = 1f,
        EyeAdaptSpeed = 0.9f,
        EmissiveMult = 1f,
        TargetLum = 1.0f,
        UpperLumClamp = 1.0f,
        Saturation = 1f,
        ContrastAvgLum = 0.5f,
        Contrast = 1f,
        Brightness = 1f,
        CinematicFlags = ImageSpaceCinematicFlags.All,
        TintR = 1f,
        TintG = 1f,
        TintB = 1f,
        TintAmount = 0f,
        BloomEnabled = true,
        BlurRadius = 7f,
        BlurPasses = 2f,
        BrightScale = 2f,
        BrightClamp = 0.35f,
        SunlightScale = 1.5f,
        GrassScale = 1.5f
    };

    /// <summary>
    ///     TES4 engine-default HDR values. Semantics + field mapping recovered from the remaster-PDB
    ///     decompile of <c>Sky::UpdateHDRValues</c> (per-field "authored ≤ 0 → engine-default
    ///     Setting" substitution, emulated in Oblivion.exe 0x540850: OB-SKYHDR H6); numeric defaults are the
    ///     shipped <c>Oblivion_default.ini</c> <c>[BlurShaderHDR]</c> values and the exe's own Setting objects
    ///     0xB06DE4..0xB06E64: see <c>tools/GhidraProject/tes4_hdr_engine_defaults_decompiled.txt</c>. The
    ///     bright-pass trio matches FNV (which inherited TES4's settings); TES4 differs on BlurRadius 4 (FNV 8),
    ///     EyeAdaptSpeed 0.7, and UpperLumClamp 1.0. Cinematic grade is neutral — TES4 has no IMGS,
    ///     so none of FNV's exterior tint/saturation may leak in. HDR006 weights the HISTORY by k
    ///     (<see cref="ClassicAdaptWeighting.History" />), and the LUM ramp no tex default is 1.1 (0xB2C73C).
    /// </summary>
    public static GpuTonemapSettings EngineTes4Defaults { get; } = new()
    {
        Mode = GpuTonemapMode.EngineFo3Fnv,
        AdaptWeighting = ClassicAdaptWeighting.History,
        Tes4LumRampNoTex = 1.1f,
        Exposure = 1f,
        EyeAdaptSpeed = 0.7f, // fEyeAdaptSpeed
        EmissiveMult = 1f, // fEmissiveHDRMult
        TargetLum = 1.2f, // fTargetLUM
        UpperLumClamp = 1f, // fUpperLUMClamp
        Saturation = 1f,
        ContrastAvgLum = 0.5f,
        Contrast = 1f,
        Brightness = 1f,
        CinematicFlags = ImageSpaceCinematicFlags.All,
        TintR = 1f,
        TintG = 1f,
        TintB = 1f,
        TintAmount = 0f,
        BloomEnabled = true,
        ClassicBloomTopology = ClassicHdrBloomTopology.Tes4SeparateBrightPassCumulative,
        BlurRadius = 4f, // fBlurRadius
        BlurPasses = 2f, // iNumBlurpasses
        BrightScale = 1.5f, // fBrightScale
        BrightClamp = 0.35f, // fBrightClamp
        // TES4 HNAM's SunlightDimmer is retained on the record; this bounded consumer is recovered
        // only for the FO3/FNV scene-light path, so stay neutral here.
        SunlightScale = 1f,
        GrassScale = 1f
    };

    /// <summary>
    ///     TES4 interior HDR values: the exe's <c>[BlurShaderHDRInterior]</c> Setting objects 0xB06E6C..0xB06EA4
    ///     (Oblivion_default.ini:473-481 agrees). Interiors read them through the getters 0x507060..0x5071C5, which
    ///     select the +4 interior slots by [0xB43074], so a weather's HNAM never reaches an interior frame (OB-SKYHDR
    ///     H7, confirmed for EyeAdaptSpeed, UpperLumClamp, TargetLum and BrightScale). BlurRadius 7 (getter
    ///     0x5070E0), BlurPasses 1 (the blur loop's abs([0xB43224]) at 0x7BE849), EmissiveMult 1 (getter 0x507140)
    ///     and BrightClamp 0.225 are read at their getters by the design review but not confirmed by the verifier,
    ///     and the radius and emissive consumers are untraced (stated approximation A-10). BrightClamp and
    ///     BrightScale, exterior and interior, pass through 0xB2C7A4, which one writer sets to 1.0 under HDR
    ///     (0x6A6AA0); its order against the other four writers is Open (O-1).
    /// </summary>
    public static GpuTonemapSettings EngineTes4InteriorDefaults { get; } = EngineTes4Defaults with
    {
        EyeAdaptSpeed = 0.5f, // fEyeAdaptSpeed:BlurShaderHDRInterior
        BlurRadius = 7f, // fBlurRadius:BlurShaderHDRInterior
        BlurPasses = 1f, // iNumBlurpasses:BlurShaderHDRInterior
        BrightScale = 2.25f, // fBrightScale:BlurShaderHDRInterior
        BrightClamp = 0.225f, // fBrightClamp:BlurShaderHDRInterior
        EmissiveMult = 1f, // fEmissiveHDRMult:BlurShaderHDRInterior
        TargetLum = 1f, // fTargetLUM:BlurShaderHDRInterior
        UpperLumClamp = 1f // fUpperLUMClamp:BlurShaderHDRInterior
    };

    public static GpuTonemapSettings GammaAcesDefaults { get; } = new()
    {
        Mode = GpuTonemapMode.GammaAces,
        Exposure = 1f,
        EmissiveMult = 1f,
        TargetLum = 1f,
        UpperLumClamp = 1f,
        Saturation = 1f,
        ContrastAvgLum = 0.5f,
        Contrast = 1f,
        Brightness = 1f,
        CinematicFlags = ImageSpaceCinematicFlags.All,
        TintR = 1f,
        TintG = 1f,
        TintB = 1f,
        TintAmount = 0f,
        // Bloom params carry the engine exterior values but stay DISABLED: the ACES stand-in has no
        // bloom until the Skyrim/FO4 imagespace port. FALLOUT_VIEWER_BLOOM=1 (+TONEMAP=engine)
        // force-enables for NIF-harness A/Bs.
        BloomEnabled = false,
        BlurRadius = 8f,
        BlurPasses = 2f,
        BrightScale = 1.5f,
        BrightClamp = 0.35f,
        SunlightScale = 1f,
        GrassScale = 1f,
        SkyScale = 1f
    };

    /// <summary>
    ///     <c>FALLOUT_VIEWER_MODERN_IMAGESPACE</c>: Fallout 76's explicit opt-in to the CreationModern stand-in. Fallout
    ///     4 always draws <see cref="GpuTonemapMode.EngineFallout4" /> (FO4-NIGHT), whatever it says.
    /// </summary>
    internal static bool ModernPipelineEnabled
    {
        get
        {
            var value = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_MODERN_IMAGESPACE");
            return value == "1" || string.Equals(value, "on", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    ///     Resolves the recovered Lighting30 material-emittance multiplier without conflating an authored
    ///     zero with a missing value. Disabling either HDR itself or imagespace modifiers restores the
    ///     neutral multiplier because the engine applies this global only in its HDR emittance path.
    /// </summary>
    internal static float ResolveEmissiveMult(
        float familyDefault, float? authoredValue, bool hdrEnabled, bool imagespaceModifiersEnabled)
    {
        return !hdrEnabled || !imagespaceModifiersEnabled ? 1f : authoredValue ?? familyDefault;
    }

    /// <summary>
    ///     Whether the GUI's HDR-off state selects the standalone classic cinematic effect. The
    ///     explicit game check is intentional: Oblivion shares parts of the classic HDR pass but has
    ///     no IMGS record type or standalone cinematic effect.
    /// </summary>
    internal static bool UsesCinematicOnly(
        BethesdaGame game, bool guiHdrEnabled, bool tonemapAvailable)
    {
        return tonemapAvailable && !guiHdrEnabled &&
               game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
    }

    /// <summary>
    ///     Applies live viewer gates after base IMGS, weather IMAD, and diagnostic overrides have
    ///     resolved. Centralizing this final step prevents an early-return path or an HDR IMAD channel
    ///     from leaking bloom/emissive scene scaling back into the HDR-off cinematic effect.
    /// </summary>
    internal static GpuTonemapSettings FinalizeViewerPostProcessing(
        GpuTonemapSettings settings,
        BethesdaGame game,
        GpuTonemapGuiMode guiMode,
        bool tonemapAvailable,
        GpuTonemapMode? operatorOverride,
        bool guiBloomEnabled,
        ulong historyKey)
    {
        if (!tonemapAvailable)
        {
            return settings with
            {
                // FALLOUT_VIEWER_HDR=0 removes the float target/tonemap infrastructure, so no
                // display-operator override can be honored on this path.
                Mode = GpuTonemapMode.LegacyClamp,
                BloomEnabled = false,
                EmissiveMult = 1f,
                HistoryKey = historyKey
            };
        }

        if (guiMode == GpuTonemapGuiMode.SdrBloom)
        {
            // The launcher's middle state: SDR display + classic bloom. Scene-side HDR
            // multipliers neutralize exactly like HDR-off (retail's parallel [BlurShader] set
            // ships fSunlightDimmer=1.0 where [BlurShaderHDR] ships 1.3).
            var mode = operatorOverride ?? GpuTonemapMode.ClassicSdrBloom;
            return settings with
            {
                Mode = mode,
                BloomEnabled = GpuTonemapModeTraits.For(mode, true).AllowsClassicBloom
                               && settings.BloomEnabled && guiBloomEnabled,
                EmissiveMult = 1f,
                HistoryKey = historyKey
            };
        }

        if (guiMode == GpuTonemapGuiMode.Sdr)
        {
            var mode = operatorOverride ?? (UsesCinematicOnly(game, false, tonemapAvailable)
                ? GpuTonemapMode.CinematicFo3Fnv
                : GpuTonemapMode.LegacyClamp);
            return settings with
            {
                // An explicit FALLOUT_VIEWER_TONEMAP override is a diagnostic display-pass A/B and
                // wins over the GUI's automatic cinematic choice. The GUI engine-HDR gate still
                // neutralizes scene-side HDR multipliers.
                Mode = mode,
                BloomEnabled = GpuTonemapModeTraits.For(mode, true).AllowsClassicBloom
                               && settings.BloomEnabled && guiBloomEnabled,
                EmissiveMult = 1f,
                HistoryKey = historyKey
            };
        }

        if (operatorOverride is { } forcedMode)
        {
            // Display-operator A/Bs do not change the engine-HDR scene gate. Preserve authored
            // scene multipliers while truthfully disabling classic bloom for non-engine operators.
            return settings with
            {
                Mode = forcedMode,
                BloomEnabled = GpuTonemapModeTraits.For(forcedMode, true).AllowsClassicBloom
                               && settings.BloomEnabled && guiBloomEnabled,
                HistoryKey = historyKey
            };
        }

        return settings with
        {
            BloomEnabled = settings.BloomEnabled && guiBloomEnabled,
            HistoryKey = historyKey
        };
    }

    /// <summary>Returns a neutral imagespace overlay while retaining unrelated HDR parameters.</summary>
    internal static GpuTonemapSettings WithoutImagespaceModifiers(GpuTonemapSettings settings)
    {
        return settings with
        {
            EmissiveMult = 1f,
            Saturation = 1f,
            ContrastAvgLum = 0.5f,
            Contrast = 1f,
            Brightness = 1f,
            TintR = 1f,
            TintG = 1f,
            TintB = 1f,
            TintAmount = 0f,
            CinematicFlags = ImageSpaceCinematicFlags.All,
            SunlightScale = 1f,
            GrassScale = 1f,
            SkyScale = 1f,
            // The GUI's "(None)" names no color table: the identity.
            Fallout4Luts = null
        };
    }

    /// <summary>
    ///     Resolves the scene-light consumer separately from the authored/retained IMGS value.
    ///     FO3/FNV's 3.x and legacy 1.x/2.x directional setup both guard SunlightDimmer with
    ///     <c>bHDR &amp;&amp; !bInterior</c>. Creation-era SunlightScale keeps its existing scene route,
    ///     identified by retained family metadata so a display-operator A/B does not suppress it.
    /// </summary>
    internal static float ResolveSceneSunlightScale(
        GpuTonemapSettings settings, BethesdaGame game, bool hdrActive, bool isInterior)
    {
        if (!hdrActive) return 1f;
        if (settings.ModernFamily is not null)
        {
            // Fallout 4 (FO4-NIGHT, C13's confirmed part): GeometrySetupConstantDirectionalLight multiplies the light
            // by powf(c, 2.2) x HDR[6] on the CPU, upstream of the display pass. BMT's scene is gamma-encoded, so
            // HDR[6] enters encoded and the composite's 2.2 decode gives back the engine's linear product, whatever
            // the display operator. Its other readers (BSEffectShader, AIProcess) are not modeled (SA-12).
            if (game == BethesdaGame.Fallout4)
            {
                return EncodePhysicalScaleForGammaScene(settings.SunlightScale);
            }

            return game == BethesdaGame.Skyrim
                   && settings.Mode is not GpuTonemapMode.CreationModern
                       and not GpuTonemapMode.EngineSkyrim
                ? EncodePhysicalScaleForGammaScene(settings.SunlightScale)
                : settings.SunlightScale;
        }

        var classicExterior = !isInterior && GameProfiles.For(game).UsesClassicHdrImagespace;
        return classicExterior ? settings.SunlightScale : 1f;
    }

    /// <summary>
    ///     Resolves the GRASS sun multiplier. Same <c>bHDR &amp;&amp; !bInterior</c> guard as
    ///     <see cref="ResolveSceneSunlightScale" /> — the write lives in the same
    ///     <c>TallGrassShader::SetupGeometryConstants</c> HDR branch — but it is a distinct constant
    ///     and it REPLACES rather than compounds the sunlight dimmer: retail hands the grass program
    ///     the sun light's colour raw and multiplies the sun term by this value alone. Only the
    ///     classic FO3/FNV grass program consumes it; every other game returns neutral.
    /// </summary>
    internal static float ResolveSceneGrassScale(
        GpuTonemapSettings settings, BethesdaGame game, bool hdrActive, bool isInterior)
    {
        if (!hdrActive || isInterior) return 1f;
        return game is BethesdaGame.FalloutNewVegas or BethesdaGame.Fallout3
            ? settings.GrassScale
            : 1f;
    }

    /// <summary>
    ///     Resolves the Creation-era scene-side sky operation separately from the display operator.
    ///     Map-matched TESV 1.1.21 <c>BSSkyShader::SetupGeometry</c> sends HNAM[7] to
    ///     <c>PParams.y</c>; shipped Oldrim 1.9.32 Atmosphere, Clouds, SkyTexture, and Stars programs
    ///     add that scalar to authored sky RGB.
    ///     It is therefore a raw additive bias, despite the record field's historical "Sky Scale"
    ///     label. Fallout 4's consumer (BSSkyShader::SetupGeometry reads HDR[7]) is unread: BMT applies it as a
    ///     physical multiplier encoded for its gamma scene (FO4-NIGHT owner call 7.2 (a), Inferred). Fallout 76
    ///     retains the prior multiplier.
    /// </summary>
    internal static SceneSkyColorTransform ResolveSceneSkyColorTransform(
        GpuTonemapSettings settings, BethesdaGame game, bool hdrActive, bool isInterior)
    {
        // Oblivion: under HDR the cloud pixel shader SKYTEX.pso multiplies RGB by Params.y, which 0x7BD6B6..0x7BD6ED
        // sets to the weather's effective LUM ramp no tex (OB-SKYHDR stated approximation A-1). It depends on the
        // game and the HDR gate only: a diagnostic display-operator override does not change this scene semantic.
        // The read gate tests the HDR flag [0xB43070] alone, so no interior term: the clouds draw only where the
        // exterior sky renders, and there the settings carry the exterior HNAM set (an interior that behaves like an
        // exterior included). The atmosphere rows keep Scale 1 and Bias 0. With HDR off the engine's value is
        // uninitialized (Open O-3).
        if (game == BethesdaGame.Oblivion)
        {
            return hdrActive
                ? new SceneSkyColorTransform(1f, 0f, settings.Tes4LumRampNoTex)
                : SceneSkyColorTransform.Identity;
        }

        if (!hdrActive || settings.ModernFamily is null)
        {
            return SceneSkyColorTransform.Identity;
        }

        // The BSSky shader is upstream of the selected display operator, so diagnostic operator A/Bs
        // must not change this scene semantic. Do not clamp: the retail shader performs a plain add.
        if (game == BethesdaGame.Skyrim)
        {
            return new SceneSkyColorTransform(1f, settings.SkyScale);
        }

        // Fallout 4 (FO4-NIGHT owner call 7.2 (a), O-1): HDR[7] as a physical multiplier encoded for the gamma scene,
        // so the composite's 2.2 decode multiplies the linear sky by HDR[7] (the verifier's R2 reading). Whether
        // BSSkyShader uses it this way is unread.
        // An authored 0 is drawn as 1 (SA-10, review PB-02): the game's own sky is not black under those IMGS, so the
        // plain multiplier cannot hold for them. This covers an IMGS picked whole (cell XCIM, worldspace INAM, an
        // explicit pick); the weather evaluator substitutes per band before blending. The rule does not test the
        // interior flag: the sky draws only where an exterior sky renders.
        if (game == BethesdaGame.Fallout4)
        {
            return new SceneSkyColorTransform(
                EncodePhysicalScaleForGammaScene(SubstituteFallout4ZeroSkyScale(settings.SkyScale)), 0f);
        }

        return settings.Mode is GpuTonemapMode.CreationModern or GpuTonemapMode.EngineSkyrim
            ? new SceneSkyColorTransform(settings.SkyScale, 0f)
            : SceneSkyColorTransform.Identity;
    }

    /// <summary>
    ///     The GammaAces input is gamma-encoded and is linearized with pow(color, 2.2) in the composite.
    ///     Encoding a physical scale by 1/2.2 therefore makes that later linear value change by exactly
    ///     the authored multiplier instead of accidentally raising the multiplier itself to 2.2.
    /// </summary>
    internal static float EncodePhysicalScaleForGammaScene(float authoredScale)
    {
        if (!float.IsFinite(authoredScale)) return 1f;
        return MathF.Pow(MathF.Max(authoredScale, 0f), 1f / 2.2f);
    }

    /// <summary>
    ///     Fallout 4 stated approximation SA-10 (FO4-NIGHT, review PB-02): an authored HDR[7] SkyScale of exactly 0
    ///     is drawn as 1. Fallout4.esm authors 0 in 19 of its 292 HNAM IMGS (DefaultImageSpace 0x167 among them), and
    ///     under BMT's encoded multiplier (owner call 7.2 (a)) each would draw a black sky, which the game's sky is not.
    ///     BSSkyShader::SetupGeometry's use of HDR[7] is unread (O-1); every other value passes through.
    /// </summary>
    internal static float SubstituteFallout4ZeroSkyScale(float skyScale)
    {
        return skyScale == 0f ? 1f : skyScale;
    }

    public static GpuTonemapSettings ModernNeutralDefaults(ImageSpaceModernFamily family)
    {
        return GammaAcesDefaults with
        {
            Mode = GpuTonemapMode.CreationModern,
            ModernFamily = family,
            // The recovered manager path proves the authored exposure values are retained, but not
            // FO4's temporal response equation. EngineSkyrim replaces these provisional values with
            // the recovered Oldrim slow/fast factors per frame.
            AdaptFactor = 1f,
            AdaptFactorFast = 1f,
            UpperLumClamp = 65504f,
            AutoExposureMin = 1f,
            AutoExposureMax = 1f,
            MiddleGray = 1f,
            White = 1f,
            EyeAdaptStrength = 1f,
            SunlightScale = 1f,
            GrassScale = 1f,
            // Skyrim's recovered HNAM[7] consumer is additive, so its no-IMGS identity is zero.
            // FO4-family semantics remain multiplicative until that consumer is recovered.
            SkyScale = family == ImageSpaceModernFamily.Skyrim ? 0f : 1f,
            // Oldrim's two-pass blur route is recovered; FO4/FO76 bloom remains unverified.
            BloomEnabled = family == ImageSpaceModernFamily.Skyrim
        };
    }

    /// <summary>
    ///     Fallout 4's defaults (FO4-NIGHT R1), exteriors and interiors alike, under
    ///     <see cref="GpuTonemapMode.EngineFallout4" />: the shipped DefaultImageSpace 0x167 (Fallout4.esm HNAM 2, 0.02,
    ///     0.33, 0.1, 5, 1, 1, 0, 0.18; CNAM 1/1/1; TNAM amount 0, RGB 1), the record TESWeather::GetImageSpace
    ///     (0x140658330) falls back to. SkyScale stays 1, not the record's 0 (SA-10: HDR[7]'s consumer is unread, and 0
    ///     under BMT's multiplier would black out the sky of a weatherless exterior). Interiors take these values too,
    ///     although Fallout4.esm also ships DefaultImageSpaceInterior 0x160 (HNAM 2, 7, 0.33, 0.1, 5, 0.5, 1.8, 1.5,
    ///     0.18): which record the engine uses for an interior without an authored IMGS is unread (SA-16, O-11).
    ///     Bloom stays off (SA-3).
    /// </summary>
    public static GpuTonemapSettings Fallout4EngineDefaults { get; } =
        ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4) with
        {
            Mode = GpuTonemapMode.EngineFallout4,
            EyeAdaptSpeed = 2f,
            TonemapE = 0.02f,
            BrightClamp = 0.33f,
            BrightScale = 0.1f,
            AutoExposureMax = 5f,
            AutoExposureMin = 1f,
            MiddleGray = 0.18f,
            SunlightScale = 1f,
            GrassScale = 1f,
            SkyScale = 1f,
            Saturation = 1f,
            Brightness = 1f,
            Contrast = 1f,
            TintAmount = 0f,
            TintR = 1f,
            TintG = 1f,
            TintB = 1f,
            BloomEnabled = false,
            // 0x167 has no TX00: the identity table (L10).
            Fallout4Luts = null
        };

    /// <summary>
    ///     Resolves the temporal weight carried by one live or capture frame. Keeping this policy in
    ///     one place prevents offscreen acceptance captures from silently using the struct defaults
    ///     (instant adaptation) while the visible viewport runs the recovered time-based equation.
    /// </summary>
    internal static GpuTonemapSettings ResolvePerFrameAdaptation(
        GpuTonemapSettings settings,
        float deltaSeconds)
    {
        deltaSeconds = Math.Max(float.IsFinite(deltaSeconds) ? deltaSeconds : 0f, 0f);
        if (settings.Mode == GpuTonemapMode.EngineSkyrim)
        {
            var factors = SkyrimImageSpaceReference.ResolveAdaptationFactors(
                settings.EyeAdaptSpeed,
                settings.EyeAdaptStrength,
                deltaSeconds);
            return settings with
            {
                AdaptFactor = factors.Slow,
                AdaptFactorFast = factors.Fast
            };
        }

        if (settings.Mode == GpuTonemapMode.EngineFallout4)
        {
            // Fallout 4 UpdateParams (FO4-NIGHT C4): k = 1 - powf(1 - 0.01 HDR[0], 30 dt), one lane, no clamp. The
            // pass treats a factor above 1 or NaN as its no-history sentinel and snaps (SA-15).
            return settings with
            {
                AdaptFactor = Fallout4ImageSpaceReference.ResolveAdaptationFactor(settings.EyeAdaptSpeed, deltaSeconds)
            };
        }

        if (settings.Mode == GpuTonemapMode.CreationModern)
        {
            // The modern temporal response has not been recovered. Replace the average immediately
            // instead of applying the unrelated FO3/FNV ADAPT equation.
            return settings with { AdaptFactor = 1f };
        }

        if (settings.EyeAdaptSpeed <= 0f)
        {
            return settings;
        }

        if (settings.AdaptWeighting == ClassicAdaptWeighting.History)
        {
            // TES4 HDR006: A = k x history + (1 - k) x average, k = speed^clamp(15 dt, 0, 1) (OB-SKYHDR H1-H4, B3).
            // The shader weights the current average, so it receives 1 - k. The speed is the effective HNAM value,
            // unclamped (HDR006 has no clamp; 37 of 37 retail weathers lie in 0.3..0.9). dt = 0 gives 0: the
            // history holds, as on the engine's paused frame. A speed of 1 or more holds it too (the shader
            // saturates the weight; the engine's lrp would extrapolate: stated approximation A-9).
            return settings with
            {
                AdaptFactor = 1f - MathF.Pow(settings.EyeAdaptSpeed, Math.Clamp(15f * deltaSeconds, 0f, 1f))
            };
        }

        var speed = Math.Clamp(settings.EyeAdaptSpeed, 0.01f, 0.999f);
        return settings with
        {
            AdaptFactor = MathF.Pow(speed, Math.Clamp(15f * deltaSeconds, 0f, 1f))
        };
    }

    /// <summary>Applies the selected IMGS record to the existing game-family display settings.</summary>
    /// <param name="settings">Family defaults or the current authored settings.</param>
    /// <param name="imageSpace">Selected source record; authored zero values remain zero.</param>
    /// <param name="hdrEnabled">Whether scene emittance uses the HDR path.</param>
    /// <returns>The same classic or modern projection used by interactive and offscreen viewers.</returns>
    internal static GpuTonemapSettings ApplyImageSpace(
        GpuTonemapSettings settings, ImageSpaceRecord imageSpace, bool hdrEnabled)
    {
        ArgumentNullException.ThrowIfNull(imageSpace);
        if (settings.ModernFamily is not null)
        {
            return ApplyModernImageSpace(settings, imageSpace);
        }

        if (imageSpace.Hdr is { } hdr)
        {
            // TESImageSpace::Load copies the full classic block; zero is authored data.
            settings = settings with
            {
                TargetLum = hdr.TargetLum,
                UpperLumClamp = hdr.UpperLumClamp,
                EyeAdaptSpeed = hdr.EyeAdaptSpeed,
                EmissiveMult = ResolveEmissiveMult(settings.EmissiveMult, hdr.EmissiveMult,
                    hdrEnabled, imagespaceModifiersEnabled: true),
                BlurRadius = hdr.BlurRadius,
                BlurPasses = hdr.BlurPasses,
                BrightScale = hdr.BrightScale,
                BrightClamp = hdr.BrightClamp,
                // Classic hdrData[11] also feeds directional-light setup, not just the display pass.
                SunlightScale = hdr.SunlightDimmer
            };
        }
        if (imageSpace.Cinematic is { } cinematic)
        {
            settings = settings with
            {
                Saturation = cinematic.Saturation,
                ContrastAvgLum = cinematic.ContrastAvgLum,
                Contrast = cinematic.Contrast,
                Brightness = cinematic.Brightness,
                CinematicFlags = ResolveCinematicFlags(settings.CinematicFlags, cinematic)
            };
        }
        if (imageSpace.Tint is { } tint)
        {
            settings = settings with
            {
                TintR = tint.Red, TintG = tint.Green, TintB = tint.Blue, TintAmount = tint.Amount
            };
        }
        return settings;
    }

    public static GpuTonemapSettings ApplyModernImageSpace(
        GpuTonemapSettings settings, ImageSpaceRecord imageSpace)
    {
        if (imageSpace.ModernHdr is { } hdr)
        {
            settings = settings with
            {
                ModernFamily = hdr.Family,
                EyeAdaptSpeed = hdr.EyeAdaptSpeed,
                BlurRadius = hdr.BloomBlurRadius ?? settings.BlurRadius,
                BrightClamp = hdr.BloomThreshold,
                BrightScale = hdr.BloomScale,
                TonemapE = hdr.TonemapE ?? 0f,
                AutoExposureMax = hdr.AutoExposureMax ?? 1f,
                AutoExposureMin = hdr.AutoExposureMin ?? 1f,
                MiddleGray = hdr.MiddleGray ?? 1f,
                White = hdr.White ?? 1f,
                EyeAdaptStrength = hdr.EyeAdaptStrength ?? 1f,
                ReceiveBloomThreshold = hdr.ReceiveBloomThreshold ?? 0f,
                SunlightScale = hdr.SunlightScale,
                GrassScale = hdr.SunlightScale,
                SkyScale = hdr.SkyScale,
                // Oldrim's ImageSpaceEffectBlur topology and shader family are recovered. The same
                // statement is not made for Special Edition or FO4/FO76.
                BloomEnabled = hdr.Family == ImageSpaceModernFamily.Skyrim
            };
        }

        if (imageSpace.Cinematic is { } cinematic)
        {
            settings = settings with
            {
                Saturation = cinematic.Saturation,
                Brightness = cinematic.Brightness,
                Contrast = cinematic.Contrast,
                ContrastAvgLum = cinematic.ContrastAvgLum,
                CinematicFlags = ResolveCinematicFlags(settings.CinematicFlags, cinematic)
            };
        }

        if (imageSpace.Tint is { } tint)
        {
            settings = settings with
            {
                TintAmount = tint.Amount,
                TintR = tint.Red,
                TintG = tint.Green,
                TintB = tint.Blue
            };
        }

        // A cell or room IMGS names one table with weight 1 (L8); an absent or empty TX00 names none (the identity).
        return settings with
        {
            Fallout4Luts = imageSpace.LutTexturePath is { Length: > 0 } lutPath ? Fallout4LutBlend.Single(lutPath) : null
        };
    }

    /// <summary>
    ///     Lossless loader-state projection for telemetry: the 148- and 152-byte classic DNAM layouts
    ///     store a mask, while the 132-byte DNAM and Creation-era CNAM/packed cinematic layouts do not.
    ///     Absent source metadata retains the current value. The shipped classic composite shader does
    ///     not consume the resolved value.
    /// </summary>
    internal static ImageSpaceCinematicFlags ResolveCinematicFlags(
        ImageSpaceCinematicFlags current,
        ImageSpaceCinematic cinematic)
    {
        return cinematic.HasExplicitFlags ? cinematic.Flags : current;
    }

    /// <summary>
    ///     Default operator per game family: FO3/FNV = their IMGS-driven engine HDR stage; Oblivion =
    ///     the same recovered HDR operator with neutral cinematic grading (its values come from WTHR HNAM),
    ///     Skyrim = its recovered retail HDR route, Fallout 4 = its read ImageSpaceEffectHDR stage
    ///     (<see cref="Fallout4EngineDefaults" />, FO4-NIGHT), Morrowind = legacy clamp (pre-HDR engine), and
    ///     the remaining families = gamma-corrected ACES unless their diagnostic route is enabled (Fallout 76:
    ///     <c>FALLOUT_VIEWER_MODERN_IMAGESPACE</c>, owner call 7.3).
    ///     <c>FALLOUT_VIEWER_TONEMAP=off|aces|engine|modern|skyrim-retail</c> overrides for A/Bs.
    /// </summary>
    public static GpuTonemapSettings ForGame(BethesdaGame game, bool interior = false)
    {
        var settings = game switch
        {
            BethesdaGame.Morrowind => GammaAcesDefaults with { Mode = GpuTonemapMode.LegacyClamp },
            BethesdaGame.Oblivion => interior ? EngineTes4InteriorDefaults : ForOblivionWeather(null),
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas =>
                interior ? EngineInteriorDefaults : EngineExteriorDefaults,
            BethesdaGame.Skyrim => ModernNeutralDefaults(ImageSpaceModernFamily.Skyrim) with
            {
                Mode = GpuTonemapMode.EngineSkyrim
            },
            BethesdaGame.Fallout4 => Fallout4EngineDefaults,
            BethesdaGame.Fallout76 when ModernPipelineEnabled =>
                ModernNeutralDefaults(ImageSpaceModernFamily.Fallout4),
            _ => GammaAcesDefaults
        };
        return ApplyOverrides(settings);
    }

    /// <summary>
    ///     Oblivion HDR factory for one exterior weather. TES4 has no IMGS cinematic grade (applying FNV's
    ///     exterior tint was the source of the washed-out/olive image). <c>Sky::UpdateHDRValues</c> (0x540850)
    ///     copies each active weather's HNAM float with a per-field "authored ≤ 0 → engine default"
    ///     substitution, so an authored 0 never reaches the shader (a 0 BrightClamp turned the bright pass into
    ///     an everything-pass, the bloomed, clipped "posterized" horizon). TES4's all-zero DefaultWeather
    ///     placeholder falls out naturally: every field substitutes. Interiors and weather transitions go
    ///     through <see cref="ForOblivion" />.
    /// </summary>
    public static GpuTonemapSettings ForOblivionWeather(WeatherHdr? hdr)
    {
        var settings = EngineTes4Defaults;
        if (hdr is null) return settings;
        return settings with
        {
            Tes4LumRampNoTex = PositiveOr(hdr.LumRampNoTex, settings.Tes4LumRampNoTex),
            EyeAdaptSpeed = PositiveOr(hdr.EyeAdaptSpeed, settings.EyeAdaptSpeed),
            BlurRadius = PositiveOr(hdr.BlurRadius, settings.BlurRadius),
            BlurPasses = PositiveOr(hdr.BlurPasses, settings.BlurPasses),
            EmissiveMult = PositiveOr(hdr.EmissiveMult, settings.EmissiveMult),
            TargetLum = PositiveOr(hdr.TargetLum, settings.TargetLum),
            UpperLumClamp = PositiveOr(hdr.UpperLumClamp, settings.UpperLumClamp),
            BrightScale = PositiveOr(hdr.BrightScale, settings.BrightScale),
            BrightClamp = PositiveOr(hdr.BrightClamp, settings.BrightClamp)
        };
    }

    /// <summary>
    ///     Oblivion HDR values for the frame (OB-SKYHDR H6, H7). An interior (BMT's <c>IsInterior &amp;&amp;
    ///     !BehavesLikeExterior</c>, standing in for [0xB43074]: stated approximation A-7) takes
    ///     <see cref="EngineTes4InteriorDefaults" />, never a weather's HNAM. An exterior takes each weather's
    ///     effective fields (<see cref="ForOblivionWeather" />) and, during a transition (an outgoing weather
    ///     exists), lerps every one of them as <c>outgoing + w x (current - outgoing)</c>, w the current weather's
    ///     weight (0x540850 with Sky+0xD8; that Sky+0xD8 equals BMT's weather weight is Inferred). BlurPasses takes
    ///     the current weather's count (the engine's int conversion of the lerped count is unread: stated
    ///     approximation A-4). Diagnostic overrides stay the caller's (<see cref="ApplyOverrides" />).
    /// </summary>
    /// <param name="current">The current weather's HNAM, or null (the engine defaults).</param>
    /// <param name="outgoing">The outgoing weather's HNAM, or null (the engine defaults).</param>
    /// <param name="currentWeight">The current weather's weight, clamped to [0, 1]; non-finite counts as 1.</param>
    /// <param name="interior">Whether the frame is an interior.</param>
    /// <param name="transitionActive">Whether a weather transition is in progress (an outgoing weather exists).</param>
    /// <returns>The frame's TES4 settings before the diagnostic overrides.</returns>
    public static GpuTonemapSettings ForOblivion(
        WeatherHdr? current, WeatherHdr? outgoing, float currentWeight, bool interior, bool transitionActive)
    {
        if (interior)
        {
            return EngineTes4InteriorDefaults;
        }

        var now = ForOblivionWeather(current);
        if (!transitionActive)
        {
            return now;
        }

        var before = ForOblivionWeather(outgoing);
        var w = float.IsFinite(currentWeight) ? Math.Clamp(currentWeight, 0f, 1f) : 1f;
        return now with
        {
            EyeAdaptSpeed = LerpTransition(before.EyeAdaptSpeed, now.EyeAdaptSpeed, w),
            BlurRadius = LerpTransition(before.BlurRadius, now.BlurRadius, w),
            EmissiveMult = LerpTransition(before.EmissiveMult, now.EmissiveMult, w),
            TargetLum = LerpTransition(before.TargetLum, now.TargetLum, w),
            UpperLumClamp = LerpTransition(before.UpperLumClamp, now.UpperLumClamp, w),
            BrightScale = LerpTransition(before.BrightScale, now.BrightScale, w),
            BrightClamp = LerpTransition(before.BrightClamp, now.BrightClamp, w),
            Tes4LumRampNoTex = LerpTransition(before.Tes4LumRampNoTex, now.Tes4LumRampNoTex, w)
        };
    }

    private static float LerpTransition(float outgoing, float current, float currentWeight)
    {
        return outgoing + (currentWeight * (current - outgoing));
    }

    private static float PositiveOr(float authored, float engineDefault)
    {
        return authored > 0f ? authored : engineDefault;
    }

    /// <summary>Parses the diagnostic display-operator override, if one is configured.</summary>
    internal static GpuTonemapMode? ParseTonemapModeOverride(string? value)
    {
        return value?.ToLowerInvariant() switch
        {
            "off" => GpuTonemapMode.LegacyClamp,
            "aces" => GpuTonemapMode.GammaAces,
            "engine" => GpuTonemapMode.EngineFo3Fnv,
            "modern" => GpuTonemapMode.CreationModern,
            "skyrim" or "skyrim-retail" => GpuTonemapMode.EngineSkyrim,
            _ => null
        };
    }

    /// <summary>
    ///     Env overrides: mode swap, bloom kill-switch, TES4 blur-pair discriminator, and exposure.
    /// </summary>
    public static GpuTonemapSettings ApplyOverrides(GpuTonemapSettings settings)
    {
        if (ParseTonemapModeOverride(
                Environment.GetEnvironmentVariable("FALLOUT_VIEWER_TONEMAP")) is { } mode)
        {
            settings = settings with { Mode = mode };
        }

        var bloom = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_BLOOM");
        if (bloom is "0" || string.Equals(bloom, "off", StringComparison.OrdinalIgnoreCase))
        {
            settings = settings with { BloomEnabled = false };
        }
        else if (bloom is "1" || string.Equals(bloom, "on", StringComparison.OrdinalIgnoreCase))
        {
            settings = settings with { BloomEnabled = true };
        }

        // FO4/FO76 bloom topology has not been recovered. Keep this bounded opt-in, and Fallout 4's read stage
        // (FO4-NIGHT SA-3), from accidentally running the D3D9-era chain even when the global diagnostic bloom
        // override is enabled.
        if (settings.Mode is GpuTonemapMode.CreationModern or GpuTonemapMode.EngineFallout4)
        {
            settings = settings with { BloomEnabled = false };
        }

        // Diagnostic-only pure pass-count discriminator for the recovered TES4 topology. It cannot
        // affect FO3/FNV/Skyrim presets because those retain the fused graph identity.
        var tes4Passes = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_TES4_BLOOM_PASSES");
        if (settings.ClassicBloomTopology ==
            ClassicHdrBloomTopology.Tes4SeparateBrightPassCumulative
            && tes4Passes is not null
            && float.TryParse(tes4Passes, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var passCount)
            && float.IsFinite(passCount))
        {
            settings = settings with { BlurPasses = passCount };
        }

        var raw = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_EXPOSURE");
        if (raw != null
            && float.TryParse(raw, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var exposure)
            && exposure > 0f)
        {
            settings = settings with { Exposure = exposure };
        }
        else if (settings.Exposure <= 0f)
        {
            settings = settings with { Exposure = 1f };
        }

        return settings;
    }
}
