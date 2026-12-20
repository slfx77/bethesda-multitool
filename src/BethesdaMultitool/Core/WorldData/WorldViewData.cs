using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.SpeedTree;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.DayNight;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     Pre-computed data for the World tab, built once from RecordCollection.
/// </summary>
internal sealed partial class WorldViewData
{
    /// <summary>Stored actor appearances from the same physical load-order winners as this world.</summary>
    internal WorldActorCatalog? ActorCatalog
    {
        get => _renderCache.ActorCatalog;
        set => _renderCache.ActorCatalog = value;
    }

    private readonly WorldRenderCache _renderCache = new();
    private WorldWaterCatalog? _waterCatalog;

    internal WorldWaterCatalog WaterCatalog
    {
        get => LazyInitializer.EnsureInitialized(ref _waterCatalog, () => WorldWaterCatalog.Create(Worldspaces, Game));
        init => _waterCatalog = value;
    }

    private MorrowindWaterSettings? _morrowindWater;
    private MorrowindLightAttenuation? _morrowindLightAttenuation;
    private MorrowindLocationSquares? _morrowindLocationSquares;

    internal MorrowindLocationSquares? MorrowindLocations => Game == BethesdaGame.Morrowind
        ? LazyInitializer.EnsureInitialized(ref _morrowindLocationSquares, () => new MorrowindLocationSquares(
            Worldspaces.Find(world => world.FormId == WorldspaceRecord.Tes3SyntheticExteriorFormId)?.Cells ?? [],
            CellWorldSize))
        : null;

    internal MorrowindLightAttenuation? Tes3LightAttenuation => Game == BethesdaGame.Morrowind
        ? LazyInitializer.EnsureInitialized(ref _morrowindLightAttenuation,
            () => MorrowindLightAttenuation.Read(MorrowindWeatherIni.TryReadInstallIni(SourceFilePath)))
        : null;

    /// <summary>
    ///     Morrowind's <c>Morrowind.ini [Water]</c> as the install of <see cref="SourceFilePath" /> holds it, read once
    ///     through the probe the weather synthesis uses (<see cref="MorrowindWaterIni.ReadFromInstall" />: the shipped
    ///     values when no ini is found); null in every other game. The 3D water and the 2D map read it.
    /// </summary>
    internal MorrowindWaterSettings? MorrowindWater => Game == BethesdaGame.Morrowind
        ? LazyInitializer.EnsureInitialized(ref _morrowindWater, () => MorrowindWaterIni.ReadFromInstall(SourceFilePath))
        : null;

    public WorldRenderCache RenderCache
    {
        get
        {
            _renderCache.WaterCatalog ??= WaterCatalog;
            _renderCache.WaterRecords ??= WatersByFormId;
            _renderCache.WaterGame ??= Game;
            // The 2D map draws each game's own surface (TerrainSurfaceTopology.ForGame, DrawnTerrainSurface) and may
            // draw before the 3D view sets the same value; a game set on the cache first is kept.
            if (_renderCache.Game == BethesdaGame.Unknown)
            {
                _renderCache.Game = Game;
            }

            return _renderCache;
        }
    }

    public required List<WorldspaceRecord> Worldspaces { get; init; }

    /// <summary>Fresh New Vegas maps open the populated Mojave instead of the first master record.</summary>
    internal int DefaultWorldspaceIndex
    {
        get
        {
            if (Game != BethesdaGame.FalloutNewVegas)
            {
                return 0;
            }

            var mojave = Worldspaces.FindIndex(static world => world.Cells.Count > 0 &&
                string.Equals(world.EditorId, "WastelandNV", StringComparison.OrdinalIgnoreCase));
            return Math.Max(0, mojave);
        }
    }

    public required List<CellRecord> InteriorCells { get; init; }
    public required Dictionary<uint, ObjectBounds> BoundsIndex { get; init; }

    /// <summary>
    ///     Base-object FormID → NIF/SPT model path (from each base record's MODL subrecord). Lets the
    ///     selected-object pane show a placed reference's model path even when the reference itself wasn't
    ///     enriched with a <see cref="PlacedReference.ModelPath" />. Not <c>required</c> so save-overlay
    ///     builders (which have no record collection) can omit it. Empty when no records were available.
    /// </summary>
    public IReadOnlyDictionary<uint, string> ModelPathIndex { get; init; } = new Dictionary<uint, string>();

