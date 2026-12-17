using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SpeedTree;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.DayNight;

namespace BethesdaMultitool;

/// <summary>
///     Builds <see cref="WorldViewData" /> from either a <see cref="RecordCollection" /> (ESM)
///     or from a save file's changed forms.  All methods are pure computation with no UI dependencies.
/// </summary>
internal static class WorldMapOverlayBuilder
{
    /// <summary>Seeds the existing placement cache without computing a whole-world heightmap or navigation indexes.</summary>
    /// <param name="semantic">The same selected record view used to choose the capture cells.</param>
    /// <param name="world">The selected world's inherited water policy, also used by grass placement.</param>
    /// <param name="actors">
    ///     Physical actor winners from that record view, or null when the source has no eligible actor bases.
    ///     Null means no actor is drawn: every ACHR and ACRE bakes to nothing, as in the 3D view without a
    ///     catalog; placed geometry is unaffected.
    /// </param>
    /// <returns>A lazy cache with material, visibility and actor metadata installed before its first cell bake.</returns>
    internal static WorldRenderCache BuildCaptureCache(RecordCollection semantic, WorldspaceRecord world,
        WorldActorCatalog? actors)
    {
        ArgumentNullException.ThrowIfNull(semantic);
        ArgumentNullException.ThrowIfNull(world);
        var textureSets = BuildTextureSetIndex(semantic.TextureSets);
        var waters = WorldWaterCatalog.Create(semantic.Worldspaces, semantic.Game);
        var water = waters.Get(world.FormId);
        var (_, categories) = ObjectBoundsIndex.BuildCombined(semantic);
        return new WorldRenderCache
        {
            ActorCatalog = actors,
            CategoryIndex = categories,
            BendableSplineIndex = BuildBendableSplineIndex(semantic.BendableSplines),
            PackIns = PackInCatalog.Build(semantic),
            ProjectedDecals = semantic.ProjectedDecals,
            TextureSetIndex = textureSets,
            AlternateTextureIndex = BuildAlternateTextureIndex(semantic.AlternateTexturesByFormId, textureSets),
            MaterialSwapIndex = BuildMaterialSwapIndex(semantic.MaterialSwaps),
            BaseMaterialSwapIndex = semantic.BaseMaterialSwapFormIds,
            BaseColorRemapIndex = semantic.BaseColorRemapIndices,
            XespDisabledRefs = PlacedReferenceEnableStateResolver.ResolveXespDisabledRefs(PlacedRefIndex.Build(semantic.Cells)),
            LightIndex = BuildLightIndex(semantic.Lights),
            ExternalEmittanceIndex = ExternalEmittanceResolver.BuildIndex(semantic.Regions, semantic.Lights,
                BuildWeatherIndex(semantic.Weather)),
            LandTextureIndex = BuildLandTextureIndex(semantic.LandTextures),
            GrassIndex = BuildGrassIndex(semantic.Grasses),
            // Oblivion's grass reads a west or south neighbor's LAND for a candidate its jitter moved there (OB-GRASS).
            ExteriorCellsByGrid = semantic.Game == BethesdaGame.Oblivion
                ? WorldRenderCache.BuildExteriorCellIndex(semantic.Worldspaces)
                : null,
            Game = semantic.Game,
            // The same item-base set BuildFromRecords gives the 3D view (FO4-PRECOMBINE R6), so the capture hides
            // exactly the references the view hides.
            CombinedObjectItemBases = semantic.Game == BethesdaGame.Fallout4
                ? Fallout4CombinedObjectPolicy.BuildItemBaseIndex(semantic)
                : null,
            WaterCatalog = waters,
            WaterRecords = BuildWaterIndex(semantic.Water),
            WaterGame = semantic.Game,
            DefaultWaterHeight = water.Height,
            DefaultWaterRequiresCellHasWater = water.RequiresCellHasWater
        };
    }

