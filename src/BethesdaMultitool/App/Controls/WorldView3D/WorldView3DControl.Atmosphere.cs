using System.IO;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Water;

namespace BethesdaMultitool;

public sealed partial class WorldView3DControl
{
    // Diagnostic toggle for the sky-geometry pipeline — env FALLOUT_VIEWER_SKY_DIAG=1. Logs once per
    // climate/weather change (RebuildSkyGeometry), so it's quiet during steady-state rendering. Used to
    // ground per-game cloud diagnoses (which NIF, how many sky-typed submeshes, which cloud layers resolve).
    private static readonly bool _skyDiag =
        Environment.GetEnvironmentVariable("FALLOUT_VIEWER_SKY_DIAG") == "1";

    private readonly Fallout76SkyLightResolver _fallout76SkyLight = new();

    // Conventional sky-element asset names, tried against the LOADED archives (first existing wins). This
    // is NOT a per-game path table: an asset is used only if the loaded game actually ships it, so the
    // wrong game's texture can never be applied. These cover the genuinely engine-side moon (no record /
    // NIF carries it) and act as a safety net for stars when a sky NIF can't be harvested.
    private static readonly string[] StarCandidates =
        { @"textures\sky\skystars.dds", @"textures\sky\stars.dds" };

    private string? _authoredAtmosphereNifPath;
    private bool _authoredAtmospherePolicyEnabled;
    private int _authoredAtmosphereRecoveredSkyLayerCount;

    // Oblivion's MoonShadow.dds bindless index (OB-SKYHDR C22-C24), with the resolver that issued it: the asset
    // reload path blanks the other sky indices when it recreates the resolver, so this one is used only while it
    // belongs to the live resolver.
    private TerrainTextureResolver12? _moonShadowTexResolver;
    private uint _moonShadowTexIndex = SkyBillboardRenderer12.NoTexture;

    private SkyTexturePaths? _resolvedSkyTexturePaths;
    private StarfieldCelestialRoute? _starfieldCelestialRoute;
    private StarfieldEnvironmentApproximationChannels _starfieldEnvironmentAppliedChannels;
    private StarfieldEnvironmentApproximationChannels _starfieldEnvironmentRejectedChannels;
    private StarfieldEnvironmentRoute? _starfieldEnvironmentRoute;
    private string? _tonemapBaseImageSpaceEditorId;
    private uint? _tonemapBaseImageSpaceFormId;
    private ResolvedImageSpaceSelection _tonemapBaseImageSpaceSelection;
    private string _tonemapBaseImageSpaceSource = "unavailable";
    private string? _tonemapBaseImageSpaceUnavailableReason;
    private WeatherImageSpaceEvaluation? _weatherImageSpaceEvaluation;
    private string _weatherImageSpaceTelemetry = "inactive";
    private string? _weatherImageSpaceTelemetryLogKey;

    /// <summary>Last classic WTHR→IMAD selection and sampled tonemap values, for captures/profiling.</summary>
    internal string WeatherImageSpaceTelemetry => _weatherImageSpaceTelemetry;

    // The per-game moon configuration: how many moons this engine draws, from which assets, at what
    // apparent size. Each Bethesda engine differs (Morrowind/Oblivion/Skyrim draw two moons, FO3/FNV/4/76
    // one, Starfield/Unknown none), so the moon is resolved from the loaded game rather than a shared
    // constant — and each game probes only ITS own moon assets, so the wrong game's texture can never be
    // drawn as a billboard moon. Cheap (returns a cached per-game singleton); read per use.
    private SkyMoonProfile MoonProfile =>
        SkyMoonProfile.ForGame(_data?.Game ?? BethesdaMultitool.Core.Games.BethesdaGame.Unknown);

    /// <summary>The worldspace selected by the exterior picker, independent of interior mode.</summary>
    private WorldspaceRecord? CurrentSelectedExteriorWorldspace()
    {
        if (_data is null) return null;
        var index = WorldspaceComboBox.SelectedIndex;
        return index >= 0 && index < _data.Worldspaces.Count ? _data.Worldspaces[index] : null;
    }

    /// <summary>
    ///     Canonical sky context for the loaded cell/worldspace. Classic Behave Like Exterior and
    ///     Creation Show Sky both expose a sky, but only the classic flag replaces the cell's
    ///     interior lighting/image-space classification. For callers outside the render bodies; a body
    ///     resolves <see cref="ResolveFrameWorldContext" /> once and passes it on.
    /// </summary>
    private ResolvedSkySceneContext CurrentSkySceneContext() => ResolveFrameWorldContext().Sky;

    /// <summary>
    ///     The world a render body draws, read ONCE per body on the UI thread (R1 cut C1): the worldspace
    ///     picker's selection and the sky context it resolves to with the selected interior. The live
    ///     frame, capture, top-down and export bodies resolve it where they first need the world and pass
    ///     it to every frame-path helper below (tonemap, weather, atmosphere, sky, water appearance), so
    ///     none of them reads <c>WorldspaceComboBox</c> while a body records.
    /// </summary>
    private FrameWorldContext ResolveFrameWorldContext()
    {
        var parent = _selectedInterior?.WorldspaceFormId is { } parentId
            ? FindWorldspace(parentId)
            : null;
        var selectionIndex = WorldspaceComboBox.SelectedIndex;
        var selectedExterior = _data is not null && selectionIndex >= 0 && selectionIndex < _data.Worldspaces.Count
            ? _data.Worldspaces[selectionIndex]
            : null;
        return new FrameWorldContext(
            selectionIndex,
            selectedExterior,
            SkySceneContextResolver.Resolve(_selectedInterior, selectedExterior, parent));
    }

    private StarfieldEnvironmentRoute? CurrentStarfieldEnvironmentRoute(
        ResolvedSkySceneContext skyContext)
    {
        return _data?.Game == BethesdaGame.Starfield &&
               skyContext.RendersExteriorSky &&
               skyContext.Worldspace is { } worldspace &&
               _starfieldEnvironmentRoute is { } route &&
               route.WorldspaceFormId == worldspace.FormId
            ? route
            : null;
    }

    private StarfieldCelestialRoute? CurrentStarfieldCelestialRoute(
        ResolvedSkySceneContext skyContext)
    {
        return _data?.Game == BethesdaGame.Starfield &&
               skyContext.RendersExteriorSky &&
               skyContext.Worldspace is { } worldspace &&
               _starfieldCelestialRoute is { } route &&
               route.PlanetCandidate.Worldspace.WorldspaceFormId == worldspace.FormId
            ? route
            : null;
    }

    /// <summary>
    ///     The climate driving the sky for an exterior worldspace or sky-bearing interior, via the
    ///     engine's precedence:
    ///     <list type="number">
    ///         <item>the selected CELL's classic <c>XCCM</c> climate override;</item>
    ///         <item>
    ///             the worldspace's own climate (WRLD <c>CNAM</c>) — present in FO3/FNV/Skyrim/FO4 and the
    ///             Oblivion worldspaces that set one;
    ///         </item>
    ///         <item>
    ///             a global default climate when the worldspace carries none — Oblivion's Tamriel has NO
    ///             <c>CNAM</c> (climate is a rare per-cell <c>XCCM</c> override there — only ~55 in the whole
    ///             277&#160;MB Oblivion.esm, so nothing to sample at cell 0,0), and the engine falls back to a
    ///             global default. Oblivion, Fallout 3 and New Vegas resolve CLMT 0000015F.
    ///         </item>
    ///     </list>
    ///     Returns null for an ordinary interior or unlinked exterior selection. The fallback only fires
    ///     for a sky-bearing CELL/WRLD context whose authored climate doesn't resolve.
    /// </summary>
    private ClimateRecord? ResolveClimate(ResolvedSkySceneContext skyContext)
    {
        if (_data is null || !skyContext.RendersExteriorSky) return null;
        if (_data.Game == BethesdaGame.Starfield)
        {
            // CE2 does not source the active planet climate from WRLD CNAM. Use only the unique,
            // fail-closed PNDT→ATMO route refreshed for this exact worldspace; falling through to
            // a heuristic fallback would silently select an unrelated CLMT by list order.
            return CurrentStarfieldEnvironmentRoute(skyContext)?.Climate;
        }

        var preferredClimate = skyContext.PreferredClimateFormId;
        if (_data.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim or BethesdaGame.Fallout4 &&
            skyContext.CellClimateFormId is not > 0)
        {
            var route = WorldspaceInheritanceResolver.Resolve(
                skyContext.Worldspace, _data.Worldspaces, WorldspaceComponent.Climate,
                useLocalWithoutParentId: _data.Game is BethesdaGame.Skyrim or BethesdaGame.Fallout4);
            if (route.Source is null) return null;
            preferredClimate = route.Source.ClimateFormId;
        }
        if (preferredClimate is uint climateFormId &&
            _data.ClimatesByFormId.TryGetValue(climateFormId, out var climate))
        {
            return climate;
        }

        if (skyContext.Worldspace is null && skyContext.CellClimateFormId is null)
        {
            return null;
        }

        return MapDaylightResolver.DefaultClimate(_data.Game, _data.ClimatesByFormId, _data.WeathersByFormId);
    }

    /// <summary>
    ///     The climate's default weather, resolved to a record. The climate's weather list (WLST)
    ///     gates conditional variants with a Global FormID — e.g. NVDefaultClimate lists NVWastelandClearNight
    ///     gated by the VNight global (night only, cloud = a starfield) AND NVWastelandClear with NO gate. The
    ///     UNGATED entry is the base/default weather, so prefer it; otherwise a night-gated variant could become
    ///     the daytime default. Falls back to the first entry when every entry is gated. Null when the
    ///     worldspace has no climate / weather list.
    /// </summary>
    private WeatherRecord? ResolveClimateDefaultWeather(ResolvedSkySceneContext skyContext)
    {
        var climate = ResolveClimate(skyContext);
        return _data is null ? null : MapDaylightResolver.ClimateDefaultWeather(
            climate, _data.WeathersByFormId, _data.Game, _data.WeatherGlobalValues);
    }

    /// <summary>
    ///     Return the WTHS inheritance result selected by the current unique PNDT→ATMO→CLMT route.
    ///     The route fails closed on weighted, global-gated, or otherwise ambiguous WSLT choices;
    ///     this typed CE2 data is never converted into a legacy WTHR record.
    /// </summary>
    private StarfieldWeatherSettingsResolution? ResolveClimateDefaultWeatherSettings(
        ResolvedSkySceneContext skyContext)
    {
        if (_data is not { Game: BethesdaGame.Starfield } ||
            CurrentStarfieldEnvironmentRoute(skyContext) is not { } route)
        {
            return null;
        }

        // Preserve a failed resolver envelope for capture diagnostics. Rendering reads EffectivePatch,
        // which remains null unless the complete inheritance chain resolved successfully.
        return route.WeatherSettings;
    }