    /// <summary>
    ///     Base-object FormID → its resolved <c>MODS</c> ("Alternate Textures") re-skin, or absent when
    ///     the base has none. Drives per-placement texture swapping in the 3D viewer: the render cache
    ///     keys a placement's mesh on <c>ModelPath + VariantKey</c> so, e.g., each billboard shows its
    ///     own vendor ad instead of one shared default. Empty for save-overlay builders and games
    ///     without alternate textures.
    /// </summary>
    public IReadOnlyDictionary<uint, AlternateTextureSet> AlternateTexturesByFormId { get; init; } =
        new Dictionary<uint, AlternateTextureSet>();

    /// <summary>
    ///     MSWP FormID → its material-swap table (original <c>.bgsm</c> path → replacement and palette row).
    ///     FO4/FO76 per-PLACEMENT re-skins: a placement whose REFR carries <c>XMSP</c> resolves through
    ///     here at bake time and gets its own mesh-cache variant with the swapped materials' render
    ///     state applied. Empty for earlier games and save-overlay builders.
    /// </summary>
    public IReadOnlyDictionary<uint, MaterialSwapTable> MaterialSwapsByFormId { get; init; } =
        new Dictionary<uint, MaterialSwapTable>();

    /// <summary>
    ///     Base-object FormID → its default MSWP FormID (the FO4-family <c>MODS</c> subrecord — a
    ///     bare Material Swap FormID there). The per-BASE fallback wherever a placement carries no
    ///     REFR <c>XMSP</c> of its own; XMSP always wins. Empty for earlier games.
    /// </summary>
    public IReadOnlyDictionary<uint, uint> BaseMaterialSwapsByFormId { get; init; } =
        new Dictionary<uint, uint>();

    /// <summary>
    ///     Base-object FormID → its <c>MODC</c> "Color Remapping Index" (0–1, FO4-family). Overrides
    ///     a grayscale-to-palette material's <c>GradientMapV</c> row at decode time — the engine's
    ///     shared-mesh colorway mechanism (shipping crates). Empty for earlier games.
    /// </summary>
    public IReadOnlyDictionary<uint, float> BaseColorRemapsByFormId { get; init; } =
        new Dictionary<uint, float>();

    /// <summary>
    ///     SpeedTree archive path (<c>trees\&lt;name&gt;.spt</c>) → the leaf-atlas texture the engine
    ///     applies, taken from the TREE record's <c>ICON</c> field (NOT the `.spt`'s dev-era material,
    ///     which often never shipped). Case-insensitive keys.
    /// </summary>
    public Dictionary<string, string> SpeedTreeLeafTextures { get; init; } = [];

    /// <summary>
    ///     SpeedTree archive path (<c>trees\&lt;name&gt;.spt</c>) → the TREE record's CNAM dimming pair
    ///     (LeafDimmingValue / BranchDimmingValue), the engine's canopy-depth darkening inputs applied
    ///     per tree via <c>CSpeedTreeRT::Set{Leaf,Branch}DimmingScalar</c>. Case-insensitive keys.
    /// </summary>
    public Dictionary<string, SpeedTreeDimming> SpeedTreeDimming { get; init; } = [];

    /// <summary>
    ///     Oblivion's FlameNode STAT table (the winning STAT MODL at FormIDs 0x1E..0x41, design OB-FIRE2), handed to
    ///     the reference mesh cache so placed torches, candles, sconces and braziers attach their flames as
    ///     TESObjectREFR::Load3D does. Null in every other game and when no STAT in range has a model.
    /// </summary>
    public OblivionFlameForms? FlameForms { get; init; }

    /// <summary>
    ///     Fallout 4's item-base set (design FO4-PRECOMBINE R6, <c>Fallout4CombinedObjectPolicy.BuildItemBaseIndex</c>):
    ///     the bases whose placed references keep their own 3D although a cell's XCRI lists them. Handed to the render
    ///     cache's per-cell bake. Null in every other game.
    /// </summary>
    public IReadOnlySet<uint>? CombinedObjectItemBases { get; init; }

    public required Dictionary<uint, PlacedObjectCategory> CategoryIndex { get; init; }
    public required FormIdResolver Resolver { get; init; }
    public required List<PlacedReference> MapMarkers { get; init; }

