using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Render;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Core.Worlds.Capture;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using SharpGen.Runtime;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Operations;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Slfx77.Multitool.Media.Images;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;

namespace BethesdaMultitool;

/// <summary>Captures one classic world's 3D scene without a window, composed and framed as Explore &gt; Maps shows it.</summary>
/// <remarks>
///     <para>
///         <b>Mirror of the viewer.</b> The install opens through the same adapter registry
///         (<see cref="ClassicWorldAdapters" />), the entry's scene loads through the same
///         <see cref="IWorldDocumentSource.LoadSceneAsync" /> on the thread pool, and the scene is composed the way the
///         Shared <c>NativeWorldScenePresenter</c> composes it: <see cref="WorldSceneCompositionPlan.Create" /> with the
///         presenter's default excluded states (disabled, helper, level-of-detail stand-ins) and placement ceiling; each
///         distinct model key loaded once, in plan order, through the document's content provider, its source forms
///         lowered and then the attribute streams its palette light programs select restored
///         (<see cref="WorldScenePaletteLightStreams.Restore" />); one <see cref="ModelScenePlacement" /> per planned
///         placement whose model loaded (identity <see cref="WorldScenePlacementName.Format" />, <c>{id:X16}#{ordinal}</c>,
///         the instance's exact transform); <see cref="ModelSceneComposer.Compose" /> under the entry's label, over the
///         document's units, with no basis and the entry id as source identity; then
///         <see cref="WorldSceneCompositionMap.Create" />. <c>WorldSceneModelComposer</c> itself is internal to Shared, so
///         its loop is restated here line for line. The composed document is acquired through
///         <see cref="NativeSceneInput.CreateInSourceCoordinates(ModelDocument, Func{INativeSceneDrawRoute}, int, NativeSceneColorDomain, IAsyncDisposable, NativeSceneDrawSchedule, NativeSceneDepthFormat, NativeSceneTextureDeclarations, NativeSceneDisplayBlends)" />
///         as the presenter options acquire it (linear light, no schedule, the default depth, no application textures, the
///         declaration of <see cref="ClassicWorldDisplayBlends.Create" />) with Shared's palette light route over the
///         source's registry
///         (<see
///             cref="ScenePaletteLightRouteFactory.ForDocument(ModelDocument, Func{string, ScenePaletteLightEnvironment}, IScenePaletteLightLensControl)" />,
///         <see cref="ClassicWorldSource.PaletteLights" />), as Explore &gt; Maps' presenter draws every source through its
///         route factory (a document without programs gets an empty route), with the scene's palette light lens control
///         (<c>WorldSceneDocument.PaletteLightLens</c>) as the presenter's scene factory binds it, so a Game lens capture
///         eases at any pose as the live view does; the camera comes from
///         <see cref="WorldSceneCameraPlan.CreateStartCamera" /> at the aspect of the picture as the presenter frames it
///         by default (the output's, or the centered rectangle a scene's stated view shape takes in it unless
///         <c>--fill-view</c>: <see cref="ClassicWorldNativeCaptureSelection.CameraAspect" />), with the world up the
///         presenter's
///         camera input normalizes, and the appearance is the presenter's (0.04 gray, black for a Shadowkey zone (see
///         below), the plan's light at 0.75, ambient 0.2) with the document's <see cref="WorldSceneDocument.ScreenBackground" /> (a Redguard world's sky as
///         RG.EXE paints it, a Daggerfall exterior's sky as FALL.EXE paints it, an Arena city's or wilderness window's sky
///         and water as ACD.EXE paints them, a Battlespire line's sky sheet and water plane as GAME.EXE paints
///         them, a Brotherhood of Steel level's black clear, the solid frame clear of a Battlespire level with
///         neither, a Daggerfall dungeon, a Shadowkey zone without effects or an Oblivion PSP zone)
///         drawn at the source's first frame: the frame
///         the FIRST sky world a presenter shows opens on, before its 12 Hz counter advances, unless the pane showed a
///         Brotherhood of Steel level before any Redguard world (the presenter seeds its counter from the first scene
///         that declares a background, and that clear declares first frame 0, so the sky opens one drift step before
///         this frame; the other solid clears declare the sky's first frame, 1), or showed an animated Battlespire level
///         or a Redguard sky earlier (the counter then runs on from their frames, the Battlespire environment's at 20 a
///         second, the Redguard sky's at 12; the receipt states the frame drawn). Every retail Redguard sky drifts
///         (SYSTEM.INI sky_move=1), and the presenter's counter is never reset (RG.EXE's sky_frame is not either), so a
///         later world in the same Explore &gt; Maps pane, or a recomposed one, presents at the presenter's running count
///         instead; the receipt states the frame drawn. The preparation and GPU budgets are the presenter's numbers. As
///         the presenter's two factories do, a Shadowkey zone clears to black (<see cref="ShadowkeyDisplayBlends.FrameClear" />;
///         so a zone without effects records the clear 0 instead of 0.04 under the same black screen background; its pixels
///         are expected unchanged (Inferred; the azra before/after capture pair is the check)), and a zone with effects, which declares no screen background, declares its effect materials for
///         Shared's display-encoded blend (<see cref="ClassicWorldDisplayBlends.Create" />), whose digest the request
///         carries and the receipt records.
///     </para>
///     <para>
///         <b>What differs.</b> There is no camera input, collision, selection domain or walk mode (nothing to interact
///         with); the frame renders into an offscreen target read back opaque (a viewport's AlphaMode.Ignore) instead of
///         a swap chain; and an explicit pose replaces the document's start pose before the same camera plan runs.
///     </para>
///     <para>
///         <b>Receipt.</b> Written by hand with <see cref="Utf8JsonWriter" />: the CLI is trimmed and reflection
///         serialization throws in it. An install is not a bounded input set, so the inputs it hashes are the profile's
///         install markers (the files that identified the game), re-hashed before anything is published. Schema v2 adds
///         <c>paletteLight</c>: the route's program revision, the programmed materials, each environment the composed
///         document names with its digest, revision and the state the capture's eye selects, and whether Shared exposes the
///         uncorrected camera to routes; programmed materials fetch their indices exactly, whatever the faithful and
///         distant-filtering settings. Schema v3 additionally records the effective fill/source-aspect policy and both
///         request aspects as strict comparison facts, so replay never substitutes a later viewer default. Schema v4 (D9)
///         records request.distanceFade, a request fact: on or off for a Stormhold or Dawnstar scene drawn with or
///         without its fog (<c>--no-fog</c>), none for every other game. A capture that declares display blends writes
///         <c>request.displayBlendsDigest</c>, a request fact (<see cref="ClassicCaptureReceipt.DisplayBlendsDigestPath" />):
///         two captures under different declarations are not taken under equal conditions.
///     </para>
/// </remarks>
internal static class ClassicWorldNativeCapture
{
    /// <summary>The CPU preparation budgets: the Shared world presenter's (256 MiB samples, 16 MiB per PNG, 256 MiB pixels).</summary>
    internal static readonly NativeScenePreparationOptions Preparation = new(
        ClassicWorldNativeCaptureOptions.PreparationSampleBytes,
        ClassicWorldNativeCaptureOptions.PreparationEncodedImageBytes,
        ClassicWorldNativeCaptureOptions.PreparationPixelBytes);

    /// <summary>The GPU budgets: the presenter's (256 MiB geometry, 512 MiB textures, 256 MiB depth; the rest default).</summary>
    internal static readonly NativeSceneLimits Limits = new(ClassicWorldNativeCaptureOptions.LimitGeometryBytes,
        ClassicWorldNativeCaptureOptions.LimitTextureBytes, ClassicWorldNativeCaptureOptions.LimitDepthBytes);

    private const string Schema = ClassicCaptureReceipt.Schema;

    /// <summary>
    ///     Whether Shared's <c>NativeSceneDrawContext</c> hands a route the uncorrected camera (<c>UncorrectedEye</c>,
    ///     <c>UncorrectedForward</c>, <c>IsPerspective</c>): true from the palette light
    ///     Stage A integration on, which this package's apply.py requires of the Shared pin. A constant, not a probe:
    ///     the members are part of the pinned API this file compiles against.
    /// </summary>
    private const bool UncorrectedCameraMembers = true;

