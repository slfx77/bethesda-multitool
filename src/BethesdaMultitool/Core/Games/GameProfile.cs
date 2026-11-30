namespace BethesdaMultitool.Core.Games;

/// <summary>Record-stream family. TES3 (Morrowind) is a flat stream; everything since is TES4-style.</summary>
public enum EngineFamily
{
    /// <summary>Morrowind: flat record stream, 4-byte subrecord sizes, no GRUPs, no FormIDs.</summary>
    Tes3,

    /// <summary>Oblivion and later: GRUP-nested records, 2-byte subrecord sizes, FormIDs.</summary>
    Tes4,

    /// <summary>
    ///     Pre-plugin-era game (Arena through Fallout Tactics): no ESM/ESP record stream exists at
    ///     all. This is a plugin-FRAMING statement, not a family-dispatch key — per-game decisions
    ///     still key on <see cref="BethesdaGame" />. The record/group framing members carry 0/0/false
    ///     sentinels and must never reach <c>EsmParser</c>.
    /// </summary>
    None
}

/// <summary>
///     How the 2D world map sources marker icon art for a game. The marker <c>TNAM</c> type value is
///     game-specific (resolved via <c>MapMarkerCatalog</c>); this picks where the icon picture comes from.
/// </summary>
public enum MarkerArtStrategy
{
    /// <summary>No authentic art wired yet — draw the catalog's type-distinct glyph/color dot.</summary>
    GlyphOnly,

    /// <summary>
    ///     FO3/FNV/FO4: white-silhouette art, tinted to the map color scheme at draw time. Direct DDS
    ///     assets are loaded from the game archive when available; bundled PNGs are the fallback.
    /// </summary>
    EmbeddedTinted,

    /// <summary>
    ///     Oblivion/Skyrim/FO76: pre-styled per-type icons (drawn untinted). Oblivion's individual DDS
    ///     assets can load directly from its game archive; SWF-only Skyrim/FO76 use the offline-rasterized
    ///     bundled PNGs, which also keep asset-less memory dumps functional.
    /// </summary>
    EmbeddedColored
}

/// <summary>
///     The single source of truth for everything that varies by game. One immutable instance per
///     <see cref="BethesdaGame" /> lives in <see cref="GameProfiles" />; adding a new game is adding
///     one entry there. Resolve a profile with <see cref="GameProfiles.For" /> or detect one from a
///     file with <see cref="GameDetector" />.
/// </summary>
public sealed record GameProfile
{
    public required BethesdaGame Game { get; init; }

    public required EngineFamily Engine { get; init; }

    /// <summary>True for Morrowind, which routes to the dedicated TES3 parser family.</summary>
    public bool IsTes3 => Engine == EngineFamily.Tes3;

    // ---- Plugin record/group framing (consumed by EsmParser via PluginFormat) ----

    public required int RecordHeaderSize { get; init; }
    public required int GroupHeaderSize { get; init; }
    public required bool HasRecordVersionTrailer { get; init; }

    /// <summary>
    ///     False for the classic (pre-Morrowind-plugin) games, whose content lives in containers and
    ///     typed data files rather than a plugin record stream. When false the framing members above
    ///     are 0/0/false sentinels (the Morrowind <c>GroupHeaderSize = 0</c> precedent) and the file
    ///     never routes through <c>EsmParser</c>/<c>PluginFormat</c>.
    /// </summary>
    public bool HasPluginRecordStream => Engine != EngineFamily.None;

    // ---- Classic-game install layout (consumed by ClassicGameLocator and the classic VFS mount) ----

    /// <summary>
    ///     Root-relative names/globs of this game's content archives, listed HIGHEST-precedence first
    ///     (the order the classic VFS mounts them, e.g. Fallout 2's <c>f2_res.dat</c> over
    ///     <c>patch*.dat</c> over <c>critter.dat</c> over <c>master.dat</c>). Empty for plugin-era
    ///     games (the <c>*.bsa</c>/<c>*.ba2</c> Data-folder convention applies) and for classics with
    ///     no general-purpose archive (Redguard is loose-file based; its per-map ROB archives belong
    ///     to the mesh pipeline, not the VFS).
    /// </summary>
    public IReadOnlyList<string> ClassicArchiveGlobs { get; init; } = [];

    /// <summary>
    ///     Root-relative directory acting as the loose-file override tree the engine layers over the
    ///     archives (Fallout 1 <c>DATA</c>, Fallout 2 <c>data</c>, Tactics <c>core</c>, Daggerfall
    ///     <c>ARENA2</c>). Empty = the game root itself.
    /// </summary>
    public string ClassicLooseRoot { get; init; } = string.Empty;