    /// <summary>
    ///     Build full <see cref="WorldViewData" /> from a semantic record collection (ESM or DMP).
    /// </summary>
    public static WorldViewData BuildFromRecords(RecordCollection semantic, string? sourceFilePath)
    {
        var game = semantic.Game != BethesdaGame.Unknown ? semantic.Game : DetectGame(sourceFilePath);
        var waterCatalog = WorldWaterCatalog.Create(semantic.Worldspaces, game);

        var (weatherRecords, climateRecords) = WeatherRecords(semantic, game, sourceFilePath);

        var (boundsIndex, categoryIndex) = ObjectBoundsIndex.BuildCombined(semantic);
        var modelPathIndex = ObjectBoundsIndex.BuildModelPathIndex(semantic);

        var defaultWorld = semantic.Worldspaces.FirstOrDefault();
        var defaultWaterHeight = defaultWorld is { Cells.Count: > 0 }
            ? waterCatalog.Get(defaultWorld.FormId).Height : null;

        // Group map markers by worldspace using cell ownership (GRUP-based, not coordinates)
        var markersByWorldspace = GroupMarkersByWorldspace(semantic.Worldspaces, game, semantic.MapMarkers);

        // Find exterior cells with grid coords but no worldspace linkage (common in DMP files)
        var linkedCellFormIds = CollectLinkedCellFormIds(semantic.Worldspaces);

        var unlinkedExterior = semantic.Cells
            .Where(c => !c.IsInterior && c.GridX.HasValue && c.GridY.HasValue &&
                        !linkedCellFormIds.Contains(c.FormId))
            .ToList();

        // Collect map markers not assigned to any worldspace (common in DMP files)
        var linkedMarkerFormIds = new HashSet<uint>(
            markersByWorldspace.Values.SelectMany(m => m).Select(m => m.FormId));
        var unlinkedMarkers = semantic.MapMarkers
            .Where(m => !linkedMarkerFormIds.Contains(m.FormId))
            .ToList();

        // Build cell FormID lookup for navigation
        var cellByFormId = BuildCellByFormId(semantic.Cells);

        // One shared placement index (FormID -> ref + parent cell) serves the ref->cell and
        // ref->position lookups AND the XESP/day-night resolvers below — previously four separate
        // full-population dictionaries (5.1M entries each on FO76).
        var placedRefs = PlacedRefIndex.Build(semantic.Cells);

        // Build spawn resolution index
        var spawnIndex = SpawnResolutionIndex.Build(semantic);
        var usageIndex = FormUsageIndex.Build(semantic);
        var (moonPrimarySize, moonSecondarySize) = ComputeMoonSizes(semantic, game, sourceFilePath);
        var gameSettingsByEditorId = BuildGameSettingIndex(semantic.GameSettings);
        var textureSetsByFormId = BuildTextureSetIndex(semantic.TextureSets);
        var weathersByFormId = BuildWeatherIndex(weatherRecords);

        return new WorldViewData
        {
            Worldspaces = semantic.Worldspaces,
            WaterCatalog = waterCatalog,
            InteriorCells = semantic.Cells.Where(c => c.IsInterior).ToList(),
            UnlinkedExteriorCells = unlinkedExterior,
            UnlinkedMapMarkers = unlinkedMarkers,
            AllCells = semantic.Cells,
            XespDisabledRefs = PlacedReferenceEnableStateResolver.ResolveXespDisabledRefs(placedRefs),
            DayNightSchedule = DayNightRefSchedule.Build(
                semantic.Scripts, semantic.Cells, semantic.Activators, semantic.Lights, placedRefs),
            CellWorldSize = ResolveCellWorldSize(semantic.Cells),
            CellByFormId = cellByFormId,
            PlacedRefs = placedRefs,
            BoundsIndex = boundsIndex,
            ModelPathIndex = modelPathIndex,
            SpeedTreeLeafTextures = BuildSpeedTreeLeafTextures(semantic),
            SpeedTreeDimming = BuildSpeedTreeDimming(semantic),
            FlameForms = game == BethesdaGame.Oblivion ? OblivionFlameForms.Build(semantic) : null,
            CombinedObjectItemBases = game == BethesdaGame.Fallout4
                ? Fallout4CombinedObjectPolicy.BuildItemBaseIndex(semantic)
                : null,
            CategoryIndex = categoryIndex,
            Resolver = semantic.CreateResolver(),
            MapMarkers = semantic.MapMarkers,
            MarkersByWorldspace = markersByWorldspace,
            DefaultWaterHeight = defaultWaterHeight,
            DefaultHeightmap = HeightmapRenderer.CreateOverviewCache(defaultWorld?.Cells, defaultWaterHeight, waterCatalog),
            SourceFilePath = sourceFilePath,
            Game = game,
            GameSettingsByEditorId = gameSettingsByEditorId,
            MoonPrimaryHalfSizeFraction = moonPrimarySize,
            MoonSecondaryHalfSizeFraction = moonSecondarySize,
            SpawnIndex = spawnIndex,
            UsageIndex = usageIndex,
            DanglingRefs = DanglingRefAttributions.LoadDefault(),
            NavMeshesByCell = BuildNavMeshIndex(semantic.NavMeshes, semantic.Cells),
            LandTexturesByFormId = BuildLandTextureIndex(semantic.LandTextures),
            GrassesByFormId = BuildGrassIndex(semantic.Grasses),
            TextureSetsByFormId = textureSetsByFormId,
            BendableSplinesByFormId = BuildBendableSplineIndex(semantic.BendableSplines),
            PackIns = PackInCatalog.Build(semantic),
            ProjectedDecals = semantic.ProjectedDecals,
            AlternateTexturesByFormId = BuildAlternateTextureIndex(
                semantic.AlternateTexturesByFormId, textureSetsByFormId),
            MaterialSwapsByFormId = BuildMaterialSwapIndex(semantic.MaterialSwaps),
            BaseMaterialSwapsByFormId = semantic.BaseMaterialSwapFormIds,
            BaseColorRemapsByFormId = semantic.BaseColorRemapIndices,
            WatersByFormId = BuildWaterIndex(semantic.Water),
            Curves3DByFormId = BuildCurve3DIndex(semantic.Curves3D),
            WeatherGlobalValues = WeatherPreviewSelection.Applies(game) && game != BethesdaGame.Oblivion
                ? BuildWeatherGlobals(semantic.Globals) : new Dictionary<uint, float>(),
            WeathersByFormId = weathersByFormId,
            WeatherSettingsByFormId = BuildWeatherSettingsIndex(semantic.WeatherSettings),
            VolumetricLightingByFormId = BuildVolumetricLightingIndex(semantic.VolumetricLightingSettings),
            Fallout76VolumetricLightingByFormId = BuildFallout76VolumetricLightingIndex(
                semantic.Fallout76VolumetricLightingSettings),
            CloudFormsByFormId = BuildCloudFormIndex(semantic.CloudForms),
            AtmospheresByFormId = BuildAtmosphereIndex(semantic.Atmospheres),
            PlanetWorldspaceIndex = StarfieldPlanetWorldspaceIndex.Build(semantic.PlanetData),
            StarDataIndex = StarfieldStarDataIndex.Build(semantic.StarData),
            SunPresetsByFormId = BuildSunPresetIndex(semantic.SunPresets),
            RegionsByFormId = BuildRegionIndex(semantic.Regions),
            Tes3WeatherByRegion = MorrowindRegionWeather.BuildIndex(semantic.GenericRecords, game),
            RuntimeWeatherTransition = semantic.RuntimeWeatherTransition,
            ClimatesByFormId = BuildClimateIndex(climateRecords),
            ImageSpacesByFormId = BuildImageSpaceIndex(semantic.ImageSpaces),
            ImageSpaceModifiersByFormId = BuildImageSpaceModifierIndex(semantic.ImageSpaceModifiers),
            LightingTemplatesByFormId = BuildLightingTemplateIndex(semantic.LightingTemplates),
            LightsByFormId = BuildLightIndex(semantic.Lights),
            ExternalEmittanceSourcesByFormId = ExternalEmittanceResolver.BuildIndex(
                semantic.Regions, semantic.Lights, weathersByFormId),
            AllWeathers = BuildAllWeathers(weatherRecords)
        };
    }