    /// <summary>What the receipt states about programmed materials and the texture settings.</summary>
    private const string PaletteLightFiltering =
        "programmed materials fetch their index texels at level 0 with point sampling whatever the faithful and distant-filtering settings";

    private const string Scope =
        "Native offscreen only; composed and framed as NativeWorldScenePresenter composes and frames a world scene; GUI and release acceptance unrun.";

    private const string AdapterSelection =
        "First non-software DXGI adapter that creates a Direct3D 12 device at feature level 11.0, enumerated separately by the rule NativeSceneCapture's device uses; the capture's own device label is not exposed.";

    /// <summary>The presenter's excluded element states (NativeWorldScenePresenterOptions defaults).</summary>
    private const WorldElementStates ExcludedStates =
        WorldElementStates.Disabled | WorldElementStates.Helper | WorldElementStates.LodStandIn;

    /// <summary>The presenter's directional light intensity.</summary>
    private const float LightIntensity = .75f;

    /// <summary>The presenter's orbit rate, used only to reproduce its camera input's normalized world up.</summary>
    private const double OrbitRadiansPerHeight = 2 * Math.PI;

    /// <summary>The presenter's wheel factor, used only to reproduce its camera input's normalized world up.</summary>
    private const double WheelFactorPerDetent = .8;

    /// <summary>The presenter's drag threshold, used only to reproduce its camera input's normalized world up.</summary>
    private const double DragThresholdDip = 4;

    /// <summary>The presenter's linear clear color.</summary>
    private static readonly Vector3 Background = new(.04f);

    /// <summary>The presenter's linear ambient light.</summary>
    private static readonly Vector3 Ambient = new(.2f);

    /// <summary>Lists a classic install's world catalog, opening it through its adapter.</summary>
    /// <param name="options">The validated request; its entry selector, when present, filters the listing.</param>
    /// <param name="token">Cooperative cancellation.</param>
    /// <returns>A header line, then one tab-separated line per entry (id, views, kind, name, detail).</returns>
    internal static async Task<IReadOnlyList<string>> ListAsync(ClassicWorldNativeCaptureOptions options,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(options);
        var install = ClassicWorldNativeCaptureSelection.ResolveInstall(options);
        await using var source = install.Source;
        var catalog = await source.LoadCatalogAsync(token).ConfigureAwait(false);
        var entries = options.Entry is { } selector
            ? ClassicWorldNativeCaptureSelection.MatchEntries(catalog, selector)
            : catalog.Entries;
        var scenes = catalog.Entries.Count(static entry => entry.HasScene3D);
        var lines = new List<string>(entries.Count + 1)
        {
            string.Create(CultureInfo.InvariantCulture,
                $"# {source.Profile.Game} at {source.InstallRoot}: {entries.Count} of {catalog.Entries.Count} entries listed, {scenes} with a 3D scene")
        };
        foreach (var entry in entries) lines.Add(ClassicWorldNativeCaptureSelection.FormatEntry(entry));
        return lines;
    }

    /// <summary>Opens the install, composes the entry's scene as the viewer does, captures it and publishes the PNG and receipt.</summary>
    /// <param name="options">The validated request, naming an entry and a new PNG.</param>
    /// <param name="token">Cooperative command cancellation, also checked by image publication.</param>
    /// <returns>Completion only after native disposal and both output publications succeed.</returns>
    /// <exception cref="ArgumentException">No install was detected, or the entry selector matches nothing or several entries.</exception>
    /// <exception cref="NotSupportedException">The game, the entry or the composition offers nothing the viewer would draw.</exception>
    /// <exception cref="IOException">Output admission or publication fails, or an install marker changed during the capture.</exception>
    /// <remarks>PNG and receipt are separately atomic, not a two-file transaction: a receipt failure leaves the complete PNG.</remarks>
    internal static async Task RunAsync(ClassicWorldNativeCaptureOptions options, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(options);
        var outputPath = options.OutputPath ??
                         throw new ArgumentException("Capture needs a PNG destination (--output).", nameof(options));
        var receiptPath = options.ReceiptPath ??
                          throw new ArgumentException("Capture needs a receipt destination.", nameof(options));
        var selector = options.Entry ??
                       throw new ArgumentException("Capture needs an entry (--entry).", nameof(options));
        options.EnsureDestinationsAbsent();
        token.ThrowIfCancellationRequested();
        var total = Stopwatch.StartNew();
        var phase = Stopwatch.StartNew();
        var install = ClassicWorldNativeCaptureSelection.ResolveInstall(options);
        await using var source = install.Source;
        // The game's depth scale (TravelsGameLens): set before any scene loads; it rides on the fog's faded copy.
        ClassicWorldNativeCaptureSelection.ApplyGameLens(options, source);

        var markers = await HashMarkersAsync(source, token).ConfigureAwait(false);
        var installMs = phase.ElapsedMilliseconds;
        phase.Restart();
        var catalog = await source.LoadCatalogAsync(token).ConfigureAwait(false);
        var entry = ClassicWorldNativeCaptureSelection.SelectEntry(catalog, selector);
        var catalogMs = phase.ElapsedMilliseconds;
        phase.Restart();
        // The host loads a scene on the thread pool and checks that the source answered for the entry it asked about.
        var presentation = await Task.Run(() => source.LoadSceneAsync(entry, token).AsTask(), token)
                               .ConfigureAwait(false) ??
                           throw new NotSupportedException("'" + entry.Id + "' offers no 3D scene.");
        if (!string.Equals(presentation.Entry.Id, entry.Id, StringComparison.Ordinal) ||
            presentation.Entry.SourceGeneration != entry.SourceGeneration)
            throw new InvalidDataException("The world source returned the scene of another entry.");
        var sceneMs = phase.ElapsedMilliseconds;
        // The adapter's default-off layer sets join the request's, as Explore > Maps tells its presenter to turn them off.
        var hiddenLayerSets = ClassicWorldNativeCaptureSelection.HiddenLayerSets(options, source);
        var composition = await Task.Run(() => ComposeAsync(presentation, options.PointSampledTextures, hiddenLayerSets, token), token)
            .ConfigureAwait(false);
        // The viewer's default framing: a scene that states its game's view shape is framed in it unless asked to fill.
        var preferredAspect =
            ClassicWorldNativeCaptureSelection.PreferredAspect(presentation.Document, options.FillsView);
        var camera = CreateCamera(presentation.Document, options.Width, options.Height, preferredAspect, options.Pose);
        var composed = composition.Map.Document;
        // The presenter's two factories over the same composed document (ClassicWorldMapPane): the display-blend
        // declaration of a Shadowkey zone's effects, whose digest the request carries, and a Shadowkey zone's black clear.
        var blends = ClassicWorldDisplayBlends.Create(composed);
        var request = CreateRequest(options.Width, options.Height,
            CreateAppearance(presentation.Document, camera, ShadowkeyDisplayBlends.FrameClear(composed)),
            blends?.Digest);
        phase.Restart();
        // The presenter's exact acquisition: the composed document's default scene in its own coordinates, no lease, drawn
        // through the palette light route over the registry the source's models registered their environments in, as the
        // presenter draws every source through its route factory, with the same display-blend declaration, and with
        // the scene's own lens control as the presenter's scene factory binds it (design d20 3.7).
        var routes = ScenePaletteLightRouteFactory.ForDocument(composed, source.PaletteLights.Resolve,
            presentation.Document.PaletteLightLens);
        var image = await NativeOffscreenCapture.CaptureAsync(
            _ => NativeOffscreenCapture.AdoptInSourceCoordinatesAsync(composed, null, routes, blends), request, token)
            .ConfigureAwait(false);
        var captureMs = phase.ElapsedMilliseconds;
        var adapter = DescribeAdapter();

        await VerifyMarkersUnchangedAsync(markers, token).ConfigureAwait(false);
        options.EnsureDestinationsAbsent();
        phase.Restart();
        await PngExporter.SavePngAsync(image, outputPath, overwrite: false, token).ConfigureAwait(false);
        var pngMs = phase.ElapsedMilliseconds;
        long pngLength;
        string pngHash;
        using (var png = OpenBounded(outputPath, ClassicWorldNativeCaptureOptions.MaximumPngBytes))
        {
            pngLength = png.Length;
            pngHash = await HashAsync(png, token).ConfigureAwait(false);
        }

        var timings = new ClassicWorldTimings(installMs, catalogMs, sceneMs, composition.ModelsMilliseconds,
            composition.ComposeMilliseconds, captureMs, pngMs, total.ElapsedMilliseconds);
        var receipt = WriteReceipt(new ClassicWorldReceiptInput(options, install, markers, catalog, entry,
            presentation, composition, camera, request, image, adapter, outputPath, pngLength, pngHash, timings));
        using var receiptStream = new MemoryStream(receipt, writable: false);
        await StagedStreamExport.WriteAsync(receiptStream, receiptPath, receipt.Length,
            overwrite: false, cancellationToken: token).ConfigureAwait(false);
    }