    /// <summary>
    ///     Root-relative directories OUTSIDE <see cref="ClassicLooseRoot" /> that still hold game
    ///     assets and are mounted as further loose layers below it — the Battlespire CD's
    ///     <c>videos</c> (its six Smacker movies sit beside <c>GAME.EXE</c>, not under
    ///     <c>GAMEDATA</c>). Each is mounted under its own name so its files keep a distinct path.
    ///     A directory that does not exist is skipped, so the Steam install (which ships no such
    ///     directory) is unaffected.
    /// </summary>
    public IReadOnlyList<string> ClassicExtraLooseDirectories { get; init; } = [];

    /// <summary>
    ///     Files this game's install may hold only inside another container (<see cref="ClassicPackedFile" />): the
    ///     Daggerfall 1.0 CD's ARCH3D.BSA and DAGGER.SND inside ARENA2\PACKED.DAT. Served, decoded in memory, where the
    ///     loose file would be, by <c>ClassicPackedArchive</c>; never extracted to disk. Empty for every other game.
    /// </summary>
    public IReadOnlyList<ClassicPackedFile> ClassicPackedFiles { get; init; } = [];

    /// <summary>
    ///     Root-relative marker files whose JOINT presence identifies this game's install root
    ///     (consumed by <see cref="ClassicGameLocator" />). Every entry must be satisfied; within one
    ///     entry, <c>|</c> separates alternatives of which any one suffices (e.g. Fallout 1's
    ///     <c>"FALLOUTW.EXE|FALLOUT.EXE|fallout.cfg"</c> beside the DAT pair that Fallout 2 also has).
    ///     Daggerfall's first entry accepts the 1.0 CD's <c>ARENA2\PACKED.DAT</c> in place of a loose ARCH3D.BSA, its
    ///     second and third accept <c>ARENA2\TEXT.RSC</c> beside <c>FALL.EXE</c> in place of MAPS.BSA (the 1995 demos),
    ///     and Fallout's the executables the CDs store under <c>PROGRAM</c>.
    ///     Empty for plugin-era games, which are detected from plugin bytes instead.
    /// </summary>
    public IReadOnlyList<string> InstallMarkers { get; init; } = [];

    /// <summary>
    ///     Marker alternatives that only identify the install (root-relative, as <see cref="InstallMarkers" /> spells
    ///     them): a file named here is no declared artifact, so opened by itself it keeps the route it had before it
    ///     became a marker (Daggerfall's <c>ARENA2\TEXT.RSC</c> and <c>FALL.EXE</c>, which identify the 1995 demos, and
    ///     Van Buren's <c>data\_CRT.grp</c>, which stays the archive Explore opens). Empty for every other game.
    /// </summary>
    public IReadOnlyList<string> ClassicMarkerOnlyFiles { get; init; } = [];

    /// <summary>
    ///     Substrings matched (case-insensitively) against a plugin's master list + filename to
    ///     disambiguate the 24-byte TES4 family, whose HEDR version floats overlap (e.g. Skyrim 0.94 ≈
    ///     FO3 0.94). Newest/most-specific games are tried first in <see cref="GameProfiles.ResolveByNames" />.
    /// </summary>
    public IReadOnlyList<string> MasterFileHints { get; init; } = [];

    /// <summary>
    ///     True when the worldspace WRLD record carries a DNAM block with a default land/water height
    ///     (introduced in Fallout 3). When false (Oblivion), the engine has no per-worldspace water
    ///     default: an exterior cell only stores an explicit XCLW when it overrides sea level, so a
    ///     water-referencing worldspace (NAM2) with no DNAM renders its ocean at Z 0 by convention.
    ///     Lets the parser key the default-water decision on the detected game instead of inferring it
    ///     from the absence of a subrecord. See <c>WorldspaceRecordHandler.ParseWorldspaceFromAccessor</c>.
    /// </summary>
    public bool HasWorldspaceDefaultWaterHeight { get; init; }

    /// <summary>
    ///     True when this game's SCPT records carry inline Obscript bytecode our decompiler (with the
    ///     game's command table from <c>ScriptFunctionTables</c>) can decompile: Oblivion, FO3, FNV.
    ///     Skyrim+ compile to external Papyrus <c>.pex</c> instead. On the schema-primary parse path
    ///     (Oblivion) this flag keeps <c>ParseScripts()</c> running even though the other typed
    ///     collections are viewer-only.
    /// </summary>
    public bool SupportsObscriptDecompilation { get; init; }

