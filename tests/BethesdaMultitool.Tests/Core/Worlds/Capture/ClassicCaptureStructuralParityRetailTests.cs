using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     The classic capture parity gate's structural half (plan slice B15): for one entry per classic 3D game, what the
///     capture route's receipt records must equal what the Explore route composes, field by field and exactly.
/// </summary>
/// <remarks>
///     <para>
///         The Explore route is run here, in process: the install opened as Explore opens it
///         (<see cref="ClassicGameLocator.DetectFromDirectory" /> on the install root, then
///         <see cref="ClassicWorldAdapters.TryOpen" />), the catalog and the entry's scene loaded through the world source,
///         and the scene composed as the Shared presenter's composer composes it at the presenter's defaults
///         (<c>WorldSceneModelComposer.ComposeAsync</c>, internal to Shared and restated here from its source: the plan
///         with the disabled, helper and level-of-detail states excluded and at most 4,096 placements; each model loaded
///         once and lowered by <see cref="WorldSceneLayerLowering" /> then <see cref="WorldSceneSourceLowering" />, its
///         palette light streams restored (<see cref="WorldScenePaletteLightStreams.Restore" />); one placement per planned
///         placement whose model loaded, named by <see cref="WorldScenePlacementName.Format" />;
///         <see cref="ModelSceneComposer.Compose" /> over the document's units;
///         <see cref="WorldSceneCompositionMap.Create" />), with the layer sets the adapter opens its
///         scenes with turned off (<see cref="ClassicWorldSource.HiddenLayerSets" />), as Explore &gt; Maps tells its
///         presenter and the capture route joins them to its request. The capture route is the Windows build's
///         <c>render classic-world</c>, run as a child process (owner decision OD-8: exe-level receipts; this project
///         targets net10.0 only). Its receipt must record the same catalog, entry, document facts, composition counts, per
///         model counts, layer-set decisions, source-form lowering counts and composed counts, and the same palette light
///         programs and environments (digests from the Explore route's own source registry): Redguard START's terrain,
///         Arena START.MIF (an interior, lit by ACD.EXE's light since palette light slice 2), Battlespire L1's level
///         (palette light adoption 7.4), Shadowkey azra's terrain (6r51.app's vertex light, adoption 7.3) and the
///         Stormhold and Dawnstar maps (the derived D9 fade, <c>bmt.travels.distance-fade</c>) are the lit worlds, every
///         other gate entry draws no program.
///     </para>
///     <para>
///         The comparison needs no GPU, but the receipt only exists after a native capture, which creates a Direct3D 12
///         device, so this runs under <c>RUN_BUCKET_B=1</c> and <c>RUN_GPU_TESTS=1</c> together, and skips with its reason
///         when the Windows build is absent or stale. The capture is small (640 x 360): no structural fact depends on the
///         size. The fresh capture is also compared with itself through the gate's comparer, which proves on real pixels
///         that the repository's PNG decoder reproduces the receipt's rgbaSha256 and that the mirrored control
///         discriminates. <see cref="ClassicCaptureReceiptChecksTests" /> shows the checks can fail.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
public sealed class ClassicCaptureStructuralParityRetailTests
{
    /// <summary>The Shared presenter's excluded states (NativeWorldScenePresenterOptions defaults).</summary>
    private const WorldElementStates PresenterExcludedStates =
        WorldElementStates.Disabled | WorldElementStates.Helper | WorldElementStates.LodStandIn;

    private const string CaptureSize = "640x360";

    private static readonly TimeSpan CaptureTimeout = TimeSpan.FromMinutes(20);

