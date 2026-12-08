using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Per-game configuration for the v3 textured-sky moon billboards. Each Bethesda engine draws a
///     different NUMBER of moons (Morrowind/Oblivion/Skyrim have two — Masser + Secunda; Fallout 3 / New
///     Vegas / 4 / 76 have one) from different ASSETS at different apparent SIZES, so the viewer cannot
///     share one moon constant across games. The renderer is otherwise game-agnostic; this profile is the
///     single place the moon's count, textures, and fallback size are decided from <see cref="BethesdaGame" />.
///     <para>
///         Texture paths are *candidates* probed against the loaded game's own archives (first existing
///         wins), so the wrong game's asset can never be drawn even when two games share a file name. Asset
///         names were verified against each retail archive (Morrowind.bsa, Oblivion/Skyrim Textures BSAs,
///         FO4/FO76 *Textures*.ba2): Morrowind moons live at <c>textures\tx_*_full.dds</c>; Oblivion and
///         Skyrim use the Creation slots <c>textures\sky\masser_full.dds</c> / <c>secunda_full.dds</c>;
///         FO4/FO76 ship both leftover Skyrim sets but the engine's single moon is the SECUNDA artwork
///         (the small white-gray disc — matched against an in-game FO4 screenshot); FO3/FNV's engine
///         moon is "Masser" too (decompile-verified; FNV ships the 8-phase <c>masser_*</c> set — the
///         old <c>skymoonfull.dds</c> is an unreferenced legacy asset, kept as a fallback candidate).
///     </para>
///     <para>
///         The half-size fractions here are FALLBACKS. The Oblivion, FNV and Skyrim implementations build a <c>±iMasserSize</c>/<c>±iSecundaSize</c> quad and
///         translate its rotated-arm node to local <c>(0,512,0)</c>. Their apparent half-size is therefore
///         the authored size divided by the fixed 512-unit arm, independently of <c>fSunXExtreme</c>.
///         FO4's recovered triangle path is a separate family and continues to use its authored
///         <c>fSunXExtreme</c> radius. Because the sizes are GMSTs they can vary per mod, so the viewer reads
///         them from the loaded ESM at runtime (see <see cref="HalfSizeFractionFromGmst" />) and falls back
///         to these constants when the required GMSTs are absent (e.g. Morrowind TES3, or DMP captures
///         without a settings table). Fractions are relative to the billboard radius
///         (<c>SkyBillboardRenderer12.Radius</c>).
///     </para>
///     <para>
///         The Fallout 3 / New Vegas glare is the moon texture's own halo (masser_*.dds alpha), drawn additive with
///         the disc: Moon::Initialize builds one quad and no glare quad (FNV-SKYFX A1). See <see cref="MoonBlend" />.
///     </para>
/// </summary>
public sealed record SkyMoonProfile
{
    /// <summary>
    ///     Local Y translation used by the recovered Oblivion, FNV and Skyrim rotated-arm moon nodes. This is an
    ///     executable constant, not <c>fSunXExtreme</c>.
    /// </summary>
    public const float RotatedArmLength = 512f;

    /// <summary>A game the viewer draws no billboard moon for (Starfield / Unknown).</summary>
    public static readonly SkyMoonProfile None = new() { MoonCount = 0 };

    // Verified asset paths (see class remarks). Candidate order = preference; the probe skips any the
    // loaded archives don't ship.
    // FO3/FNV: the engine moon is "Masser" (Sky::HandleClimateChange passes the Oblivion-holdover base
    // name — MemDebug rdata, docs/research/fnv_engine_hdr_imagespace.md §2) and FNV Textures2.bsa ships
    // the full masser_* 8-phase set; skymoonfull.dds is a legacy asset no Moon code references, kept
    // only as a fallback for archives that lack the masser set.
    private static readonly string[] FalloutSingleMoon =
        [@"textures\sky\masser_full.dds", @"textures\sky\skymoonfull.dds"];

    private static readonly string[] CreationMasser = [@"textures\sky\masser_full.dds"];
    private static readonly string[] CreationSecunda = [@"textures\sky\secunda_full.dds"];
    private static readonly string[] MorrowindMasser = [@"textures\tx_masser_full.dds"];
    private static readonly string[] MorrowindSecunda = [@"textures\tx_secunda_full.dds"];