    /// <summary>Uses the CLI's exact composition for a source-start map thumbnail; no source or native owner is acquired here.</summary>
    /// <param name="presentation">The exact catalog entry's scene.</param>
    /// <param name="hiddenLayerSets">The adapter's existing default-off layers.</param>
    /// <param name="token">The bounded thumbnail worker's request lifetime.</param>
    /// <returns>The same source-coordinate model that the default CLI capture would draw.</returns>
    internal static async Task<ModelDocument> ComposeThumbnailAsync(WorldScenePresentation presentation,
        IReadOnlyList<string> hiddenLayerSets, CancellationToken token)
    {
        return (await ComposeAsync(presentation, false, hiddenLayerSets, token).ConfigureAwait(false)).Map.Document;
    }

    /// <summary>Uses the CLI's existing source-start camera, first-frame background, lighting and allocation limits.</summary>
    /// <param name="document">The exact entry's scene.</param>
    /// <param name="pixels">The positive square output extent.</param>
    /// <returns>The same request as a default square CLI capture of this entry.</returns>
    internal static NativeSceneCaptureRequest CreateThumbnailRequest(WorldSceneDocument document, int pixels)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pixels, ClassicWorldNativeCaptureOptions.MinimumDimension);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pixels, ClassicWorldNativeCaptureOptions.MaximumDimension);
        var preferredAspect = ClassicWorldNativeCaptureSelection.PreferredAspect(document, false);
        return CreateRequest(pixels, pixels,
            CreateAppearance(document, CreateCamera(document, pixels, pixels, preferredAspect)));
    }

    /// <summary>Loads the planned models and composes the placements exactly as the presenter's composer does.</summary>
    /// <param name="presentation">The loaded scene.</param>
    /// <param name="pointSampledTextures">Whether the request explicitly selected faithful point filtering.</param>
    /// <param name="hiddenLayerSets">
    ///     The layer sets turned off: the request's and the adapter's (<see cref="ClassicWorldNativeCaptureSelection.HiddenLayerSets" />).
    /// </param>
    /// <param name="token">Cancels loading and composing.</param>
    /// <returns>The composition, its map and what was loaded.</returns>
    /// <exception cref="NotSupportedException">The plan is refused, there is no content provider, or no model loaded.</exception>
    private static async Task<ClassicWorldComposition> ComposeAsync(WorldScenePresentation presentation,
        bool pointSampledTextures, IReadOnlyList<string> hiddenLayerSets, CancellationToken token)
    {
        var document = presentation.Document;
        var plan = WorldSceneCompositionPlan.Create(document, ExcludedStates,
            ClassicWorldNativeCaptureOptions.MaximumPlacements, token);
        if (plan.IsRefused) throw new NotSupportedException(Refusal(plan));
        if (document.Content is not { } content)
            throw new NotSupportedException(
                "The scene names no content provider; the shared default renderer cannot resolve its model keys.");
        var phase = Stopwatch.StartNew();
        // The presenter's display settings, as its settings panel would leave them (Shared WorldSceneModelComposer).
        HashSet<string>? hidden = hiddenLayerSets.Count == 0
            ? null
            : new HashSet<string>(hiddenLayerSets, StringComparer.Ordinal);
        var models = new ModelDocument?[plan.ModelKeys.Count];
        var lowerings = new WorldSceneLayerLowering?[plan.ModelKeys.Count];
        var sources = new WorldSceneSourceLowering?[plan.ModelKeys.Count];
        for (var model = 0; model < models.Length; model++)
        {
            // Lowered once per distinct model, exactly as the presenter's composer does (Shared WorldSceneModelComposer):
            // the native stack refuses a document that still declares source layer sets, then one that carries source
            // geometry forms or unnormalized vertex normals, and the composer's metadata budget would carry its extras.
            if (await content.LoadModelAsync(plan.ModelKeys[model], token).ConfigureAwait(false) is not { } loaded)
                continue;
            var lowering = WorldSceneLayerLowering.Lower(loaded, plan.ModelKeys[model], hidden, token);
            lowerings[model] = lowering;
            var shown = pointSampledTextures
                ? WorldSceneTextureFiltering.PointSample(lowering.Document, token)
                : lowering.Document;
            var source = WorldSceneSourceLowering.Lower(shown, plan.ModelKeys[model], token);
            sources[model] = source;
            // The composer's next call (Shared WorldSceneModelComposer, palette light Stage A): the Vertex and Face streams
            // a model's palette light programs select come back after the lowering dropped them; nothing else changes.
            models[model] = WorldScenePaletteLightStreams.Restore(source, token);
        }

        var modelsMs = phase.ElapsedMilliseconds;
        phase.Restart();
        var placements = new List<ModelScenePlacement>(plan.PlacementCount);
        var elementIds = new List<ulong>(plan.PlacementCount);
        var selectable = new List<bool>(plan.PlacementCount);
        var instances = new List<int>(plan.PlacementCount);
        var missing = 0;
        for (var placement = 0; placement < plan.PlacementCount; placement++)
        {
            token.ThrowIfCancellationRequested();
            if (models[plan.ModelIndices[placement]] is not { } model)
            {
                missing++;
                continue;
            }

            var instanceIndex = plan.InstanceIndices[placement];
            var instance = document.Instances[instanceIndex];
            // The presenter's placement identity: the element identity plus the ordinal, which keeps repeats distinct.
            var identity = WorldScenePlacementName.Format(instance.Id, placement);
            placements.Add(new ModelScenePlacement(identity, model, instance.Transform));
            elementIds.Add(instance.Id);
            selectable.Add(plan.IsSelectable(placement));
            instances.Add(instanceIndex);
        }

        if (placements.Count == 0)
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"None of the {plan.PlacementCount} planned placements could load its model ({missing} missing); the viewer refuses the scene the same way."));
        var entry = presentation.Entry;
        var name = string.IsNullOrWhiteSpace(entry.Label) ? entry.Id : entry.Label;
        var composition = ModelSceneComposer.Compose(name, placements, document.Units, null, entry.Id, token);
        var map = WorldSceneCompositionMap.Create(composition, elementIds, selectable, token);
        var loads = new ClassicWorldModelLoad[models.Length];
        for (var model = 0; model < models.Length; model++)
            loads[model] = new ClassicWorldModelLoad(plan.ModelKeys[model], models[model], lowerings[model],
                sources[model]);
        return new ClassicWorldComposition(plan, map, instances, missing, loads, modelsMs, phase.ElapsedMilliseconds);
    }

    /// <summary>The presenter's refusal of a plan, in its words.</summary>
    /// <param name="plan">The refused plan.</param>
    /// <returns>The message.</returns>
    private static string Refusal(WorldSceneCompositionPlan plan)
    {
        if ((plan.States & WorldSceneCompositionStates.TooManyPlacements) != 0)
            return string.Create(CultureInfo.InvariantCulture,
                $"The scene has {plan.CandidateCount} placements; the viewer composes at most {ClassicWorldNativeCaptureOptions.MaximumPlacements} (WorldScene.TooManyPlacements).");
        return (plan.States & WorldSceneCompositionStates.StreamedContentOnly) != 0
            ? "The scene only streams cells, which the viewer does not draw yet (WorldScene.StreamedOnly)."
            : "The scene has nothing to show (WorldScene.Empty).";
    }

    /// <summary>The presenter's start camera, or the same plan over the document with an explicit start pose.</summary>
    /// <param name="document">The scene document.</param>
    /// <param name="width">The output width.</param>
    /// <param name="height">The output height.</param>
    /// <param name="preferredAspect">The source aspect the picture is framed in, or null to fill the output.</param>
    /// <param name="explicitPose">An explicitly requested pose, or null for the existing source start.</param>
    /// <returns>The camera and the values the plan derived it from.</returns>
    private static ClassicWorldCamera CreateCamera(WorldSceneDocument document,
        int width, int height, double? preferredAspect, ClassicWorldCapturePose? explicitPose = null)
    {
        // The presenter's camera input normalizes the document's world up once (NativeSceneCameraInputOptions) and
        // hands that exact value to every plan call; the same options reproduce it bit for bit without a view.
        var up = new NativeSceneCameraInputOptions(document.WorldUp, WorldSceneCameraPlan.PolarMargin / 2,
            Math.PI - WorldSceneCameraPlan.PolarMargin / 2, OrbitRadiansPerHeight, WheelFactorPerDetent,
            DragThresholdDip, true).WorldUp;
        var motion = WorldSceneCameraPlan.CreateMotionOptions(document, up);
        var front = WorldSceneCameraPlan.ResolveFront(document, up);
        var framed = document;
        string framing;
        if (explicitPose is { } pose)
        {
            framed = ClassicWorldNativeCaptureSelection.WithStartPose(document,
                ClassicWorldNativeCaptureSelection.CreatePose(document, up, pose));
            framing = "explicit";
        }
        else
        {
            framing = document.StartPose is null ? "sceneFraming" : "startPose";
        }

        // The presenter's camera aspect: the framed rectangle's (SceneViewportFraming), else the output's.
        var aspect = ClassicWorldNativeCaptureSelection.CameraAspect(width, height, preferredAspect);
        var camera = WorldSceneCameraPlan.CreateStartCamera(framed, up, motion, aspect);
        return new ClassicWorldCamera(camera, up, front, motion, framing, preferredAspect);
    }

    /// <summary>Uses the same first-frame background and lighting for CLI captures and catalog map previews.</summary>
    /// <param name="document">The exact loaded scene.</param>
    /// <param name="camera">The source-start camera at the requested aspect.</param>
    /// <param name="background">
    ///     The presenter's BackgroundFactory result for the composed document
    ///     (<see cref="ShadowkeyDisplayBlends.FrameClear" />), or null for the presenter's 0.04 gray.
    /// </param>
    /// <returns>The existing native world appearance.</returns>
    private static NativeSceneAppearance CreateAppearance(WorldSceneDocument document, ClassicWorldCamera camera,
        Vector3? background = null)
    {
        var light = WorldSceneCameraPlan.ResolveLightDirection(camera.Up, camera.Front);
        return new NativeSceneAppearance(camera.Camera.Pose, camera.Camera.Lens, background ?? Background, light,
            LightIntensity, Ambient).WithScreenBackground(document.ScreenBackground)
            .WithPreferredAspectRatio(camera.PreferredAspectRatio);
    }

    /// <summary>The bounded, opaque, static capture request at the presenter's budgets.</summary>
    /// <param name="width">The output width.</param>
    /// <param name="height">The output height.</param>
    /// <param name="appearance">The presenter's appearance with the chosen camera.</param>
    /// <param name="displayBlendsDigest">The display-blend declaration's digest, or null when none is declared.</param>
    /// <returns>The request.</returns>
    private static NativeSceneCaptureRequest CreateRequest(int width, int height,
        NativeSceneAppearance appearance, string? displayBlendsDigest = null)
    {
        return new NativeSceneCaptureRequest(width, height, appearance)
        {
            Preparation = Preparation,
            Limits = Limits,
            MaximumTargetBytes = ClassicWorldNativeCaptureOptions.MaximumTargetBytes,
            MaximumReadbackBytes = ClassicWorldNativeCaptureOptions.MaximumReadbackBytes,
            IgnoreOutputAlpha = true,
            LoopClip = false,
            DisplayBlendsDigest = displayBlendsDigest
        };
    }

    /// <summary>Names the adapter the capture device selects, by the rule Shared's device applies (see <see cref="AdapterSelection" />).</summary>
    /// <returns>The adapter description, "none", or why enumeration failed.</returns>
    private static string DescribeAdapter()
    {
        try
        {
            using var factory = DXGI.CreateDXGIFactory2<IDXGIFactory4>(false);
            for (uint index = 0; factory.EnumAdapters1(index, out var adapter).Success && adapter is not null; index++)
            {
                using (adapter)
                {
                    var description = adapter.Description1;
                    if ((description.Flags & AdapterFlags.Software) != 0) continue;
                    var result = D3D12.D3D12CreateDevice(adapter, FeatureLevel.Level_11_0, out ID3D12Device? device);
                    if (result.Failure || device is null)
                    {
                        device?.Dispose();
                        continue;
                    }

                    device.Dispose();
                    return description.Description;
                }
            }

            return "none";
        }
        catch (Exception exception) when (exception is SharpGenException or DllNotFoundException or
                                              EntryPointNotFoundException or InvalidOperationException or
                                              NotSupportedException)
        {
            return "unavailable: " + exception.Message;
        }
    }

    /// <summary>
    ///     Hashes the profile's install markers under the opened root, the files that identified the game: under a tree's
    ///     directory, or inside a disc image root as its members (<see cref="ClassicCaptureMarkers" />, psp-zone-export).
    /// </summary>
    /// <param name="source">The world source, for the profile and root.</param>
    /// <param name="token">Cancellation during hashing.</param>
    /// <returns>One record per marker entry: the first existing alternative with its digest, or a note.</returns>
    private static Task<IReadOnlyList<ClassicCaptureMarker>> HashMarkersAsync(ClassicWorldSource source,
        CancellationToken token)
    {
        return ClassicCaptureMarkers.HashAsync(source.Profile.InstallMarkers, source.InstallRoot, ArchiveReader.Opener,
            ClassicWorldNativeCaptureOptions.MaximumMarkerBytes, token);
    }

    /// <summary>Proves the hashed markers are unchanged before any capture output is published.</summary>
    /// <param name="markers">The markers hashed before the capture.</param>
    /// <param name="token">Cancellation during the final streaming comparison.</param>
    /// <returns>Completion only if every digested marker still has its digest.</returns>
    /// <exception cref="IOException">A marker's bytes changed during the capture.</exception>
    private static Task VerifyMarkersUnchangedAsync(IReadOnlyList<ClassicCaptureMarker> markers,
        CancellationToken token)
    {
        return ClassicCaptureMarkers.VerifyUnchangedAsync(markers, ArchiveReader.Opener,
            ClassicWorldNativeCaptureOptions.MaximumMarkerBytes, token);
    }

    /// <summary>Opens a nonempty bounded file read-only and prevents cooperating Windows writers from changing it.</summary>
    /// <param name="path">One marker or completed PNG path.</param>
    /// <param name="maximumBytes">Inclusive per-file byte limit before hashing.</param>
    /// <returns>A caller-owned read handle.</returns>
    private static FileStream OpenBounded(string path, long maximumBytes)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        try
        {
            if (stream.Length is <= 0 || stream.Length > maximumBytes)
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{path}' exceeds the nonempty {maximumBytes}-byte capture admission."));
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>Hashes the entire bounded handle and restores its position.</summary>
    /// <param name="stream">An owned seekable handle already admitted by length.</param>
    /// <param name="token">Cancellation during bounded streaming.</param>
    /// <returns>The lowercase raw-byte SHA-256 digest.</returns>
    private static async Task<string> HashAsync(FileStream stream, CancellationToken token)
    {
        stream.Position = 0;
        var hash = await SHA256.HashDataAsync(stream, token).ConfigureAwait(false);
        stream.Position = 0;
        return Convert.ToHexStringLower(hash);
    }

    /// <summary>Writes the receipt by hand (no reflection: the CLI is trimmed).</summary>
    /// <param name="input">Everything the capture measured.</param>
    /// <returns>The indented UTF-8 JSON.</returns>
    private static byte[] WriteReceipt(ClassicWorldReceiptInput input)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            var source = input.Install.Source;
            writer.WriteStartObject();
            writer.WriteString("schema", Schema);
            writer.WriteString("scope", Scope);
            writer.WriteString("profile", source.Profile.Game.ToString());
            writer.WriteString("worldDimensions", source.Profile.WorldDimensions.ToString());
            writer.WriteString("dataRoot", input.Options.DataRoot);
            writer.WriteString("installRoot", source.InstallRoot);
            writer.WriteBoolean("installDetected", input.Install.Detected);
            writer.WriteNumber("sourceGeneration", source.CurrentGeneration);
            WriteMarkers(writer, input.Markers);
            writer.WriteStartObject("catalog");
            writer.WriteNumber("groups", input.Catalog.Groups.Count);
            writer.WriteNumber("entries", input.Catalog.Entries.Count);
            writer.WriteNumber("sceneEntries", input.Catalog.Entries.Count(static entry => entry.HasScene3D));
            writer.WriteEndObject();
            WriteEntry(writer, input.Catalog, input.Entry);
            WriteDocument(writer, input.Presentation.Document);
            WriteComposition(writer, input.Composition, input.Options,
                ClassicWorldNativeCaptureSelection.HiddenLayerSets(input.Options, source));
            WriteComposed(writer, input.Composition.Map.Document);
            WritePaletteLight(writer, input.Composition.Map.Document, source.PaletteLights,
                input.Camera.Camera.Pose.Position, input.Camera.Camera.Pose.Forward,
                input.Camera.Camera.Lens.IsPerspective, input.Presentation.Document.PaletteLightLens);
            WriteCamera(writer, input.Camera, input.Options.Pose);
            WriteAppearance(writer, input.Request);
            WriteRequest(writer, input.Request, ClassicWorldNativeCaptureSelection.DistanceFade(input.Options, source),
                input.Options.GameLens);
            writer.WriteStartObject("adapter");
            writer.WriteString("name", input.Adapter);
            writer.WriteString("selection", AdapterSelection);
            writer.WriteEndObject();
            WriteTimings(writer, input.Timings);
            writer.WriteString("captureState", "completed");
            writer.WriteStartObject("output");
            writer.WriteString("pngPath", input.PngPath);
            writer.WriteNumber("pngLength", input.PngLength);
            writer.WriteString("pngSha256", input.PngSha256);
            writer.WriteString("rgbaSha256", Convert.ToHexStringLower(SHA256.HashData(input.Image.Pixels.Span)));
            writer.WriteNumber("width", input.Image.Width);
            writer.WriteNumber("height", input.Image.Height);
            writer.WriteEndObject();
            writer.WriteBoolean("nativeDisposalSucceeded", true);
            writer.WriteBoolean("inputHashesUnchanged", true);
            writer.WriteEndObject();
        }

        return buffer.ToArray();
    }

    /// <summary>Writes the hashed install markers.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="markers">The markers.</param>
    private static void WriteMarkers(Utf8JsonWriter writer, IReadOnlyList<ClassicCaptureMarker> markers)
    {
        writer.WriteStartArray("inputs");
        foreach (var marker in markers)
        {
            writer.WriteStartObject();
            writer.WriteString("path", marker.Path);
            writer.WriteNumber("length", marker.Length);
            writer.WriteString("sha256", marker.Sha256);
            if (marker.Note is { } note) writer.WriteString("note", note);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes the captured entry.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="catalog">The catalog, for the entry's group path.</param>
    /// <param name="entry">The entry.</param>
    private static void WriteEntry(Utf8JsonWriter writer, WorldCatalog catalog, WorldEntry entry)
    {
        writer.WriteStartObject("entry");
        writer.WriteString("id", entry.Id);
        writer.WriteString("label", entry.Label);
        writer.WriteString("kind", entry.Kind.ToString());
        writer.WriteString("detail", entry.Detail);
        writer.WriteString("groupId", entry.GroupId);
        writer.WriteString("parentId", entry.ParentId);
        writer.WriteBoolean("hasMap2D", entry.HasMap2D);
        writer.WriteBoolean("hasScene3D", entry.HasScene3D);
        if (entry.ContentCount is { } count) writer.WriteNumber("contentCount", count);
        writer.WriteStartArray("groupPath");
        foreach (var group in catalog.GetGroupPath(entry.Id)) writer.WriteStringValue(group.Id);
        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>Writes the scene document's counts and frame.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="document">The scene document.</param>
    private static void WriteDocument(Utf8JsonWriter writer, WorldSceneDocument document)
    {
        writer.WriteStartObject("document");
        writer.WriteNumber("instances", document.Instances.Count);
        writer.WriteNumber("billboards", document.Billboards.Count);
        writer.WriteNumber("lights", document.Lights.Count);
        writer.WriteNumber("waterPlanes", document.WaterPlanes.Count);
        writer.WriteBoolean("streamsChunks", document.ChunkSource is not null);
        writer.WriteBoolean("hasStartPose", document.StartPose is not null);
        writer.WriteBoolean("hasCollision", document.Collision is not null);
        writer.WriteBoolean("hasGroundCollision", document.GroundCollision is not null);
        writer.WriteBoolean("canWalk", document.CanWalk);
        writer.WriteBoolean("hasMotionOptions", document.MotionOptions is not null);
        writer.WriteNumber("legendCategories", document.Legend.Categories.Count);
        WriteVector(writer, "worldUp", document.WorldUp);
        if (document.MapPlaneNormal is { } normal) WriteVector(writer, "mapPlaneNormal", normal);
        writer.WriteStartObject("coordinates");
        writer.WriteString("worldId", document.Coordinates.WorldId);
        writer.WriteString("cellId", document.Coordinates.CellId);
        writer.WriteString("units", document.Coordinates.Units);
        writer.WriteBoolean("hasWorldMapping", document.Coordinates.HasWorldMapping);
        writer.WriteEndObject();
        WriteUnits(writer, "units", document.Units);
        WriteBounds(writer, document.Bounds);
        writer.WriteEndObject();
    }

    /// <summary>Writes the composition plan, what loaded and what the map numbers.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="composition">The composition.</param>
    /// <param name="options">The request, for the faithful filtering.</param>
    /// <param name="hiddenLayerSets">The layer sets the composition turned off: the request's and the adapter's.</param>
    private static void WriteComposition(Utf8JsonWriter writer, ClassicWorldComposition composition,
        ClassicWorldNativeCaptureOptions options, IReadOnlyList<string> hiddenLayerSets)
    {
        var plan = composition.Plan;
        writer.WriteStartObject("composition");
        writer.WriteString("excludedStates", ExcludedStates.ToString());
        writer.WriteNumber("maximumPlacements", ClassicWorldNativeCaptureOptions.MaximumPlacements);
        writer.WriteBoolean("pointSampledTextures", options.PointSampledTextures);
        writer.WriteStartArray("hiddenLayerSets");
        foreach (var id in hiddenLayerSets) writer.WriteStringValue(id);
        writer.WriteEndArray();
        writer.WriteString("states", plan.States.ToString());
        writer.WriteNumber("candidateCount", plan.CandidateCount);
        writer.WriteNumber("excludedCount", plan.ExcludedCount);
        writer.WriteNumber("plannedPlacements", plan.PlacementCount);
        writer.WriteNumber("composedPlacements", composition.Map.PlacementCount);
        writer.WriteNumber("missingModels", composition.MissingCount);
        writer.WriteNumber("distinctModels", plan.ModelKeys.Count);
        writer.WriteNumber("loadedModels", composition.Models.Count(static load => load.Model is not null));
        writer.WriteNumber("selectableElements", composition.Map.SelectableElementIds.Count);
        writer.WriteNumber("pickOccurrences", composition.Map.PickOccurrenceCount);
        writer.WriteStartArray("notes");
        if (composition.MissingCount > 0)
            writer.WriteStringValue(string.Create(CultureInfo.InvariantCulture,
                $"{composition.MissingCount} of {plan.PlacementCount} placements could not load their model (WorldScene.MissingModels)."));
        var layered = composition.Models.Select(static load => load.Lowering).OfType<WorldSceneLayerLowering>()
            .Where(static lowering => lowering.IsLowered).ToArray();
        if (layered.Length > 0)
            writer.WriteStringValue(string.Create(CultureInfo.InvariantCulture,
                $"{layered.Sum(static lowering => lowering.SetCount)} source layer sets were lowered: {layered.Sum(static lowering => lowering.DrawnSetCount)} drawn, {layered.Sum(static lowering => lowering.HiddenSetCount - lowering.ViewerHiddenSetCount)} non-default alternatives hidden, {layered.Sum(static lowering => lowering.ViewerHiddenSetCount)} turned off (WorldScene.LayersLowered)."));
        // The presenter notes a source lowering when it lowered primitives, images or samplers (Shared NativeWorldScenePresenter).
        var sourced = composition.Models.Select(static load => load.Sources).OfType<WorldSceneSourceLowering>()
            .Where(static lowering => lowering.LoweredPrimitiveCount > 0 || lowering.LoweredImageCount > 0 ||
                                      lowering.MergedSamplerCount > 0).ToArray();
        if (sourced.Length > 0)
            writer.WriteStringValue(string.Create(CultureInfo.InvariantCulture,
                $"{sourced.Sum(static lowering => lowering.LoweredPrimitiveCount)} source primitives were lowered, {sourced.Sum(static lowering => lowering.RenormalizedNormalCount)} vertex normals rescaled, {sourced.Sum(static lowering => lowering.LoweredImageCount)} images drawn from their PNG and {sourced.Sum(static lowering => lowering.MergedSamplerCount)} equal-valued samplers merged (WorldScene.SourcesLowered)."));
        if ((plan.States & (WorldSceneCompositionStates.StreamedContentSkipped |
                            WorldSceneCompositionStates.BillboardsSkipped |
                            WorldSceneCompositionStates.LightsSkipped |
                            WorldSceneCompositionStates.WaterSkipped)) != 0)
            writer.WriteStringValue(
                "Streamed cells, billboards, lights or water are not drawn by the default view (WorldScene.Skipped).");
        if ((plan.States & WorldSceneCompositionStates.DuplicateElementIds) != 0)
            writer.WriteStringValue("Several placements share an element identity (WorldScene.Duplicates).");
        writer.WriteEndArray();
        writer.WriteStartArray("models");
        foreach (var load in composition.Models)
        {
            writer.WriteStartObject();
            writer.WriteString("key", load.Key);
            writer.WriteBoolean("loaded", load.Model is not null);
            if (load.Model is { } model)
            {
                writer.WriteString("name", model.Name);
                writer.WriteString("sourceFormat", model.SourceFormat);
                writer.WriteNumber("nodes", model.Nodes.Count);
                writer.WriteNumber("meshes", model.Meshes.Count);
                writer.WriteNumber("materials", model.Materials.Count);
                writer.WriteNumber("images", model.Images.Count);
                writer.WriteNumber("animations", model.Animations.Count);
            }

            if (load.Lowering is { IsLowered: true } lowering)
            {
                writer.WriteStartObject("layerSets");
                writer.WriteNumber("sets", lowering.SetCount);
                writer.WriteNumber("drawnSets", lowering.DrawnSetCount);
                writer.WriteNumber("hiddenSets", lowering.HiddenSetCount);
                writer.WriteNumber("suppressedNodes", lowering.HiddenNodeCount);
                writer.WriteStartArray("decisions");
                foreach (var set in lowering.Sets)
                {
                    writer.WriteStartObject();
                    writer.WriteString("id", set.Id);
                    writer.WriteBoolean("defaultOn", set.DefaultOn);
                    writer.WriteBoolean("drawn", set.IsDrawn);
                    if (set.IsViewerHidden) writer.WriteBoolean("turnedOff", true);
                    writer.WriteNumber("members", set.MemberCount);
                    if (set.ExclusiveGroup is { } group) writer.WriteString("exclusiveGroup", group);
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            if (load.Sources is { IsLowered: true } source) WriteSourceForms(writer, source);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>Writes what the source-form lowering dropped or rescaled for one model.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="source">The model's source-form lowering.</param>
    private static void WriteSourceForms(Utf8JsonWriter writer, WorldSceneSourceLowering source)
    {
        writer.WriteStartObject("sourceForms");
        writer.WriteNumber("primitives", source.LoweredPrimitiveCount);
        writer.WriteNumber("normalProvenance", source.NormalProvenanceCount);
        writer.WriteNumber("faceLists", source.FaceListCount);
        writer.WriteNumber("pointIndices", source.PointIndexCount);
        writer.WriteNumber("attributeStreams", source.AttributeStreamCount);
        writer.WriteNumber("renormalizedNormals", source.RenormalizedNormalCount);
        if (source.MinimumRenormalizedLengthSquared is { } minimum)
            writer.WriteNumber("minimumLengthSquared", minimum);
        if (source.MaximumRenormalizedLengthSquared is { } maximum)
            writer.WriteNumber("maximumLengthSquared", maximum);
        writer.WriteNumber("extrasCharacters", source.ExtrasCharacterCount);
        writer.WriteNumber("images", source.LoweredImageCount);
        writer.WriteNumber("mergedSamplers", source.MergedSamplerCount);
        writer.WriteEndObject();
    }

    /// <summary>Writes the composed document's counts.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="composed">The composed document.</param>
    private static void WriteComposed(Utf8JsonWriter writer, ModelDocument composed)
    {
        writer.WriteStartObject("composed");
        writer.WriteString("name", composed.Name);
        writer.WriteString("sourceFormat", composed.SourceFormat);
        writer.WriteString("sourceIdentity", composed.SourceIdentity);
        writer.WriteNumber("defaultSceneIndex", composed.DefaultSceneIndex);
        writer.WriteNumber("scenes", composed.Scenes.Count);
        writer.WriteNumber("nodes", composed.Nodes.Count);
        writer.WriteNumber("meshes", composed.Meshes.Count);
        writer.WriteNumber("materials", composed.Materials.Count);
        writer.WriteNumber("images", composed.Images.Count);
        writer.WriteNumber("samplers", composed.Samplers.Count);
        writer.WriteNumber("animations", composed.Animations.Count);
        writer.WriteNumber("skins", composed.Skins.Count);
        writer.WriteNumber("nativeStates", composed.NativeStates.Count);
        writer.WriteNumber("diagnostics", composed.Diagnostics.Count);
        if (composed.Units is { } units) WriteUnits(writer, "units", units);
        else writer.WriteNull("units");
        writer.WriteEndObject();
    }

    /// <summary>
    ///     Writes what the palette light route draws (see the type remarks): the program revision, the programmed materials,
    ///     each environment the composed document names, ordered by id, with its digest, revision and the state the capture's
    ///     eye selects (or a note when it does not resolve, which the route refuses), and the camera members' presence.
    /// </summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="composed">The composed document.</param>
    /// <param name="registry">The registry the route resolves through.</param>
    /// <param name="eye">The capture camera's position in the composed document's coordinates.</param>
    /// <param name="forward">The capture camera's forward direction.</param>
    /// <param name="isPerspective">Whether the capture camera's projection is a perspective one.</param>
    /// <param name="lens">
    ///     The scene's palette light lens control, or null: with one, the state the route reads at this camera is
    ///     written as <c>lens</c> (design d20 3.7), evaluated as the route evaluates it (the forward normalized by
    ///     division, -Z for a zero forward; each fade clamped to 0 to 1, a NaN fade 1; a non-finite direction zero).
    /// </param>
    private static void WritePaletteLight(Utf8JsonWriter writer, ModelDocument composed,
        ClassicPaletteLightRegistry registry, Vector3 eye, Vector3 forward, bool isPerspective,
        IScenePaletteLightLensControl? lens)
    {
        var programs = composed.Materials.Select(static material => material.Source?.PaletteLight)
            .OfType<ScenePaletteLightProgram>().ToArray();
        writer.WriteStartObject("paletteLight");
        writer.WriteString("programRevision", ScenePaletteLightRoute.ProgramRevision);
        writer.WriteNumber("programmedMaterials", programs.Length);
        writer.WriteBoolean("uncorrectedCameraMembers", UncorrectedCameraMembers);
        writer.WriteString("filtering", PaletteLightFiltering);
        writer.WriteStartArray("environments");
        foreach (var id in programs.Select(static program => program.Environment).Distinct(StringComparer.Ordinal)
                     .Order(StringComparer.Ordinal))
        {
            writer.WriteStartObject();
            writer.WriteString("id", id);
            if (registry.Resolve(id) is { } environment)
            {
                writer.WriteString("digest", environment.Digest);
                writer.WriteString("revision", environment.Revision);
                writer.WriteString("state", environment.States[environment.SelectState(eye)].Id);
                writer.WriteNumber("states", environment.States.Count);
            }
            else
            {
                writer.WriteNull("digest");
                writer.WriteString("note", "unresolved: no source generation registered it");
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        if (lens is not null)
        {
            var length = forward.Length();
            var direction = length > 0 ? forward / length : -Vector3.UnitZ;
            var environmentId = programs.Select(static program => program.Environment).Order(StringComparer.Ordinal)
                .FirstOrDefault() ?? string.Empty;
            var state = lens.Evaluate(new ScenePaletteLightLensFrame(environmentId, eye, direction, isPerspective));
            var ahead = float.IsFinite(state.Ahead.X) && float.IsFinite(state.Ahead.Y) && float.IsFinite(state.Ahead.Z)
                ? state.Ahead
                : Vector3.Zero;
            writer.WriteStartObject("lens");
            writer.WriteNumber("fade", LensFade(state.Fade));
            writer.WriteStartArray("ahead");
            writer.WriteNumberValue(ahead.X);
            writer.WriteNumberValue(ahead.Y);
            writer.WriteNumberValue(ahead.Z);
            writer.WriteEndArray();
            writer.WriteNumber("artFade", LensFade(state.ArtFade));
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    /// <summary>A lens fade as the route reads it: clamped to 0 to 1, a NaN fade 1.</summary>
    private static float LensFade(float value)
    {
        return float.IsNaN(value) ? 1f : Math.Clamp(value, 0f, 1f);
    }

    /// <summary>Writes the camera, how it was chosen, and the motion constants it derives from.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="camera">The camera and its inputs.</param>
    /// <param name="explicitPose">The explicit pose when one was given.</param>
    private static void WriteCamera(Utf8JsonWriter writer, ClassicWorldCamera camera,
        ClassicWorldCapturePose? explicitPose)
    {
        var state = camera.Camera;
        writer.WriteStartObject("camera");
        writer.WriteString("framing", camera.Framing);
        if (explicitPose is { } pose)
        {
            writer.WriteStartObject("explicitPose");
            writer.WriteNumber("x", pose.X);
            writer.WriteNumber("y", pose.Y);
            writer.WriteNumber("z", pose.Z);
            writer.WriteNumber("yawDegrees", pose.YawDegrees);
            writer.WriteNumber("pitchDegrees", pose.PitchDegrees);
            writer.WriteEndObject();
        }

        WriteVector(writer, "worldUp", camera.Up);
        WriteVector(writer, "front", camera.Front);
        WriteVector(writer, "eye", state.Pose.Position);
        WriteVector(writer, "forward", state.Pose.Forward);
        WriteVector(writer, "right", state.Pose.Right);
        WriteVector(writer, "up", state.Pose.Up);
        WriteVector(writer, "pivot", state.Pivot);
        writer.WriteNumber("distance", state.Distance);
        writer.WriteStartObject("lens");
        writer.WriteBoolean("perspective", state.Lens.IsPerspective);
        writer.WriteNumber("verticalExtent", state.Lens.VerticalExtent);
        writer.WriteNumber("near", state.Lens.Near);
        writer.WriteNumber("far", state.Lens.Far);
        writer.WriteEndObject();
        writer.WriteStartObject("limits");
        writer.WriteNumber("minimumDistance", state.Limits.MinimumDistance);
        writer.WriteNumber("maximumDistance", state.Limits.MaximumDistance);
        writer.WriteNumber("minimumOrthographicHeight", state.Limits.MinimumOrthographicHeight);
        writer.WriteNumber("maximumOrthographicHeight", state.Limits.MaximumOrthographicHeight);
        writer.WriteEndObject();
        writer.WriteStartObject("motion");
        writer.WriteNumber("unitScale", camera.Motion.UnitScale);
        writer.WriteNumber("eyeHeight", camera.Motion.EyeHeight);
        writer.WriteNumber("flySpeed", camera.Motion.FlySpeed);
        writer.WriteNumber("walkSpeed", camera.Motion.WalkSpeed);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>Writes the lighting, the clear color and the screen background with the frame it drew.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="request">The capture request, for its appearance and background frame.</param>
    private static void WriteAppearance(Utf8JsonWriter writer, NativeSceneCaptureRequest request)
    {
        var appearance = request.Appearance;
        writer.WriteStartObject("appearance");
        WriteVector(writer, "background", appearance.Background);
        WriteVector(writer, "lightDirection", appearance.LightDirection);
        writer.WriteNumber("lightIntensity", appearance.LightIntensity);
        WriteVector(writer, "ambient", appearance.Ambient);
        writer.WriteBoolean("wireframe", appearance.Wireframe);
        if (appearance.ScreenBackground is { } screenBackground)
        {
            // Context for the comparer (reported, never refused): which source painted behind the scene, at which frame
            // (Shared's rule for a capture, NativeSceneCapture.RenderNative: the request's frame, else the source's first),
            // and what it painted, so a sky-only difference between two captures is explained by the receipts. A capture
            // without a screen background writes no member, so its appearance block reads as before 2026-10-20.
            writer.WriteStartObject("screenBackground");
            writer.WriteString("source", screenBackground.GetType().Name);
            writer.WriteNumber("frame", request.BackgroundFrame ?? screenBackground.FirstFrame);
            writer.WriteNumber("firstFrame", screenBackground.FirstFrame);
            writer.WriteNumber("framesPerSecond", screenBackground.FramesPerSecond);
            if (screenBackground is RedguardSkyBackground sky)
            {
                writer.WriteBoolean("isBand", sky.Renderer.IsBand);
                writer.WriteBoolean("isAnimated", sky.Renderer.IsAnimated);
                writer.WriteString("description", sky.Renderer.Summary());
            }
            else if (screenBackground is DaggerfallSkyBackground daggerfall)
            {
                writer.WriteString("description", daggerfall.Renderer.Summary());
            }
            else if (screenBackground is ArenaSkyBackground arena)
            {
                writer.WriteString("description", arena.Renderer.Summary());
            }
            else if (screenBackground is BattlespireEnvironmentBackground battlespire)
            {
                writer.WriteBoolean("isAnimated", battlespire.Renderer.IsAnimated);
                writer.WriteString("description", battlespire.Renderer.Summary());
            }

            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    /// <summary>Writes the output size, output policy and every budget as a number.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="request">The capture request.</param>
    /// <param name="distanceFade">
    ///     The request's distance fade (D9): on or off for a Stormhold or Dawnstar scene, none for every other game
    ///     (<see cref="ClassicWorldNativeCaptureSelection.DistanceFade" />).
    /// </param>
    /// <param name="gameLens">
    ///     The request's Game lens strength (<c>--game-lens</c>, checked by
    ///     <see cref="ClassicWorldNativeCaptureSelection.ApplyGameLens" />), written as request.gameLens when above 0;
    ///     no member at 0.
    /// </param>
    private static void WriteRequest(Utf8JsonWriter writer, NativeSceneCaptureRequest request, string distanceFade,
        double gameLens)
    {
        writer.WriteStartObject("request");
        writer.WriteNumber("width", request.Width);
        writer.WriteNumber("height", request.Height);
        writer.WriteNumber("aspectRatio", request.AspectRatio);
        if (request.Appearance.PreferredAspectRatio is { } preferred)
        {
            writer.WriteString("framingPolicy", ClassicCaptureReceipt.SourceAspectPolicy);
            writer.WriteNumber("preferredAspectRatio", preferred);
        }
        else
        {
            writer.WriteString("framingPolicy", ClassicCaptureReceipt.FillPolicy);
            writer.WriteNull("preferredAspectRatio");
        }
        writer.WriteString("distanceFade", distanceFade);
        writer.WriteBoolean("ignoreOutputAlpha", request.IgnoreOutputAlpha);
        writer.WriteNumber("backgroundAlpha", request.BackgroundAlpha);
        if (request.DisplayBlendsDigest is { } displayBlends)
        {
            // Which stock display-blend declaration drew the picture (Shared checked it against the acquired input): a
            // request fact the comparer refuses on when it differs. A capture without one writes no member.
            writer.WriteString("displayBlendsDigest", displayBlends);
        }

        if (gameLens > 0)
        {
            // The Game lens's strength (Stormhold and Dawnstar): a request fact the comparer refuses on when it
            // differs, and the capture gate replays as --game-lens. A capture without the lens writes no member.
            writer.WriteNumber("gameLens", gameLens);
        }

        writer.WriteBoolean("loopClip", request.LoopClip);
        writer.WriteBoolean("frameFromRestPose", request.FrameFromRestPose);
        writer.WriteStartObject("budgets");
        writer.WriteNumber("preparationSampleBytes", request.Preparation.MaximumSampleBytes);
        writer.WriteNumber("preparationEncodedImageBytes", request.Preparation.MaximumEncodedImageBytes);
        writer.WriteNumber("preparationPixelBytes", request.Preparation.MaximumPixelBytes);
        writer.WriteNumber("minimumReciprocalCondition", request.Preparation.MinimumReciprocalCondition);
        writer.WriteNumber("geometryBytes", request.Limits.GeometryBytes);
        writer.WriteNumber("textureBytes", request.Limits.TextureBytes);
        writer.WriteNumber("depthBytes", request.Limits.DepthBytes);
        writer.WriteNumber("inspectionBytes", request.Limits.InspectionBytes);
        writer.WriteNumber("presentedNormalBytes", request.Limits.PresentedNormalBytes);
        writer.WriteNumber("transmissionBytes", request.Limits.TransmissionBytes);
        writer.WriteNumber("multisampleColorBytes", request.Limits.MultisampleColorBytes);
        writer.WriteNumber("maximumTargetBytes", request.MaximumTargetBytes);
        writer.WriteNumber("maximumReadbackBytes", request.MaximumReadbackBytes);
        writer.WriteNumber("maximumPlacements", ClassicWorldNativeCaptureOptions.MaximumPlacements);
        writer.WriteNumber("maximumMarkerBytes", ClassicWorldNativeCaptureOptions.MaximumMarkerBytes);
        writer.WriteNumber("maximumPngBytes", ClassicWorldNativeCaptureOptions.MaximumPngBytes);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    /// <summary>Writes the elapsed times of each phase.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="timings">The timings.</param>
    private static void WriteTimings(Utf8JsonWriter writer, ClassicWorldTimings timings)
    {
        writer.WriteStartObject("elapsedMilliseconds");
        writer.WriteNumber("install", timings.InstallMs);
        writer.WriteNumber("catalog", timings.CatalogMs);
        writer.WriteNumber("scene", timings.SceneMs);
        writer.WriteNumber("models", timings.ModelsMs);
        writer.WriteNumber("compose", timings.ComposeMs);
        writer.WriteNumber("capture", timings.CaptureMs);
        writer.WriteNumber("png", timings.PngMs);
        writer.WriteNumber("total", timings.TotalMs);
        writer.WriteEndObject();
    }

    /// <summary>Writes a unit declaration.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="name">The property name.</param>
    /// <param name="units">The units.</param>
    private static void WriteUnits(Utf8JsonWriter writer, string name, SceneUnits units)
    {
        writer.WriteStartObject(name);
        writer.WriteNumber("metersPerUnit", units.MetersPerUnit);
        writer.WriteString("provenance", units.Provenance.ToString());
        writer.WriteString("evidence", units.Evidence);
        writer.WriteEndObject();
    }

    /// <summary>Writes a document-space box.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="bounds">The bounds.</param>
    private static void WriteBounds(Utf8JsonWriter writer, Bounds3 bounds)
    {
        writer.WriteStartObject("bounds");
        WriteVector(writer, "minimum", bounds.Minimum);
        WriteVector(writer, "maximum", bounds.Maximum);
        WriteVector(writer, "center", bounds.Center);
        writer.WriteNumber("radius", bounds.Radius);
        writer.WriteEndObject();
    }

    /// <summary>Writes a vector as a three-number array.</summary>
    /// <param name="writer">The receipt writer.</param>
    /// <param name="name">The property name.</param>
    /// <param name="value">The vector.</param>
    private static void WriteVector(Utf8JsonWriter writer, string name, Vector3 value)
    {
        writer.WriteStartArray(name);
        writer.WriteNumberValue(value.X);
        writer.WriteNumberValue(value.Y);
        writer.WriteNumberValue(value.Z);
        writer.WriteEndArray();
    }

    /// <summary>One planned model key and what the content provider returned for it.</summary>
    /// <param name="Key">The model key.</param>
    /// <param name="Model">
    ///     The model as composed (layer sets and source forms lowered), or null when the key resolved to nothing.
    /// </param>
    /// <param name="Lowering">The world policy's layer-set lowering of the loaded model, or null when nothing loaded.</param>
    /// <param name="Sources">The source-form lowering that followed it, or null when nothing loaded.</param>
    private sealed record ClassicWorldModelLoad(string Key, ModelDocument? Model, WorldSceneLayerLowering? Lowering,
        WorldSceneSourceLowering? Sources);

    /// <summary>A completed composition: the plan, the map of the composed document, and what was loaded.</summary>
    /// <param name="Plan">The admitted plan.</param>
    /// <param name="Map">The element map of the composed document.</param>
    /// <param name="InstanceIndices">Each composed placement's index into the scene document's instances.</param>
    /// <param name="MissingCount">The planned placements left out because their model could not be loaded.</param>
    /// <param name="Models">Each distinct model key with its loaded model.</param>
    /// <param name="ModelsMilliseconds">Time spent loading the models.</param>
    /// <param name="ComposeMilliseconds">Time spent composing and mapping.</param>
    private sealed record ClassicWorldComposition(WorldSceneCompositionPlan Plan, WorldSceneCompositionMap Map,
        IReadOnlyList<int> InstanceIndices, int MissingCount, IReadOnlyList<ClassicWorldModelLoad> Models,
        long ModelsMilliseconds, long ComposeMilliseconds);

    /// <summary>The chosen camera and the values the camera plan derived it from.</summary>
    /// <param name="Camera">The camera.</param>
    /// <param name="Up">The normalized world up handed to the plan.</param>
    /// <param name="Front">The ground-plane direction toward the map's top.</param>
    /// <param name="Motion">The document's motion options.</param>
    /// <param name="Framing">startPose, sceneFraming or explicit.</param>
    /// <param name="PreferredAspectRatio">The source aspect the picture is framed in, or null when it fills the output.</param>
    private sealed record ClassicWorldCamera(CameraNavigationState Camera, Vector3 Up, Vector3 Front,
        CameraMotionOptions Motion, string Framing, double? PreferredAspectRatio);

    /// <summary>Elapsed milliseconds per phase.</summary>
    /// <param name="InstallMs">Resolving the install and hashing its markers.</param>
    /// <param name="CatalogMs">Loading the catalog and selecting the entry.</param>
    /// <param name="SceneMs">Loading the scene document.</param>
    /// <param name="ModelsMs">Loading the models.</param>
    /// <param name="ComposeMs">Composing and mapping.</param>
    /// <param name="CaptureMs">Native preparation, rendering, readback and retirement.</param>
    /// <param name="PngMs">Encoding and publishing the PNG.</param>
    /// <param name="TotalMs">Everything up to the receipt.</param>
    private sealed record ClassicWorldTimings(long InstallMs, long CatalogMs, long SceneMs, long ModelsMs,
        long ComposeMs, long CaptureMs, long PngMs, long TotalMs);

    /// <summary>Everything the receipt records.</summary>
    /// <param name="Options">The request.</param>
    /// <param name="Install">The resolved install.</param>
    /// <param name="Markers">The hashed markers.</param>
    /// <param name="Catalog">The catalog.</param>
    /// <param name="Entry">The captured entry.</param>
    /// <param name="Presentation">The loaded scene.</param>
    /// <param name="Composition">The composition.</param>
    /// <param name="Camera">The camera.</param>
    /// <param name="Request">The capture request.</param>
    /// <param name="Image">The captured pixels.</param>
    /// <param name="Adapter">The adapter description.</param>
    /// <param name="PngPath">The published PNG.</param>
    /// <param name="PngLength">Its length.</param>
    /// <param name="PngSha256">Its digest.</param>
    /// <param name="Timings">The phase timings.</param>
    private sealed record ClassicWorldReceiptInput(ClassicWorldNativeCaptureOptions Options,
        ClassicWorldCaptureInstall Install, IReadOnlyList<ClassicCaptureMarker> Markers, WorldCatalog Catalog,
        WorldEntry Entry, WorldScenePresentation Presentation, ClassicWorldComposition Composition,
        ClassicWorldCamera Camera, NativeSceneCaptureRequest Request, DecodedImage Image, string Adapter,
        string PngPath, long PngLength, string PngSha256, ClassicWorldTimings Timings);
}