    /// <summary>
    ///     World units per exterior-cell edge for this worldspace: 4096 for Fallout/Oblivion/Skyrim,
    ///     8192 for Morrowind. The spatial index, 3D camera/picking/render-distance, the 2D map's
    ///     canvas mapping, and the top-down overlay all key off this single value so 2D and 3D share
    ///     one coordinate system (otherwise Morrowind's 8192-unit geometry mis-aligns with a 4096-based
    ///     camera/index). Defaults to the Fallout-family <see cref="WorldGridConstants.CellSize" />.
    /// </summary>
    public float CellWorldSize { get; init; } = WorldGridConstants.CellSize;

    /// <summary>Map markers grouped by worldspace FormID for per-worldspace filtering.</summary>
    public required Dictionary<uint, List<PlacedReference>> MarkersByWorldspace { get; init; }

    /// <summary>All cells (exterior + interior) for cell browser mode.</summary>
    public required List<CellRecord> AllCells { get; init; }

    /// <summary>Lookup from FormID to CellRecord for navigation.</summary>
    public required Dictionary<uint, CellRecord> CellByFormId { get; init; }

    /// <summary>
    ///     Shared placement index (FormID → placement + parent cell), consolidating the old separate
    ///     ref→cell and ref→position dictionaries and the XESP/day-night resolvers' transient byId
    ///     maps into one build (5.1M entries each on FO76).
    /// </summary>
    public required PlacedRefIndex PlacedRefs { get; init; }

    /// <summary>Exterior cells with grid coordinates that aren't linked to any worldspace (common in DMP files).</summary>
    public required List<CellRecord> UnlinkedExteriorCells { get; init; }

    /// <summary>Maps an exterior cell to its picker entry, including captured cells whose parent is missing.</summary>
    internal int ExteriorWorldspaceIndex(CellRecord cell)
    {
        if (UnlinkedExteriorCells.Exists(c => c.FormId == cell.FormId)) return Worldspaces.Count;
        return Worldspaces.FindIndex(w => w.FormId == cell.WorldspaceFormId);
    }

    /// <summary>Map markers not assigned to any worldspace (common in DMP files).</summary>
    public required List<PlacedReference> UnlinkedMapMarkers { get; init; }

    /// <summary>Default water height for the first worldspace (WRLD DNAM fallback).</summary>
    public float? DefaultWaterHeight { get; init; }

    /// <summary>Dry overview raster shared by the live map and export on first use.</summary>
    internal Lazy<(byte[] Grayscale, byte[] WaterMask, int Width, int Height, int MinCellX, int MaxCellY)?>?
        DefaultHeightmap { get; init; }

    /// <summary>Source file path, used for default color scheme selection.</summary>
    public string? SourceFilePath { get; init; }

    /// <summary>
    ///     Which Bethesda game this data was loaded from (detected from the source file's structural
    ///     plugin format + master list). Drives game-specific rendering choices — currently the 3D
    ///     viewer's sky textures (FNV vs Skyrim cloud/star/sun/moon sets) and moon count (Skyrim has two).
    /// </summary>
    public BethesdaGame Game { get; init; } = BethesdaGame.Unknown;

    /// <summary>Effective GLOB values used by the weighted climate and region weather lists.</summary>
    public IReadOnlyDictionary<uint, float> WeatherGlobalValues { get; init; } = new Dictionary<uint, float>();

    /// <summary>
    ///     Case-insensitive GMST registry retained for renderer settings which are read dynamically by the
    ///     retail engine. Celestial paths/fades consume their Masser/Secunda entries from here instead of
    ///     baking the shipped values into renderer-only constants.
    /// </summary>
    public IReadOnlyDictionary<string, GameSettingRecord> GameSettingsByEditorId { get; init; } =
        new Dictionary<string, GameSettingRecord>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Apparent moon sizes for this game, resolved from its GMSTs at load. FNV/Skyrim divide the
    ///     authored <c>iMasserSize</c>/<c>iSecundaSize</c> quad extent by the recovered fixed 512-unit moon
    ///     arm; FO4's separate path family uses <c>fSunXExtreme</c>. Values are fractions of the billboard
    ///     radius. Null when required GMSTs are absent, in which case the viewer uses the per-game
    ///     <c>SkyMoonProfile</c> fallback. An ESM override remains mod-aware.
    /// </summary>
    public float? MoonPrimaryHalfSizeFraction { get; init; }