    // Morrowind ships 8 per-phase textures per moon (tx_masser_<token>.dds / tx_secunda_<token>.dds),
    // in waxing→full→waning order; phase 0 = new, 4 = full.
    // Fallout 76 currently uses this sequence as well.
    private static readonly string[] MorrowindPhaseTokens =
        ["new", "one_wax", "half_wax", "three_wax", "full", "three_wan", "half_wan", "one_wan"];

    private static readonly SkyMoonProfile Morrowind = new()
    {
        PathFamily = MoonPathFamily.CalibratedTesOrbit,
        MoonCount = 2,
        PrimaryTextureCandidates = MorrowindMasser,
        SecondaryTextureCandidates = MorrowindSecunda,
        // Missing-key defaults of the two GetPrivateProfileStringA reads. The shipped INI overrides these.
        PrimaryHalfSizeFraction = MorrowindMoonIni.DefaultMasserSize / RotatedArmLength,
        SecondaryHalfSizeFraction = MorrowindMoonIni.DefaultSecundaSize / RotatedArmLength,
        // 0x44499F..0x4449CC installs NiAlphaProperty 0x200D on the phase-textured quad.
        MoonBlend = SkyMoonBlend.Additive,
        // Two distinct arcs (the headline fix): Masser climbs higher and culminates toward a different
        // compass bearing than Secunda, and a slightly longer Secunda period makes them drift apart over
        // days. Seeded from the decompiled orbit FORM; the literal Morrowind constants aren't in the shared
        // calendar code, so M5 calibrates these against OpenMW night-sky captures.
        PrimaryOrbit = new MoonSky.MoonOrbit(
            24f, 0f, 72f, 100f, 22f),
        SecondaryOrbit = new MoonSky.MoonOrbit(
            24.6f, 0.14f, 56f, 55f, 30f),
        PhaseLengthDays = MoonSky.MorrowindPhaseLengthDays,
        UsesMorrowindPhaseCalendar = true,
        PrimaryPhaseTexturePattern = @"textures\tx_masser_{0}.dds",
        SecondaryPhaseTexturePattern = @"textures\tx_secunda_{0}.dds",
        PhaseTokens = MorrowindPhaseTokens
    };

    private static readonly SkyMoonProfile Oblivion = new()
    {
        PathFamily = MoonPathFamily.OblivionRotatedArm,
        MoonCount = 2,
        PrimaryTextureCandidates = CreationMasser,
        SecondaryTextureCandidates = CreationSecunda,
        // Oblivion.exe 1.2.0416 places both meshes at (0,512,0). The two independent
        // integer settings default to 94 and 40. Oblivion.esm overrides Masser alone to 100.
        PrimaryHalfSizeFraction = 94f / RotatedArmLength,
        SecondaryHalfSizeFraction = 40f / RotatedArmLength,
        PrimaryAngleFadeStartDegrees = 55f,
        PrimaryAngleFadeEndDegrees = 45f,
        SecondaryAngleFadeStartDegrees = 55f,
        SecondaryAngleFadeEndDegrees = 40f,
        PrimaryOrbit = new MoonSky.MoonOrbit(24f, 0f, 55f, 0f, 0f),
        SecondaryOrbit = new MoonSky.MoonOrbit(20f, 0f, 40f, 0f, 0f),
        // Oblivion ships the full 8-texture phase set for BOTH moons (sky\masser_<token>.dds /
        // sky\secunda_<token>.dds — archive-verified) with the same token names Morrowind/FO4 use.
        // Phase length comes from the active climate's TNAM (ClimateTiming.MoonPhaseDays) at the
        // consumption site; PhaseLengthDays is the no-climate fallback.
        PrimaryPhaseTexturePattern = @"textures\sky\masser_{0}.dds",
        SecondaryPhaseTexturePattern = @"textures\sky\secunda_{0}.dds",
        PhaseTokens = MorrowindPhaseTokens,
        PhaseLengthDays = MoonSky.MorrowindPhaseLengthDays,
        // Oblivion.exe 1.2.0416 (OB-SKYHDR C22-C24, Read): the moon's NiAlphaProperty flags are 0x200D, blend
        // SRC_ALPHA / ONE with no test (0x53CEEE..0x53CF37; type 6, additive in SetupGeometry 0x53D1E8). So every
        // phase draws, the new-moon stub too: masser_new.dds and secunda_new.dds are 8x8 DXT1 whose 56 data bytes
        // are all zero, black, and add nothing. Behind each moon the engine draws a normal-blend shadow disc
        // (type 7, 0x53D231) textured "Textures\Sky\MoonShadow.dds" (0xA56CD8, loaded at 0x53CFB0).
        MoonBlend = SkyMoonBlend.Additive,
        MoonShadowTexturePath = @"textures\sky\moonshadow.dds"
    };