    /// <summary>
    ///     Detects which Bethesda game a source file belongs to, for game-specific rendering (e.g. the
    ///     engine-default landscape texture). Delegates to the shared <see cref="GameDetector" />, which
    ///     does the structural plugin probe plus master-list/filename refinement.
    /// </summary>
    private static BethesdaGame DetectGame(string? sourceFilePath)
    {
        return GameDetector.DetectFromFile(sourceFilePath).Game;
    }

    // Moon-disc sizes for the loaded game, read from iMasserSize/iSecundaSize. Oblivion, FNV and Skyrim
    // Moon::Initialize implementations place their ±size billboard quad on a fixed 512-unit arm; FO4's
    // separate triangle family uses fSunXExtreme as its path radius. The profile owns that distinction so
    // the loaded GMST remains mod-aware without incorrectly coupling the classic arm to the sun path.
    private static (float? Primary, float? Secondary) ComputeMoonSizes(
        RecordCollection records, BethesdaGame game, string? sourcePath)
    {
        if (game == BethesdaGame.Morrowind)
        {
            var settings = MorrowindMoonIni.Read(MorrowindWeatherIni.TryReadInstallIni(sourcePath));
            return (settings.Masser / SkyMoonProfile.RotatedArmLength, settings.Secunda / SkyMoonProfile.RotatedArmLength);
        }

        int? GmstInt(string id)
        {
            return records.GameSettings
                .FirstOrDefault(g => string.Equals(g.EditorId, id, StringComparison.OrdinalIgnoreCase))?.IntValue;
        }

        float? GmstFloat(string id)
        {
            return records.GameSettings
                .FirstOrDefault(g => string.Equals(g.EditorId, id, StringComparison.OrdinalIgnoreCase))?.FloatValue;
        }

        var profile = SkyMoonProfile.ForGame(game);

        // Keep the existing 800-unit calibration only for unrecovered legacy families
        // when fSunXExtreme is absent. Recovered rotated arms ignore it; modern paths must fall back to
        // their profile rather than silently borrowing a classic radius.
        const float fallbackDomeRadius = 800f;
        var dome = GmstFloat("fSunXExtreme");
        if (dome is null && profile.PathFamily == MoonPathFamily.CalibratedTesOrbit)
        {
            dome = fallbackDomeRadius;
        }

        var masser = GmstInt("iMasserSize");
        var secunda = GmstInt("iSecundaSize");
        if (secunda is null && game != BethesdaGame.Oblivion && masser is int m)
        {
            secunda = (int)(m * 0.55f);
        }

        return (profile.HalfSizeFractionFromGmst(masser, dome),
            profile.HalfSizeFractionFromGmst(secunda, dome));
    }

    internal static Dictionary<string, GameSettingRecord> BuildGameSettingIndex(
        IReadOnlyList<GameSettingRecord> settings)
    {
        return GameSettingRegistry.BuildIndex(settings);
    }