    /// <summary>
    ///     Engine-exact Secunda size (see <see cref="MoonPrimaryHalfSizeFraction" />); only used by
    ///     two-moon games.
    /// </summary>
    public float? MoonSecondaryHalfSizeFraction { get; init; }

    /// <summary>Spawn resolution index for leveled list and AI package lookups.</summary>
    public SpawnResolutionIndex? SpawnIndex { get; init; }

    /// <summary>GECK-style reverse usage index for scripts, lists, containers, and packages.</summary>
    public FormUsageIndex? UsageIndex { get; init; }

    /// <summary>Additional placed references from save file overlay (changed form positions).</summary>
    public List<PlacedReference>? SaveOverlayMarkers { get; set; }

    /// <summary>Player position from save file, if available.</summary>
    public (float X, float Y, float Z)? PlayerPosition { get; set; }

    /// <summary>
    ///     Heuristically-attributed dangling-REFR clusters loaded from the
    ///     <c>dangling_refs</c> section of <c>cell_worldspace_authority.json</c>.
    ///     Always non-null; <see cref="DanglingRefAttributions.Grid" /> is empty when
    ///     the authority JSON is missing or lacks the section.
    /// </summary>
    public DanglingRefAttributions DanglingRefs { get; init; } = new();

    /// <summary>
    ///     NAVM records keyed by parent CellFormId. Used by the Nav Mesh layer overlay.
    ///     A cell can have multiple NAVMs (e.g. small auxiliary patches alongside the main
    ///     navmesh), so values are lists. Empty when the source had no navmeshes
    ///     (e.g. save files, DMP captures lacking NAVM).
    /// </summary>
    public Dictionary<uint, List<NavMeshRecord>> NavMeshesByCell { get; init; } = new();

    /// <summary>Landscape texture records keyed by FormID. Used by the rendered-terrain layer.</summary>
    public IReadOnlyDictionary<uint, LandscapeTextureRecord> LandTexturesByFormId { get; init; } =
        new Dictionary<uint, LandscapeTextureRecord>();

    /// <summary>GRAS records keyed by FormID. LTEX GNAM entries resolve through this for terrain scatter.</summary>
    public IReadOnlyDictionary<uint, GrassRecord> GrassesByFormId { get; init; } =
        new Dictionary<uint, GrassRecord>();

    /// <summary>Texture set records keyed by FormID. Used by the rendered-terrain layer.</summary>
    public IReadOnlyDictionary<uint, TextureSetRecord> TextureSetsByFormId { get; init; } =
        new Dictionary<uint, TextureSetRecord>();

    /// <summary>Starfield's decals by FormID; null or empty for other games.</summary>
    internal IReadOnlyDictionary<uint, ProjectedDecalRecord>? ProjectedDecals
    {
        get => _renderCache.ProjectedDecals;
        init => _renderCache.ProjectedDecals = value;
    }

    /// <summary>The objects of Starfield's pack-ins, or null when the load has none.</summary>
    internal PackInCatalog? PackIns
    {
        get => _renderCache.PackIns;
        init => _renderCache.PackIns = value;
    }

    /// <summary>
    ///     Fallout 4-family BNDS definitions keyed by base FormID. A procedural spline renderer
    ///     resolves a placement's BaseFormId here, then its TNAM through <see cref="TextureSetsByFormId" />.
    /// </summary>
    public IReadOnlyDictionary<uint, BendableSplineRecord> BendableSplinesByFormId { get; init; } =
        new Dictionary<uint, BendableSplineRecord>();

    /// <summary>
    ///     Water (WATR) records keyed by FormID. Used by the 2D map's water overlay so each
    ///     worldspace can sample its own NNAM noise tile (Potomac muddy brown vs Lake Mead
    ///     clean blue, etc.) instead of a hardcoded blue tint.
    /// </summary>
    public IReadOnlyDictionary<uint, WaterRecord> WatersByFormId { get; init; } =
        new Dictionary<uint, WaterRecord>();

    /// <summary>
    ///     Starfield three-dimensional curve (CUR3) source records keyed by FormID. Definitions are
    ///     retained for reference resolution only; this index does not select or sample a curve.
    /// </summary>
    public IReadOnlyDictionary<uint, StarfieldCurve3DRecord> Curves3DByFormId { get; init; } =
        new Dictionary<uint, StarfieldCurve3DRecord>();