    // A plain nightly arc for the single-moon Fallout games (no second moon, no per-phase textures).
    private static readonly MoonSky.MoonOrbit SingleNightlyOrbit = new(
        24f, 0f, 68f, 90f, 20f);

    // Skyrim and FO3/FNV phase-token order, decompile-verified (Moon::Update indexes its 8 texture-name members by
    // (phase+3)·8; the ctor's token→member assignments put FULL at phase 0 and NEW at phase 4 — also
    // used by Skyrim's moon texture table). masser_new.dds ships as a stub (black disc);
    // day 0 = full moon in FO3/FNV.
    private static readonly string[] FalloutPhaseTokens =
        ["full", "three_wan", "half_wan", "one_wan", "new", "one_wax", "half_wax", "three_wax"];

    // FO3/FNV: single moon ("Masser"). Fallback size = the FNV shipped iMasserSize 85 divided by the
    // fixed 512-unit Moon node arm = 0.166015625. Orbit constants from Sky::HandleClimateChange's ctor args
    // (static_data_dump.txt): speed 0.25 × 60°/h = 15°/h → an exact 24h period (the FNV moon rises at
    // the same time nightly — the day slider changes PHASE, not position), inclination 35° → culmination
    // ≈ 55°. Direction evaluates the recovered rotated-arm matrix, including its 90-degree initial state.
    private static readonly SkyMoonProfile Fallout = new()
    {
        PathFamily = MoonPathFamily.FalloutRotatedArm,
        // The executable's static defaults (X360 .data, FNV-SKYFX A2), used only when the load order carries no
        // fMasserAngleFadeStart / End; the shipped masters carry 35 / 20.
        PrimaryAngleFadeStartDegrees = 55f,
        PrimaryAngleFadeEndDegrees = 45f,
        MoonCount = 1,
        PrimaryTextureCandidates = FalloutSingleMoon,
        PrimaryHalfSizeFraction = 85f / RotatedArmLength,
        PrimaryOrbit = new MoonSky.MoonOrbit(
            24f, 0f, 55f, 90f, 20f),
        PrimaryPhaseTexturePattern = @"textures\sky\masser_{0}.dds",
        PhaseTokens = FalloutPhaseTokens,
        HiddenPhaseIndex = 4, // masser_new.dds is a black stub — skip the draw at new moon
        // SRC_ALPHA / ONE (FNV-SKYFX A4, A9, A10): NiAlphaProperty flags 0x200D plus SkyShader::SetupGeometryConstants'
        // per-geometry SetAlphaBlendFunc(6, 0) for SO_SUN and SO_MOON (X360 0x82A921F8, restored in PostGeometry
        // 0x82A92258; PC 1.4 0xB8A14B; Fallout3_PC.exe 0xBA6704). SKYTEX draws rgb = texel x white and
        // a = texel.a x visibility, linear (A5).
        MoonBlend = SkyMoonBlend.Additive
    };

    // Skyrim: fallback = the shipped Skyrim.esm GMSTs divided by the fixed 512-unit Moon node arm
    // (iMasserSize 90 / 512, iSecundaSize 40 / 512). TESV.exe 1.9.32 Moon::Update and
    // Sky::HandleClimateChange prove
    // that both moons use the rotated-arm matrices, with the executable's GMST defaults passed to the
    // constructor: Masser speed=.25 / z-offset=35 degrees, Secunda speed=.30 / z-offset=50 degrees.
    // Thus their periods are exactly 24h and 20h and their maximum altitudes are 55 and 40 degrees.
    private static readonly SkyMoonProfile Skyrim = new()
    {
        PathFamily = MoonPathFamily.SkyrimRotatedArm,
        // Skyrim.esm authors both Masser and Secunda's f*AngleFadeStart/End as 35/20 degrees.
        PrimaryAngleFadeStartDegrees = 35f,
        PrimaryAngleFadeEndDegrees = 20f,
        SecondaryAngleFadeStartDegrees = 35f,
        SecondaryAngleFadeEndDegrees = 20f,
        MoonCount = 2,
        PrimaryTextureCandidates = CreationMasser,
        SecondaryTextureCandidates = CreationSecunda,
        PrimaryHalfSizeFraction = 90f / RotatedArmLength,
        SecondaryHalfSizeFraction = 40f / RotatedArmLength,
        // Moon::Update indexes the same full-first table for both moons (TESV 0x62634A).
        PrimaryPhaseTexturePattern = @"textures\sky\masser_{0}.dds",
        SecondaryPhaseTexturePattern = @"textures\sky\secunda_{0}.dds",
        PhaseTokens = FalloutPhaseTokens,
        HideMissingPhaseTexture = true,
        MoonBlend = SkyMoonBlend.Additive,
        PrimaryOrbit = new MoonSky.MoonOrbit(
            24f, 0f, 55f, 0f, 0f),
        SecondaryOrbit = new MoonSky.MoonOrbit(
            20f, 0f, 40f, 0f, 0f)
    };