    /// <summary>
    ///     Build <see cref="WorldViewData" /> from a save file, optionally enriched with a supplementary ESM.
    /// </summary>
    public static WorldViewData BuildFromSave(
        SaveFile save,
        RecordCollection? suppRecords,
        FormIdResolver resolver,
        string? supplementaryEsmPath)
    {
        var formIdArray = save.FormIdArray.ToArray();

        // Build save overlay markers from changed forms with positions
        var overlayMarkers = BuildSaveOverlayMarkers(save, formIdArray, resolver);

        // Player position
        (float X, float Y, float Z)? playerPos = save.PlayerLocation != null
            ? (save.PlayerLocation.PosX, save.PlayerLocation.PosY, save.PlayerLocation.PosZ)
            : null;

        if (suppRecords != null)
        {
            var weatherGlobals = new Dictionary<uint, float>();
            var weatherGame = suppRecords.Game == BethesdaGame.Unknown ? DetectGame(supplementaryEsmPath) : suppRecords.Game;
            if (WeatherPreviewSelection.Applies(weatherGame) && weatherGame != BethesdaGame.Oblivion)
            {
                weatherGlobals = BuildWeatherGlobals(suppRecords.Globals);
                foreach (var value in save.GlobalVariables)
                {
                    var id = value.RefId.ResolveFormId(formIdArray);
                    if (id != 0) weatherGlobals[id] = value.Value;
                }
            }

            return BuildFromSaveWithEsm(
                suppRecords, resolver, supplementaryEsmPath, overlayMarkers, playerPos, weatherGlobals);
        }

        // Minimal world data from save positions only (no terrain)
        return new WorldViewData
        {
            Worldspaces = [],
            InteriorCells = [],
            UnlinkedExteriorCells = [],
            UnlinkedMapMarkers = [],
            AllCells = [],
            CellByFormId = [],
            PlacedRefs = PlacedRefIndex.Empty,
            BoundsIndex = [],
            CategoryIndex = [],
            Resolver = resolver,
            MapMarkers = [],
            MarkersByWorldspace = [],
            UsageIndex = null,
            SaveOverlayMarkers = overlayMarkers,
            PlayerPosition = playerPos
        };
    }