    /// <summary>
    ///     Select the current Starfield planet environment and celestial records from the active WRLD.
    ///     Both resolvers preserve ambiguity/failure state and never choose by record order.
    /// </summary>
    private void RefreshStarfieldEnvironmentRoutes(ResolvedSkySceneContext skyContext)
    {
        _starfieldEnvironmentRoute = null;
        _starfieldCelestialRoute = null;
        if (_data is not { Game: BethesdaGame.Starfield } data ||
            !skyContext.RendersExteriorSky ||
            skyContext.Worldspace is not { } worldspace)
        {
            return;
        }

        var environment = StarfieldEnvironmentRouteResolver.Resolve(
            worldspace.FormId,
            data.PlanetWorldspaceIndex,
            data.AtmospheresByFormId,
            data.ClimatesByFormId,
            data.WeatherSettingsByFormId);
        _starfieldEnvironmentRoute = environment;

        // Environment resolution may stop after ATMO/CLMT/WTHS while the same unique PNDT candidate
        // can still author a valid STDT/SUNP route. Keep those failure domains independent.
        var planet = environment.PlanetCandidate;
        if (planet is null &&
            !data.PlanetWorldspaceIndex.TryResolveUnique(worldspace.FormId, out planet))
        {
            return;
        }

        _starfieldCelestialRoute = StarfieldCelestialRouteResolver.Resolve(
            planet!,
            data.StarDataIndex,
            data.SunPresetsByFormId);
    }

    /// <summary>
    ///     Return the primary STDT/SUNP preset only when the resolved ATMO does not author a nonzero
    ///     sun override. The override field is retained and reported, but its precedence/combination
    ///     with binary-star data is not yet recovered, so substituting either preset would invent it.
    /// </summary>
    private static StarfieldSunPresetPatch? StarfieldSunPresetForRenderingApproximation(
        StarfieldEnvironmentRoute? environment,
        StarfieldCelestialRoute? celestial)
    {
        if (environment?.PlanetCandidate is not { } environmentPlanet ||
            celestial is null ||
            environmentPlanet.Planet.FormId != celestial.PlanetCandidate.Planet.FormId)
        {
            return null;
        }

        // An explicit null ATMO reference proves there can be no atmosphere-level sun override and
        // still permits an airless planet's STDT sun. Every decoded ATMO path must resolve before its
        // override state is trusted; malformed/missing inheritance therefore blocks the approximation.
        if (environment.Status != StarfieldEnvironmentRouteStatus.MissingAtmosphereReference &&
            environment.Atmosphere?.IsResolved != true)
        {
            return null;
        }

        if (environment.Atmosphere?.EffectivePatch?.SunPresetOverrideFormId is
                { } overrideFormId && overrideFormId != 0)
        {
            return null;
        }

        return celestial.PrimaryStar?.EffectiveSunPreset;
    }

    /// <summary>
    ///     The scene atmosphere for the current view. Interiors resolve from their AUTHORED cell
    ///     lighting (XCLL, with LGTM lighting-template fallback) — time-of-day independent, so the
    ///     time slider no longer drives interiors to black at night. Exteriors use the weather/climate
    ///     sun model as before.
    /// </summary>
    private ResolvedWeatherTransition ResolveSelectedWeatherTransition(FrameWorldContext world)
    {
        ResolvedRegionWeatherSelection? regionSelection = null;
        // FO3 parity 2026-08-10: widened from FNV-only. Region weather is record semantics
        // (REGN RPLI/RPLD containment + a deterministic single 100% ungated RDWT entry), the
        // resolver is game-neutral and fails closed on every ambiguous case, and Fallout3.esm
        // authors REGN weather data the same way.
        if (_weatherSelectionIsClimateDefault &&
            _selectedInterior is null &&
            _data is
            {
                RuntimeWeatherTransition: null
            } data &&
            (data.Game is BethesdaGame.FalloutNewVegas or BethesdaGame.Fallout3 || WeatherPreviewSelection.Applies(data.Game)))
        {
            // XCLR is a cell-level candidate list, not proof that the camera is inside a REGN.
            // Resolve at the same camera/projection-focus point used by CELL XCIM selection and
            // require retained RPLI/RPLD containment before a deterministic RDWT may win.
            var point = ProjectionActive ? _projectionFocus : _camera.Position;
            var cellContext = CurrentImageSpaceCellContext();
            regionSelection = RegionWeatherSelectionResolver.Resolve(
                cellContext.Cell,
                point.X,
                point.Y,
                world.Sky.Worldspace?.FormId,
                data.RegionsByFormId,
                data.WeathersByFormId, data.Game, data.WeatherGlobalValues);
        }

        if (_weatherSelectionIsClimateDefault &&
            _data is { Game: BethesdaGame.Morrowind, RuntimeWeatherTransition: null } tes3)
        {
            var cell = CurrentImageSpaceCellContext().Cell;
            var selected = MorrowindRegionWeather.Resolve(cell, tes3.Tes3WeatherByRegion, tes3.WeathersByFormId);
            return WeatherTransitionSelectionResolver.Atomic(selected ?? _climateDefaultWeather,
                selected is null ? "tes3-climate-fallback" : "tes3-region-weat-highest-weight", false);
        }

        var transition = WeatherTransitionSelectionResolver.Resolve(
            _selectedWeather,
            _weatherSelectionIsClimateDefault,
            regionSelection?.Status == RegionWeatherSelectionStatus.IncompleteWeightedList ? null : _climateDefaultWeather,
            _data?.RuntimeWeatherTransition,
            _data?.WeathersByFormId,
            deterministicRegionWeather: regionSelection?.Weather);
        return regionSelection is { } selection
            ? transition with { Telemetry = $"{transition.Telemetry} {selection.Telemetry}" }
            : transition;
    }

    private AtmosphereState.Resolved ResolveSceneAtmosphere(
        FrameWorldContext world, float gameHour, bool lightingEnabled, WeatherRecord? weatherOverride = null)
    {
        _starfieldEnvironmentAppliedChannels = StarfieldEnvironmentApproximationChannels.None;
        _starfieldEnvironmentRejectedChannels = StarfieldEnvironmentApproximationChannels.None;
        // Classic CELL DATA bit 7 means "behave like exterior" and replaces interior atmosphere.
        // Creation bit 7 only means "show sky", so those cells still resolve their authored XCLL/LGTM.
        var skyContext = world.Sky;
        if (_selectedInterior is { } cell && _data is not null && !skyContext.BehavesLikeExterior)
        {
            var template = cell.LightingTemplateFormId is { } lgtmId
                           && _data.LightingTemplatesByFormId.TryGetValue(lgtmId, out var lgtm)
                ? lgtm.LightingData
                : null;
            return AtmosphereState.ResolveInterior(
                cell.LightingData, template, cell.LightingTemplateInheritanceFlags ?? 0u, lightingEnabled);
        }

        // The 2D map's overlay names its own weather (the map's Weather choice or its climate default): one weather,
        // no transition, as a pick from this view's list resolves. Null: this view's selection and region weather.
        var weather = weatherOverride is not null
            ? WeatherTransitionSelectionResolver.Atomic(weatherOverride, "map-weather", false)
            : ResolveSelectedWeatherTransition(world);
        var resolved = AtmosphereState.ResolveWeatherTransition(
            gameHour, weather.CurrentWeather, weather.OutgoingWeather, weather.CurrentWeatherWeight,
            _currentClimateTiming, lightingEnabled, _data?.Game ?? default,
            GmstFloat("fSunXExtreme"), GmstFloat("fSunYExtreme"), GmstFloat("fSunAlphaTransTime"),
            sunZExtreme: GmstFloat("fSunZExtreme"));
        if (_data is { Game: BethesdaGame.Fallout76 } fallout76Data
            && (Fallout76ExteriorAmbient.AppliesTo(fallout76Data.Game, weather.CurrentWeather)
                || Fallout76ExteriorAmbient.AppliesTo(fallout76Data.Game, weather.OutgoingWeather)))
        {
            // The weather's own image-space bands, whatever the image-space list shows: the list previews the grade,
            // the sky light is scene lighting (docs/formats/reference/fallout4-fallout76.md, Fallout 76 exterior ambient).
            var scales = _fallout76SkyLight.Resolve(gameHour, _currentClimateTiming, weather.CurrentWeather,
                weather.OutgoingWeather, weather.CurrentWeatherWeight, fallout76Data.ImageSpacesByFormId,
                out var skyLightLog);
            if (skyLightLog is not null)
            {
                Log.Info(skyLightLog);
            }

            resolved = Fallout76ExteriorAmbient.Apply(
                resolved, fallout76Data.Game, weather.CurrentWeather, weather.OutgoingWeather, scales);
        }

        if (_data?.Game != BethesdaGame.Starfield)
        {
            return resolved;
        }

        var environment = CurrentStarfieldEnvironmentRoute(skyContext);
        var celestial = CurrentStarfieldCelestialRoute(skyContext);
        var approximation = StarfieldEnvironmentRenderingApproximation.Apply(
            resolved,
            environment?.WeatherSettings?.EffectivePatch,
            StarfieldSunPresetForRenderingApproximation(environment, celestial));
        _starfieldEnvironmentAppliedChannels = approximation.AppliedChannels;
        _starfieldEnvironmentRejectedChannels = approximation.RejectedChannels;
        return approximation.Atmosphere;
    }

    /// <summary>
    ///     Refreshes the climate timing + default weather for whatever worldspace is now showing,
    ///     then re-applies the dropdown selection (so "(Climate default)" picks up the new default).
    /// </summary>
    private void RefreshAtmosphereForCurrentWorldspace()
    {
        var skyContext = CurrentSkySceneContext();
        RefreshStarfieldEnvironmentRoutes(skyContext);
        // Oblivion widens its NAM0 windows by the load order's fDaytimeColorExtension (Oblivion.esm 1.0, exe
        // default 0.5; OB-SKYHDR C20), and Fallout 4 its colors and IMGS bands (Fallout4.esm 2.0, exe default 0.5;
        // FO4-NIGHT K1, owner call 7.1 (a)); profiles that do not read it ignore the value.
        _currentClimateTiming = AtmosphereState.ClimateTiming.FromClimateData(ResolveClimate(skyContext)?.Timing) with
        {
            DaytimeColorExtensionHours = GmstFloat("fDaytimeColorExtension")
        };
        _climateDefaultWeather = ResolveClimateDefaultWeather(skyContext);
        _skyTexKey = null; // force the sky textures to re-resolve for the new climate/weather next frame
        ApplyWeatherSelection();
    }

    /// <summary>
    ///     Active CELL for image-space selection. Perspective mode follows the camera position;
    ///     orthographic inspection modes follow their visible projection focus because the perspective
    ///     camera is intentionally parked/stale there.
    /// </summary>
    private ImageSpaceCellContext CurrentImageSpaceCellContext()
    {
        if (_selectedInterior is { } selectedInterior)
        {
            return ImageSpaceCellContext.ForSelectedInterior(selectedInterior);
        }

        var focus = ProjectionActive ? _projectionFocus : _camera.Position;
        return ImageSpaceSelectionResolver.ResolveExteriorCell(
            _cellGridLookup,
            focus.X,
            focus.Y,
            _cellSize,
            ProjectionActive
                ? ImageSpaceCellContextSource.ProjectionFocusGrid
                : ImageSpaceCellContextSource.CameraGrid);
    }