    // FO4/FO76: single moon drawn from the Creation SECUNDA slot. The FO4 BA2s ship ONLY the Skyrim
    // Masser_*/Secunda_* sets (full name-table sweep — no Moon_full/other moon asset exists), and the
    // in-game night sky shows the small white-gray cratered disc + soft halo that is exactly FO4's
    // Secunda_full.DDS artwork. Masser is the unused leftover of the pair — drawing it rendered the red-brown TES
    // "Mars moon". The complete 8-texture secunda phase set ships and the engine cycles phases.
    // Fallback size = FO4's shipped GMSTs (iSecundaSize 75 / fSunXExtreme 600 = 0.125); the runtime
    // GMST read overrides, taking iSecundaSize for the primary via PrimaryUsesSecundaSize.
    private static readonly SkyMoonProfile FalloutCreation = new()
    {
        PathFamily = MoonPathFamily.CreationTriangle,
        MoonCount = 1,
        PrimaryTextureCandidates = CreationSecunda,
        PrimaryHalfSizeFraction = 0.125f,
        PrimaryUsesSecundaSize = true,
        PrimaryOrbit = SingleNightlyOrbit,
        PrimaryPhaseTexturePattern = @"textures\sky\secunda_{0}.dds",
        PhaseTokens = MorrowindPhaseTokens
    };

    private static readonly SkyMoonProfile Fallout4Moon = FalloutCreation with
    {
        PhaseTokens = FalloutPhaseTokens,
        MoonBlend = SkyMoonBlend.Additive,
        TruncatesPhaseDay = true,
        TextureAlphaExponent = 2.2f
    };

    /// <summary>Recovered orbit implementation used by this engine family.</summary>
    public MoonPathFamily PathFamily { get; init; }

    /// <summary>
    ///     The destination blend the engine draws this game's moons with. Fallout 3 / New Vegas: additive
    ///     (FNV-SKYFX A4, read). Oblivion: additive (NiAlphaProperty 0x200D, OB-SKYHDR C22). Skyrim uses the same blend factors. Other games
    ///     keep the alpha composite, which is unread.
    /// </summary>
    public SkyMoonBlend MoonBlend { get; init; }

    private bool TruncatesPhaseDay { get; init; }

    public float TextureAlphaExponent { get; init; } = 1f;

    private bool HideMissingPhaseTexture { get; init; }

    /// <summary>
    ///     The texture of the shadow disc the engine draws behind each moon, or null for a game that draws none.
    ///     Oblivion: <c>textures\sky\moonshadow.dds</c> (the moon setup at 0x53CFB0 loads
    ///     "Textures\Sky\MoonShadow.dds", 0xA56CD8). The engine's shadow mesh is type 7 (normal blend, 0x53D231), colored Sky+0x3C..0x44 (NAM0 type 0,
    ///     sky upper; 0x53C565..0x53C5A5), alpha min(shadow angular fade, stars' alpha) (0x53C31D..0x53C347)
    ///     (OB-SKYHDR C22-C24, Read). Its retail texture is a DXT3 512 x 512 white disc: 4-bit alpha 15 on 198,379
    ///     texels (radius about 251 px), 0 elsewhere (Measured). BMT draws it at the moon billboard's center and
    ///     half-size (stated approximation A-5).
    /// </summary>
    public string? MoonShadowTexturePath { get; init; }

    /// <summary>
    ///     True when the engine draws a shadow disc behind each moon (<see cref="MoonShadowTexturePath" />).
    /// </summary>
    public bool DrawsMoonShadow => MoonShadowTexturePath is not null;