    /// <summary>
    ///     Weather (WTHR) records keyed by FormID. Used by the 3D viewer's atmosphere layer to resolve
    ///     a worldspace climate's weather candidates and to drive the time-of-day/weather color blend.
    /// </summary>
    public IReadOnlyDictionary<uint, WeatherRecord> WeathersByFormId { get; init; } =
        new Dictionary<uint, WeatherRecord>();

    /// <summary>
    ///     Starfield Creation Engine 2 Weather Settings (WTHS) keyed by FormID. CLMT WSLT entries
    ///     resolve through this index; callers must use <see cref="StarfieldWeatherSettingsResolver" />
    ///     before consuming a DIFF record.
    /// </summary>
    public IReadOnlyDictionary<uint, StarfieldWeatherSettingsRecord> WeatherSettingsByFormId { get; init; } =
        new Dictionary<uint, StarfieldWeatherSettingsRecord>();

    /// <summary>
    ///     Starfield volumetric-lighting presets (VOLI) keyed by FormID. Effective WTHS
    ///     <c>pVolumeticLighting</c> references resolve through this index.
    /// </summary>
    public IReadOnlyDictionary<uint, StarfieldVolumetricLightingRecord> VolumetricLightingByFormId { get; init; } =
        new Dictionary<uint, StarfieldVolumetricLightingRecord>();

    /// <summary>
    ///     Fallout 76 classic volumetric-lighting presets (VOLI) keyed by FormID. WTHR HNAM time-band
    ///     references resolve through this index; it is separate from Starfield's reflected VOLI schema.
    /// </summary>
    public IReadOnlyDictionary<uint, Fallout76VolumetricLightingRecord>
        Fallout76VolumetricLightingByFormId { get; init; } =
        new Dictionary<uint, Fallout76VolumetricLightingRecord>();

    /// <summary>
    ///     Starfield cloud forms (CLDF) keyed by FormID. Effective WTHS <c>pClouds</c> references
    ///     resolve through this index.
    /// </summary>
    public IReadOnlyDictionary<uint, StarfieldCloudFormRecord> CloudFormsByFormId { get; init; } =
        new Dictionary<uint, StarfieldCloudFormRecord>();

    /// <summary>
    ///     Starfield atmosphere records (ATMO) keyed by FormID. DIFF entries are source patches;
    ///     callers must resolve them through <see cref="StarfieldAtmosphereResolver" />. This index
    ///     exposes decoded structural source data only, not Creation Engine 2 scattering equations
    ///     or runtime planet-weather selection.
    /// </summary>
    public IReadOnlyDictionary<uint, StarfieldAtmosphereRecord> AtmospheresByFormId { get; init; } =
        new Dictionary<uint, StarfieldAtmosphereRecord>();

    /// <summary>
    ///     Load-order-folded PNDT records and ambiguity-preserving inverse WRLD candidates. Internal
    ///     because this is selection plumbing rather than a stable public rendering contract.
    /// </summary>
    internal StarfieldPlanetWorldspaceIndexResult PlanetWorldspaceIndex { get; init; } =
        StarfieldPlanetWorldspaceIndex.Build([]);

    /// <summary>
    ///     Ambiguity-preserving Starfield STDT lookup by both record FormID and scalar system ID.
    ///     Internal because it is static celestial-routing data, not a rendering equation.
    /// </summary>
    internal StarfieldStarDataIndex StarDataIndex { get; init; } =
        StarfieldStarDataIndex.Build([]);

    /// <summary>
    ///     Load-order-merged Starfield SUNP records keyed by FormID. Entries remain raw roots/diffs;
    ///     callers must use <see cref="StarfieldSunPresetResolver" /> before consuming effective data.
    /// </summary>
    public IReadOnlyDictionary<uint, StarfieldSunPresetRecord> SunPresetsByFormId { get; init; } =
        new Dictionary<uint, StarfieldSunPresetRecord>();

    /// <summary>
    ///     Region (REGN) records keyed by FormID. Exterior CELL XCLR entries resolve through this
    ///     index, then the camera position is tested against the retained RPLI/RPLD polygons before
    ///     any deterministic RDWT weather override may replace the climate fallback.
    /// </summary>
    public IReadOnlyDictionary<uint, RegionRecord> RegionsByFormId { get; init; } =
        new Dictionary<uint, RegionRecord>();