    /// <summary>
    ///     Engine-default landscape diffuse texture, bound for a quadrant whose LAND has no BTXT, for a FormID-0 ATXT and
    ///     on CreateLandscape's flat default plane. Each engine builds it in code: from the
    ///     <c>sDefaultLandDiffuseTexture</c> INI setting in Fallout 3, New Vegas and Skyrim, from a code literal in
    ///     Oblivion (see <c>GameProfiles</c>). Game-keyed: another game's path loads nothing where that game's archives
    ///     lack it, and a wrong path its archives do hold draws the wrong texture.
    /// </summary>
    public string DefaultLandscapeDiffuse { get; init; } = string.Empty;

    /// <inheritdoc cref="DefaultLandscapeDiffuse" />
    public string DefaultLandscapeNormal { get; init; } = string.Empty;

    // ---- Terrain source (see BtdTerrainInjector) ----

    /// <summary>
    ///     True when exterior terrain heights live in external Bethesda Terrain Data (<c>.btd</c>) files
    ///     instead of a LAND record's VHGT — Fallout 76 and Starfield. Starfield is the extreme case:
    ///     xEdit's <c>wbDefinitionsSF1.pas</c> defines no LAND record at all, so without the BTD the
    ///     whole worldspace is flat and every terrain-derived map layer renders nothing.
    /// </summary>
    public bool HasExternalBtdTerrain { get; init; }

    /// <summary>
    ///     Filename globs of the archives that carry <c>terrain\*.btd</c>, probed before the rest of the
    ///     Data folder. Empty means "loose files only" (Fallout 76 ships <c>Data\Terrain\Appalachia.btd</c>
    ///     loose, so it never opens an archive). Starfield ships no loose assets at all, and a blind
    ///     lookup across its 89 archives would index ~1.5 M entries to find one file.
    /// </summary>
    public IReadOnlyList<string> TerrainArchiveNamePatterns { get; init; } = [];

    /// <summary>
    ///     Allows a fallback probe across the whole Data folder when
    ///     <see cref="TerrainArchiveNamePatterns" /> misses. Starfield needs it: the DLC and update
    ///     archives (<c>SFBGS00D - Main.ba2</c>, <c>ShatteredSpace - Main01.ba2</c>, …) carry their own
    ///     <c>terrain\*.btd</c> outside the <c>Terrain*</c> set.
    /// </summary>
    public bool TerrainSearchesAllDataArchives { get; init; }

    /// <summary>
    ///     Side length of one exterior cell in world units. The Fallout/TES default is 4096; Creation
    ///     Engine 2 went metric and Starfield uses <b>100</b> — xEdit's <c>wbWorldObjectBounds</c> scales
    ///     WRLD NAM0/NAM9 by <c>IsSF1(1/100, 1/4096)</c>, and sampled REFR positions satisfy
    ///     <c>floor(pos / 100) == XCLC</c>. Zero means "use the engine default"; the value reaches the
    ///     viewer through <c>CellRecord.CellWorldSize</c>, the same route Morrowind's 8192 takes.
    /// </summary>
    public float ExteriorCellWorldSize { get; init; }

    /// <summary>
    ///     How big one world unit physically is, with the provenance of the number. Required: every
    ///     profile states its unit and its grounds, so a consumer can print
    ///     <see cref="WorldUnitScale.Describe" /> beside any metric figure instead of presenting an
    ///     assumption as a fact. FNV, FO3, Oblivion and Skyrim carry the value read from their
    ///     executables (RE-1, docs/world_scale_units_re1.md: 128 units = 6 feet, so 69.99125 or
    ///     69.9904 units per meter, ReverseEngineered); Fallout 4 and 76 carry the same chain Assumed
    ///     (not read yet); Morrowind and Starfield carry Assumed values; the classic games carry the viewer's classic-unit assumption with
    ///     evidence saying so, because their formats' own units belong to the per-format registry the
    ///     model-document design schedules for cut 1c (docs/design/model-document-design-20260923.md
    ///     §4.1, §9 rows 10 and 14).
    ///     <para>
    ///         ⚠ This is NOT derivable from <see cref="ExteriorCellWorldSize" />. The cell shrank by
    ///         4096→100 (40.96×) while the unit grew by 70→1 (70×), because a Starfield cell covers 100 m
    ///         where a Fallout cell covers ~58 m. Anything human-scaled (eye height, walk pace, step
    ///         height, jump) must scale by THIS; only cell-grid distances scale by the cell size.
    ///     </para>
    /// </summary>
    public required WorldUnitScale Units { get; init; }