    [Theory]
    [Trait("Category", TestCategories.BucketB)]
    [Trait("Category", TestCategories.Gpu)]
    [InlineData("arena")]
    [InlineData("daggerfall")]
    [InlineData("battlespire")]
    [InlineData("redguard")]
    [InlineData("shadowkey")]
    [InlineData("oblivion-psp")]
    // BEGIN bos-map-layers gate entries
    [InlineData("bos-ps2")]
    [InlineData("bos-xbox")]
    // END bos-map-layers gate entries
    // BEGIN travels-3d gate entries
    [InlineData("stormhold")]
    [InlineData("dawnstar")]
    // END travels-3d gate entries
    public async Task TheCaptureReceiptRecordsTheExploreRouteComposition(string game)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        GpuTestGuard.SkipUnlessEnabled();
        var gate = GateEntry.For(game);
        var dataRoot = gate.DataRoot();
        Assert.SkipWhen(dataRoot is null, RealAssetPaths.SkipMessage(gate.Title));
        var (executable, skipReason) = WindowsCaptureExe.Locate();
        Assert.SkipWhen(executable is null, skipReason);
        var token = TestContext.Current.CancellationToken;
        var detected = ClassicGameLocator.DetectRootForFile(Path.Combine(dataRoot, "_"));
        Assert.True(detected.HasValue, "No classic install was detected at or above " + dataRoot);
        var (profile, installRoot) = detected.Value;
        Assert.Equal(gate.Game, profile.Game);
        Assert.Same(profile, ClassicGameLocator.DetectFromDirectory(installRoot));

        using var directory = CliExeRunner.CreateTempDirectory();
        var png = Path.Combine(directory.Path, game + ".png");
        var run = await WindowsCaptureExe.RunAsync(executable,
            ["render", "classic-world", installRoot, "-e", gate.EntryId, "-o", png, "--size", CaptureSize],
            CaptureTimeout, directory.Path, token);
        Assert.True(run.ExitCode == 0, run.Describe());