    private static WorldViewData BuildFromSaveWithEsm(
        RecordCollection suppRecords,
        FormIdResolver resolver,
        string? supplementaryEsmPath,
        List<PlacedReference> overlayMarkers,
        (float X, float Y, float Z)? playerPos, IReadOnlyDictionary<uint, float> weatherGlobals)
    {
        var game = suppRecords.Game != BethesdaGame.Unknown ? suppRecords.Game : DetectGame(supplementaryEsmPath);
        var waterCatalog = WorldWaterCatalog.Create(suppRecords.Worldspaces, game);
        var (boundsIndex, categoryIndex) = ObjectBoundsIndex.BuildCombined(suppRecords);
        var modelPathIndex = ObjectBoundsIndex.BuildModelPathIndex(suppRecords);

        var defaultWorld = suppRecords.Worldspaces.FirstOrDefault();
        var defaultWaterHeight = defaultWorld is { Cells.Count: > 0 }
            ? waterCatalog.Get(defaultWorld.FormId).Height : null;

        var markersByWorldspace = GroupMarkersByWorldspace(suppRecords.Worldspaces, game, suppRecords.MapMarkers);
        var linkedCellFormIds = CollectLinkedCellFormIds(suppRecords.Worldspaces);

        var unlinkedExterior = suppRecords.Cells
            .Where(c => !c.IsInterior && c.GridX.HasValue && c.GridY.HasValue &&
                        !linkedCellFormIds.Contains(c.FormId))
            .ToList();

        var linkedMarkerFormIds = new HashSet<uint>(
            markersByWorldspace.Values.SelectMany(m => m).Select(m => m.FormId));
        var unlinkedMarkers = suppRecords.MapMarkers
            .Where(m => !linkedMarkerFormIds.Contains(m.FormId))
            .ToList();

        var cellByFormId = BuildCellByFormId(suppRecords.Cells);
        var placedRefs = PlacedRefIndex.Build(suppRecords.Cells);
        var spawnIndex = SpawnResolutionIndex.Build(suppRecords);
        var usageIndex = FormUsageIndex.Build(suppRecords);
        var (moonPrimarySize, moonSecondarySize) = ComputeMoonSizes(suppRecords, game, supplementaryEsmPath);
        var gameSettingsByEditorId = BuildGameSettingIndex(suppRecords.GameSettings);
        var textureSetsByFormId = BuildTextureSetIndex(suppRecords.TextureSets);
        var (weatherRecords, climateRecords) = WeatherRecords(suppRecords, game, supplementaryEsmPath);
        var weathersByFormId = BuildWeatherIndex(weatherRecords);

        return new WorldViewData
        {
            Worldspaces = suppRecords.Worldspaces,
            WaterCatalog = waterCatalog,
            InteriorCells = suppRecords.Cells.Where(c => c.IsInterior).ToList(),
            UnlinkedExteriorCells = unlinkedExterior,
            UnlinkedMapMarkers = unlinkedMarkers,
            AllCells = suppRecords.Cells,
            XespDisabledRefs = PlacedReferenceEnableStateResolver.ResolveXespDisabledRefs(placedRefs),
            CellWorldSize = ResolveCellWorldSize(suppRecords.Cells),
            CellByFormId = cellByFormId,
            PlacedRefs = placedRefs,
            BoundsIndex = boundsIndex,
            ModelPathIndex = modelPathIndex,
            SpeedTreeLeafTextures = BuildSpeedTreeLeafTextures(suppRecords),
            SpeedTreeDimming = BuildSpeedTreeDimming(suppRecords),
            FlameForms = game == BethesdaGame.Oblivion ? OblivionFlameForms.Build(suppRecords) : null,
            CombinedObjectItemBases = game == BethesdaGame.Fallout4
                ? Fallout4CombinedObjectPolicy.BuildItemBaseIndex(suppRecords)
                : null,
            CategoryIndex = categoryIndex,
            Resolver = resolver,
            MapMarkers = suppRecords.MapMarkers,
            MarkersByWorldspace = markersByWorldspace,
            DefaultWaterHeight = defaultWaterHeight,
            DefaultHeightmap = HeightmapRenderer.CreateOverviewCache(defaultWorld?.Cells, defaultWaterHeight, waterCatalog),
            SourceFilePath = supplementaryEsmPath,
            Game = game,
            GameSettingsByEditorId = gameSettingsByEditorId,
            MoonPrimaryHalfSizeFraction = moonPrimarySize,
            MoonSecondaryHalfSizeFraction = moonSecondarySize,
            SpawnIndex = spawnIndex,
            UsageIndex = usageIndex,
            SaveOverlayMarkers = overlayMarkers,
            PlayerPosition = playerPos,
            DanglingRefs = DanglingRefAttributions.LoadDefault(),
            NavMeshesByCell = BuildNavMeshIndex(suppRecords.NavMeshes, suppRecords.Cells),
            LandTexturesByFormId = BuildLandTextureIndex(suppRecords.LandTextures),
            GrassesByFormId = BuildGrassIndex(suppRecords.Grasses),
            TextureSetsByFormId = textureSetsByFormId,
            BendableSplinesByFormId = BuildBendableSplineIndex(suppRecords.BendableSplines),
            PackIns = PackInCatalog.Build(suppRecords),
            ProjectedDecals = suppRecords.ProjectedDecals,
            AlternateTexturesByFormId = BuildAlternateTextureIndex(
                suppRecords.AlternateTexturesByFormId, textureSetsByFormId),
            MaterialSwapsByFormId = BuildMaterialSwapIndex(suppRecords.MaterialSwaps),
            BaseMaterialSwapsByFormId = suppRecords.BaseMaterialSwapFormIds,
            BaseColorRemapsByFormId = suppRecords.BaseColorRemapIndices,
            WatersByFormId = BuildWaterIndex(suppRecords.Water),
            Curves3DByFormId = BuildCurve3DIndex(suppRecords.Curves3D),
            WeatherGlobalValues = weatherGlobals,
            WeathersByFormId = weathersByFormId,
            WeatherSettingsByFormId = BuildWeatherSettingsIndex(suppRecords.WeatherSettings),
            VolumetricLightingByFormId = BuildVolumetricLightingIndex(suppRecords.VolumetricLightingSettings),
            Fallout76VolumetricLightingByFormId = BuildFallout76VolumetricLightingIndex(
                suppRecords.Fallout76VolumetricLightingSettings),
            CloudFormsByFormId = BuildCloudFormIndex(suppRecords.CloudForms),
            AtmospheresByFormId = BuildAtmosphereIndex(suppRecords.Atmospheres),
            PlanetWorldspaceIndex = StarfieldPlanetWorldspaceIndex.Build(suppRecords.PlanetData),
            StarDataIndex = StarfieldStarDataIndex.Build(suppRecords.StarData),
            SunPresetsByFormId = BuildSunPresetIndex(suppRecords.SunPresets),
            RegionsByFormId = BuildRegionIndex(suppRecords.Regions),
            Tes3WeatherByRegion = MorrowindRegionWeather.BuildIndex(suppRecords.GenericRecords, game),
            RuntimeWeatherTransition = suppRecords.RuntimeWeatherTransition,
            ClimatesByFormId = BuildClimateIndex(climateRecords),
            ImageSpacesByFormId = BuildImageSpaceIndex(suppRecords.ImageSpaces),
            ImageSpaceModifiersByFormId = BuildImageSpaceModifierIndex(suppRecords.ImageSpaceModifiers),
            LightingTemplatesByFormId = BuildLightingTemplateIndex(suppRecords.LightingTemplates),
            LightsByFormId = BuildLightIndex(suppRecords.Lights),
            ExternalEmittanceSourcesByFormId = ExternalEmittanceResolver.BuildIndex(
                suppRecords.Regions, suppRecords.Lights, weathersByFormId),
            AllWeathers = BuildAllWeathers(weatherRecords)
        };
    }