    /// <summary>
    ///     The viewer's camera unit convention, in world units per meter: 70 for every Gamebryo/Creation
    ///     and classic profile (the unit every human-scale camera constant in this codebase was
    ///     authored against; a 112-unit eye is a 1.6 m human) and 1 for Starfield. This is a
    ///     convention, deliberately distinct from <see cref="Units" />: the measured Gamebryo unit is
    ///     69.99125 or 69.9904 units per meter (RE-1), 0.0125% away, and adopting it here would move
    ///     <see cref="GameProfiles.HumanScaleFactor" /> off its bit-exact 1 for no visible gain. Export
    ///     and <c>mesh info</c> read <see cref="Units" />; the camera reads this.
    /// </summary>
    public float ViewerUnitsPerMeter { get; init; } = 70f;

    // ---- World viewer (consumed by the classic world adapters, Core/Worlds/ClassicWorldAdapters) ----

    /// <summary>
    ///     Whether this game's worlds are 3D scenes or 2D maps only (design section 6 of
    ///     <c>docs/design/one-world-viewer-design-20261007.md</c>). A two-dimensional game's world entries never offer
    ///     a 3D view, so the world viewer creates no 3D presenter for it and refuses an adapter catalog that offers one;
    ///     a three-dimensional game's entries offer one only where the scene is decoded. Three-dimensional unless the
    ///     profile says otherwise: Fallout 1 and 2, Fallout Tactics and Oblivion mobile are 2D.
    /// </summary>
    public WorldDimensions WorldDimensions { get; init; }

    // ---- Map markers (consumed by the 2D world map; see MapMarkerCatalog + IMapMarkerIconSet) ----

    /// <summary>
    ///     True when this game places world-map markers (every TES4 game does; Morrowind has none).
    ///     Marker type values are decoded per game by <c>MapMarkerCatalog</c>.
    /// </summary>
    public bool HasMapMarkers { get; init; }

    /// <summary>Where the 2D map sources this game's marker icon art. Defaults to glyph-only.</summary>
    public MarkerArtStrategy MarkerArt { get; init; } = MarkerArtStrategy.GlyphOnly;

    /// <summary>True only for white-silhouette art (FO3/FNV/FO4), which is tinted at draw time.</summary>
    public bool MarkersAreTinted => MarkerArt == MarkerArtStrategy.EmbeddedTinted;

    /// <summary>
    ///     Multiplier on the 2D map's base marker icon size for this game. FO3/FNV's bold silhouettes
    ///     read well at the base size (1.0); games whose icons are taller/finer (Skyrim) are bumped so
    ///     they don't render cramped. Tune here per game; the draw also preserves each icon's aspect ratio.
    /// </summary>
    public float MarkerIconScale { get; init; } = 1.0f;

    /// <summary>
    ///     Smallest screen-space scale applied to markers at overview zoom. The default 1 keeps the
    ///     historical constant-pixel-size behavior; games whose detailed icon tiles overwhelm a
    ///     zoom-to-fit overview can shrink them while retaining full size when zoomed in.
    /// </summary>
    public float MarkerMinScreenScale { get; init; } = 1.0f;

    /// <summary>
    ///     View zoom at which markers reach their full screen-space size. Zero disables zoom-aware
    ///     scaling. Between zero zoom and this value the draw interpolates from
    ///     <see cref="MarkerMinScreenScale" /> to 1.
    /// </summary>
    public float MarkerFullSizeZoom { get; init; }

    // ---- Weather / imagespace record-generation capabilities (consumed by MiscEnvironmentHandler
    // and the atmosphere/tonemap pipeline) ----

    /// <summary>
    ///     True when WTHR uses the Skyrim-and-later <c>wbWeatherTimeOfDay</c> struct layout
    ///     (JNAM/IMSP/DALC era) instead of the fixed 10-category NAM0 color block:
    ///     Skyrim, FO4, FO76, Starfield.
    /// </summary>
    public bool HasModernWeatherLayout { get; init; }

    /// <summary>
    ///     Which of the two incompatible semantic layouts this game's modern 36-byte IMGS HNAM
    ///     uses — <see cref="ImageSpaceModernFamily.Skyrim" /> or <see cref="ImageSpaceModernFamily.Fallout4" />
    ///     (FO4/FO76/Starfield). <c>null</c> for the classic single-DNAM games (Morrowind through FNV),
    ///     which also disables the modern split ENAM/HNAM/CNAM/TNAM parse path entirely.
    /// </summary>
    public ImageSpaceModernFamily? ImageSpaceFamily { get; init; }