        await using var source = ClassicWorldAdapters.TryOpen(profile, installRoot, 1);
        Assert.NotNull(source);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(gate.EntryId, out var entry), gate.EntryId);
        var presentation = await source.LoadSceneAsync(entry, token);
        Assert.NotNull(presentation);
        var composition = await ExploreComposition.ComposeAsync(presentation, source.HiddenLayerSets, token);

        using var receipt = JsonDocument.Parse(
            await File.ReadAllBytesAsync(ClassicCaptureImage.ReceiptPathFor(png), token));
        var checks = new ClassicCaptureReceiptChecks(receipt.RootElement);
        ExpectInstall(checks, profile, installRoot);
        ExpectCatalog(checks, catalog, entry);
        ExpectDocument(checks, presentation.Document);
        ExpectRequestFraming(checks, presentation.Document);
        ExpectComposition(checks, composition);
        ExpectComposed(checks, composition.Map.Document);
        ExpectPaletteLight(checks, composition.Map.Document, source.PaletteLights,
            gate.Game is BethesdaGame.Redguard or BethesdaGame.Arena or BethesdaGame.Battlespire or
                BethesdaGame.Shadowkey or BethesdaGame.Stormhold or BethesdaGame.Dawnstar);
        Assert.Empty(checks.Mismatches);

        var image = await ClassicCaptureImage.LoadAsync(png, token);
        var self = ClassicCaptureComparer.Compare(image, image, ClassicCaptureTolerance.Gate);
        Assert.True(self.Verdict == ClassicCaptureVerdict.Pass && self.Exact,
            ClassicCaptureComparisonReport.Summarize(self));
    }

    private static void ExpectInstall(ClassicCaptureReceiptChecks checks, GameProfile profile, string installRoot)
    {
        checks.ExpectString("schema", ClassicCaptureReceipt.Schema);
        checks.ExpectString("profile", profile.Game.ToString());
        checks.ExpectString("worldDimensions", profile.WorldDimensions.ToString());
        checks.ExpectString("dataRoot", installRoot);
        checks.ExpectString("installRoot", installRoot);
        checks.ExpectBoolean("installDetected", true);
        checks.ExpectString("captureState", "completed");
    }

    private static void ExpectCatalog(ClassicCaptureReceiptChecks checks, WorldCatalog catalog, WorldEntry entry)
    {
        checks.ExpectInteger("catalog.groups", catalog.Groups.Count);
        checks.ExpectInteger("catalog.entries", catalog.Entries.Count);
        checks.ExpectInteger("catalog.sceneEntries", catalog.Entries.Count(static candidate => candidate.HasScene3D));
        checks.ExpectString("entry.id", entry.Id);
        checks.ExpectString("entry.label", entry.Label);
        checks.ExpectString("entry.kind", entry.Kind.ToString());
        checks.ExpectString("entry.detail", entry.Detail);
        checks.ExpectString("entry.groupId", entry.GroupId);
        checks.ExpectString("entry.parentId", entry.ParentId);
        checks.ExpectBoolean("entry.hasMap2D", entry.HasMap2D);
        checks.ExpectBoolean("entry.hasScene3D", entry.HasScene3D);
        if (entry.ContentCount is { } count) checks.ExpectInteger("entry.contentCount", count);
        else checks.ExpectAbsent("entry.contentCount");
        var groups = catalog.GetGroupPath(entry.Id);
        checks.ExpectCount("entry.groupPath", groups.Count);
        for (var index = 0; index < groups.Count; index++)
            checks.ExpectString(Element("entry.groupPath", index), groups[index].Id);
    }

    private static void ExpectDocument(ClassicCaptureReceiptChecks checks, WorldSceneDocument document)
    {
        checks.ExpectInteger("document.instances", document.Instances.Count);
        checks.ExpectInteger("document.billboards", document.Billboards.Count);
        checks.ExpectInteger("document.lights", document.Lights.Count);
        checks.ExpectInteger("document.waterPlanes", document.WaterPlanes.Count);
        checks.ExpectBoolean("document.streamsChunks", document.ChunkSource is not null);
        checks.ExpectBoolean("document.hasStartPose", document.StartPose is not null);
        checks.ExpectBoolean("document.hasCollision", document.Collision is not null);
        checks.ExpectBoolean("document.canWalk", document.CanWalk);
        checks.ExpectBoolean("document.hasMotionOptions", document.MotionOptions is not null);
        checks.ExpectInteger("document.legendCategories", document.Legend.Categories.Count);
        checks.ExpectVector("document.worldUp", document.WorldUp);
        if (document.MapPlaneNormal is { } normal) checks.ExpectVector("document.mapPlaneNormal", normal);
        else checks.ExpectAbsent("document.mapPlaneNormal");
        checks.ExpectString("document.coordinates.worldId", document.Coordinates.WorldId);
        checks.ExpectString("document.coordinates.cellId", document.Coordinates.CellId);
        checks.ExpectString("document.coordinates.units", document.Coordinates.Units);
        checks.ExpectBoolean("document.coordinates.hasWorldMapping", document.Coordinates.HasWorldMapping);
        ExpectUnits(checks, "document.units", document.Units);
        checks.ExpectVector("document.bounds.minimum", document.Bounds.Minimum);
        checks.ExpectVector("document.bounds.maximum", document.Bounds.Maximum);
        checks.ExpectVector("document.bounds.center", document.Bounds.Center);
        checks.ExpectDouble("document.bounds.radius", document.Bounds.Radius);
    }

    /// <summary>Checks the actual request against the source document and Shared's integer fitted viewport.</summary>
    /// <param name="checks">The native writer's receipt assertions.</param>
    /// <param name="document">The same entry's source-declared default framing.</param>
    private static void ExpectRequestFraming(ClassicCaptureReceiptChecks checks, WorldSceneDocument document)
    {
        var preferred = document.PreferredAspectRatio;
        var framing = SceneViewportFraming.Resolve(640, 360, preferred);
        checks.ExpectString(ClassicCaptureReceipt.FramingPolicyPath,
            preferred.HasValue ? ClassicCaptureReceipt.SourceAspectPolicy : ClassicCaptureReceipt.FillPolicy);
        if (preferred is { } aspect)
        {
            checks.ExpectDouble(ClassicCaptureReceipt.PreferredAspectRatioPath, aspect);
        }
        else
        {
            checks.ExpectString(ClassicCaptureReceipt.PreferredAspectRatioPath, null);
        }
        checks.ExpectSingle(ClassicCaptureReceipt.AspectRatioPath, framing.AspectRatio);
    }

    private static void ExpectComposition(ClassicCaptureReceiptChecks checks, ExploreComposition composition)
    {
        var plan = composition.Plan;
        var map = composition.Map;
        checks.ExpectString("composition.excludedStates", PresenterExcludedStates.ToString());
        checks.ExpectInteger("composition.maximumPlacements", WorldSceneCompositionPlan.DefaultMaximumPlacements);
        checks.ExpectBoolean("composition.pointSampledTextures", false);
        // The adapter's default-off sets, in its order (the request names none); which sets a game hides is the
        // adapter's to say, never this test's.
        checks.ExpectCount("composition.hiddenLayerSets", composition.HiddenLayerSets.Count);
        for (var index = 0; index < composition.HiddenLayerSets.Count; index++)
            checks.ExpectString(Element("composition.hiddenLayerSets", index), composition.HiddenLayerSets[index]);
        checks.ExpectString("composition.states", plan.States.ToString());
        checks.ExpectInteger("composition.candidateCount", plan.CandidateCount);
        checks.ExpectInteger("composition.excludedCount", plan.ExcludedCount);
        checks.ExpectInteger("composition.plannedPlacements", plan.PlacementCount);
        checks.ExpectInteger("composition.composedPlacements", map.PlacementCount);
        checks.ExpectInteger("composition.missingModels", composition.MissingCount);
        checks.ExpectInteger("composition.distinctModels", plan.ModelKeys.Count);
        checks.ExpectInteger("composition.loadedModels",
            composition.Models.Count(static model => model.Model is not null));
        checks.ExpectInteger("composition.selectableElements", map.SelectableElementIds.Count);
        checks.ExpectInteger("composition.pickOccurrences", map.PickOccurrenceCount);
        checks.ExpectCount("composition.models", composition.Models.Count);
        for (var index = 0; index < composition.Models.Count; index++)
            ExpectModel(checks, Element("composition.models", index), composition.Models[index]);
    }

    private static void ExpectModel(ClassicCaptureReceiptChecks checks, string path, ExploreModel load)
    {
        checks.ExpectString(path + ".key", load.Key);
        checks.ExpectBoolean(path + ".loaded", load.Model is not null);
        if (load.Model is { } model)
        {
            checks.ExpectString(path + ".name", model.Name);
            checks.ExpectString(path + ".sourceFormat", model.SourceFormat);
            checks.ExpectInteger(path + ".nodes", model.Nodes.Count);
            checks.ExpectInteger(path + ".meshes", model.Meshes.Count);
            checks.ExpectInteger(path + ".materials", model.Materials.Count);
            checks.ExpectInteger(path + ".images", model.Images.Count);
            checks.ExpectInteger(path + ".animations", model.Animations.Count);
        }

        if (load.Layers is { IsLowered: true } layers) ExpectLayerSets(checks, path + ".layerSets", layers);
        else checks.ExpectAbsent(path + ".layerSets");
        if (load.Sources is { IsLowered: true } sources) ExpectSourceForms(checks, path + ".sourceForms", sources);
        else checks.ExpectAbsent(path + ".sourceForms");
    }

    private static void ExpectLayerSets(ClassicCaptureReceiptChecks checks, string path,
        WorldSceneLayerLowering layers)
    {
        checks.ExpectInteger(path + ".sets", layers.SetCount);
        checks.ExpectInteger(path + ".drawnSets", layers.DrawnSetCount);
        checks.ExpectInteger(path + ".hiddenSets", layers.HiddenSetCount);
        checks.ExpectInteger(path + ".suppressedNodes", layers.HiddenNodeCount);
        checks.ExpectCount(path + ".decisions", layers.Sets.Count);
        for (var index = 0; index < layers.Sets.Count; index++)
        {
            var set = layers.Sets[index];
            var decision = Element(path + ".decisions", index);
            checks.ExpectString(decision + ".id", set.Id);
            checks.ExpectBoolean(decision + ".defaultOn", set.DefaultOn);
            checks.ExpectBoolean(decision + ".drawn", set.IsDrawn);
            if (set.IsViewerHidden) checks.ExpectBoolean(decision + ".turnedOff", true);
            else checks.ExpectAbsent(decision + ".turnedOff");
            checks.ExpectInteger(decision + ".members", set.MemberCount);
            if (set.ExclusiveGroup is { } group) checks.ExpectString(decision + ".exclusiveGroup", group);
            else checks.ExpectAbsent(decision + ".exclusiveGroup");
        }
    }

    private static void ExpectSourceForms(ClassicCaptureReceiptChecks checks, string path,
        WorldSceneSourceLowering sources)
    {
        checks.ExpectInteger(path + ".primitives", sources.LoweredPrimitiveCount);
        checks.ExpectInteger(path + ".normalProvenance", sources.NormalProvenanceCount);
        checks.ExpectInteger(path + ".faceLists", sources.FaceListCount);
        checks.ExpectInteger(path + ".pointIndices", sources.PointIndexCount);
        checks.ExpectInteger(path + ".attributeStreams", sources.AttributeStreamCount);
        checks.ExpectInteger(path + ".renormalizedNormals", sources.RenormalizedNormalCount);
        if (sources.MinimumRenormalizedLengthSquared is { } minimum)
            checks.ExpectSingle(path + ".minimumLengthSquared", minimum);
        else checks.ExpectAbsent(path + ".minimumLengthSquared");
        if (sources.MaximumRenormalizedLengthSquared is { } maximum)
            checks.ExpectSingle(path + ".maximumLengthSquared", maximum);
        else checks.ExpectAbsent(path + ".maximumLengthSquared");
        checks.ExpectInteger(path + ".extrasCharacters", sources.ExtrasCharacterCount);
        checks.ExpectInteger(path + ".images", sources.LoweredImageCount);
        checks.ExpectInteger(path + ".mergedSamplers", sources.MergedSamplerCount);
    }

    private static void ExpectComposed(ClassicCaptureReceiptChecks checks, ModelDocument composed)
    {
        checks.ExpectString("composed.name", composed.Name);
        checks.ExpectString("composed.sourceFormat", composed.SourceFormat);
        checks.ExpectString("composed.sourceIdentity", composed.SourceIdentity);
        checks.ExpectInteger("composed.defaultSceneIndex", composed.DefaultSceneIndex);
        checks.ExpectInteger("composed.scenes", composed.Scenes.Count);
        checks.ExpectInteger("composed.nodes", composed.Nodes.Count);
        checks.ExpectInteger("composed.meshes", composed.Meshes.Count);
        checks.ExpectInteger("composed.materials", composed.Materials.Count);
        checks.ExpectInteger("composed.images", composed.Images.Count);
        checks.ExpectInteger("composed.samplers", composed.Samplers.Count);
        checks.ExpectInteger("composed.animations", composed.Animations.Count);
        checks.ExpectInteger("composed.skins", composed.Skins.Count);
        checks.ExpectInteger("composed.nativeStates", composed.NativeStates.Count);
        checks.ExpectInteger("composed.diagnostics", composed.Diagnostics.Count);
        if (composed.Units is { } units) ExpectUnits(checks, "composed.units", units);
        else checks.ExpectString("composed.units", null);
    }

    /// <summary>
    ///     The receipt's palette light object equals the Explore route's composition: the route's revision, the programmed
    ///     material count (positive exactly for the lit gate worlds), the camera-member flag, and each environment the
    ///     composed document names, ordered by id, with the digest the Explore route's registry holds and, for an
    ///     environment of one state, that state. ⛔ Near miss: an Explore route without the stream restore composes the same
    ///     counts but its programs read no row stream, which the route refuses; the lit world's positive count is what shows
    ///     the receipt describes the programmed composition.
    /// </summary>
    private static void ExpectPaletteLight(ClassicCaptureReceiptChecks checks, ModelDocument composed,
        ClassicPaletteLightRegistry registry, bool lit)
    {
        var programs = composed.Materials.Select(static material => material.Source?.PaletteLight)
            .OfType<ScenePaletteLightProgram>().ToArray();
        Assert.Equal(lit, programs.Length > 0);
        checks.ExpectString("paletteLight.programRevision", ScenePaletteLightProgram.Revision);
        checks.ExpectInteger("paletteLight.programmedMaterials", programs.Length);
        checks.ExpectBoolean("paletteLight.uncorrectedCameraMembers", true);
        var ids = programs.Select(static program => program.Environment).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToArray();
        checks.ExpectCount("paletteLight.environments", ids.Length);
        for (var index = 0; index < ids.Length; index++)
        {
            var path = Element("paletteLight.environments", index);
            var environment = registry.Resolve(ids[index]);
            Assert.NotNull(environment);
            checks.ExpectString(path + ".id", ids[index]);
            checks.ExpectString(path + ".digest", environment.Digest);
            checks.ExpectString(path + ".revision", environment.Revision);
            if (environment.States.Count == 1) checks.ExpectString(path + ".state", environment.States[0].Id);
        }
    }

    private static void ExpectUnits(ClassicCaptureReceiptChecks checks, string path, SceneUnits units)
    {
        checks.ExpectDouble(path + ".metersPerUnit", units.MetersPerUnit);
        checks.ExpectString(path + ".provenance", units.Provenance.ToString());
        checks.ExpectString(path + ".evidence", units.Evidence);
    }

    private static string Element(string path, int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]");
    }

    /// <summary>One gate entry: the game, the entry, and where its install resolves.</summary>
    /// <param name="Game">The game the install must be detected as.</param>
    /// <param name="Title">The game's title, for the skip message.</param>
    /// <param name="EntryId">The catalog entry.</param>
    /// <param name="DataRoot">Resolves the install's data root, or null when it is not installed.</param>
    private sealed record GateEntry(BethesdaGame Game, string Title, string EntryId, Func<string?> DataRoot)
    {
        /// <summary>
        ///     The ten tree gate entries, one per classic 3D game and Brotherhood of Steel's BAR per console, as the gate's
        ///     driver captures them (the driver's other entry, Rhalta_2 from the UMD image, is the driver's only:
        ///     this test detects roots with the tree rule).
        /// </summary>
        /// <param name="game">
        ///     arena, daggerfall, battlespire, redguard, shadowkey, oblivion-psp, bos-ps2, bos-xbox, stormhold or
        ///     dawnstar.
        /// </param>
        /// <returns>The entry.</returns>
        internal static GateEntry For(string game)
        {
            return game switch
            {
                "arena" => new GateEntry(BethesdaGame.Arena, "The Elder Scrolls: Arena", "arena/mif/START.MIF",
                    RealAssetPaths.Classics.Arena),
                "daggerfall" => new GateEntry(BethesdaGame.Daggerfall, "The Elder Scrolls II: Daggerfall",
                    "daggerfall/location/17/179/dungeon", RealAssetPaths.Classics.Daggerfall),
                "battlespire" => new GateEntry(BethesdaGame.Battlespire, "An Elder Scrolls Legend: Battlespire",
                    "battlespire/level/L1", RealAssetPaths.Classics.Battlespire),
                "redguard" => new GateEntry(BethesdaGame.Redguard, "The Elder Scrolls Adventures: Redguard",
                    "redguard/map/START", RealAssetPaths.Classics.Redguard),
                "shadowkey" => new GateEntry(BethesdaGame.Shadowkey, "The Elder Scrolls Travels: Shadowkey",
                    "shadowkey/zone/azra", RealAssetPaths.Travels.ShadowkeyRoot),
                // BEGIN psp-zone-export gate entry
                "oblivion-psp" => new GateEntry(BethesdaGame.OblivionPsp,
                    "The Elder Scrolls Travels: Oblivion (PSP prototype, 2007-1-31)", "oblivion-psp/zone/rhalta_2",
                    static () => RealAssetPaths.Travels.OblivionPspBuild("2007-1-31")),
                // END psp-zone-export gate entry
                // BEGIN bos-map-layers gate entry
                "bos-ps2" => new GateEntry(BethesdaGame.FalloutBrotherhoodOfSteel,
                    "Fallout: Brotherhood of Steel (PS2)", "bos/level/data/c1/bar",
                    RealAssetPaths.Consoles.BrotherhoodOfSteelPs2Build),
                "bos-xbox" => new GateEntry(BethesdaGame.FalloutBrotherhoodOfSteel,
                    "Fallout: Brotherhood of Steel (Xbox)", "bos/level/resx/c1/bar",
                    RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted),
                // END bos-map-layers gate entry
                // BEGIN travels-3d gate entry
                "stormhold" => new GateEntry(BethesdaGame.Stormhold, "The Elder Scrolls Travels: Stormhold",
                    "travels/dungeon/1", static () => RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                        "The Elder Scrolls Travels - Stormhold (J2ME - Final)"))),
                "dawnstar" => new GateEntry(BethesdaGame.Dawnstar, "The Elder Scrolls Travels: Dawnstar",
                    "travels/dungeon/2", static () => RealAssetPaths.SampleDirectory(Path.Combine("Builds",
                        "The Elder Scrolls Travels - Dawnstar (J2ME - Final)"))),
                // END travels-3d gate entry
                _ => throw new ArgumentOutOfRangeException(nameof(game), game, "Not a gate entry.")
            };
        }
    }

    /// <summary>One planned model key and what the Explore route made of it.</summary>
    /// <param name="Key">The model key.</param>
    /// <param name="Model">The model as composed (both lowerings applied), or null when nothing loaded.</param>
    /// <param name="Layers">The layer-set lowering, or null when nothing loaded.</param>
    /// <param name="Sources">The source-form lowering, or null when nothing loaded.</param>
    private sealed record ExploreModel(string Key, ModelDocument? Model, WorldSceneLayerLowering? Layers,
        WorldSceneSourceLowering? Sources);

    /// <summary>The Explore route's composition of one scene, restated from Shared's WorldSceneModelComposer.</summary>
    private sealed class ExploreComposition
    {
        private ExploreComposition(WorldSceneCompositionPlan plan, WorldSceneCompositionMap map, int missingCount,
            IReadOnlyList<ExploreModel> models, IReadOnlyList<string> hiddenLayerSets)
        {
            Plan = plan;
            Map = map;
            MissingCount = missingCount;
            Models = models;
            HiddenLayerSets = hiddenLayerSets;
        }

        internal WorldSceneCompositionPlan Plan { get; }

        internal IReadOnlyList<string> HiddenLayerSets { get; }

        internal WorldSceneCompositionMap Map { get; }

        internal int MissingCount { get; }

        internal IReadOnlyList<ExploreModel> Models { get; }

        /// <summary>
        ///     Composes a scene at the presenter's defaults, samplers as declared, with the adapter's default-off layer
        ///     sets turned off as Explore &gt; Maps' presenter options turn them off
        ///     (<c>NativeWorldScenePresenterOptions.HiddenLayerSets</c>).
        /// </summary>
        /// <param name="presentation">The scene.</param>
        /// <param name="hiddenLayerSets">
        ///     The adapter's default-off layer sets (<see cref="ClassicWorldSource.HiddenLayerSets" />).
        /// </param>
        /// <param name="token">Cancellation.</param>
        /// <returns>The composition.</returns>
        internal static async Task<ExploreComposition> ComposeAsync(WorldScenePresentation presentation,
            IReadOnlyList<string> hiddenLayerSets, CancellationToken token)
        {
            HashSet<string>? hidden = hiddenLayerSets.Count == 0
                ? null
                : new HashSet<string>(hiddenLayerSets, StringComparer.Ordinal);
            var document = presentation.Document;
            var plan = WorldSceneCompositionPlan.Create(document, PresenterExcludedStates,
                WorldSceneCompositionPlan.DefaultMaximumPlacements, token);
            Assert.False(plan.IsRefused, plan.States.ToString());
            var content = document.Content;
            Assert.NotNull(content);
            var models = new List<ExploreModel>(plan.ModelKeys.Count);
            foreach (var key in plan.ModelKeys)
            {
                if (await content.LoadModelAsync(key, token) is not { } loaded)
                {
                    models.Add(new ExploreModel(key, null, null, null));
                    continue;
                }

                var layers = WorldSceneLayerLowering.Lower(loaded, key, hidden, token);
                var sources = WorldSceneSourceLowering.Lower(layers.Document, key, token);
                models.Add(new ExploreModel(key, WorldScenePaletteLightStreams.Restore(sources, token), layers,
                    sources));
            }

            var placements = new List<ModelScenePlacement>(plan.PlacementCount);
            var elementIds = new List<ulong>(plan.PlacementCount);
            var selectable = new List<bool>(plan.PlacementCount);
            var missing = 0;
            for (var placement = 0; placement < plan.PlacementCount; placement++)
            {
                if (models[plan.ModelIndices[placement]].Model is not { } model)
                {
                    missing++;
                    continue;
                }

                var instance = document.Instances[plan.InstanceIndices[placement]];
                placements.Add(new ModelScenePlacement(WorldScenePlacementName.Format(instance.Id, placement), model,
                    instance.Transform));
                elementIds.Add(instance.Id);
                selectable.Add(plan.IsSelectable(placement));
            }

            Assert.NotEmpty(placements);
            var entry = presentation.Entry;
            var name = string.IsNullOrWhiteSpace(entry.Label) ? entry.Id : entry.Label;
            var composition = ModelSceneComposer.Compose(name, placements, document.Units, null, entry.Id, token);
            var map = WorldSceneCompositionMap.Create(composition, elementIds, selectable, token);
            return new ExploreComposition(plan, map, missing, models, hiddenLayerSets);
        }
    }
}