    /// <summary>
    ///     Map each SpeedTree <c>.spt</c> archive path → the leaf atlas the engine actually applies: the
    ///     <c>TREE</c> record's <c>ICON</c> field (the `.spt`'s own leaf material is a dev-era path that
    ///     often never shipped — e.g. WhiteOak's `treewoakleaves01b` vs the shipped `WhiteOakLeaves01.dds`).
    ///     <see cref="SpeedTreeRecordSource" /> walks BOTH the typed <c>Trees</c> list (FNV/FO3) and the
    ///     generic records (bare schema-driven collections and fixtures); scanning only one drops valid trees.
    /// </summary>
    private static Dictionary<string, string> BuildSpeedTreeLeafTextures(RecordCollection semantic)
    {
        return SpeedTreeRecordSource.BuildLeafTextureMap(semantic);
    }

    /// <summary>
    ///     Map each SpeedTree <c>.spt</c> archive path → the TREE record's CNAM dimming pair — the engine's
    ///     canopy-depth darkening inputs (<c>CSpeedTreeRT::Set{Leaf,Branch}DimmingScalar</c>, applied per
    ///     tree before Compute). Without these the generator falls back to the <c>.spt</c>'s token-3010
    ///     leaf default and neutral bark.
    /// </summary>
    private static Dictionary<string, SpeedTreeDimming> BuildSpeedTreeDimming(RecordCollection semantic)
    {
        return SpeedTreeRecordSource.BuildDimmingMap(semantic);
    }

    private static Dictionary<uint, List<NavMeshRecord>> BuildNavMeshIndex(
        List<NavMeshRecord> navMeshes, List<CellRecord> cells)
    {
        // Skyrim EXTERIOR navmeshes (NVNM) identify their cell by worldspace + grid, not a direct cell
        // FormID. Build a (worldspace, gridX, gridY) → cell FormID lookup so they can be keyed by cell
        // like every other game; interior navmeshes already carry a CellFormID.
        Dictionary<(uint Worldspace, int X, int Y), uint>? exteriorCells = null;
        foreach (var c in cells)
        {
            if (c.WorldspaceFormId is { } ws and not 0 && c.GridX is { } gx && c.GridY is { } gy)
            {
                (exteriorCells ??= new Dictionary<(uint, int, int), uint>()).TryAdd((ws, gx, gy), c.FormId);
            }
        }

        var dict = new Dictionary<uint, List<NavMeshRecord>>();
        foreach (var nm in navMeshes)
        {
            var cellFormId = nm.CellFormId;
            if (cellFormId == 0 && nm.WorldspaceFormId != 0 && nm.GridX is { } ngx && nm.GridY is { } ngy &&
                exteriorCells is not null &&
                exteriorCells.TryGetValue((nm.WorldspaceFormId, ngx, ngy), out var resolved))
            {
                cellFormId = resolved;
            }

            if (cellFormId == 0) continue;
            if (!dict.TryGetValue(cellFormId, out var list))
            {
                list = new List<NavMeshRecord>();
                dict[cellFormId] = list;
            }

            list.Add(nm);
        }

        return dict;
    }