    /// <summary>Fallback primary-moon angle where the recovered rotated-arm disc reaches full opacity.</summary>
    public float PrimaryAngleFadeStartDegrees { get; init; }

    /// <summary>Fallback primary-moon angle where the recovered rotated-arm disc becomes invisible.</summary>
    public float PrimaryAngleFadeEndDegrees { get; init; }

    /// <summary>Fallback Secunda angle where the recovered rotated-arm disc reaches full opacity.</summary>
    public float SecondaryAngleFadeStartDegrees { get; init; }

    /// <summary>Fallback Secunda angle where the recovered rotated-arm disc becomes invisible.</summary>
    public float SecondaryAngleFadeEndDegrees { get; init; }

    /// <summary>Number of moons this engine draws (0 = no billboard moon for this game).</summary>
    public int MoonCount { get; init; }

    /// <summary>Primary (Masser / the single Fallout moon) texture candidates, first existing wins.</summary>
    public IReadOnlyList<string> PrimaryTextureCandidates { get; init; } = [];

    /// <summary>Second moon (Secunda) texture candidates — only used when <see cref="MoonCount" /> ≥ 2.</summary>
    public IReadOnlyList<string> SecondaryTextureCandidates { get; init; } = [];

    /// <summary>
    ///     Fallback primary-moon half-extent (fraction of the billboard radius) when the engine's
    ///     authored size inputs aren't available.
    /// </summary>
    public float PrimaryHalfSizeFraction { get; init; }

    /// <summary>Fallback second-moon half-extent (fraction of the billboard radius).</summary>
    public float SecondaryHalfSizeFraction { get; init; }

    /// <summary>
    ///     True when this game's PRIMARY (only) moon is drawn from the Secunda asset slot, so the
    ///     runtime GMST size read should take <c>iSecundaSize</c> rather than <c>iMasserSize</c>.
    ///     FO4/FO76: the engine's single moon is the Secunda artwork; Masser is the unused leftover.
    /// </summary>
    public bool PrimaryUsesSecundaSize { get; init; }

    /// <summary>
    ///     Primary moon's sky orbit (distinct from <see cref="SecondaryOrbit" /> so two moons don't
    ///     share an arc). Single-moon games use only this.
    /// </summary>
    public MoonSky.MoonOrbit PrimaryOrbit { get; init; }

    /// <summary>Second moon's sky orbit — only used when <see cref="HasSecondMoon" />.</summary>
    public MoonSky.MoonOrbit SecondaryOrbit { get; init; }

    /// <summary>
    ///     Days per moon phase for this game (8 phases × this = full lunar cycle). Morrowind = 3
    ///     (24-day cycle). Only meaningful where <see cref="HasPerPhaseTextures" />.
    /// </summary>
    public int PhaseLengthDays { get; init; } = MoonSky.MorrowindPhaseLengthDays;

    /// <summary>Optional secondary-moon offset for the shared climate calendar.</summary>
    public int SecondaryPhaseOffsetDays { get; init; }

    private bool UsesMorrowindPhaseCalendar { get; init; }

    /// <summary>Select the texture for a stable game day. Morrowind.exe feeds the same day to both moons.</summary>
    public int PhaseIndex(double daysPassed, int climatePhaseLength, bool secondary = false)
    {
        if (!UsesMorrowindPhaseCalendar)
        {
            var day = TruncatesPhaseDay ? Math.Truncate(daysPassed) : daysPassed;
            return MoonSky.PhaseIndex(day, climatePhaseLength, secondary ? SecondaryPhaseOffsetDays : 0);
        }

        // 0x444EB7 converts the DaysPassed global to an integer, adds 16 and takes the unsigned remainder by 24.
        // At 0x445700 three entries per texture use the phase order one_wan, new, one_wax, ..., half_wan.
        var daySlot = unchecked((uint)((long)daysPassed + 16)) % 24;
        return (int)((daySlot / 3 + 7) % 8);
    }

    /// <summary>
    ///     Format string for the primary moon's per-phase texture (<c>{0}</c> = a <see cref="PhaseTokens" />
    ///     entry), e.g. Morrowind's <c>textures\tx_masser_{0}.dds</c>. Null when the game ships no per-phase
    ///     moon textures — the renderer then draws the single full-moon texture for every phase.
    /// </summary>
    public string? PrimaryPhaseTexturePattern { get; init; }