    /// <summary>Highest-weight TES3 WEAT slot per loaded REGN for the static weather preview.</summary>
    internal IReadOnlyDictionary<string, uint> Tes3WeatherByRegion { get; init; } =
        new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     Runtime weather transition retained from a DMP. Null for ESM/save-only views and unsupported
    ///     runtime layouts. <see cref="WeatherTransitionSnapshot.ModifierElapsedSeconds" /> remains null
    ///     until the engine clock driving animatable weather modifiers is independently recovered.
    /// </summary>
    public WeatherTransitionSnapshot? RuntimeWeatherTransition { get; init; }

    /// <summary>
    ///     Climate (CLMT) records keyed by FormID. A worldspace's <c>ClimateFormId</c> (CNAM)
    ///     resolves through here to its sunrise/sunset timing and default weather list.
    /// </summary>
    public IReadOnlyDictionary<uint, ClimateRecord> ClimatesByFormId { get; init; } =
        new Dictionary<uint, ClimateRecord>();

    /// <summary>
    ///     Image Space (IMGS) records keyed by FormID. The active camera/interior cell's XCIM or the
    ///     worldspace's usable INAM resolves through here to the engine HDR + cinematic parameters the
    ///     viewer's tonemap stage reproduces (FO3/FNV; defaults 0x160/0x161 when unset).
    /// </summary>
    public IReadOnlyDictionary<uint, ImageSpaceRecord> ImageSpacesByFormId { get; init; } =
        new Dictionary<uint, ImageSpaceRecord>();

    /// <summary>
    ///     Lossless Image Space Modifier (IMAD) records keyed by FormID. Active WTHR time-band
    ///     references resolve through this index before the tonemap settings are uploaded.
    /// </summary>
    public IReadOnlyDictionary<uint, ImageSpaceModifierRecord> ImageSpaceModifiersByFormId { get; init; } =
        new Dictionary<uint, ImageSpaceModifierRecord>();

    /// <summary>
    ///     Lighting Template (LGTM) records keyed by FormID. An interior cell's LTMP FormID resolves
    ///     through here so <c>AtmosphereState.ResolveInterior</c> can fall back to the template's
    ///     ambient/directional/fog when the cell's XCLL is absent or inherit-flagged.
    /// </summary>
    public IReadOnlyDictionary<uint, LightingTemplateRecord> LightingTemplatesByFormId { get; init; } =
        new Dictionary<uint, LightingTemplateRecord>();

    /// <summary>
    ///     Light (LIGH) base records keyed by FormID. The render cache resolves each placed REFR's
    ///     <c>BaseFormId</c> through this index so meshless lights become emitter-only entries, while
    ///     model-bearing lights contribute both their normal mesh and a local-light emitter.
    /// </summary>
    public IReadOnlyDictionary<uint, LightRecord> LightsByFormId { get; init; } =
        new Dictionary<uint, LightRecord>();

    /// <summary>
    ///     REGN/LIGH FormID to runtime color source for placed-reference XEMI links. LIGH and
    ///     runtime-captured REGN values are constant; plugin REGNs resolve their linked weather's
    ///     Effect Lighting time band per draw.
    /// </summary>
    public IReadOnlyDictionary<uint, ExternalEmittanceSource> ExternalEmittanceSourcesByFormId { get; init; } =
        new Dictionary<uint, ExternalEmittanceSource>();

    /// <summary>
    ///     Placed-reference FormIDs whose XESP enable-parent CHAIN resolves to disabled in the initial
    ///     world state (parent initially-disabled, or enabled with the opposite-state flag). The
    ///     placement bake ORs this with each ref's own initially-disabled flag — the mechanism that
    ///     keeps condition-gated effect meshes (e.g. IndFXLightRays01) from always drawing. Refs whose
    ///     own flag is set are filtered regardless and need not appear here.
    /// </summary>
    public IReadOnlyCollection<uint> XespDisabledRefs { get; init; } = new HashSet<uint>();

    /// <summary>
    ///     Scanned day/night reference schedule: which placed refs are toggled by hour-of-day
    ///     scripts (street lights, glow FX, fire barrels) and their on-windows. Null when the
    ///     plugin has no qualifying scripts. Consumed per-frame through
    ///     <c>DayNightRefStateStore</c> so scripted lights follow the viewer's game hour.
    /// </summary>
    internal DayNightRefSchedule? DayNightSchedule { get; init; }