    private static Dictionary<uint, LandscapeTextureRecord> BuildLandTextureIndex(
        List<LandscapeTextureRecord> records)
    {
        var dict = new Dictionary<uint, LandscapeTextureRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    private static Dictionary<uint, GrassRecord> BuildGrassIndex(List<GrassRecord> records)
    {
        var dict = new Dictionary<uint, GrassRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    private static Dictionary<uint, TextureSetRecord> BuildTextureSetIndex(
        List<TextureSetRecord> records)
    {
        var dict = new Dictionary<uint, TextureSetRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    /// <summary>
    ///     Resolves each base record's raw <c>MODS</c> entries (shape → TXST FormID) into an
    ///     <see cref="AlternateTextureSet" /> keyed by base FormID, by looking each TXST FormID up in
    ///     <paramref name="textureSets" /> and taking its diffuse/normal slots. Paths are canonicalized
    ///     with <see cref="NifTexturePathUtility.Normalize" /> so a TXST's data-relative path resolves
    ///     through the same texture cache as a NIF-embedded path. Entries whose TXST is unresolved or has
    ///     no diffuse/normal are skipped; base objects left with nothing to override are omitted.
    /// </summary>
    private static Dictionary<uint, AlternateTextureSet> BuildAlternateTextureIndex(
        IReadOnlyDictionary<uint, IReadOnlyList<AlternateTextureEntry>> entriesByFormId,
        Dictionary<uint, TextureSetRecord> textureSets)
    {
        var dict = new Dictionary<uint, AlternateTextureSet>();
        if (entriesByFormId.Count == 0)
        {
            return dict;
        }

        foreach (var (baseFormId, entries) in entriesByFormId)
        {
            var overrides = new Dictionary<string, ShapeTextureOverride>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                if (!textureSets.TryGetValue(entry.TextureSetFormId, out var txst))
                {
                    continue;
                }

                var diffuse = string.IsNullOrEmpty(txst.DiffuseTexture)
                    ? null
                    : NifTexturePathUtility.Normalize(txst.DiffuseTexture);
                var normal = string.IsNullOrEmpty(txst.NormalTexture)
                    ? null
                    : NifTexturePathUtility.Normalize(txst.NormalTexture);

                if (diffuse is null && normal is null)
                {
                    continue;
                }

                // Later MODS entries for the same shape win (engine applies the array in order).
                overrides[entry.ShapeName] = new ShapeTextureOverride(
                    diffuse, normal, entry.TextureSetFormId, entry.Index);
            }

            if (AlternateTextureSet.Create(overrides) is { } set)
            {
                dict[baseFormId] = set;
            }
        }

        return dict;
    }

    /// <summary>
    ///     Indexes each MSWP record's swap table by its FormID for the placement
    ///     bake (REFR <c>XMSP</c> → swaps). Records with no effective pairs are omitted so the bake's
    ///     "has a swap" check stays a plain dictionary hit.
    /// </summary>
    private static Dictionary<uint, MaterialSwapTable> BuildMaterialSwapIndex(
        List<MaterialSwapRecord> records)
    {
        var dict = new Dictionary<uint, MaterialSwapTable>(records.Count);
        foreach (var r in records)
        {
            if (!dict.ContainsKey(r.FormId) && r.CreateTable() is { } table)
            {
                dict.Add(r.FormId, table);
            }
        }

        return dict;
    }

    private static Dictionary<uint, WaterRecord> BuildWaterIndex(List<WaterRecord> records)
    {
        var dict = new Dictionary<uint, WaterRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    private static Dictionary<uint, BendableSplineRecord> BuildBendableSplineIndex(
        List<BendableSplineRecord> records)
    {
        var dict = new Dictionary<uint, BendableSplineRecord>(records.Count);
        foreach (var record in records)
        {
            dict.TryAdd(record.FormId, record);
        }

        return dict;
    }

    private static Dictionary<uint, StarfieldCurve3DRecord> BuildCurve3DIndex(
        List<StarfieldCurve3DRecord> records)
    {
        var dict = new Dictionary<uint, StarfieldCurve3DRecord>(records.Count);
        foreach (var record in records)
        {
            dict.TryAdd(record.FormId, record);
        }

        return dict;
    }

    private static Dictionary<uint, float> BuildWeatherGlobals(List<GlobalRecord> records)
    {
        var values = new Dictionary<uint, float>(records.Count);
        foreach (var record in records) values.TryAdd(record.FormId, record.Value);
        return values;
    }

    private static Dictionary<uint, WeatherRecord> BuildWeatherIndex(List<WeatherRecord> records)
    {
        var dict = new Dictionary<uint, WeatherRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    private static Dictionary<uint, StarfieldWeatherSettingsRecord> BuildWeatherSettingsIndex(
        List<StarfieldWeatherSettingsRecord> records)
    {
        var dict = new Dictionary<uint, StarfieldWeatherSettingsRecord>(records.Count);
        foreach (var record in records)
        {
            dict.TryAdd(record.FormId, record);
        }

        return dict;
    }

    private static Dictionary<uint, StarfieldVolumetricLightingRecord> BuildVolumetricLightingIndex(
        List<StarfieldVolumetricLightingRecord> records)
    {
        var dict = new Dictionary<uint, StarfieldVolumetricLightingRecord>(records.Count);
        foreach (var record in records)
        {
            dict.TryAdd(record.FormId, record);
        }

        return dict;
    }

    private static Dictionary<uint, Fallout76VolumetricLightingRecord> BuildFallout76VolumetricLightingIndex(
        List<Fallout76VolumetricLightingRecord> records)
    {
        var dict = new Dictionary<uint, Fallout76VolumetricLightingRecord>(records.Count);
        foreach (var record in records)
        {
            dict.TryAdd(record.FormId, record);
        }

        return dict;
    }

    private static Dictionary<uint, StarfieldCloudFormRecord> BuildCloudFormIndex(
        List<StarfieldCloudFormRecord> records)
    {
        var dict = new Dictionary<uint, StarfieldCloudFormRecord>(records.Count);
        foreach (var record in records)
        {
            dict.TryAdd(record.FormId, record);
        }

        return dict;
    }

    private static Dictionary<uint, StarfieldAtmosphereRecord> BuildAtmosphereIndex(
        List<StarfieldAtmosphereRecord> records)
    {
        var dict = new Dictionary<uint, StarfieldAtmosphereRecord>(records.Count);
        foreach (var record in records)
        {
            dict.TryAdd(record.FormId, record);
        }

        return dict;
    }

    private static Dictionary<uint, StarfieldSunPresetRecord> BuildSunPresetIndex(
        List<StarfieldSunPresetRecord> records)
    {
        var dict = new Dictionary<uint, StarfieldSunPresetRecord>(records.Count);
        foreach (var record in records)
        {
            dict.TryAdd(record.FormId, record);
        }

        return dict;
    }

    private static (List<WeatherRecord>, List<ClimateRecord>) WeatherRecords(
        RecordCollection records, BethesdaGame game, string? sourceFilePath)
    {
        if (game != BethesdaGame.Morrowind || records.Weather.Count != 0)
            return (records.Weather, records.Climate);
        var (weathers, climate) = MorrowindWeatherIni.SynthesizeFromInstall(sourceFilePath);
        return (weathers, [climate]);
    }

    private static Dictionary<uint, RegionRecord> BuildRegionIndex(List<RegionRecord> records)
    {
        var dict = new Dictionary<uint, RegionRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    private static Dictionary<uint, ClimateRecord> BuildClimateIndex(List<ClimateRecord> records)
    {
        var dict = new Dictionary<uint, ClimateRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    private static Dictionary<uint, LightingTemplateRecord> BuildLightingTemplateIndex(
        List<LightingTemplateRecord> records)
    {
        var dict = new Dictionary<uint, LightingTemplateRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    private static Dictionary<uint, LightRecord> BuildLightIndex(List<LightRecord> records)
    {
        var dict = new Dictionary<uint, LightRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    private static Dictionary<uint, ImageSpaceRecord> BuildImageSpaceIndex(List<ImageSpaceRecord> records)
    {
        var dict = new Dictionary<uint, ImageSpaceRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    private static Dictionary<uint, ImageSpaceModifierRecord> BuildImageSpaceModifierIndex(
        List<ImageSpaceModifierRecord> records)
    {
        var dict = new Dictionary<uint, ImageSpaceModifierRecord>(records.Count);
        foreach (var r in records)
        {
            dict.TryAdd(r.FormId, r);
        }

        return dict;
    }

    private static List<WeatherRecord> BuildAllWeathers(List<WeatherRecord> records)
    {
        return records.OrderBy(r => r.EditorId ?? $"0x{r.FormId:X8}", StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<PlacedReference> BuildSaveOverlayMarkers(
        SaveFile save, uint[] formIdArray, FormIdResolver resolver)
    {
        var overlayMarkers = new List<PlacedReference>();
        foreach (var form in save.ChangedForms)
        {
            if (form.Initial == null) continue;
            if (form.ChangeType is not (0 or 1 or 2)) continue; // REFR, ACHR, ACRE only

            var resolvedFormId = form.RefId.ResolveFormId(formIdArray);
            var recordType = form.ChangeType switch
            {
                0 => "REFR",
                1 => "ACHR",
                2 => "ACRE",
                _ => "REFR"
            };

            overlayMarkers.Add(new PlacedReference
            {
                FormId = resolvedFormId,
                BaseFormId = resolver.GetBaseFormId(resolvedFormId) ?? resolvedFormId,
                BaseEditorId = resolver.GetBestNameWithRefChain(resolvedFormId),
                RecordType = recordType,
                X = form.Initial.PosX,
                Y = form.Initial.PosY,
                Z = form.Initial.PosZ,
                RotX = form.Initial.RotX,
                RotY = form.Initial.RotY,
                RotZ = form.Initial.RotZ
            });
        }

        return overlayMarkers;
    }

    // -- Shared helpers for both ESM and save+ESM paths --

    // Group map markers by owning worldspace, folding in markers inherited from child worldspaces
    // (FO3+ "Use Map Data" flag, or the bare WNAM chain on TES4-era games), and Morrowind's places, which
    // no cell holds. Pure record computation, so it lives in Core (WorldspaceMarkerGrouping) where it is
    // headless-unit-testable; this builder just delegates.
    private static Dictionary<uint, List<PlacedReference>> GroupMarkersByWorldspace(
        List<WorldspaceRecord> worldspaces, BethesdaGame game, List<PlacedReference> mapMarkers)
    {
        return WorldspaceMarkerGrouping.GroupByWorldspace(worldspaces, game, mapMarkers);
    }

    private static HashSet<uint> CollectLinkedCellFormIds(List<WorldspaceRecord> worldspaces)
    {
        var linkedCellFormIds = new HashSet<uint>();
        foreach (var ws in worldspaces)
        {
            foreach (var cell in ws.Cells)
            {
                linkedCellFormIds.Add(cell.FormId);
            }
        }

        return linkedCellFormIds;
    }

    /// <summary>
    ///     The worldspace's exterior cell-edge size in world units. All cells of one worldspace share
    ///     it, so the first cell that declares a non-default <see cref="CellRecord.CellWorldSize" />
    ///     (8192 for Morrowind) wins; everything else falls back to the Fallout-family 4096.
    /// </summary>
    private static float ResolveCellWorldSize(IEnumerable<CellRecord> cells)
    {
        foreach (var cell in cells)
        {
            if (cell.CellWorldSize > 0f)
            {
                return cell.CellWorldSize;
            }
        }

        return WorldGridConstants.CellSize;
    }

    private static Dictionary<uint, CellRecord> BuildCellByFormId(List<CellRecord> cells)
    {
        var cellByFormId = new Dictionary<uint, CellRecord>();
        foreach (var cell in cells)
        {
            cellByFormId.TryAdd(cell.FormId, cell);
        }

        return cellByFormId;
    }
}