    /// <summary>Format string for the second moon's per-phase texture (<c>{0}</c> = a phase token).</summary>
    public string? SecondaryPhaseTexturePattern { get; init; }

    /// <summary>
    ///     The 8 phase tokens in phase-index order (0 = new … 4 = full … 7 = waning crescent), spliced
    ///     into the phase-texture patterns. Empty when the game has no per-phase textures.
    /// </summary>
    public IReadOnlyList<string> PhaseTokens { get; init; } = [];

    /// <summary>True when this engine draws at least one billboard moon.</summary>
    public bool HasMoon => MoonCount >= 1;

    /// <summary>True when this engine draws a second moon (Secunda).</summary>
    public bool HasSecondMoon => MoonCount >= 2;

    /// <summary>
    ///     True when the profile selects a distinct image for each phase of the lunar cycle.
    /// </summary>
    public bool HasPerPhaseTextures =>
        PrimaryPhaseTexturePattern is not null && PhaseTokens.Count == MoonSky.PhaseCount;

    /// <summary>
    ///     Phase index whose shipped texture is a deliberately-black stub the engine relies on a dark
    ///     night sky to hide (FO3/FNV <c>masser_new.dds</c> = 94-byte black disc). The viewer skips the moon
    ///     draw at this phase. Null = draw every phase: Oblivion draws its all-zero <c>*_new.dds</c> stubs
    ///     additively, which adds nothing (OB-SKYHDR C22), so it hides no phase.
    /// </summary>
    public int? HiddenPhaseIndex { get; init; }

    /// <summary>
    ///     The CPU statement of one moon texel's draw, the blend the renderer's PSO choice applies (FNV-SKYFX R-M1,
    ///     R-M2): source = texel.rgb x tint, alpha = texel.a x visibility, linear (no exponent, no threshold);
    ///     <see cref="SkyMoonBlend.Additive" /> adds source x alpha to the sky, <see cref="SkyMoonBlend.AlphaComposite" />
    ///     composites over it. For FO3/FNV the tint is white (the WTHR has no moon-glare row). The texel alpha and the
    ///     visibility are clamped to [0, 1], as the pixel shader's saturate and the host's fade clamp do.
    /// </summary>
    /// <param name="destination">The sky color under the texel.</param>
    /// <param name="texel">The moon texel (rgb, alpha).</param>
    /// <param name="tint">The moon tint.</param>
    /// <param name="visibility">The moon's visibility (the recovered angular fade).</param>
    /// <returns>The composited color.</returns>
    public Vector3 CompositeMoonTexel(Vector3 destination, Vector4 texel, Vector3 tint, float visibility)
    {
        var textureAlpha = Math.Clamp(texel.W, 0f, 1f);
        if (TextureAlphaExponent != 1f)
            textureAlpha = MathF.Pow(textureAlpha, TextureAlphaExponent);
        var alpha = textureAlpha * Math.Clamp(visibility, 0f, 1f);
        var source = new Vector3(texel.X, texel.Y, texel.Z) * tint * alpha;
        return MoonBlend == SkyMoonBlend.Additive
            ? destination + source
            : (destination * (1f - alpha)) + source;
    }

    /// <summary>Whether this game's moons use the rotated 512-unit arm and its angular disc fade.</summary>
    public bool UsesRotatedArm => PathFamily is MoonPathFamily.OblivionRotatedArm
        or MoonPathFamily.FalloutRotatedArm or MoonPathFamily.SkyrimRotatedArm;

    /// <summary>Evaluates this profile's game-family-specific moon path.</summary>
    public Vector3 Direction(
        bool secondary, float gameHour, float day, AtmosphereState.ClimateTiming climate,
        float? rotatedArmSpeedOverride = null, float? rotatedArmInclinationOverride = null)
    {
        var orbit = secondary ? SecondaryOrbit : PrimaryOrbit;
        return PathFamily switch
        {
            MoonPathFamily.OblivionRotatedArm or MoonPathFamily.FalloutRotatedArm or MoonPathFamily.SkyrimRotatedArm =>
                MoonSky.ComputeRotatedArmDirection(
                    rotatedArmSpeedOverride ?? RotatedArmSpeed(secondary),
                    rotatedArmInclinationOverride ?? RotatedArmInclination(secondary),
                    gameHour,
                    day),
            MoonPathFamily.CreationTriangle => AtmosphereState.Fo4MoonPathDirection(
                gameHour,
                climate.SunriseBeginHour,
                climate.SunriseEndHour,
                climate.SunsetBeginHour,
                climate.SunsetEndHour),
            _ => MoonSky.ComputeMoonDirection(orbit, gameHour, day)
        };
    }