    /// <summary>
    ///     All weather records, sorted by EditorId — populates the 3D viewer's weather dropdown
    ///     (the user can preview any weather, not just the current climate's candidates).
    /// </summary>
    public IReadOnlyList<WeatherRecord> AllWeathers { get; init; } = [];

    /// <summary>
    ///     Additional data-file paths (ESM/ESP/DMP) from the active Load Order. When a DMP file
    ///     is loaded as <see cref="SourceFilePath" />, it has no adjacent BSAs of its own;
    ///     <c>WorldView3DControl</c> falls back to these paths to discover texture BSAs
    ///     in their parent Data folders. Settable post-construction so
    ///     <c>WorldMapOverlayBuilder</c> can stay agnostic of session/load-order state.
    /// </summary>
    private IReadOnlyList<string> _additionalDataPaths = [];
    public IReadOnlyList<string> AdditionalDataPaths
    {
        get => _additionalDataPaths;
        set
        {
            var snapshot = Array.AsReadOnly(value.ToArray());
            if (_additionalDataPaths.SequenceEqual(snapshot, StringComparer.OrdinalIgnoreCase)) return;
            _additionalDataPaths = snapshot;
            AssetInputsChanged();
        }
    }

    /// <summary>
    ///     Data folders consulted for ASSETS ONLY, in priority order — their records are never
    ///     parsed or merged. <see cref="AdditionalDataPaths" /> cannot express this: every entry
    ///     there is also a semantic source, so borrowing a donor build's meshes would drag its
    ///     records into the view as well.
    ///     <para>
    ///         Exists for cross-build asset fill-in when rendering a memory dump. A DMP references
    ///         asset paths from the build it was captured on, and no single shipped Data folder has
    ///         all of them — the April-2010 prototype ships textures but zero meshes, the July-2010
    ///         prototype ships both, and some paths survive only in Fallout 3. Probing several
    ///         builds in a declared order resolves each path from the earliest donor that has it.
    ///     </para>
    ///     <para>
    ///         Order is the declared BMT priority. Donors follow the primary and selected sources;
    ///         engine archive activation and priority are separate evidence.
    ///     </para>
    /// </summary>
    private IReadOnlyList<string> _assetDataDirectories = [];
    public IReadOnlyList<string> AssetDataDirectories
    {
        get => _assetDataDirectories;
        set
        {
            var snapshot = Array.AsReadOnly(value.ToArray());
            if (_assetDataDirectories.SequenceEqual(snapshot, StringComparer.OrdinalIgnoreCase)) return;
            _assetDataDirectories = snapshot;
            AssetInputsChanged();
        }
    }

    /// <summary>
    ///     True when this view was built from a memory dump (DMP). The 3D viewer enables the
    ///     renamed-asset fuzzy mesh fallback (and loose-file overrides) only for dumps, where
    ///     prototype mesh paths were renamed before the shipped archives; ESM/ESP/save views keep
    ///     exact-only resolution. Settable post-construction (like <see cref="AdditionalDataPaths" />).
    /// </summary>
    private bool _isMemoryDump;
    public bool IsMemoryDump
    {
        get => _isMemoryDump;
        set
        {
            if (_isMemoryDump == value) return;
            _isMemoryDump = value;
            AssetInputsChanged();
        }
    }

    /// <summary>
    ///     Persisted mesh-path rename map for this dump (normalized request → resolved donor path),
    ///     produced by the user-triggered resolution pass — the same DataFolderIndex/Resolver pass
    ///     DMP→ESM conversion runs — and stored as a sidecar next to the dump. Null when no pass has
    ///     been run. <c>MeshArchiveSet</c> consults it ahead of its live fuzzy fallback, so the
    ///     renderer previews the dump with the conversion's resolutions.
    /// </summary>
    private IReadOnlyDictionary<string, string>? _meshPathRenames;
    public IReadOnlyDictionary<string, string>? MeshPathRenames
    {
        get => _meshPathRenames;
        set
        {
            if (ReferenceEquals(_meshPathRenames, value)) return;
            _meshPathRenames = value is null ? null :
                new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                    new Dictionary<string, string>(value, StringComparer.OrdinalIgnoreCase));
            AssetInputsChanged();
        }
    }
}