    /// <summary>
    ///     Tonemap operator + parameters for the current view. FO3/FNV (and Oblivion as a labeled
    ///     stand-in) reproduce the engine's imagespace HDR stage: the active IMGS resolves like the
    ///     engine's <c>GetUsableImageSpace</c> — active camera/interior CELL XCIM → worldspace INAM → the shipped
    ///     DefaultImageSpaceInterior/Exterior values (0x160/0x161). Other games get their family
    ///     default operator (see <see cref="Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings" />).
    /// </summary>
    private Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings ResolveTonemapSettings(FrameWorldContext world)
    {
        _weatherImageSpaceTelemetry = "inactive";
        _weatherImageSpaceEvaluation = null;
        _tonemapBaseImageSpaceFormId = null;
        _tonemapBaseImageSpaceEditorId = null;
        _tonemapBaseImageSpaceSource = "unavailable";
        _tonemapBaseImageSpaceUnavailableReason = null;
        _tonemapBaseImageSpaceSelection = default;
        var skyContext = world.Sky;
        var behavesLikeExterior = skyContext.BehavesLikeExterior;
        var interior = skyContext.IsInterior && !behavesLikeExterior;
        var game = _data?.Game ?? default;
        var weatherTransition = ResolveSelectedWeatherTransition(world);
        _weatherImageSpaceTelemetry = weatherTransition.Telemetry;
        var activeWeather = weatherTransition.CurrentWeather;
        // TES4 splits interior and exterior (OB-SKYHDR H7: interiors take [BlurShaderHDRInterior], never a
        // weather's HNAM) and lerps every effective HNAM field across a weather transition (H6).
        var settings = game == Core.Games.BethesdaGame.Oblivion
            ? Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings.ApplyOverrides(
                Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings.ForOblivion(
                    activeWeather?.Hdr,
                    weatherTransition.OutgoingWeather?.Hdr,
                    weatherTransition.CurrentWeatherWeight,
                    interior,
                    transitionActive: weatherTransition.OutgoingWeather is not null))
            : Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings.ForGame(game, interior,
                skyrimSeStockDisplay: _data?.UsesSkyrimSeStockDisplay == true);
        var engineImagespaceFamily = GameProfiles.For(game).UsesEngineImagespaceDefaults;
        // Semantic Creation-family IMGS resolution is independent of the selected display operator;
        // Skyrim's recovered retail route and FO4's staged modern route share this record selection.
        var modernImagespaceFamily = settings.ModernFamily is not null;
        var imageSpaceWorld = skyContext.Worldspace;
        var cellContext = CurrentImageSpaceCellContext();
        var imageSpaceSelection = ImageSpaceSelectionResolver.Resolve(
            cellContext,
            imageSpaceWorld,
            _data?.Worldspaces,
            interior,
            useClassicDefault: engineImagespaceFamily);
        _tonemapBaseImageSpaceSelection = imageSpaceSelection;
        var formId = imageSpaceSelection.ImageSpaceFormId;
        // Explicit dropdown pick replaces the resolved cell/worldspace IMGS with the chosen record;
        // the resolver still runs so the Inspection panel can show what Automatic WOULD have used.
        var explicitImagespace = _imagespaceMode == ImagespaceSelectionMode.Explicit;
        if (explicitImagespace)
        {
            formId = _imagespaceExplicitFormId;
        }

        _tonemapBaseImageSpaceFormId = formId;
        _tonemapBaseImageSpaceSource = explicitImagespace
            ? "explicit UI selection"
            : imageSpaceSelection.SourceTelemetry;
        if (_data is null)
        {
            _tonemapBaseImageSpaceUnavailableReason = "world data is unavailable";
        }
        else if (formId is { } sourceFormId)
        {
            if (_data.ImageSpacesByFormId.TryGetValue(sourceFormId, out var sourceImageSpace))
            {
                _tonemapBaseImageSpaceEditorId = sourceImageSpace.EditorId;
            }
            else
            {
                _tonemapBaseImageSpaceUnavailableReason = imageSpaceSelection.Source is
                    ImageSpaceSelectionSource.DefaultInterior or ImageSpaceSelectionSource.DefaultExterior
                    ? "default IMGS record is not retained; the built-in shipped fallback is active"
                    : "selected IMGS FormID is not present in the retained image-space index";
            }
        }
        else
        {
            _tonemapBaseImageSpaceUnavailableReason =
                "no CELL XCIM or inherited WRLD INAM resolved; game-family defaults are active";
        }

        // Retail FNV keeps one continuous adapted-light history across ordinary scene and authored
        // imagespace transitions. Only a real clear epoch enters the semantic key; the GPU pass owns
        // render-target/device/adaptive-mode lifecycle invalidation.
        var historyKey = TonemapHistoryKeyBuilder.Build(game, _tonemapHistoryClearGeneration);

        // The live GUI gate is independent of the static infrastructure kill-switch. FO3/FNV switch
        // from ImageSpaceEffectHDR to their standalone cinematic effect when GUI HDR is off, so they
        // must continue through IMGS + IMAD resolution. FALLOUT_VIEWER_HDR=0 remains the true
        // float-target/tonemap kill-switch and every other game's GUI-off state remains LegacyClamp.
        var tonemapAvailable = Environment.GetEnvironmentVariable("FALLOUT_VIEWER_HDR") != "0";
        var operatorOverride = Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings
            .ParseTonemapModeOverride(Environment.GetEnvironmentVariable("FALLOUT_VIEWER_TONEMAP"));
        var hdrEnabled = HdrGuiActive && tonemapAvailable;
        // Not-HDR covers BOTH the None and Bloom radio states: FO3/FNV keep their standalone
        // cinematic grade (and, for Bloom, the bright-pass params) resolved through IMGS + IMAD.
        var cinematicOnly = Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings
            .UsesCinematicOnly(game, HdrGuiActive, tonemapAvailable) && operatorOverride is null;
        var diagnosticOperatorActive = tonemapAvailable && operatorOverride is not null;
        if (!hdrEnabled && !cinematicOnly && !diagnosticOperatorActive)
        {
            settings = Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings.ApplyOverrides(settings);
            return Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings.FinalizeViewerPostProcessing(
                settings, game, _tonemapGuiMode, tonemapAvailable, operatorOverride, _bloomEnabled, historyKey);
        }

        // Tonemap operator overrides are display-pass A/Bs; they must not suppress the raw FO3/FNV
        // imagespace values consumed by the scene pass (notably EmissiveMult).
        if ((!engineImagespaceFamily && !modernImagespaceFamily) || _data is null)
        {
            settings = Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings.ApplyOverrides(settings);
            return Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings.FinalizeViewerPostProcessing(
                settings, game, _tonemapGuiMode, tonemapAvailable, operatorOverride, _bloomEnabled, historyKey);
        }

        // Imagespace "(None)" = skip the authored IMGS overlay (cinematic grade + HDR params)
        // and render with a neutral scene grade. Eye-adapt exposure stays only while HDR is active;
        // cinematic-only and LegacyClamp deliberately have no adaptation.
        if (_imagespaceMode == ImagespaceSelectionMode.None)
        {
            settings = Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings
                .WithoutImagespaceModifiers(settings);
        }

        if (_imagespaceMode != ImagespaceSelectionMode.None
            && formId is { } id && _data.ImageSpacesByFormId.TryGetValue(id, out var imgs))
        {
            settings = Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings
                .ApplyImageSpace(settings, imgs, hdrEnabled);
        }

        // Creation-era WTHR IMSP entries reference IMGS records directly. FO4's recovered
        // Sky::UpdateHDRValues WeightedAdd path selects two semantic time bands and, during a
        // weather transition, two weathers (up to four base-data/LUT contributions). Fallout 4 runs it by
        // default (its EngineFallout4 settings carry the family; FO4-NIGHT): the band windows follow its color
        // windows and a missing band takes DefaultImageSpace 0x167.
        // Weather IMAD bands only ride the Automatic resolution — an explicit dropdown pick is an
        // atomic "show me this IMGS" preview and (None) is neutral by definition.
        if (_imagespaceMode == ImagespaceSelectionMode.Automatic && modernImagespaceFamily && !interior
            && (activeWeather?.ImageSpaceModifiers is not null
                || weatherTransition.OutgoingWeather?.ImageSpaceModifiers is not null))
        {
            var weatherEvaluation = Core.Formats.Nif.Rendering.Gpu.D3D12.WeatherImageSpaceEvaluator
                .EvaluateModern(settings, _gameHour, _currentClimateTiming, activeWeather,
                    weatherTransition.OutgoingWeather, weatherTransition.CurrentWeatherWeight,
                    _data.ImageSpacesByFormId, game);
            settings = weatherEvaluation.Settings;
            _weatherImageSpaceEvaluation = weatherEvaluation;
            _weatherImageSpaceTelemetry = $"{weatherTransition.Telemetry} {weatherEvaluation.Telemetry}";
            if (_skyDiag && !string.Equals(_weatherImageSpaceTelemetryLogKey, _weatherImageSpaceTelemetry,
                    StringComparison.Ordinal))
            {
                _weatherImageSpaceTelemetryLogKey = _weatherImageSpaceTelemetry;
                Log.Info($"[WeatherIMAD] {_weatherImageSpaceTelemetry}");
            }
        }

        // FNV/FO3 apply the active WTHR's two selected time-band IMADs after the base IMGS. Runtime
        // climate-default views retain Sky's outgoing/current pair; explicit previews stay atomic.
        // The IMAD elapsed clock is not in the recovered Sky layout, so animatable timelines are
        // explicitly gated as unknown instead of silently sampling a fabricated t=0.
        if (_imagespaceMode == ImagespaceSelectionMode.Automatic && !interior
                                                                 && GameProfiles.For(game).UsesClassicHdrImagespace
                                                                 && (activeWeather?.ImageSpaceModifiers is not null
                                                                     || weatherTransition.OutgoingWeather
                                                                         ?.ImageSpaceModifiers is not null))
        {
            var weatherEvaluation = Core.Formats.Nif.Rendering.Gpu.D3D12.WeatherImageSpaceEvaluator.Evaluate(
                game, settings, _gameHour, _currentClimateTiming, activeWeather,
                weatherTransition.OutgoingWeather, weatherTransition.CurrentWeatherWeight,
                _data.ImageSpaceModifiersByFormId,
                modifierElapsedSeconds: weatherTransition.UsesRuntimeTransition
                    ? weatherTransition.ModifierElapsedSeconds
                    : 0f);
            settings = weatherEvaluation.Settings;
            _weatherImageSpaceEvaluation = weatherEvaluation;
            _weatherImageSpaceTelemetry = $"{weatherTransition.Telemetry} {weatherEvaluation.Telemetry}";
            if (_skyDiag && !string.Equals(_weatherImageSpaceTelemetryLogKey, _weatherImageSpaceTelemetry,
                    StringComparison.Ordinal))
            {
                _weatherImageSpaceTelemetryLogKey = _weatherImageSpaceTelemetry;
                Log.Info($"[WeatherIMAD] {_weatherImageSpaceTelemetry}");
            }
        }

        settings = Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings.ApplyOverrides(settings);
        // Final live policy gates HDR-only state after IMAD and preserves explicit display A/Bs.
        return Core.Formats.Nif.Rendering.Gpu.D3D12.GpuTonemapSettings.FinalizeViewerPostProcessing(
            settings, game, _tonemapGuiMode, tonemapAvailable, operatorOverride, _bloomEnabled, historyKey);
    }

    private WorldspaceRecord? FindWorldspace(uint formId) =>
        _data?.Worldspaces.FirstOrDefault(w => w.FormId == formId);