    /// <summary>Fallout 4 Moon::Update at 0x140648020 uses two ramps around the climate midpoints.</summary>
    internal static float Fallout4DiscFade(float hour, AtmosphereState.ClimateTiming climate,
        float transitionHours, float start, float end)
    {
        var half = transitionHours * 0.5f;
        var dawn = (climate.SunriseBeginHour + climate.SunriseEndHour) * 0.5f - half;
        var dusk = (climate.SunsetBeginHour + climate.SunsetEndHour) * 0.5f + half;
        var duskStart = dusk + half * start;
        var dawnStart = dawn - half * start;
        float value;
        if (hour >= duskStart)
            value = (hour - duskStart) / (dusk + half * end - duskStart);
        else if (hour <= dawnStart)
            value = (hour - dawnStart) / (dawn - half * end - dawnStart);
        else
            return 0f;

        // The original's ordered comparisons also hide NaN at coincident endpoints.
        return value > 0f ? MathF.Min(value, 1f) : 0f;
    }

    /// <summary>Fallback speed GMST for a recovered rotated-arm moon.</summary>
    public float RotatedArmSpeed(bool secondary)
    {
        var orbit = secondary ? SecondaryOrbit : PrimaryOrbit;
        return 6f / MathF.Max(orbit.PeriodHours, 0.001f);
    }

    /// <summary>Fallback Z-offset/inclination GMST for a recovered rotated-arm moon.</summary>
    public float RotatedArmInclination(bool secondary)
    {
        var orbit = secondary ? SecondaryOrbit : PrimaryOrbit;
        return 90f - orbit.MaxAltitudeDeg;
    }

    /// <summary>
    ///     Evaluates the recovered per-moon angular opacity envelope. Runtime GMST values override the
    ///     profile defaults so plugin-authored fade and speed changes affect both position and opacity.
    /// </summary>
    public float RotatedArmDiscFade(
        bool secondary, float gameHour, float day,
        float? speedOverride = null, float? fadeStartOverride = null, float? fadeEndOverride = null)
    {
        if (!UsesRotatedArm)
        {
            return 1f;
        }

        var start = fadeStartOverride ??
                    (secondary ? SecondaryAngleFadeStartDegrees : PrimaryAngleFadeStartDegrees);
        var end = fadeEndOverride ??
                  (secondary ? SecondaryAngleFadeEndDegrees : PrimaryAngleFadeEndDegrees);
        var speed = speedOverride ?? RotatedArmSpeed(secondary);
        if (PathFamily == MoonPathFamily.OblivionRotatedArm)
        {
            var angle = MoonSky.ComputeRotatedArmAngleDegrees(speed, gameHour, day);
            return MoonSky.EvaluateOblivionMoonFade(angle, start, end);
        }

        return MoonSky.ComputeRotatedArmDiscFade(speed, gameHour, day, start, end);
    }

    /// <summary>TES4's separate shadow ramp ends its rise at the disc fade-end angle (0x53C100).</summary>
    public float OblivionShadowFade(
        bool secondary, float gameHour, float day, float? speedOverride, float? fadeEndOverride, float? earlyFadeOverride)
    {
        var speed = speedOverride ?? RotatedArmSpeed(secondary);
        var angle = MoonSky.ComputeRotatedArmAngleDegrees(speed, gameHour, day);
        var end = fadeEndOverride ?? (secondary ? SecondaryAngleFadeEndDegrees : PrimaryAngleFadeEndDegrees);
        // Both f*AngleShadowEarlyFade settings default to half a degree in the executable.
        return MoonSky.EvaluateOblivionMoonFade(angle, end, end - (earlyFadeOverride ?? 0.5f));
    }