    /// <summary>
    ///     Form version at which WTHR time-of-day structs widen from 4 to 8 bands (xEdit
    ///     <c>wbWeatherTimeOfDay</c>'s <c>wbFromVersion(111, …)</c>): 111 for FO4/FO76/Starfield,
    ///     <c>null</c> for games that never widen (Skyrim stays at 4). Shared by the NAM0/PNAM color
    ///     and JNAM cloud-alpha strides so the rule can't drift between them.
    /// </summary>
    public int? WideTimeOfDayBandsFormVersion { get; init; }

    /// <summary>
    ///     Form version at which the FO3/FNV IMGS DNAM gains Skin Dimmer (and so shifts every field
    ///     after +56 by four bytes): 14 for Fallout 3 and Fallout: New Vegas, <c>null</c> for games
    ///     whose IMGS is not the single-DNAM layout. ⚠ Measured from retail data across both
    ///     masters (132 B = v1-9, 148 B = v11-13, 152 B = v14-15) — xEdit's FO3/FNV definition
    ///     declares <c>wbFromVersion(10, …)</c>, which does not match either shipped file.
    ///     Decoding keys on the DNAM length; this threshold only powers a mismatch warning, so a
    ///     wrong value can never corrupt a parse.
    /// </summary>
    public int? ImageSpaceSkinDimmerFormVersion { get; init; }

    /// <summary>
    ///     True when WATR ships its noise/normal layers as NAM2/NAM3/NAM4 zstrings and that layout
    ///     has been verified against retail data: Skyrim, FO4, FO76. Deliberately false for
    ///     Starfield — its WATR layout is unverified; flip when the Starfield WATR RE lands.
    /// </summary>
    public bool HasVerifiedModernWatrLayout { get; init; }

    /// <summary>
    ///     True when WTHR cloud speeds are the legacy unsigned scalar magnitude bytes
    ///     (<c>b / 255</c>, FNV MemDebug <c>Clouds::Update</c> contract): Oblivion, FO3, FNV.
    ///     Skyrim-and-later QNAM/RNAM bytes are signed axes biased around 127 instead.
    /// </summary>
    public bool UsesLegacyCloudSpeedEncoding { get; init; }

    /// <summary>
    ///     True when WTHR ONAM carries four scalar cloud speeds rather than a FormID: FO3 and FNV
    ///     (some transitional FNV records retain the FO3 layout).
    /// </summary>
    public bool HasOnamCloudSpeeds { get; init; }

    /// <summary>
    ///     True when the game resolves engine-default IMGS records (interior 0x160 / exterior 0x161,
    ///     à la <c>GetUsableImageSpace</c>) for cells that author none: Oblivion, FO3, FNV.
    /// </summary>
    public bool UsesEngineImagespaceDefaults { get; init; }

    /// <summary>
    ///     True when runtime HDR is the classic Gamebryo FO3/FNV imagespace stage: WTHR time-band
    ///     IMADs apply after the base IMGS, and SunlightDimmer is gated by
    ///     <c>bHDR &amp;&amp; !bInterior</c> (exteriors only).
    /// </summary>
    public bool UsesClassicHdrImagespace { get; init; }

    /// <summary>
    ///     Multiplier on the ambient ("fill") term in the scene lighting sum
    ///     <c>lit = AmbientLightScale·ambient + saturate(N·L)·sun</c> (objects + terrain). The engine value
    ///     is 1.0: the SLS pixel shader consumes the ambient register at full strength
    ///     (pc_basic_sls_shader_disassembly.txt: <c>mad r1, NdotL, PSLightColor, AmbientColor</c> — no scale
    ///     constant exists in any SLS variant), and Sun::Update stores the NAM0 Ambient band into the sun
    ///     light's m_kAmb UNSCALED (atmosphere_decompiled.txt:1911). The 0.3 previously used here was a
    ///     misread of <c>fRam8323ca10</c>, which is actually the LIGHTNING-FLASH ambient boost fraction —
    ///     Sky::SetColor ADDS <c>0.3·flashIntensity</c> (fadds, clamped to the weather's Lightning Color)
    ///     and the flash decays to zero within seconds (atmosphere_decompiled.txt:842-846, 3468-3480,
    ///     4365-4371) — it never multiplies the band. Nights stay correct at 1.0 because FNV authors the
    ///     night look into the NAM0 bands themselves (bright moonlit Night ambient is vanilla-faithful).
    ///     Bound into <c>uAmbientColor.w</c>; the shader falls back to 1.0 when the slot is unset.
    /// </summary>
    public float AmbientLightScale { get; init; } = 1.0f;
}