    // The clouds a parallel body's water mirrors: the weather that body is lit by at its hour, each sheet's texture
    // resolved as the live sky resolves its own (inside the frame: a first use uploads through its command list).
    private void BindMirroredClouds(FrameWorldContext world, WeatherRecord? weatherOverride, float gameHour)
    {
        if (_water is null) return;
        var weather = weatherOverride ?? ResolveSelectedWeatherTransition(world).CurrentWeather;
        var sheets = new List<(uint BindlessIndex, WaterCloudSheet Sheet)>();
        foreach (var sheet in WaterCloudSheet.Of(_data?.Game ?? BethesdaGame.Unknown, weather, gameHour, _currentClimateTiming))
        {
            if (_textureResolver12?.ResolveDiffuseBindlessIndex(sheet.Texture) is { } index)
            {
                sheets.Add((index, sheet));
            }
        }

        _water.SetMirroredClouds(sheets.ToArray());
    }

    // Resolves the sky-element bindless texture indices for the current climate + active weather,
    // re-running only when either changes. Runs inside the render frame (a command list is open for the
    // texture cache's first upload). Everything is DERIVED from the loaded data — sun/glare from the CLMT
    // (FNAM/GNAM), stars from the climate's MODL sky NIF, clouds from the active weather's cloud layers —
    // with the genuinely engine-side moon resolved by probing whichever moon asset the game actually ships.
    private void EnsureSkyTexturesResolved(FrameWorldContext world)
    {
        if (_textureResolver12 is null) return; // retry once a worldspace (and its resolver) has loaded
        var resolver = _textureResolver12;
        var skyContext = world.Sky;
        var climate = ResolveClimate(skyContext);
        var transition = ResolveSelectedWeatherTransition(world);
        var weather = transition.CurrentWeather;
        var outgoingWeather = transition.OutgoingWeather;
        var key = (
            climate?.FormId ?? 0u,
            weather?.FormId ?? 0u,
            outgoingWeather?.FormId ?? 0u);
        if (_skyTexKey == key)
        {
            // A runtime weather percentage changes continuously. It updates the retained cloud state,
            // not the sky topology: reloading and recooking Clouds.nif for every new float bit-pattern
            // turns one weather transition into per-frame archive I/O and geometry allocation.
            _skyGeometry?.UpdateCloudWeatherTransition(
                weather, outgoingWeather, transition.CurrentWeatherWeight,
                _data?.Game ?? BethesdaGame.Unknown);
            return;
        }

        _skyTexKey = key;

        const uint none = BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.SkyBillboardRenderer12.NoTexture;
        var paths = ResolveSkyTexturePaths(climate, weather, skyContext);
        _resolvedSkyTexturePaths = paths;

        uint Resolve(string? path) =>
            path is null ? none : resolver.ResolveDiffuseBindlessIndex(path) ?? none;

        _sunDiscTexIndex = Resolve(paths.Sun);
        _sunGlareTexIndex = Resolve(paths.SunGlare);
        _moonTexIndex = Resolve(paths.Moon);
        _moonSecundaTexIndex = Resolve(paths.Secunda);

        var moonForPhases = MoonProfile;
        for (var i = 0; i < MoonSky.PhaseCount; i++)
        {
            _moonPhaseTexIndices[i] = moonForPhases.ResolvePhaseTextureIndex(false, i, _moonTexIndex,
                none, resolver.TryGetStoredWidth, resolver.ResolveDiffuseBindlessIndex);
            _moonSecundaPhaseTexIndices[i] = moonForPhases.ResolvePhaseTextureIndex(true, i, _moonSecundaTexIndex,
                none, resolver.TryGetStoredWidth, resolver.ResolveDiffuseBindlessIndex);
        }

        // Oblivion's shadow disc behind each moon (OB-SKYHDR C22-C24); NoTexture for every other game.
        _moonShadowTexIndex = Resolve(moonForPhases.MoonShadowTexturePath);
        _moonShadowTexResolver = resolver;

        // Rebuild the real sky-dome geometry (atmosphere/stars/clouds NIFs) for this climate + weather.
        // The dome layers carry their own per-layer textures, so the single cloud/star indices the old
        // procedural dome used are gone — stars come from the sky NIF, clouds from the active weather.
        RebuildSkyGeometry(climate, weather, outgoingWeather, transition.CurrentWeatherWeight, world);
    }