    /// <summary>
    ///     The per-phase texture path for a moon at <paramref name="phaseIndex" /> (0..7), or null when
    ///     this game has no per-phase textures (caller falls back to the full-moon texture). The index is
    ///     clamped into range so a bad phase can't throw.
    /// </summary>
    public string? PhaseTexturePath(bool secondary, int phaseIndex)
    {
        var pattern = secondary ? SecondaryPhaseTexturePattern : PrimaryPhaseTexturePattern;
        if (pattern is null || PhaseTokens.Count != MoonSky.PhaseCount)
        {
            return null;
        }

        var idx = Math.Clamp(phaseIndex, 0, MoonSky.PhaseCount - 1);
        return string.Format(CultureInfo.InvariantCulture, pattern, PhaseTokens[idx]);
    }

    internal uint ResolvePhaseTextureIndex(bool secondary, int phaseIndex, uint fullMoonIndex, uint noTexture,
        Func<string, int?> getStoredWidth, Func<string, uint?> resolve)
    {
        var path = PhaseTexturePath(secondary, phaseIndex);
        // A streaming texture can have a descriptor for a placeholder even when its source failed.
        if (HideMissingPhaseTexture && (path is null || getStoredWidth(path) is not > 0)) return noTexture;
        var index = path is null ? null : resolve(path);
        if (index is { } present && present != noTexture) return present;
        return HideMissingPhaseTexture ? noTexture : fullMoonIndex;
    }

    /// <summary>
    ///     Resolves an authored moon quad half-extent to this profile's apparent half-size fraction.
    ///     Recovered Oblivion/FNV/Skyrim rotated arms divide by their fixed 512-unit node translation; the FO4
    ///     triangle family and unrecovered calibrated families retain the authored/fallback sky radius.
    /// </summary>
    public float? HalfSizeFractionFromGmst(int? moonSizeSetting, float? sunXExtreme)
    {
        if (moonSizeSetting is not int size)
        {
            return null;
        }

        return UsesRotatedArm
            ? size / RotatedArmLength
            : FractionFromGmst(size, sunXExtreme);
    }

    /// <summary>
    ///     Radius-based moon apparent-size as a fraction of the billboard radius:
    ///     <paramref name="moonSizeSetting" /> (the <c>iMasserSize</c>/<c>iSecundaSize</c> ±size quad
    ///     half-extent, in world units) divided by <paramref name="sunXExtreme" /> (the <c>fSunXExtreme</c>
    ///     path radius). Returns null when either GMST is missing or the radius is non-positive. Do not use
    ///     this directly for recovered FNV/Skyrim rotated arms; use <see cref="HalfSizeFractionFromGmst" />.
    /// </summary>
    public static float? FractionFromGmst(int? moonSizeSetting, float? sunXExtreme)
    {
        return moonSizeSetting is int size && sunXExtreme is float dome && dome > 0f ? size / dome : null;
    }

    /// <summary>The moon configuration for the loaded game. Unknown/Starfield → <see cref="None" />.</summary>
    public static SkyMoonProfile ForGame(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Morrowind => Morrowind,
            BethesdaGame.Oblivion => Oblivion,
            BethesdaGame.Fallout3 => Fallout,
            BethesdaGame.FalloutNewVegas => Fallout,
            BethesdaGame.Skyrim => Skyrim,
            BethesdaGame.Fallout4 => Fallout4Moon,
            BethesdaGame.Fallout76 => FalloutCreation,
            _ => None
        };
    }
}

/// <summary>The destination blend a game's moon billboards draw with.</summary>
public enum SkyMoonBlend
{
    /// <summary>SRC_ALPHA / INV_SRC_ALPHA: the moon composites over the sky (unread for the games that keep it).</summary>
    AlphaComposite = 0,

    /// <summary>SRC_ALPHA / ONE: the moon adds texel x alpha x visibility to the sky (Fallout 3 / New Vegas, read).</summary>
    Additive = 1
}

/// <summary>Moon trajectory family selected explicitly by game identity.</summary>
public enum MoonPathFamily
{
    /// <summary>TES-family fallback pending a recovered per-game binary oracle.</summary>
    CalibratedTesOrbit,

    /// <summary>FO3/FNV rotated-arm matrices recovered from <c>Moon::Update</c>.</summary>
    FalloutRotatedArm,

    /// <summary>Skyrim's two per-GMST rotated-arm paths recovered from TESV <c>Moon::Update</c>.</summary>
    SkyrimRotatedArm,

    /// <summary>FO4/FO76 triangle-wave position recovered from <c>Moon::Update</c>.</summary>
    CreationTriangle,

    /// <summary>Oblivion's independent Masser and Secunda arms (Oblivion.exe 0x53C3EE).</summary>
    OblivionRotatedArm
}