    // Loads the climate's real sky-dome NIFs (the engine's own sky set — atmosphere, stars, clouds, in
    // render order) and hands their geometry + per-layer textures to the sky-geometry renderer. The cloud
    // layers' textures come from the ACTIVE WEATHER (version-driven), so the sky is drawn from the loaded
    // data, not a procedural approximation. Cleared for interiors / no-climate worldspaces.
    private void RebuildSkyGeometry(
        ClimateRecord? climate,
        WeatherRecord? weather,
        WeatherRecord? outgoingWeather,
        float currentWeatherWeight,
        FrameWorldContext world)
    {
        _authoredAtmospherePolicyEnabled = AuthoredSkyArchitecture.ShouldLoadAtmosphereNif(
            _data?.Game ?? BethesdaGame.Unknown,
            AuthoredSkyArchitecture.ExplicitOverride);
        _authoredAtmosphereNifPath = null;
        _authoredAtmosphereRecoveredSkyLayerCount = 0;

        if (_skyDiag)
        {
            var dws = world.Sky.Worldspace;
            Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[SkyGeo] enter: game={0} skyGeom={1} resolver={2} meshArch={3} climate={4} modl='{5}' wslt={6} | wsEdid={7} wsClimateFid={8} climCount={9} wsComboIdx={10} interior={11}",
                _data?.Game, _skyGeometry is not null, _textureResolver12 is not null, _meshArchives is not null,
                climate?.EditorId ?? "(null)", climate?.ModelPath ?? "(null)",
                climate?.WeatherSettingsTypes.Count ?? 0,
                dws?.EditorId ?? "(null)",
                dws?.ClimateFormId is uint cf ? $"0x{cf:X8}" : "(none)",
                _data?.ClimatesByFormId.Count ?? -1,
                world.WorldspaceSelectionIndex,
                _selectedInterior is not null));
        }

        if (_skyGeometry is null) return;
        _skyGeometry.Clear();
        if (_textureResolver12 is null || _meshArchives is null)
        {
            return;
        }

        var layers = new List<SkyGeometryLayer>();
        var hasOutgoing = outgoingWeather is not null;
        var currentCloudWeight = hasOutgoing ? Math.Clamp(currentWeatherWeight, 0f, 1f) : 1f;
        var outgoingCloudWeight = hasOutgoing ? 1f - currentCloudWeight : 0f;
        void LoadAtmosphere(string path)
        {
            _authoredAtmosphereNifPath = path;
            var beforeAtmosphere = layers.Count;
            AddSkyNifLayers(layers, path, weather, currentCloudWeight,
                selectOblivionDome: _data?.Game == BethesdaGame.Oblivion);
            _authoredAtmosphereRecoveredSkyLayerCount = layers.Skip(beforeAtmosphere)
                .Count(static layer => layer.Type == SkyObjectType.Sky);
        }

        var fixedAtmosphere = AuthoredSkyArchitecture.UsesFixedAtmosphereNif(_data?.Game);
        if (fixedAtmosphere && world.Sky.RendersExteriorSky)
        {
            // Atmosphere::Initialize passes this fixed path independently of the climate's star model.
            LoadAtmosphere(@"Sky\Atmosphere.nif");
        }

        if (_data?.Game == BethesdaMultitool.Core.Games.BethesdaGame.Morrowind)
        {
            // The executable attaches sky_atmosphere.nif before its star and cloud shapes.
            if (_authoredAtmospherePolicyEnabled)
            {
                _authoredAtmosphereNifPath = "sky_atmosphere.nif";
                AddSkyNifLayers(layers, _authoredAtmosphereNifPath, weather, currentCloudWeight);
                _authoredAtmosphereRecoveredSkyLayerCount = layers.Count;
            }

            // The night domes are ALTERNATES, not layers: both carry the same seven constellation/
            // nebula shapes (Mage/Warrior/Thief + star field + 3 nebulae) with slightly different
            // geometry — 02 is Bloodmoon's replacement night sky (it ships in Bloodmoon.bsa with the
            // _02 nebula textures). Drawing both stacks two near-identical star fields a few degrees
            // apart and every star doubles, so load 02 and fall back to 01 only when it's absent.
            var beforeNight = layers.Count;
            AddSkyNifLayers(layers, "sky_night_02.nif", weather, currentCloudWeight);
            if (layers.Count == beforeNight)
            {
                AddSkyNifLayers(layers, "sky_night_01.nif", weather, currentCloudWeight);
            }

            // 0x43BF8C attaches the old cap first, followed by the incoming cap at 0x43BFA0.
            if (outgoingWeather is not null)
            {
                AddSkyNifLayers(layers, "sky_clouds_01.nif", outgoingWeather,
                    outgoingCloudWeight, cloudsOnly: true, isOutgoingCloudPass: true);
            }
            AddSkyNifLayers(layers, "sky_clouds_01.nif", weather, currentCloudWeight);

            foreach (var layer in layers)
            {
                if (layer.Type == SkyObjectType.Clouds && layer.CloudSourceIndex == 0)
                {
                    layer.VertexColors = MorrowindCloudCap.Colors(layer.Positions.Length / 3, layer.VertexColors);
                }
            }
        }
        else if (climate?.ModelPath is string modl && !string.IsNullOrWhiteSpace(modl))
        {
            // The climate MODL is the stars dome (e.g. "Sky\Stars.nif"); the exact stars/cloud layers
            // remain active on both paths. Atmosphere.nif is an explicit candidate until its
            // game-specific capture matrix proves the blend-weight interpretation. Loading remains
            // fail-soft, so the procedural dome is the compatibility path when disabled, absent, or
            // undecodable.
            var skyDir = Path.GetDirectoryName(modl.Replace('/', '\\')) ?? string.Empty;
            if (_authoredAtmospherePolicyEnabled && !fixedAtmosphere)
            {
                LoadAtmosphere(Path.Combine(skyDir, "Atmosphere.nif"));
            }

            AddSkyNifLayers(layers, modl, weather, currentCloudWeight);
            var cloudsPath = Path.Combine(skyDir, "Clouds.nif");
            AddSkyNifLayers(layers, cloudsPath, weather, currentCloudWeight);
            if (outgoingWeather is not null)
            {
                // Retain both texture candidates for the lifetime of the weather pair, even at a zero-
                // weight endpoint. The cache key deliberately excludes the continuously changing weight;
                // draw-time suppression handles zero while preserving topology for a later lower weight.
                AddSkyNifLayers(layers, cloudsPath, outgoingWeather,
                    outgoingCloudWeight, cloudsOnly: true, isOutgoingCloudPass: true);
            }
        }
        else if (!fixedAtmosphere)
        {
            return;
        }

        if (outgoingWeather is not null)
        {
            ApplyCloudWeatherTransition(
                layers, weather, outgoingWeather, currentCloudWeight,
                _data?.Game ?? BethesdaGame.Unknown);
        }

        if (_skyDiag)
        {
            var cloudTex = weather?.CloudLayerTextures is { Count: > 0 } ct ? string.Join(", ", ct) : "(none)";
            Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[SkyGeo] game={0} climate={1} modl='{2}' weather={3} outgoing={4}@{5:0.###} cloudTex=[{6}] => layers: {7} stars, {8} clouds (of {9} total)",
                _data?.Game, climate?.EditorId, climate?.ModelPath ?? "(game-keyed)",
                weather?.EditorId ?? "(default)", outgoingWeather?.EditorId ?? "(none)",
                outgoingCloudWeight, cloudTex,
                layers.Count(l => l.Type == SkyObjectType.Stars),
                layers.Count(l => l.Type == SkyObjectType.Clouds), layers.Count));
        }

        if (layers.Count > 0)
        {
            _skyGeometry.SetLayers(layers);
        }
    }

    // Classifies a sky-dome shape by NAME, for pre-SkyShaderProperty NIFs (Oblivion's clouds.nif "CloudDome"
    // + stars.nif "Stars" shapes, NIF 20.0.0.4) that carry no Sky Object Type. Returns null for shapes that
    // aren't a cloud/star layer (e.g. an atmosphere/sky-dome base — the renderer's fallback gradient covers
    // that). Only consulted when the NIF gives no SkyType, so shader-typed games are unaffected.
    private static SkyObjectType? InferSkyTypeFromName(string? shapeName)
    {
        if (string.IsNullOrEmpty(shapeName)) return null;
        if (shapeName.Contains("Cloud", StringComparison.OrdinalIgnoreCase)) return SkyObjectType.Clouds;
        if (shapeName.Contains("Star", StringComparison.OrdinalIgnoreCase)) return SkyObjectType.Stars;
        // Morrowind's stars domes are named sky_night_01/02 ("Tri sky_night_01 0") — the engine's
        // own error string calls them "sky stars". Gated (like the rest of this method) to shapes
        // with no SkyShaderProperty type, so shader-typed games are unaffected.
        if (shapeName.Contains("Night", StringComparison.OrdinalIgnoreCase)) return SkyObjectType.Stars;
        return null;
    }


    // Extracts one sky NIF's renderable layers (filtered to sky-shader submeshes) and appends them as
    // cooked render layers. Stars take the sky NIF's baked texture; clouds take the active weather's
    // cloud-layer texture by authored source-shape index; the atmosphere gradient needs none.
    private void AddSkyNifLayers(
        List<SkyGeometryLayer> layers,
        string modlPath,
        WeatherRecord? weather,
        float cloudWeatherWeight = 1f,
        bool cloudsOnly = false,
        bool isOutgoingCloudPass = false,
        bool selectOblivionDome = false)
    {
        var submeshes = TryLoadSkyNif(modlPath, selectOblivionDome);
        if (_skyDiag)
        {
            Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[SkyGeo]   nif '{0}': {1}", modlPath,
                submeshes is null
                    ? "NOT LOADED (missing/unparseable)"
                    : $"{submeshes.Count} submeshes [{string.Join(", ", submeshes.Select(s => $"{(s.SkyType?.ToString() ?? "null")}:{s.Triangles.Length / 3}tri"))}]"));
        }

        if (submeshes is null) return;

        var cloudOrdinal = 0;
        foreach (var sm in submeshes)
        {
            // SkyType comes from the NIF's SkyShaderProperty (FO3/FNV/Skyrim/FO4). Oblivion's
            // pre-SkyShaderProperty sky NIFs (clouds.nif/stars.nif, NIF 20.0.0.4) carry no such block, so
            // their CloudDome/Stars shapes arrive with SkyType=null and were dropped. Classify those by
            // NAME instead (the engine keys them by node name). Gated to null-SkyType, so the shader-typed
            // games keep their authoritative type; this method only processes sky NIFs, so it's safe here.
            // 0x43BD0C retains the root NiTriShape from this named NIF. Its 32 vertices form a cap and rim.
            var morrowindAtmosphere = _data?.Game == BethesdaGame.Morrowind &&
                modlPath.Equals("sky_atmosphere.nif", StringComparison.OrdinalIgnoreCase);
            if (morrowindAtmosphere && sm.Positions.Length != MorrowindSkyAtmosphere.VertexCount * 3) continue;
            var resolved = morrowindAtmosphere ? SkyObjectType.Sky : sm.SkyType ?? InferSkyTypeFromName(sm.ShapeName);
            if (resolved is not SkyObjectType type ||
                type is not (SkyObjectType.Sky or SkyObjectType.Stars or SkyObjectType.Clouds) ||
                sm.Triangles.Length == 0)
            {
                continue;
            }

            if (cloudsOnly && type != SkyObjectType.Clouds)
            {
                continue;
            }

            var texIndex = uint.MaxValue;
            var scrollSpeed = Vector2.Zero;
            var cloudSourceIndex = -1;
            WeatherColor? cloudColor = null;
            WeatherCloudAlpha? cloudAlpha = null;
            if (type == SkyObjectType.Clouds)
            {
                // The engine textures clouds.nif's (up to 4) cloud-layer shapes from the ACTIVE weather's
                // cloud textures in order (Clouds::Initialize attaches the shapes; Clouds::Update indexes
                // them 1:1 with the weather's per-layer textures — MemDebug XEX). A weather marks an UNUSED
                // layer by binding it to sky\alpha.dds, a fully transparent texture: FNV clear weather is
                // [alpha, alpha, alpha, NVCloudlight] — i.e. ONE real cloud sheet, three empty placeholders.
                // So we draw ONLY the weather's real (non-alpha) layers, with no baked-NIF fallback. Drawing
                // every baked cap (or the alpha placeholders) was the "5 separate domes" bug — it rendered
                // all four authored cloud shapes at once instead of the single sheet the engine shows.
                var layerIndex = cloudOrdinal;
                cloudOrdinal++;
                // Skyrim's Clouds.nif root owns 29 shapes directly and in source order. Retail weathers
                // commonly author only slots 15/19/20 (?0TX/C0TX/D0TX). Bind those textures to root
                // children 15/19/20, not to the first three dense extracted shapes. Oblivion binds root child k
                // to source layer k (Clouds::Initialize 0x53BDB0, Clouds::Update 0x53B730): child 0 CloudDome:0 =
                // DNAM + NAM0 type 9 + DATA byte 2, child 1 CloudDome:1 = CNAM + type 2 + byte 1 (OB-SKYHDR R1;
                // that the extraction order is the root-child order is pinned by OblivionSkyRetailTests).
                var authoredLayer = weather?.FindCloudLayerBySourceIndex(layerIndex);
                var cloudPath = authoredLayer?.Texture;
                var sourceLayerIndex = authoredLayer?.SourceIndex ?? layerIndex;
                cloudSourceIndex = sourceLayerIndex;
                if (cloudPath is null || IsUnusedCloudLayer(cloudPath))
                {
                    if (_skyDiag)
                        Log.Info(
                            $"[SkyGeo]     cloud shape #{layerIndex}: layer='{cloudPath ?? "(no layer)"}' -> SKIP (unused/no-layer)");
                    continue;
                }

                texIndex = ResolveSkyTexture(cloudPath);
                if (texIndex == uint.MaxValue)
                {
                    if (_skyDiag)
                        Log.Info(
                            $"[SkyGeo]     cloud shape #{layerIndex}: layer='{cloudPath}' -> SKIP (texture unresolved)");
                    continue; // texture missing -> don't draw it
                }

                if (_skyDiag)
                {
                    var cc = WeatherCloudColor(weather, sourceLayerIndex);
                    var a = cc is null ? "n/a" : $"R{cc.Day.R} G{cc.Day.G} B{cc.Day.B} A{cc.Day.A}";
                    Log.Info(
                        $"[SkyGeo]     cloud shape #{layerIndex}: sourceLayer={sourceLayerIndex} layer='{cloudPath}' -> DRAW (tex#{texIndex}) dayColor=[{a}]");
                }

                // This layer's per-draw color (PNAM), per-layer opacity (JNAM) + drift speed (QNAM/RNAM) —
                // the engine drives each cloud layer's color/opacity/scroll independently
                // (SkyShader::SetupGeometryConstants / Clouds::Update). Skyrim's texture signatures can be
                // sparse (?0TX/C0TX/D0TX = 15/19/20), so every parallel array lookup uses the retained
                // SOURCE index rather than the dense shape/texture ordinal. JNAM (modern weathers)
                // hides/thins layers per weather; FO3/FNV carry none, so cloudAlpha stays null.
                cloudColor = authoredLayer?.Color ?? WeatherCloudColor(weather, sourceLayerIndex);
                cloudAlpha = authoredLayer?.Opacity ?? WeatherCloudAlphaFor(weather, sourceLayerIndex);
                scrollSpeed = WeatherCloudMotion.Resolve(
                    weather, authoredLayer, sourceLayerIndex,
                    _data?.Game ?? BethesdaGame.Unknown);
            }
            else if (type == SkyObjectType.Stars)
            {
                // TES4's climate model supplies a separate base map per star shape. Substituting
                // the default star field here would also paint missing nebula/constellation layers.
                texIndex = ResolveSkyTexture(sm.DiffuseTexturePath);
                if (texIndex == uint.MaxValue && _data?.Game != BethesdaGame.Oblivion)
                {
                    texIndex = ResolveSkyTexture(ProbeFirstExisting(StarCandidates));
                }

                if (texIndex == uint.MaxValue) continue;
            }

            var vertexColors = sm.VertexColors;
            if (morrowindAtmosphere)
            {
                vertexColors = MorrowindSkyAtmosphere.BlendWeights();
            }
            else if (type == SkyObjectType.Stars && _data?.Game == BethesdaGame.Morrowind)
            {
                vertexColors = MorrowindStarMesh.AlphaMask(sm.VertexColors);
            }
            else if (type == SkyObjectType.Clouds && _data?.Game == BethesdaGame.Oblivion)
            {
                vertexColors = Tes4SkyCloudRules.LoadTimeVertexColors(sm.VertexColors, sm.Positions.Length / 3);
            }

            layers.Add(new SkyGeometryLayer
            {
                PreserveRelativeRadii = morrowindAtmosphere ||
                    (_data?.Game == BethesdaGame.Morrowind && type == SkyObjectType.Clouds),
                Positions = sm.Positions,
                Uvs = sm.UVs,
                // The cloud/star caps carry the engine's horizon fade in their per-vertex ALPHA
                // (cloudcloudy ~2 at the rim → 255 overhead) — hand it to the renderer so the sky fades
                // exactly as the mesh authors baked it, instead of a guessed shader curve. Oblivion's
                // Clouds::Initialize also overwrites every cloud vertex's RGB with (1,0,0), keeping that alpha
                // (0x541790; OB-SKYHDR C8), so its tint is the layer's NAM0 color (BlendColor0).
                VertexColors = vertexColors,
                Indices = sm.Triangles,
                Type = type,
                TextureIndex = texIndex,
                ScrollSpeed = scrollSpeed,
                CloudColor = cloudColor,
                CloudAlpha = cloudAlpha,
                CloudSourceIndex = cloudSourceIndex,
                IsOutgoingCloudPass = type == SkyObjectType.Clouds && isOutgoingCloudPass,
                CloudWeatherWeight = type == SkyObjectType.Clouds ? cloudWeatherWeight : 1f
            });
        }

        // Clouds::Initialize 0x53BDB0 requires Clouds.nif root children 0 and 1 and raises this text when one is
        // missing (0xA56BF0; OB-SKYHDR C1). The engine stops there; BMT logs it and draws what it has.
        if (_skyDiag && _data?.Game == BethesdaGame.Oblivion && submeshes.Any(IsCloudShape) &&
            cloudOrdinal < Tes4SkyCloudRules.RequiredCloudLayers)
        {
            Log.Info(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[SkyGeo]   nif '{0}': {1} ({2} of {3} cloud shapes)", modlPath,
                Tes4SkyCloudRules.MissingLayerMessage, cloudOrdinal, Tes4SkyCloudRules.RequiredCloudLayers));
        }

        static bool IsCloudShape(RenderableSubmesh shape)
        {
            return (shape.SkyType ?? InferSkyTypeFromName(shape.ShapeName)) == SkyObjectType.Clouds;
        }
    }

    /// <summary>
    ///     Applies the recovered one-offset weather-transition contract after the current/outgoing
    ///     texture candidates have been resolved. Equal textures collapse to one draw. Differing
    ///     textures temporarily keep weighted draws, but share the exact blended velocity, PNAM, and
    ///     JNAM state until the dual-texture pixel equation is recovered under SKY-15.
    /// </summary>
    private static void ApplyCloudWeatherTransition(
        List<SkyGeometryLayer> layers,
        WeatherRecord? currentWeather,
        WeatherRecord outgoingWeather,
        float currentWeatherWeight,
        BethesdaGame game)
    {
        var sourceIndices = layers
            .Where(static layer => layer.Type == SkyObjectType.Clouds && layer.CloudSourceIndex >= 0)
            .Select(static layer => layer.CloudSourceIndex)
            .Distinct()
            .ToArray();

        foreach (var sourceIndex in sourceIndices)
        {
            var transition = WeatherCloudTransitionResolver.Resolve(
                currentWeather, outgoingWeather, sourceIndex, currentWeatherWeight, game);
            var currentColor = transition.CurrentLayer?.Color
                               ?? WeatherCloudColor(currentWeather, sourceIndex);
            var outgoingColor = transition.OutgoingLayer?.Color
                                ?? WeatherCloudColor(outgoingWeather, sourceIndex);
            if ((game is BethesdaGame.Skyrim or BethesdaGame.Fallout4) && currentColor is not null && outgoingColor is not null)
            {
                var current = currentColor;
                currentColor = WeatherCloudTransitionResolver.FillEmptyCloudColorBands(current, outgoingColor);
                outgoingColor = WeatherCloudTransitionResolver.FillEmptyCloudColorBands(outgoingColor, current);
            }

            var currentAlpha = transition.CurrentLayer?.Opacity
                               ?? WeatherCloudAlphaFor(currentWeather, sourceIndex);
            var outgoingAlpha = transition.OutgoingLayer?.Opacity
                                ?? WeatherCloudAlphaFor(outgoingWeather, sourceIndex);

            foreach (var layer in layers.Where(layer =>
                         layer.Type == SkyObjectType.Clouds &&
                         layer.CloudSourceIndex == sourceIndex))
            {
                layer.ScrollSpeed = transition.ScrollVelocity;
                layer.CloudColor = currentColor;
                layer.OutgoingCloudColor = outgoingColor;
                layer.CloudAlpha = currentAlpha;
                layer.OutgoingCloudAlpha = outgoingAlpha;
                layer.CloudCurrentWeatherWeight = transition.CurrentWeatherWeight;
                layer.CloudWeatherWeight = layer.IsOutgoingCloudPass
                    ? transition.OutgoingTextureWeight
                    : transition.CurrentTextureWeight;
            }

            if (transition.CoalescesTexturePasses)
            {
                layers.RemoveAll(layer =>
                    layer.Type == SkyObjectType.Clouds &&
                    layer.CloudSourceIndex == sourceIndex &&
                    layer.IsOutgoingCloudPass);
            }
        }
    }

    private uint ResolveSkyTexture(string? path) =>
        path is null || _textureResolver12 is null
            ? uint.MaxValue
            : _textureResolver12.ResolveDiffuseBindlessIndex(NormalizeSkyTexturePath(path)) ?? uint.MaxValue;

    // WTHR cloud-texture paths are stored relative to the textures\ root (e.g. "sky\NVCloudlight.dds"),
    // but the texture cache keys off the full "textures\..." path the NIFs use — a bare "sky\..." path
    // misses and resolves to the transparent placeholder, so the cloud sheet renders invisible. Prepend
    // the prefix when absent (idempotent for the NIF/sun/moon paths that already carry it).
    private static string NormalizeSkyTexturePath(string path)
    {
        var p = path.Replace('/', '\\').TrimStart('\\');
        return p.StartsWith(@"textures\", StringComparison.OrdinalIgnoreCase) ? p : @"textures\" + p;
    }

    // Loads + extracts a sky NIF from the mesh archives (big-endian Xbox NIFs converted first). Returns the
    // renderable submeshes (each carrying its SkyType + baked texture) or null when absent/unparseable.
    private List<RenderableSubmesh>? TryLoadSkyNif(string modlPath, bool selectOblivionDome)
    {
        if (_meshArchives is null || string.IsNullOrWhiteSpace(modlPath)) return null;

        var meshPath = modlPath.Replace('/', '\\').TrimStart('\\');
        if (!meshPath.StartsWith(@"meshes\", StringComparison.OrdinalIgnoreCase))
        {
            meshPath = @"meshes\" + meshPath;
        }

        if (!_meshArchives.TryExtractFile(meshPath, out var bytes, out var sourceArchive)) return null;

        var nif = NifParser.Parse(bytes);
        if (nif is null) return null;
        if (nif.IsBigEndian)
        {
            // Packed vertex colors read in the order of the install that holds the serving archive.
            var converted = NifConverter.Convert(bytes, NifPackedPlatformSources.ForSource(sourceArchive));
            if (!converted.Success || converted.OutputData is null) return null;
            bytes = converted.OutputData;
            nif = NifParser.Parse(bytes);
            if (nif is null) return null;
        }

        try
        {
            var submeshes = NifGeometryExtractor.Extract(bytes, nif)?.Submeshes;
            if (!selectOblivionDome || submeshes is null) return submeshes;
            var selected = AuthoredSkyArchitecture.OblivionAtmosphereBlock(bytes, nif);
            if (selected is not int block ||
                submeshes.Find(mesh => mesh.SourceBlockIndex == block) is not { } dome) return null;
            dome.SkyType = SkyObjectType.Sky;
            return [dome];
        }
        catch
        {
            return null;
        }
    }

    // A weather binds sky\alpha.dds to a cloud layer to mean "unused this weather" — a fully transparent
    // texture. The engine renders nothing for such a layer; we likewise skip it so we draw only the
    // weather's real cloud sheet(s) instead of empty placeholder dome caps.
    private static bool IsUnusedCloudLayer(string path) =>
        Path.GetFileNameWithoutExtension(path).Equals("alpha", StringComparison.OrdinalIgnoreCase);

    // The active weather's PNAM cloud color for a layer ordinal (RGB tint + A opacity, per time-of-day).
    // The renderer blends its time bands by the game hour — the engine's per-draw cloud color uniform.
    private static WeatherColor? WeatherCloudColor(WeatherRecord? weather, int layer)
    {
        var colors = weather?.CloudColors;
        return colors is not null && layer >= 0 && layer < colors.Count ? colors[layer] : null;
    }

    // The active weather's JNAM per-layer cloud OPACITY for a layer ordinal (modern weathers only). The
    // renderer multiplies the host cloud opacity by the time-of-day-sampled value, so a layer authored 0 is
    // hidden and fractional layers thin out. Null when the weather has no JNAM (FO3/FNV) or the ordinal is
    // past the authored layers — the renderer then keeps its flat per-layer opacity.
    private static WeatherCloudAlpha? WeatherCloudAlphaFor(WeatherRecord? weather, int layer)
    {
        var alphas = weather?.CloudLayerAlphas;
        return alphas is not null && layer >= 0 && layer < alphas.Count ? alphas[layer] : null;
    }

    // Builds the sky texture set from the loaded climate + weather. Stars come from the climate's own
    // MODL sky-dome NIF (the sky-shader block tagged STARS); clouds from the active weather's last
    // meaningful cloud layer; moons by probing the loaded archives (engine-procedural, not in the data).
    private SkyTexturePaths ResolveSkyTexturePaths(
        ClimateRecord? climate, WeatherRecord? weather, ResolvedSkySceneContext skyContext)
    {
        // The moon/secunda/star archive PROBE is only a billboard-sky feature; drive it from the per-game
        // moon profile so a game with no billboard moon can't surface a probe match, and each game probes
        // only ITS own moon assets at ITS own count.
        var moon = MoonProfile;

        // Skyrim's stars.nif tags FOUR blocks STARS (base stars + two constellation layers + galaxy); the
        // single-layer skybox wants the dense base field, so prefer the one whose name reads like "stars"
        // (FNV has just one — SkyStars.dds — which also matches). Falls back to the first STARS block, then
        // an archive probe when no sky NIF is harvestable. The HARVEST stays ungated (it reads the loaded
        // game's own climate NIF); only the generic probe fallback is gated to billboard-moon games.
        var star = HarvestSkyNifTexture(climate?.ModelPath, SkyObjectType.Stars, preferNameContains: "star")
                   ?? (moon.HasMoon && _data?.Game != BethesdaGame.Oblivion ? ProbeFirstExisting(StarCandidates) : null);

        var cloud = PickCloudTexture(weather)
                    ?? HarvestSkyNifTexture(climate?.ModelPath, SkyObjectType.Clouds, preferNameContains: null);
        var starfieldSunPreset = StarfieldSunPresetForRenderingApproximation(
            CurrentStarfieldEnvironmentRoute(skyContext),
            CurrentStarfieldCelestialRoute(skyContext));
        var starfieldSunDisk = _data?.Game == BethesdaGame.Starfield &&
                               starfieldSunPreset?.SunDiskTexture is
                                   { Length: > 0 } authoredSunDisk
            ? authoredSunDisk
            : null;

        return new SkyTexturePaths(
            // Starfield SUNP authors the disc texture directly. The classic CLMT FNAM path remains
            // the source for earlier engines; no cross-game conventional asset probe is used.
            Sun: starfieldSunDisk ?? climate?.SunTexture,
            SunGlare: climate?.SunGlareTexture,
            Cloud: cloud,
            Star: star,
            Moon: moon.HasMoon ? ProbeFirstExisting(moon.PrimaryTextureCandidates) : null,
            Secunda: moon.HasSecondMoon ? ProbeFirstExisting(moon.SecondaryTextureCandidates) : null);
    }

    // The active weather's clouds = its last non-placeholder cloud layer (DNAM/CNAM/ANAM/BNAM, layer
    // order). sky\alpha.dds is the transparent "unused layer" placeholder; the front-most real layer is
    // the one the single-layer skybox shows. Null when the weather has no real cloud layer (clear sky).
    private static string? PickCloudTexture(WeatherRecord? weather)
    {
        if (weather is null) return null;
        string? pick = null;
        foreach (var layer in weather.CloudLayerTextures)
        {
            if (string.IsNullOrWhiteSpace(layer)) continue;
            var slash = layer.LastIndexOf('\\');
            var name = slash >= 0 ? layer.AsSpan(slash + 1) : layer.AsSpan();
            if (name.Equals("alpha.dds", StringComparison.OrdinalIgnoreCase)) continue;
            pick = layer;
        }

        return pick;
    }

    // Returns the FileName of the climate sky NIF's sky-shader block for the given object type (e.g. the
    // stars texture). When several blocks share the type and <paramref name="preferNameContains"/> is set,
    // the first whose file name contains that token wins (else the first of the type). Null when there's no
    // MODL, the NIF isn't in the mesh archives, or it carries no such block (→ caller probes the archives).
    private string? HarvestSkyNifTexture(string? modlPath, SkyObjectType type, string? preferNameContains)
    {
        var harvested = HarvestSkyNif(modlPath);
        if (harvested is null || harvested.Count == 0) return null;

        string? firstOfType = null;
        foreach (var tex in harvested)
        {
            if (tex.Type != type) continue;
            firstOfType ??= tex.FileName;
            if (preferNameContains is null ||
                tex.FileName.Contains(preferNameContains, StringComparison.OrdinalIgnoreCase))
            {
                return tex.FileName;
            }
        }

        return firstOfType;
    }

    // Loads + harvests the climate's MODL sky-dome NIF once per MODL path (cached). The MODL is authored
    // relative to the Data folder (e.g. "Sky\Stars.nif"); the mesh archives key on "meshes\...".
    private IReadOnlyList<SkyNifTexture>? HarvestSkyNif(string? modlPath)
    {
        if (string.IsNullOrWhiteSpace(modlPath) || _meshArchives is null) return null;

        var meshPath = modlPath.Replace('/', '\\').TrimStart('\\');
        if (!meshPath.StartsWith(@"meshes\", StringComparison.OrdinalIgnoreCase))
        {
            meshPath = @"meshes\" + meshPath;
        }

        if (string.Equals(_skyNifModlKey, meshPath, StringComparison.OrdinalIgnoreCase))
        {
            return _skyNifTextures;
        }

        _skyNifModlKey = meshPath;
        _skyNifTextures = _meshArchives.TryExtractFile(meshPath, out var bytes, out _)
            ? SkyNifTextureHarvester.Harvest(bytes)
            : null;
        return _skyNifTextures;
    }

    // First candidate path that exists in the loaded texture archives / loose files, or null if none do.
    private string? ProbeFirstExisting(IReadOnlyList<string> candidates)
    {
        if (_textureResolver12 is null) return null;
        foreach (var candidate in candidates)
        {
            if (_textureResolver12.TextureExists(candidate)) return candidate;
        }

        return null;
    }

    // Draws the whole sky for the frame: the gradient + cloud/star textures (skybox), then the sun/moon
    // billboards over them. The atmosphere is resolved ONCE here with lighting forced on (the sky shows
    // regardless of the lighting toggle) and shared by both. Clouds/stars are exterior-only (suppressed,
    // not the gradient, in interiors); the sun/moon billboards are exterior-only too.
    // <paramref name="domeCenter"/> is the world-space center of the sky dome / sun-moon billboards. The
    // live frame passes Vector3.Zero together with a translation-free viewProj (camera-relative, jitter-
    // free); the offscreen scene capture passes the absolute camera position with its absolute viewProj.
    // <paramref name="billboardBasis"/> overrides the sun/moon billboard camera basis — the ortho
    // projection modes pass their own camera axes because the perspective camera is parked/stale there.
    // <paramref name="advanceCloudScroll"/> is false for a SECOND draw of the same frame's sky (the
    // planar water reflection): the cloud scroll integrates once per Render call, so re-advancing it
    // would double the drift and desync the reflected clouds from the sky's.
    // <paramref name="world"/> is the calling body's once-resolved world context (R1 C1); the sky reads
    // its climate, weather and exterior flag from it instead of the worldspace picker.
    private void RenderSky(Matrix4x4 viewProj, Vector3 domeCenter, FrameWorldContext world,
        (Vector3 Right, Vector3 Up)? billboardBasis = null,
        float? animationTimeSeconds = null,
        SceneSkyColorTransform? skyColorTransform = null,
        bool advanceCloudScroll = true,
        bool waterReflection = false)
    {
        EnsureSkyTexturesResolved(world);
        var transform = skyColorTransform ?? SceneSkyColorTransform.Identity;
        // Keep the private sky draw's authored rows raw: retail adds HNAM[7] AFTER the atmosphere
        // vertex-weight blend. Pre-adding to all three rows is only algebraically equivalent when the
        // quantized vertex weights sum to exactly one. The shared b3/water consumers are transformed
        // separately in BindAtmosphereConstants and the reflection clear paths.
        var atmo = ResolveSceneAtmosphere(world, _gameHour, lightingEnabled: true);
        // Preserve the existing FO4-family multiplicative route without pre-applying Skyrim's bias.
        // Skyrim resolves Scale=1; FO4 currently resolves Bias=0 pending its own consumer audit.
        var game = _data?.Game ?? BethesdaGame.Unknown;
        var scaledAtmo = AtmosphereState.ApplySkyColorTransform(atmo, transform.AtmosphereMeshScale(game), bias: 0f);
        var exterior = world.Sky.RendersExteriorSky;

        // The weather already authors per-layer PNAM tint and JNAM opacity. Keep the host gates neutral:
        // the old blue night tint, 0.55 opacity ceiling, and night multiplier all double-graded those values.
        var cloudTint = Vector3.One;
        var cloudOpacity = exterior ? 1f : 0f;
        var starTint = new Vector3(atmo.StarsColor.X, atmo.StarsColor.Y, atmo.StarsColor.Z);
        // WTHR celestial rows are RGBX. Keep the raw X byte in telemetry/data, but visibility is
        // supplied by the sky state rather than that commonly-zero padding byte.
        var starFade = atmo.StarsDrawAlpha;
        var domeStarFade = exterior ? starFade : 0f;
        // Fallout 4's Stars technique applies the same positive HDR[7] multiplier as the sky and clouds.
        if (game == BethesdaGame.Fallout4) starTint *= transform.Scale;

        // Real sky-dome NIF geometry centered on the camera, using each layer's authored UVs. A local
        // submitter keeps both the unified route and FO3/FNV's recovered split route on identical inputs.
        void RenderGeometry(SkyGeometryPass12 pass, bool advanceScroll)
        {
            _skyGeometry?.Render(viewProj, domeCenter,
                scaledAtmo.SkyTopColor, scaledAtmo.SkyLowerColor,
                scaledAtmo.AuthoredHorizonColor, scaledAtmo.SkyHorizonColor,
                cloudTint, cloudOpacity, starTint, domeStarFade, _gameHour, _currentClimateTiming,
                game, animationTimeSeconds, advanceScroll,
                skyColorBias: transform.Bias,
                pass: pass,
                cloudColorScale: transform.CloudScale,
                atmosphereBackground: exterior ? game switch
                {
                    BethesdaGame.Oblivion => atmo.FogColor,
                    BethesdaGame.Skyrim => atmo.FogFarColor * 0.8333299756f,
                    BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas => atmo.FogColor,
                    _ => null
                } : null);
        }

        if (exterior && SkyRenderPassPolicy12.UsesFallout3NewVegasSunOrder(game))
        {
            // FNV Sky::GetRenderPasses order: atmosphere/stars -> alpha sun base -> clouds ->
            // additive sun glare. Advance retained cloud offsets only on the first geometry submit;
            // the later cloud stage and a second reflection draw reuse that same frame's offsets.
            RenderGeometry(SkyGeometryPass12.AtmosphereAndStars, advanceCloudScroll);
            RenderSkyBillboards(viewProj, atmo, domeCenter, billboardBasis, SkyBillboardPass12.SunBase);
            RenderGeometry(SkyGeometryPass12.Clouds, advanceScroll: false);
            RenderSkyBillboards(
                viewProj, atmo, domeCenter, billboardBasis, SkyBillboardPass12.SunGlareAndMoons);
        }
        else if (exterior && game == BethesdaGame.Fallout4 && !waterReflection)
        {
            // Ordinary batches contain the base and phase discs. GG_SKYCLOUDS follows them in the
            // pre-resolve pass, and GG_SUN_GLARE closes the post-resolve pass.
            RenderGeometry(SkyGeometryPass12.AtmosphereAndStars, advanceCloudScroll);
            RenderSkyBillboards(viewProj, atmo, domeCenter, billboardBasis, SkyBillboardPass12.AdditiveSunBaseAndMoons,
                sunDiscColorScale: transform.Scale);
            RenderGeometry(SkyGeometryPass12.Clouds, advanceScroll: false);
            RenderSkyBillboards(viewProj, atmo, domeCenter, billboardBasis, SkyBillboardPass12.SunGlare);
        }
        else if (exterior && (game == BethesdaGame.Oblivion || (game == BethesdaGame.Skyrim && !waterReflection)))
        {
            // Skyrim uses an early textured base and moons, then clouds, then a separate glare pass.
            // Oblivion's sun geometry, moons and clouds are in BSSM_SKYBASEPRE. Only the glare
            // uses BSSM_SKYBASEPOST, visited later by the desktop shader accumulator.
            RenderGeometry(SkyGeometryPass12.AtmosphereAndStars, advanceCloudScroll);
            RenderSkyBillboards(viewProj, atmo, domeCenter, billboardBasis, SkyBillboardPass12.AdditiveSunBaseAndMoons);
            RenderGeometry(SkyGeometryPass12.Clouds, advanceScroll: false);
            // The mirrored water camera directly submits only BSSM_SKYBASEPRE (0x49C4CC, 0x7AD4A0).
            if (!waterReflection)
            {
                RenderSkyBillboards(viewProj, atmo, domeCenter, billboardBasis, SkyBillboardPass12.SunGlare);
            }
        }
        else
        {
            // Preserve the existing all-geometry-then-all-billboards ordering for Skyrim and Fallout 4 water reflections, Fallout 76,
            // Starfield, Morrowind, and unknown inputs (and every interior).
            RenderGeometry(SkyGeometryPass12.All, advanceCloudScroll);
            if (exterior)
            {
                RenderSkyBillboards(viewProj, atmo, domeCenter, billboardBasis);
            }
        }
    }

    // Draws the textured sun (disc + glare, day) + moon (night) billboards after the sky gradient. Sun
    // direction/intensity come from the decompile-grounded AtmosphereState (already resolved by the
    // caller with lighting forced on); the moon uses the game-family profile's recovered path where an
    // oracle exists (FO3/FNV rotated arm, Skyrim per-moon rotated arms, FO4-family triangle wave).
    private void RenderSkyBillboards(Matrix4x4 viewProj, AtmosphereState.Resolved atmo, Vector3 domeCenter,
        (Vector3 Right, Vector3 Up)? basisOverride = null,
        SkyBillboardPass12 pass = SkyBillboardPass12.All, float sunDiscColorScale = 1f)
    {
        if (_skyBillboards is null)
        {
            return;
        }

        Vector3 camRight, camUp;
        if (basisOverride is { } basis)
        {
            // Ortho projection modes: the perspective camera is parked wherever the user left it,
            // so the billboards face the projection camera's axes instead.
            (camRight, camUp) = basis;
        }
        else
        {
            // Camera world basis from the inverse view matrix (System.Numerics row-vector: invView's
            // rows are the camera's world-space right/up).
            if (!Matrix4x4.Invert(_camera.GetViewMatrix(), out var invView))
            {
                return;
            }

            camRight = Vector3.Normalize(new Vector3(invView.M11, invView.M12, invView.M13));
            camUp = Vector3.Normalize(new Vector3(invView.M21, invView.M22, invView.M23));
        }

        // Billboard origin = the dome center. The live frame passes 0 (camera-relative, with a translation-
        // free viewProj) so the sun/moon don't jitter at far-from-origin camera positions; the offscreen
        // capture passes the absolute camera position. camRight/camUp are pure directions either way.
        var camPos = domeCenter;

        // FO4 applies fSunShadowMinAngle only to the directional-light copy. Its base and glare nodes
        // receive the unfloored SunPos, exposed separately here so the billboard stays on its authored
        // triangle path near dawn/dusk.
        var sunDir = atmo.SunBillboardDirection;
        var sunTint = new Vector3(atmo.SunDiscColor.X, atmo.SunDiscColor.Y, atmo.SunDiscColor.Z) * sunDiscColorScale;
        var sunFade = atmo.SunDiscDrawAlpha;
        var sunGlareTint = new Vector3(atmo.SunGlareColor.X, atmo.SunGlareColor.Y, atmo.SunGlareColor.Z);
        var sunGlareFade = atmo.SunGlareDrawAlpha;
        // Human-scale radius: unscaled, Starfield's metre unit puts the 30,000-unit sky sphere far
        // beyond the cell-scaled far plane and the sun/moons clip away entirely. All half-sizes below
        // derive from the same value, so the angular sizes are unchanged.
        _skyBillboards.Radius = SkyBillboardRenderer12.ClassicRadius * _unitScale;
        var sunSizes = SkySunProfile.ForGame(_data?.Game ?? BethesdaGame.Unknown)
            .ResolveBillboardHalfSizes(
                _skyBillboards.Radius,
                _gameHour,
                _currentClimateTiming,
                GmstFloat("fSunXExtreme"),
                GmstFloat("fSunYExtreme"),
                alphaTransitionHours: GmstFloat("fSunAlphaTransTime"));

        // Game-family moon paths (MoonSky, decompile-grounded). Absolute day participates in recovered
        // arm state, but a 24-hour Masser returns to the same nightly route while Skyrim's 20-hour Secunda
        // drifts by 72 degrees/day; day always advances phase. The renderer skips below-horizon moons and
        // omits Secunda entirely for single-moon games.
        var moonProfile = MoonProfile;
        var masserSpeed = GmstFloat("fMasserSpeed");
        var masserInclination = GmstFloat("fMasserZOffset");
        var secundaSpeed = GmstFloat("fSecundaSpeed");
        var secundaInclination = GmstFloat("fSecundaZOffset");
        var moonDir = moonProfile.Direction(
            secondary: false, _gameHour, _gameDay, _currentClimateTiming,
            masserSpeed, masserInclination);
        var secundaDir = moonProfile.HasSecondMoon
            ? moonProfile.Direction(
                secondary: true, _gameHour, _gameDay, _currentClimateTiming,
                secundaSpeed, secundaInclination)
            : Vector3.UnitZ;
        // FO3/FNV WTHR records carry no moon-glare row, so MoonGlareColor falls back to white: the engine's
        // white VertexColor row 0 (FNV-SKYFX A5).
        var moonTint = new Vector3(atmo.MoonGlareColor.X, atmo.MoonGlareColor.Y, atmo.MoonGlareColor.Z);
        var masserFadeEnd = GmstFloat("fMasserAngleFadeEnd");
        var secundaFadeEnd = GmstFloat("fSecundaAngleFadeEnd");
        var fallbackMoonFade = ResolveMoonDiscFade(_gameHour, _currentClimateTiming, atmo.SunIntensity);
        var recoveredAngularFade = moonProfile.UsesRotatedArm;
        var moonFade = atmo.MoonDiscDrawAlpha(recoveredAngularFade
            ? moonProfile.RotatedArmDiscFade(
                secondary: false, _gameHour, _gameDay,
                masserSpeed,
                GmstFloat("fMasserAngleFadeStart"),
                masserFadeEnd)
            : fallbackMoonFade);
        var secundaFade = atmo.MoonDiscDrawAlpha(recoveredAngularFade
            ? moonProfile.RotatedArmDiscFade(
                secondary: true, _gameHour, _gameDay,
                secundaSpeed,
                GmstFloat("fSecundaAngleFadeStart"),
                secundaFadeEnd)
            : fallbackMoonFade);

        // Morrowind uses a shared calendar. Other games can take the phase length from the climate.
        var phaseLengthDays = _currentClimateTiming.MoonPhaseDays > 0
            ? _currentClimateTiming.MoonPhaseDays
            : moonProfile.PhaseLengthDays;
        var masserPhase = moonProfile.PhaseIndex(_gameDay, phaseLengthDays);
        var secundaPhase = moonProfile.PhaseIndex(_gameDay, phaseLengthDays, secondary: true);
        var moonTex = _moonPhaseTexIndices[Math.Clamp(masserPhase, 0, _moonPhaseTexIndices.Length - 1)];
        var secundaTex = _moonSecundaPhaseTexIndices[Math.Clamp(secundaPhase, 0, _moonSecundaPhaseTexIndices.Length - 1)];

        // Deliberately-black new-moon stubs (FO3/FNV masser_new) are not drawn: skipping the draw IS the new-moon
        // look. Oblivion hides no phase: its moons draw additively, so its all-zero *_new stubs add nothing
        // (OB-SKYHDR C22).
        if (moonProfile.HiddenPhaseIndex is { } hidden)
        {
            if (masserPhase == hidden) moonTex = SkyBillboardRenderer12.NoTexture;
            if (secundaPhase == hidden) secundaTex = SkyBillboardRenderer12.NoTexture;
        }

        // Per-game moon disc sizes (fraction of the billboard radius → world half-extent). Prefer the
        // recovered size read from the loaded ESM's GMSTs (fixed 512-unit arm for Oblivion/FNV/Skyrim; authored
        // path radius for FO4), falling back to the per-game SkyMoonProfile default when inputs are absent
        // (Morrowind TES3, DMP/save without a settings table). FO4/FO76's single moon is the SECUNDA
        // slot, so its size comes from iSecundaSize (the secondary GMST fraction).
        var primaryGmstFraction = moonProfile.PrimaryUsesSecundaSize
            ? _data?.MoonSecondaryHalfSizeFraction
            : _data?.MoonPrimaryHalfSizeFraction;
        var primaryFraction = primaryGmstFraction ?? moonProfile.PrimaryHalfSizeFraction;
        var secondaryFraction = _data?.MoonSecondaryHalfSizeFraction ?? moonProfile.SecondaryHalfSizeFraction;
        var moonHalf = _skyBillboards.Radius * primaryFraction;
        var moon2Half = _skyBillboards.Radius * secondaryFraction;

        // Oblivion's shadow disc: colored the NAM0 type 0 sky-upper row (Sky+0x3C), alpha capped by the stars' draw
        // alpha (OB-SKYHDR C22-C24). The unscaled row equals the scaled one here: TES4's sky transform keeps
        // Scale 1 and Bias 0.
        SkyMoonShadowDraw? moonShadow = moonProfile.DrawsMoonShadow &&
                                        ReferenceEquals(_moonShadowTexResolver, _textureResolver12) &&
                                        _moonShadowTexIndex != SkyBillboardRenderer12.NoTexture
            ? new SkyMoonShadowDraw(_moonShadowTexIndex, atmo.SkyTopColor, atmo.StarsDrawAlpha,
                moonProfile.OblivionShadowFade(false, _gameHour, _gameDay, masserSpeed, masserFadeEnd,
                    GmstFloat("fMasserAngleShadowEarlyFade")),
                moonProfile.OblivionShadowFade(true, _gameHour, _gameDay, secundaSpeed, secundaFadeEnd,
                    GmstFloat("fSecundaAngleShadowEarlyFade")))
            : null;

        _skyBillboards.Render(viewProj, camPos, camRight, camUp,
            sunDir, sunFade, sunTint, sunGlareFade, sunGlareTint,
            sunSizes.Disc, sunSizes.Glare, _sunDiscTexIndex, _sunGlareTexIndex,
            moonDir, moonFade, moonTint, moonTex, moonHalf,
            secundaDir, secundaFade, moonTint, secundaTex, moon2Half,
            moonProfile.MoonBlend,
            moonShadow,
            pass, moonProfile.TextureAlphaExponent,
            fallout4SunMaterial: _data?.Game == BethesdaGame.Fallout4 && pass != SkyBillboardPass12.All);
    }

    private float ResolveMoonDiscFade(float hour, AtmosphereState.ClimateTiming climate, float sunIntensity)
    {
        if (_data?.Game != BethesdaGame.Fallout4) return Math.Clamp(1f - sunIntensity * 1.4f, 0f, 1f);
        return SkyMoonProfile.Fallout4DiscFade(hour, climate, GmstFloat("fSunAlphaTransTime") ?? 2f,
            GmstFloat("fSecundaAngleFadeStart") ?? 5f, GmstFloat("fSecundaAngleFadeEnd") ?? 10f);
    }

    private float? GmstFloat(string editorId)
    {
        return _data?.GameSettingsByEditorId.TryGetValue(editorId, out var setting) == true
            ? setting.FloatValue
            : null;
    }

    /// <summary>
    ///     Maps the lighting panel's current weather selection to <see cref="_selectedWeather" />
    ///     (the "(Climate default)" item resolves to the current worldspace default).
    /// </summary>
    private void ApplyWeatherSelection()
    {
        var sel = LightingPanel.CurrentWeatherSelection;
        _weatherSelectionIsClimateDefault = sel.IsClimateDefault;
        _selectedWeather = sel.IsClimateDefault ? _climateDefaultWeather : sel.Weather;
    }

    /// <summary>
    ///     Builds the weather dropdown once per load via the shared lighting panel: a
    ///     "(Climate default)" entry plus every weather in the file. Defaults to the panel's localized
    ///     "(Climate default)", as the 2D map's list does.
    /// </summary>
    private void PopulateWeatherDropdown()
    {
        if (_data is null) return;
        var preview = (_data.Game == BethesdaGame.Morrowind || WeatherPreviewSelection.Applies(_data.Game)) &&
            _data.RuntimeWeatherTransition is null;
        LightingPanel.SetWeathers(_data.AllWeathers, preview ? WeatherPreviewSelection.Label : null);
    }

    private void LightingPanel_WeatherChanged(object? sender, WeatherSelection sel)
    {
        // Null-guard _data — the handler can early-fire during XAML load before LoadData runs.
        if (_data is null) return;
        _weatherSelectionIsClimateDefault = sel.IsClimateDefault;
        _selectedWeather = sel.IsClimateDefault ? _climateDefaultWeather : sel.Weather;
        _skyTexKey = null;
        // Wind: nothing to do — auto mode reads this weather's wind byte next frame, and an explicit
        // "Override wind" pin deliberately survives weather changes.
    }

    private void LightingPanel_TimeChanged(object? sender, double hour)
    {
        // Continuous input — no _show flag; the next frame's BindAtmosphereConstants reads _gameHour.
        _gameHour = (float)hour;
    }

    private void LightingPanel_DayChanged(object? sender, double day)
    {
        // Drives the moon phase (texture) + orbit position; the next frame's RenderSkyBillboards reads it.
        _gameDay = (float)day;
    }

    // Sky-element texture paths DERIVED from the loaded game's data (not a hardcoded per-game table):
    // sun/glare ← CLMT FNAM/GNAM, stars ← the CLMT MODL sky NIF, clouds ← the active weather's cloud
    // layers, moons ← whichever conventional moon asset the loaded archives actually ship. Any field
    // may be null → that sky element is skipped.
    private sealed record SkyTexturePaths(
        string? Sun,
        string? SunGlare,
        string? Cloud,
        string? Star,
        string? Moon,
        string? Secunda);
}
