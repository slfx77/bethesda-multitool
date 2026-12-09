using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

namespace BethesdaRendererProfiler;

internal sealed record RendererProfilerOptions
{
    internal const string DefaultStressScene = "WastelandNVHeavy";

    internal static RendererProfilerOptions Default { get; } = CreateDefault();

    internal string? InputPath { get; init; }
    internal string? DataDirectory { get; init; }
    internal IReadOnlyList<string> LoadOrderPaths { get; init; } = [];
    internal bool FillMissingTerrain { get; init; }

    /// <summary>
    ///     Data folders searched for ASSETS ONLY, in priority order — records are never parsed or
    ///     merged from them. Unlike <see cref="LoadOrderPaths" />, which are semantic sources whose
    ///     records join the view, these only contribute their BSAs to mesh/texture resolution.
    ///     Exists so a memory dump can borrow meshes/textures from several game builds at once
    ///     (see <c>WorldViewData.AssetDataDirectories</c>).
    /// </summary>
    internal IReadOnlyList<string> AssetDataDirectories { get; init; } = [];

    internal string ProfileOutputPath { get; init; } = CreateDefaultProfileOutputPath();

    internal string ProfileJsonlOutputPath { get; init; } =
        CreateDefaultProfileJsonlOutputPath(CreateDefaultProfileOutputPath());

    internal int ProfileIntervalMilliseconds { get; init; } = 2000;
    internal int? DurationSeconds { get; init; }

    /// <summary>
    ///     Optional deterministic image captured from the live profile's exact scored camera and
    ///     pixel viewport after <see cref="DurationSeconds" /> elapses, but before shutdown. This is
    ///     deliberately a live-profile epilogue rather than a second capture process so architectural
    ///     A/B runs can prove that their scored renderer state is pixel-equivalent.
    /// </summary>
    internal string? ProfileEndCapturePath { get; init; }

    /// <summary>
    ///     Optional PNG of the LIVE swap chain's back buffer, read back from the first frame presented after
    ///     <see cref="DurationSeconds" /> elapses, at the retained scored camera and viewport. Every other gate image is
    ///     an offscreen capture; this one is the presented frame, so the steps only the live body runs (projection
    ///     modes, the leaf basis and hidden categories the live frame re-asserts, the cell grid, the LDR overlays, the
    ///     multisampled-depth water path) can be compared byte for byte. The live animation clocks run unless
    ///     <see cref="ProfileEndBackBufferClockSeconds" /> pins them.
    /// </summary>
    internal string? ProfileEndBackBufferPath { get; init; }

    /// <summary>
    ///     Optional pinned animation clock, in seconds, for the frame <see cref="ProfileEndBackBufferPath" /> reads back
    ///     (renderer design v3, R0 instrument 5): that frame draws the reference animation and wind, the sky and clouds
    ///     and the water at this time, as <see cref="CaptureAnimationTimeSeconds" /> pins a capture, so two launches can
    ///     present the same frame. Eye adaptation keeps its live history. Null runs the live clocks.
    /// </summary>
    internal float? ProfileEndBackBufferClockSeconds { get; init; }

    /// <summary>
    ///     Optional one-shot export-tile route. After the live loop settles the scene at the requested pose
    ///     (<see cref="ProfileSettleTimeoutSeconds" />), run the World tab's 3D export through the Export tab's own
    ///     pipeline over the <see cref="CaptureExportCells" /> x <see cref="CaptureExportCells" /> exterior cells around
    ///     the camera, write the PNG here (one tile) or beside it as <c>{name}_r{row}_c{col}.png</c> plus
    ///     <c>{name}_manifest.json</c> (several tiles), record each PNG's SHA-256, then exit. The export is otherwise
    ///     reachable only from the Export tab.
    /// </summary>
    internal string? CaptureExportTilePath { get; init; }

    /// <summary>The export-tile route's projection, the Export tab's Projection choice. Default orthographic.</summary>
    internal ProjectionMode CaptureExportProjection { get; init; } = ProjectionMode.Orthographic;

    /// <summary>The export-tile route's direction quadrant, 0 to 3, the Export tab's Direction choice.</summary>
    internal int CaptureExportDirection { get; init; }

    /// <summary>The export-tile route's scale, up to the Export tab's largest preset (4). Default 1.</summary>
    internal float CaptureExportScale { get; init; } = 1f;

    /// <summary>Cells per side of the export-tile route's window around the camera, 1 to 8. Default 1.</summary>
    internal int CaptureExportCells { get; init; } = 1;

    /// <summary>
    ///     Write the inherited-state trace: every World-tab render body (live, capture, top-down, export) records the
    ///     renderer state it inherits from the previous body as <c>inherited-state</c> trace events. Sets
    ///     <c>FALLOUT_VIEWER_INHERITED_STATE_TRACE=1</c> in-process. Reads only, so no pixel changes.
    /// </summary>
    internal bool TraceInheritedState { get; init; }

    /// <summary>
    ///     Optional live-profile warm-up gate. When set, frame aggregates, stalls and GPU rows stay
    ///     outside the scored window until the rendered scene reaches the existing clean, stable
    ///     streaming fixpoint. The timeout is deliberately opt-in because some diagnostic sessions
    ///     are intended to measure cold streaming itself.
    /// </summary>
    internal int? ProfileSettleTimeoutSeconds { get; init; }

    internal string? StressScene { get; init; } = DefaultStressScene;
    internal RendererCameraMotionKind CameraMotion { get; init; } = RendererCameraMotionKind.Static;
    internal float CameraSpeed { get; init; } = 2048f;

    /// <summary>Render distance in cells. Null = keep the worldspace/bookmark default (16 cells).</summary>
    internal float? RenderDistanceCells { get; init; }

    /// <summary>Explicitly permits the live memory governor to reduce effective coverage while retaining the request.</summary>
    internal bool AdaptiveRenderDistance { get; init; }

    /// <summary>
    ///     Optional bounded scene radius for a standalone one-shot perspective capture. Unlike
    ///     <see cref="RenderDistanceCells" />, this capture-only scope may be smaller than the live
    ///     viewer's four-cell interaction floor. Exterior demand uses the viewer's axis-aligned square
    ///     XY footprint: cells are admitted by Chebyshev distance / cell-AABB intersection. Content
    ///     outside that footprint is excluded by design, while the expanded far plane preserves vertical
    ///     geometry belonging to in-scope cells. The capture still has to reach a clean, stable fixpoint
    ///     inside the declared scope.
    /// </summary>
    internal float? CaptureLocalRadiusCells { get; init; }

    internal double StallThresholdMilliseconds { get; init; } = 50;
    internal bool ForceGpuTimestamps { get; init; }
    internal bool ShowFrameStats { get; init; } = true;
    internal bool Verbose { get; init; }
    internal int WindowWidth { get; init; } = 1450;
    internal int WindowHeight { get; init; } = 900;

    /// <summary>
    ///     When set, renders one top-down "Rendered models" overlay (the 2D-map feature) of a
    ///     window around the camera, saves it to this PNG, logs coverage, and exits. Autonomous test for
    ///     the offscreen top-down render path.
    /// </summary>
    internal string? CaptureTopDownPath { get; init; }

    /// <summary>Width/height of the top-down capture window in cells (default 6).</summary>
    internal int CaptureSpanCells { get; init; } = 6;

    /// <summary>
    ///     When set, renders EVERY exterior worldspace and EVERY interior cell in the loaded source
    ///     top-down, one PNG each, into this directory, then exits. Unlike
    ///     <see cref="CaptureTopDownPath" /> — which captures a fixed-size window around one point —
    ///     each render is framed to the subject's own extent, so the whole worldspace or the whole
    ///     interior floor plan fits.
    ///     <para>
    ///         The source is loaded ONCE and every subject rendered from it. Loading a memory dump
    ///         costs seconds to minutes, so a per-subject process would re-pay that hundreds of
    ///         times over a corpus.
    ///     </para>
    /// </summary>
    internal string? CaptureTopDownBatchDirectory { get; init; }

    /// <summary>
    ///     Filename prefix for <see cref="CaptureTopDownBatchDirectory" /> output; each PNG is
    ///     <c>&lt;prefix&gt;_&lt;worldspace-or-interior EditorID&gt;.png</c>. Empty = no prefix.
    /// </summary>
    internal string CaptureNamePrefix { get; init; } = "";

    /// <summary>
    ///     Zoom for batch capture, where 1.0 renders at the reference scale: a standing human figure
    ///     is 64 px tall in the image (see
    ///     <see cref="TrimetricViewProjBuilder.WorldUnitsPerPixelAtUnitScale" />).
    ///     <para>
    ///         A FIXED world-units-per-pixel scale, not a fixed image size. Fitting every subject
    ///         into the same pixel box makes scale meaningless — a broom closet and a worldspace come
    ///         out the same size — and squeezes long thin subjects (a sewer corridor) into a
    ///         letterbox strip where nothing is legible. Here the image dimensions follow the
    ///         content instead.
    ///     </para>
    /// </summary>
    internal float CaptureBatchScale { get; init; } = 1f;

    /// <summary>
    ///     Hard cap on either image dimension, in pixels (default 16384 — the D3D12 maximum texture
    ///     dimension, so the default IS the hardware ceiling). A whole worldspace at the reference
    ///     scale would be tens of thousands of pixels across; when the cap binds, the effective
    ///     scale is reduced to fit.
    /// </summary>
    internal int CaptureBatchMaxPixels { get; init; } = 16384;

    /// <summary>
    ///     When true (the default), batch captures render unlit — every texture at full brightness.
    ///     These images are inventory documents of what a dump holds, and directional shading works
    ///     against that: interiors have no sun, so lit captures came out murky, and half of every
    ///     exterior mesh faces away from the fixed noon light. Pass <c>--capture-batch-lit</c> to
    ///     restore the lit path when shading itself is what a capture is meant to show.
    /// </summary>
    internal bool CaptureBatchFullBright { get; init; } = true;

    /// <summary>
    ///     Compass angles to render per subject: 4 (default) or 1. One tilted view hides whatever
    ///     stands behind its near-side walls; the four-corner set (NE/SE/SW/NW camera positions)
    ///     covers every facade. 1 keeps the primary NE view only. Forced to 1 for the straight-down
    ///     projection, where every yaw produces the same image.
    /// </summary>
    internal int CaptureBatchAngles { get; init; } = 4;

    /// <summary>
    ///     Case-insensitive substring filter on subject EditorIDs. Empty renders everything.
    ///     Exists so one broken subject can be re-rendered for verification without paying for the
    ///     whole dump's sweep.
    /// </summary>
    internal string CaptureBatchFilter { get; init; } = "";

    /// <summary>
    ///     Path to a file of exact subject EditorIDs, one per line (case-insensitive). Unlike
    ///     <see cref="CaptureBatchFilter" /> this never over-selects by substring, and a scripted
    ///     partial re-render can pass hundreds of names without hitting command-line limits.
    /// </summary>
    internal string CaptureBatchFilterFile { get; init; } = "";

    /// <summary>
    ///     Print the subject inventory (name, kind, placement counts, residency-gate verdict) and
    ///     exit without rendering. Needs no GPU and no asset donors — it exists so a driver script
    ///     can diff a dump's CURRENT attribution against an existing corpus manifest and re-render
    ///     only the subjects that changed.
    /// </summary>
    internal bool CaptureBatchListOnly { get; init; }

    /// <summary>
    ///     Per-subject settle budget for batch capture, in seconds (default 90). A subject that has
    ///     not converged by then is saved anyway and reported as unsettled rather than stalling the
    ///     whole corpus — regions with permanently-missing assets never fully quiesce.
    /// </summary>
    internal int CaptureBatchTimeoutSeconds { get; init; } = 90;

    /// <summary>
    ///     Run the conversion-grade mesh rename resolution pass before rendering a dump: resolve
    ///     every distinct mesh path against the donor Data folders (the same
    ///     DataFolderIndex/Resolver pass DMP→ESM conversion uses) and persist the result as a
    ///     sidecar next to the dump (<c>&lt;dump&gt;.assetrenames.json</c>). Without the flag an
    ///     existing sidecar is still picked up automatically.
    /// </summary>
    internal bool ResolveRenames { get; init; }

    /// <summary>
    ///     When true, batch capture skips a subject whose PNG already exists, making a corpus run
    ///     resumable after an interruption.
    /// </summary>
    internal bool CaptureBatchResume { get; init; }

    /// <summary>
    ///     Camera framing for batch capture. Defaults to trimetric: a straight-down view flattens
    ///     every wall to nothing, which makes one building indistinguishable from the next.
    /// </summary>
    internal TopDownProjection CaptureBatchProjection { get; init; } = TopDownProjection.Trimetric;

    /// <summary>
    ///     When set with --capture-topdown, targets this exterior worldspace by index (centered
    ///     on its centroid) instead of the camera position — exercises the top-down worldspace sync.
    /// </summary>
    internal int? CaptureWorldspaceIndex { get; init; }

    /// <summary>
    ///     When set with --capture-topdown, overrides the capture window center with these world
    ///     coordinates (the selected worldspace's FormId is still used for the overlay sync). Lets a
    ///     headless capture be aimed at a specific landmark (e.g. Camp McCarran) rather than the
    ///     camera pose or worldspace centroid.
    /// </summary>
    internal float? CaptureCenterX { get; init; }

    internal float? CaptureCenterY { get; init; }

    /// <summary>
    ///     Camera height (world Z) for a perspective <see cref="CaptureFramePath" /> aimed via
    ///     <see cref="CaptureCenterX" />/<see cref="CaptureCenterY" /> — e.g. hover a few hundred units
    ///     above a water/lava plane. When unset the framing height from worldspace selection is kept.
    /// </summary>
    internal float? CaptureZ { get; init; }

    /// <summary>
    ///     When set, renders ONE live perspective frame (sky dome + sun/moon + scene) to this PNG and exits
    ///     — the sky-verification capture. Honors <see cref="CaptureWorldspaceName" /> /
    ///     <see cref="CaptureWeatherName" /> / <see cref="CaptureHour" /> / <see cref="CapturePitchDegrees" /> /
    ///     <see cref="CaptureYawDegrees" /> and the explicit capture dimensions.
    /// </summary>
    internal string? CaptureFramePath { get; init; }

    /// <summary>
    ///     Diagnostic-only one-shot capture option. Disables only the viewer's distance-fog gate;
    ///     HDR, bloom, imagespace selection, shadows, weather, and every other render setting remain
    ///     unchanged so the result isolates fog from the normal perspective capture.
    /// </summary>
    internal bool CaptureNoFog { get; init; }

    /// <summary>
    ///     Diagnostic-only one-shot capture option. Immediately before the perspective capture's
    ///     phase-two settle, force a blocking non-compacting full GC and ask Windows to trim this
    ///     process's working set. The settle still uses its normal readiness contract; page faults
    ///     are reported as an observation, not accepted against an invented threshold.
    /// </summary>
    internal bool TrimWorkingSetBeforeSettle { get; init; }

    /// <summary>Exterior worldspace EditorID to frame for <see cref="CaptureFramePath" /> (e.g. WastelandNV).</summary>
    internal string? CaptureWorldspaceName { get; init; }

    /// <summary>
    ///     Interior CELL EditorID or hexadecimal FormID to select before <see cref="CaptureFramePath" />
    ///     runs (e.g. <c>GSDocMitchellHouse</c> or <c>0x00103DF9</c>).
    /// </summary>
    internal string? CaptureInterior { get; init; }

    /// <summary>
    ///     Worldspace EditorID/FullName the 3D control selects at load (sets
    ///     <c>FALLOUT_VIEWER_WORLDSPACE</c> IN-PROCESS — the WinUI activation path doesn't inherit
    ///     the launching shell's environment, so the env var alone silently does nothing). Applies
    ///     to every mode, including the live <c>--duration-seconds</c> profile loop.
    /// </summary>
    internal string? WorldspaceName { get; init; }

    /// <summary>Weather EditorID to force for the capture (e.g. NVWastelandClear).</summary>
    internal string? CaptureWeatherName { get; init; }

    /// <summary>Time-of-day (0..24) for the capture. Default 12 (noon).</summary>
    internal float CaptureHour { get; init; } = 12f;

    /// <summary>
    ///     Day of the lunar cycle for the capture — drives the moon phase + orbit position
    ///     (Profiler_SetGameDay). Default 0.
    /// </summary>
    internal float CaptureDay { get; init; }

    /// <summary>
    ///     Pinned renderer animation clock, or NULL (the DEFAULT) to run the live clock. Pinning
    ///     freezes every time-varying path — water noise scroll, UV animation, wind sway — at one
    ///     phase, so nothing that animates can be observed. Opt in only when byte-comparable repeat
    ///     captures are the actual goal.
    /// </summary>
    internal float? CaptureAnimationTimeSeconds { get; init; }

    /// <summary>
    ///     Optional camera pitch in degrees for the capture; positive looks UP (90 ≈ straight up at the sky).
    ///     Null preserves the selected scene's pitch — the interior framing from <see cref="CaptureInterior" />,
    ///     or the worldspace bookmark. This used to default to 80° because the capture path began life as a
    ///     sky/celestial check, but it has since become the general render-verification path: an unqualified
    ///     capture of water, grass or an interior was silently aimed at the sky (or at an interior's ceiling),
    ///     which reads as "the scene renders nothing". Sky captures now ask for <c>--capture-pitch 80</c>.
    /// </summary>
    internal float? CapturePitchDegrees { get; init; }

    /// <summary>
    ///     Optional camera yaw in degrees for the capture. Null preserves the selected scene bookmark's yaw.
    /// </summary>
    internal float? CaptureYawDegrees { get; init; }

    /// <summary>
    ///     Optional perspective vertical FOV in degrees for the capture (clamped to the viewer's [30,110]
    ///     range). Null keeps the camera's 60° default. Matches the live FOV slider so a P-key pose
    ///     reproduces the on-screen zoom instead of silently reframing at 60°.
    /// </summary>
    internal float? CaptureFovDegrees { get; init; }

    /// <summary>
    ///     Number of consecutive frames a perspective capture renders, each with the camera advanced
    ///     by <see cref="CaptureMotionYawStepDegrees" /> / <see cref="CaptureMotionForwardStep" />.
    ///     Default 1 (a single static frame).
    ///     <para>
    ///         A one-shot static frame cannot reproduce anything that depends on FRAME-TO-FRAME
    ///         renderer state — snapshot prepare/restore pairing, cloud scroll, batch reuse, cascade
    ///         re-render throttles, or any artefact the user only sees while panning. Those are
    ///         exactly the reports that arrive with a camera pose attached, so the harness has to be
    ///         able to move the camera the way the live view does.
    ///     </para>
    /// </summary>
    internal int CaptureMotionFrames { get; init; } = 1;

    /// <summary>Yaw advance in degrees applied between consecutive motion-capture frames.</summary>
    internal float CaptureMotionYawStepDegrees { get; init; }

    /// <summary>Forward translation in world units applied between consecutive motion-capture frames.</summary>
    internal float CaptureMotionForwardStep { get; init; }

    /// <summary>
    ///     Live render-loop frames driven at each new pose BEFORE the offscreen capture of that pose
    ///     (default 6, i.e. ~100 ms of real motion). Zero reverts to isolated offscreen frames.
    ///     <para>
    ///         A capture detaches the render loop and collapses the view, so a motion run built only
    ///         from captures never exercises the live path with a moving camera — the exact thing a
    ///         "only happens while I move" report describes. It also made the harness window look
    ///         frozen while it ran.
    ///     </para>
    /// </summary>
    internal int CaptureMotionLiveFrames { get; init; } = 6;

    /// <summary>Pitch advance in degrees applied between consecutive motion-capture frames.</summary>
    internal float CaptureMotionPitchStepDegrees { get; init; }

    /// <summary>
    ///     Angular radius, in degrees, of a CIRCULAR look pattern: yaw and pitch sweep 90° out of
    ///     phase, one full revolution over <see cref="CaptureMotionFrames" />, starting and ending on
    ///     the requested pose. This is what a user circling the mouse actually produces, and it is
    ///     not reachable by stepping yaw alone — a pure pan holds pitch constant, so anything that
    ///     depends on the pitch axis (view-angle-dependent depth, grazing-angle terms, per-frame
    ///     re-fit heuristics keyed on the view vector) never varies.
    /// </summary>
    internal float CaptureMotionOrbitDegrees { get; init; }

    /// <summary>
    ///     Pixel width of a frame capture (perspective and single-shot top-down, which renders a
    ///     square at max(width, height)). Default 1920 — USER RULING 2026-09-01: 512px is far too
    ///     small for a capture deliverable; 1920×1080 is the minimum acceptable resolution.
    /// </summary>
    internal int CaptureWidth { get; init; } = 1920;

    /// <summary>Pixel height of a frame capture. Default 1080 (see <see cref="CaptureWidth" />).</summary>
    internal int CaptureHeight { get; init; } = 1080;

    /// <summary>
    ///     When true, --capture-topdown renders self-contained colored terrain (like the batch
    ///     path) instead of the default depth-only transparent ground that mirrors the 2D map's
    ///     "Rendered models" overlay compositing.
    /// </summary>
    internal bool CaptureTopDownTerrainColor { get; init; }

    /// <summary>
    ///     Maximum seconds a one-shot perspective capture waits for reference AND terrain streaming
    ///     to quiesce (sustained for 4 consecutive polls). 120 because the gate now includes terrain
    ///     and a decoded-mesh cache version bump makes the first capture after it a full cold decode;
    ///     the timeout is FATAL (exit 1), so generosity costs wall-clock only on broken scenes.
    /// </summary>
    internal int CaptureSettleTimeoutSeconds { get; init; } = 120;

    /// <summary>Canonical named same-process acceptance scenario, or null for the legacy modes.</summary>
    internal string? ScenarioName { get; init; }

    /// <summary>Artifact directory for a named scenario. Contains its PNG matrix and, by default, logs.</summary>
    internal string? ScenarioOutputDirectory { get; init; }

    /// <summary>
    ///     The gate A pose list whose exterior captures of <see cref="PoseListGame" /> this launch takes as one
    ///     scenario (<see cref="RendererProfilerPoseList" />), or null.
    /// </summary>
    internal string? PoseListPath { get; init; }

    /// <summary>The pose list's game key (mw, ob, fo3, fnv, sk, sse, fo4, fo76, sf or dmp).</summary>
    internal string? PoseListGame { get; init; }

    /// <summary>The worldspace to take when the game's exterior poses span more than one, or null.</summary>
    internal string? PoseListWorldspace { get; init; }

    internal static string Usage =>
        """
        BethesdaRendererProfiler

        Required:
          --input <esm|esp|dmp>       Open one semantic source directly.
             or
          --data-dir <directory>      Resolve and open all ESM/ESP files in a Data directory.

        Optional:
          --load-order <paths>        Extra ESM/ESP/DMP files, repeatable or semicolon-separated.
          --fill-missing-terrain      Fill missing dump terrain from the load order (Maps preview setting).
          --asset-data-dir <dir>      Repeatable. Data folder searched for MESHES/TEXTURES only, in
                                      priority order (first hit wins); its records are never loaded.
                                      Use to fill a dump's assets from several builds at once.
          --capture-topdown-batch <dir>  Render EVERY worldspace + EVERY interior top-down, framed to
                                      its own extent, one PNG each into <dir>, then exit.
          --capture-name-prefix <s>   Filename prefix for --capture-topdown-batch output.
          --capture-batch-scale <f>   Batch zoom; 1.0 = reference scale (a standing figure is 64 px
                                      tall). Image size follows content, so this sets scale, not size.
          --capture-batch-max-pixels <n>
                                      Cap on either image dimension (default 16384, the D3D12
                                      texture maximum). When it binds the effective scale drops to fit.
          --capture-batch-lit         Render batch captures with directional lighting instead of the
                                      default unlit full-bright.
          --capture-batch-angles <1|4>
                                      Views per subject (default 4: NE/SE/SW/NW camera positions,
                                      suffixed _ne/_se/_sw/_nw). 1 = the primary NE view only.
          --capture-batch-filter <s>  Only render subjects whose EditorID contains <s>
                                      (case-insensitive). For re-rendering one subject quickly.
          --capture-batch-filter-file <path>
                                      Only render subjects whose EditorID exactly matches a line
                                      of <path>. For scripted partial re-renders. A filtered run
                                      into an existing output dir MERGES the manifest and skip
                                      lists instead of overwriting them.
          --capture-batch-list-only   Print the subject inventory (with placement counts and the
                                      residency-gate verdict) and exit without rendering.
          --capture-batch-timeout <n> Per-subject settle budget in seconds (default 90).
          --capture-batch-resume      Skip subjects whose PNG already exists.
          --capture-batch-projection <trimetric|top-down>
                                      Batch camera framing. Default trimetric (tilted orthographic,
                                      so walls and height stay visible); top-down is the flat plan.
          --resolve-renames           Build + persist the DMP mesh rename map before rendering: the
                                      conversion-parity fuzzy pass over the donor Data folders,
                                      saved as <dump>.assetrenames.json. An existing sidecar is
                                      picked up automatically without this flag.
          --profile-output <path>     Profile/log output file. Defaults to a timestamped temp log.
          --profile-jsonl <path>      Structured JSONL output. Defaults to profile-output with .jsonl.
          --profile-interval-ms <n>   Aggregate profile interval. Default: 2000.
          --profile-settle-timeout-seconds <n>
                                      Before a live profile, wait up to n seconds for four clean,
                                      unchanged streaming censuses; scoring/duration start afterward.
          --duration-seconds <n>      Exit automatically after the viewer has loaded.
          --profile-end-capture <png> After the scored duration, capture the exact benchmark camera
                                      and live pixel viewport, then exit. Requires static camera motion
                                      plus --profile-settle-timeout-seconds and
                                      --capture-animation-time for byte-comparable A/B evidence.
          --profile-end-backbuffer <png>
                                      After the scored duration, read back the swap chain's back buffer of
                                      the next presented LIVE frame at the retained camera and viewport,
                                      then exit (runs before --profile-end-capture when both are given).
                                      Requires static camera motion, --duration-seconds and
                                      --profile-settle-timeout-seconds. Live clocks run unless
                                      --profile-end-backbuffer-clock pins them.
          --profile-end-backbuffer-clock <s>
                                      Pin the read-back frame's animation clock (reference animation and wind,
                                      sky and clouds, water) to s seconds, as --capture-animation-time pins a
                                      capture, so two launches can present the same frame. Eye adaptation keeps
                                      its live history. Requires --profile-end-backbuffer.
          --capture-export-tile <png> One-shot: once --profile-settle-timeout-seconds has settled the live
                                      scene at the pose, run the World tab's 3D export (the Export tab's
                                      own pipeline, include options and tiled output) over the cells
                                      around the camera, write <png> or <name>_r<row>_c<col>.png plus
                                      <name>_manifest.json, log each PNG's SHA-256, then exit.
          --capture-export-projection <orthographic|isometric|trimetric>
                                      Export-tile projection. Default orthographic.
          --capture-export-direction <0-3>
                                      Export-tile direction quadrant (the Export tab's Direction). Default 0.
          --capture-export-scale <f>  Export-tile scale, at most 4 (1 = a standing figure 64 px tall). Default 1.
          --capture-export-cells <n>  Cells per side of the export window around the camera, 1 to 8. Default 1.
          --trace-inherited-state     Trace the renderer state each render body (live, capture, top-down,
                                      export) inherits, as inherited-state events. Sets
                                      FALLOUT_VIEWER_INHERITED_STATE_TRACE=1. Reads only.
          --scenario <name>           Run a deterministic same-process acceptance scenario and exit.
                                      Names: fnv-water-night-matrix, fnv-water001-synthetic,
                                      fnv-cloud-motion, fnv-celestial, fnv-prospector-neon-bloom, fnv-sunlight-dimmer,
                                      fnv-adaptation-history, fnv-weather-imagespace-bands, fnv-active-adt-base.
          --scenario-output <dir>     Scenario artifact directory. Defaults beside the timestamped profile log.
          --pose-list <json>          Take every exterior capture of one game's gate A pose list as one scenario
                                      (pose x hour, weather pinned per pose) and exit; interior poses are listed
                                      as skipped (take them with --capture-interior). Needs --pose-game.
          --pose-game <key>           The pose list's game: mw, ob, fo3, fnv, sk, sse, fo4, fo76, sf or dmp.
          --pose-worldspace <name>    The worldspace to take when the game's exterior poses span more than one.
          --stress-scene <name>       Sets FALLOUT_VIEWER_STRESS_SCENE. Default without --worldspace: WastelandNV; use none to disable.
          --worldspace <name>         Select this worldspace at load (EditorID/FullName; in-process FALLOUT_VIEWER_WORLDSPACE).
          --camera-motion <mode>      static, forward, orbit, or sweep. Default: static.
          --camera-speed <n>          Camera automation speed in world units/sec. Default: 2048.
          --render-distance <cells>   Override the view/render distance in cells. Default: scene default (16).
          --adaptive-render-distance Allow unsaved live memory reductions; requested/effective radius are logged.
                                      Requires a timed live profile with settlement. Exact captures/exports are excluded.
          --stall-threshold-ms <n>    Emit per-frame stall events at/above this time. Default: 50; 0 disables.
          --gpu-timestamps            Collect D3D12 GPU timestamps from the first rendered frame.
          --no-frame-stats            Do not set FALLOUT_VIEWER_FRAME_STATS=1.
          --verbose                   Enables debug logging.
          --width <px>                Window width. Default: 1450.
          --height <px>               Window height. Default: 900.
          --capture-topdown <path>    Render one top-down "Rendered models" overlay to a PNG, log coverage, then exit.
                                      Square, at max(--capture-width, --capture-height) per side.
          --capture-topdown-terrain-color
                                      Make --capture-topdown a self-contained image with colored
                                      terrain (like the batch path) instead of the depth-only
                                      transparent ground that mirrors the 2D map overlay.
          --capture-frame <path>      Render one perspective frame to a PNG, then exit.
          --capture-no-fog           Diagnostic only; disable distance fog for --capture-frame while
                                      preserving HDR, bloom, imagespace, shadows, and weather.
          --capture-local-radius-cells <f>
                                      Bound standalone --capture-frame scene demand to this positive
                                      half-extent in cells (axis-aligned square XY footprint; Chebyshev
                                      distance). Outside content is EXCLUDED BY DESIGN and reported as
                                      such; in-scope work must settle.
                                      Requires a static single frame; cannot use --render-distance.
          --trim-working-set-before-settle
                                      Diagnostic only; with --capture-frame, force one non-compacting
                                      full GC and trim this process's working set before phase-two settle.
                                      Logs pre/post memory and post-settle page-fault observations.
          --capture-width <px>        Capture width. Default: 1920; maximum: 16384.
          --capture-height <px>       Capture height. Default: 1080; maximum: 16384.
          --capture-worldspace-name <id>
                                      Select this exterior Worldspace EditorID for --capture-frame; mismatch fails.
          --capture-interior <cell>   Select an interior by EditorID or 0xFormID for a capture or timed profile.
          --capture-weather <id>      Select this Weather EditorID for --capture-frame; mismatch fails.
          --capture-hour <n>          Capture time of day from 0 through 24. Default: 12.
          --capture-day <n>           Day of the lunar cycle for the capture (moon phase + orbit). Default: 0.
          --capture-animation-time <s>   (OPT-IN; default is the LIVE clock, same as the on-screen view)
                                      Pin UV/particle/tree/cloud/water animation time. Default: 0 seconds.
          --capture-pitch <degrees>   Camera pitch; positive looks up. Default: preserve the selected
                                      scene's pitch (interior framing / worldspace bookmark). Sky and
                                      celestial captures want an explicit --capture-pitch 80.
          --capture-yaw <degrees>     Camera yaw. Default: preserve the selected scene bookmark yaw.
          --capture-motion-frames <n> Render n consecutive frames, advancing the camera between each, and
                                      write <out>.NNN.png per frame (default 1 = one static frame). Needed
                                      for anything that only appears while the camera MOVES.
          --capture-motion-yaw-step <degrees>
                                      Yaw advance per motion frame (e.g. 2 = a slow pan).
          --capture-motion-live-frames <n>
                                      Live render-loop frames driven at each pose before capturing it
                                      (default 6). 0 = isolated offscreen frames only.
          --capture-motion-pitch-step <degrees>
                                      Pitch advance per motion frame.
          --capture-motion-orbit-degrees <degrees>
                                      Circular look: yaw+pitch sweep 90 degrees out of phase, one full
                                      revolution over --capture-motion-frames (what circling the mouse does).
          --capture-motion-forward-step <units>
                                      Forward translation per motion frame.
          --capture-fov <degrees>     Perspective vertical FOV (30-110). Default: 60 (the camera default).
          --capture-settle-timeout-seconds <n>
                                      Fail unless reference streaming quiesces within n seconds. Default: 60.
          --capture-cells <n>         Top-down capture window size in cells (default 6).
          --capture-worldspace <i>    Target exterior worldspace index i (centered on its centroid) — tests the top-down worldspace sync.
          --capture-center-x <x>      Override the capture window center X (world units). Aims the capture at a landmark.
          --capture-center-y <y>      Override the capture window center Y (world units).
          --capture-z <z>             Camera height for an aimed perspective --capture-frame (world units).

        Examples:
          BethesdaRendererProfiler --input "C:\Games\Fallout New Vegas\Data\FalloutNV.esm" --duration-seconds 60
          BethesdaRendererProfiler --input capture.dmp --data-dir "C:\Games\Fallout New Vegas\Data" --stress-scene WastelandNVHeavy
        """;

    internal static bool TryParse(
        string[] args,
        out RendererProfilerOptions options,
        out string? error)
    {
        string? input = null;
        string? dataDir = null;
        string? profileOutput = null;
        string? profileJsonl = null;
        var stressScene = DefaultStressScene;
        var stressSceneWasExplicit = false;
        var loadOrder = new List<string>();
        var assetDataDirs = new List<string>();
        string? captureTopDownBatch = null;
        var captureNamePrefix = "";
        var captureBatchScale = 1f;
        var captureBatchMaxPixels = 16384;
        var captureBatchFullBright = true;
        var captureBatchAngles = 4;
        var captureBatchFilter = "";
        var captureBatchFilterFile = "";
        var captureBatchListOnly = false;
        var captureBatchTimeoutSeconds = 90;
        var captureBatchResume = false;
        var resolveRenames = false;
        var captureBatchProjection = TopDownProjection.Trimetric;
        var profileIntervalMs = 2000;
        int? durationSeconds = null;
        string? profileEndCapture = null;
        var profileEndCaptureSpecified = false;
        string? profileEndBackBuffer = null;
        var profileEndBackBufferSpecified = false;
        float? profileEndBackBufferClockSeconds = null;
        string? captureExportTile = null;
        var captureExportTileSpecified = false;
        var captureExportSettingSpecified = false;
        var captureExportProjection = ProjectionMode.Orthographic;
        var captureExportDirection = 0;
        var captureExportScale = 1f;
        var captureExportCells = 1;
        var traceInheritedState = false;
        int? profileSettleTimeoutSeconds = null;
        var cameraMotion = RendererCameraMotionKind.Static;
        var cameraSpeed = 2048f;
        float? renderDistanceCells = null;
        var adaptiveRenderDistance = false;
        var stallThresholdMs = 50d;
        var forceGpuTimestamps = false;
        var showFrameStats = true;
        var verbose = false;
        var fillMissingTerrain = false;
        var width = 1450;
        var height = 900;
        string? captureTopDown = null;
        var captureSpanCells = 6;
        int? captureWorldspaceIndex = null;
        float? captureCenterX = null;
        float? captureCenterY = null;
        float? captureZ = null;
        string? captureFrame = null;
        var captureNoFog = false;
        float? captureLocalRadiusCells = null;
        var trimWorkingSetBeforeSettle = false;
        string? captureWorldspaceName = null;
        string? captureInterior = null;
        string? worldspaceName = null;
        string? captureWeatherName = null;
        var captureHour = 12f;
        var captureDay = 0f;
        float? captureAnimationTimeSeconds = null;
        float? capturePitchDegrees = null;
        float? captureYawDegrees = null;
        var captureMotionFrames = 1;
        var captureMotionYawStepDegrees = 0f;
        var captureMotionForwardStep = 0f;
        var captureMotionPitchStepDegrees = 0f;
        var captureMotionLiveFrames = 6;
        var captureMotionOrbitDegrees = 0f;
        float? captureFovDegrees = null;
        // 1920×1080 default per the 2026-09-01 capture-resolution ruling (512/768-class captures
        // are only acceptable as downscales, never as the deliverable).
        var captureWidth = 1920;
        var captureHeight = 1080;
        var captureTopDownTerrainColor = false;
        var captureSettleTimeoutSeconds = 60;
        string? scenarioName = null;
        string? scenarioOutput = null;
        string? poseList = null;
        string? poseGame = null;
        string? poseWorldspace = null;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "-h":
                case "--help":
                case "/?":
                    options = Default;
                    error = null;
                    return false;

                case "-i":
                case "--input":
                    input = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--data-dir":
                    dataDir = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--load-order":
                    var value = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    AddPathList(loadOrder, value);
                    break;

                case "--profile-output":
                case "--log":
                    profileOutput = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--profile-jsonl":
                    profileJsonl = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--profile-interval-ms":
                    if (!TryReadPositiveInt(args, ref i, arg, out profileIntervalMs, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--duration-seconds":
                    if (!TryReadPositiveInt(args, ref i, arg, out var seconds, out error))
                    {
                        return Fail(out options);
                    }

                    durationSeconds = seconds;
                    break;

                case "--profile-end-capture":
                    profileEndCaptureSpecified = true;
                    profileEndCapture = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--profile-end-backbuffer":
                    profileEndBackBufferSpecified = true;
                    profileEndBackBuffer = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--profile-end-backbuffer-clock":
                    if (!TryReadNonNegativeFloat(args, ref i, arg, out var pinnedBackBufferClock, out error))
                    {
                        return Fail(out options);
                    }

                    profileEndBackBufferClockSeconds = pinnedBackBufferClock;
                    break;

                case "--capture-export-tile":
                    captureExportTileSpecified = true;
                    captureExportTile = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--capture-export-projection":
                    var exportProjectionValue = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    switch (exportProjectionValue!.Trim().ToLowerInvariant())
                    {
                        case "orthographic":
                            captureExportProjection = ProjectionMode.Orthographic;
                            break;
                        case "isometric":
                            captureExportProjection = ProjectionMode.Isometric;
                            break;
                        case "trimetric":
                            captureExportProjection = ProjectionMode.Trimetric;
                            break;
                        default:
                            error = "--capture-export-projection expects 'orthographic', 'isometric' or " +
                                    $"'trimetric', got '{exportProjectionValue}'.";
                            return Fail(out options);
                    }

                    captureExportSettingSpecified = true;
                    break;

                case "--capture-export-direction":
                    if (!TryReadNonNegativeInt(args, ref i, arg, out captureExportDirection, out error))
                    {
                        return Fail(out options);
                    }

                    if (captureExportDirection > 3)
                    {
                        error = $"--capture-export-direction expects 0, 1, 2 or 3, got {captureExportDirection}.";
                        return Fail(out options);
                    }

                    captureExportSettingSpecified = true;
                    break;

                case "--capture-export-scale":
                    if (!TryReadPositiveFloat(args, ref i, arg, out captureExportScale, out error))
                    {
                        return Fail(out options);
                    }

                    if (captureExportScale > 4f)
                    {
                        error = "--capture-export-scale must be at most 4 (the Export tab's largest preset).";
                        return Fail(out options);
                    }

                    captureExportSettingSpecified = true;
                    break;

                case "--capture-export-cells":
                    if (!TryReadPositiveInt(args, ref i, arg, out captureExportCells, out error))
                    {
                        return Fail(out options);
                    }

                    if (captureExportCells > ExportCellWindow.MaxSpan)
                    {
                        error = $"--capture-export-cells must be between 1 and {ExportCellWindow.MaxSpan} (inclusive).";
                        return Fail(out options);
                    }

                    captureExportSettingSpecified = true;
                    break;

                case "--trace-inherited-state":
                    traceInheritedState = true;
                    break;

                case "--profile-settle-timeout-seconds":
                    if (!TryReadPositiveInt(args, ref i, arg, out var settleSeconds, out error))
                    {
                        return Fail(out options);
                    }

                    profileSettleTimeoutSeconds = settleSeconds;
                    break;

                case "--scenario":
                    scenarioName = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--scenario-output":
                    scenarioOutput = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--pose-list":
                    poseList = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--pose-game":
                    poseGame = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--pose-worldspace":
                    poseWorldspace = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--stress-scene":
                    var stressSceneRaw = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    stressScene = NormalizeStressScene(stressSceneRaw);
                    stressSceneWasExplicit = true;
                    break;

                case "--camera-motion":
                    var motionRaw = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    if (!RendererCameraMotion.TryParseKind(motionRaw, out cameraMotion))
                    {
                        error = $"Unknown camera motion: {motionRaw}";
                        return Fail(out options);
                    }

                    break;

                case "--camera-speed":
                    if (!TryReadPositiveFloat(args, ref i, arg, out cameraSpeed, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--adaptive-render-distance":
                    adaptiveRenderDistance = true;
                    break;

                case "--render-distance":
                    if (!TryReadPositiveFloat(args, ref i, arg, out var renderDistanceValue, out error))
                    {
                        return Fail(out options);
                    }

                    renderDistanceCells = renderDistanceValue;
                    break;

                case "--stall-threshold-ms":
                    if (!TryReadNonNegativeDouble(args, ref i, arg, out stallThresholdMs, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--gpu-timestamps":
                    forceGpuTimestamps = true;
                    break;

                case "--no-frame-stats":
                    showFrameStats = false;
                    break;

                case "--fill-missing-terrain":
                    fillMissingTerrain = true;
                    break;
                case "--verbose":
                    verbose = true;
                    break;

                case "--capture-topdown":
                    captureTopDown = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--capture-topdown-terrain-color":
                    captureTopDownTerrainColor = true;
                    break;

                case "--asset-data-dir":
                    var assetDir = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    assetDataDirs.Add(assetDir!);
                    break;

                case "--capture-topdown-batch":
                    captureTopDownBatch = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--capture-name-prefix":
                    captureNamePrefix = RequireValue(args, ref i, arg, out error) ?? "";
                    if (error != null) return Fail(out options);
                    break;

                case "--capture-batch-scale":
                    var scaleText = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    if (!float.TryParse(scaleText, NumberStyles.Float, CultureInfo.InvariantCulture,
                            out captureBatchScale) || captureBatchScale <= 0f)
                    {
                        error = $"--capture-batch-scale expects a positive number, got '{scaleText}'.";
                        return Fail(out options);
                    }

                    break;

                case "--capture-batch-max-pixels":
                    if (!TryReadPositiveInt(args, ref i, arg, out captureBatchMaxPixels, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-batch-lit":
                    captureBatchFullBright = false;
                    break;

                case "--capture-batch-filter":
                    captureBatchFilter = RequireValue(args, ref i, arg, out error) ?? "";
                    if (error != null) return Fail(out options);
                    break;

                case "--capture-batch-filter-file":
                    captureBatchFilterFile = RequireValue(args, ref i, arg, out error) ?? "";
                    if (error != null) return Fail(out options);
                    break;

                case "--capture-batch-list-only":
                    captureBatchListOnly = true;
                    break;

                case "--resolve-renames":
                    resolveRenames = true;
                    break;

                case "--capture-batch-angles":
                    if (!TryReadPositiveInt(args, ref i, arg, out captureBatchAngles, out error))
                    {
                        return Fail(out options);
                    }

                    if (captureBatchAngles is not (1 or 4))
                    {
                        error = $"--capture-batch-angles expects 1 or 4, got {captureBatchAngles}.";
                        return Fail(out options);
                    }

                    break;

                case "--capture-batch-timeout":
                    if (!TryReadPositiveInt(args, ref i, arg, out captureBatchTimeoutSeconds, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-batch-resume":
                    captureBatchResume = true;
                    break;

                case "--capture-batch-projection":
                    var projectionValue = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    switch (projectionValue!.Trim().ToLowerInvariant())
                    {
                        case "trimetric":
                            captureBatchProjection = TopDownProjection.Trimetric;
                            break;
                        case "top-down":
                        case "topdown":
                            captureBatchProjection = TopDownProjection.Straight;
                            break;
                        default:
                            error =
                                $"--capture-batch-projection expects 'trimetric' or 'top-down', got '{projectionValue}'.";
                            return Fail(out options);
                    }

                    break;

                case "--capture-cells":
                    if (!TryReadPositiveInt(args, ref i, arg, out captureSpanCells, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-worldspace":
                    var wsRaw = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    if (!int.TryParse(wsRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var wsIdx) ||
                        wsIdx < 0)
                    {
                        error = $"{arg} requires a non-negative integer.";
                        return Fail(out options);
                    }

                    captureWorldspaceIndex = wsIdx;
                    break;

                // Read the value directly (not via RequireValue) so negative coordinates,
                // which start with '-', are accepted rather than treated as a missing value.
                case "--capture-center-x":
                    if (!TryReadFiniteFloat(args, ref i, arg, "a finite number", out var ccx, out error))
                    {
                        return Fail(out options);
                    }

                    captureCenterX = ccx;
                    break;

                case "--capture-center-y":
                    if (!TryReadFiniteFloat(args, ref i, arg, "a finite number", out var ccy, out error))
                    {
                        return Fail(out options);
                    }

                    captureCenterY = ccy;
                    break;

                case "--capture-z":
                    if (!TryReadFiniteFloat(args, ref i, arg, "a finite number", out var ccz, out error))
                    {
                        return Fail(out options);
                    }

                    captureZ = ccz;
                    break;

                case "--capture-frame":
                    captureFrame = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--capture-no-fog":
                    captureNoFog = true;
                    break;

                case "--capture-local-radius-cells":
                    if (!TryReadPositiveFloat(args, ref i, arg, out var captureLocalRadius, out error))
                    {
                        return Fail(out options);
                    }

                    captureLocalRadiusCells = captureLocalRadius;
                    break;

                case "--trim-working-set-before-settle":
                    trimWorkingSetBeforeSettle = true;
                    break;

                case "--capture-width":
                    if (!TryReadCaptureDimension(args, ref i, arg, out captureWidth, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-height":
                    if (!TryReadCaptureDimension(args, ref i, arg, out captureHeight, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-settle-timeout-seconds":
                    if (!TryReadPositiveInt(args, ref i, arg, out captureSettleTimeoutSeconds, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-worldspace-name":
                    captureWorldspaceName = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--capture-interior":
                    captureInterior = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--worldspace":
                    worldspaceName = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--capture-weather":
                    captureWeatherName = RequireValue(args, ref i, arg, out error);
                    if (error != null) return Fail(out options);
                    break;

                case "--capture-hour":
                    if (!TryReadNonNegativeDouble(args, ref i, arg, out var hour, out error))
                    {
                        return Fail(out options);
                    }

                    captureHour = (float)hour;
                    if (captureHour > 24f)
                    {
                        error = $"{arg} must be between 0 and 24 (inclusive).";
                        return Fail(out options);
                    }

                    break;

                case "--capture-day":
                    if (!TryReadNonNegativeDouble(args, ref i, arg, out var day, out error))
                    {
                        return Fail(out options);
                    }

                    captureDay = (float)day;
                    break;

                case "--capture-animation-time":
                    if (!TryReadNonNegativeFloat(args, ref i, arg, out var pinnedAnimationClock, out error))
                    {
                        return Fail(out options);
                    }

                    captureAnimationTimeSeconds = pinnedAnimationClock;
                    break;

                // Pitch can be negative (look down), so read the value directly rather than via RequireValue.
                case "--capture-pitch":
                    if (!TryReadFiniteFloat(
                            args, ref i, arg, "a finite number (degrees; positive looks up)",
                            out var pitchDegrees, out error))
                    {
                        return Fail(out options);
                    }

                    capturePitchDegrees = pitchDegrees;
                    break;

                // Yaw can be negative, so read the value directly rather than via RequireValue.
                case "--capture-yaw":
                    if (!TryReadFiniteFloat(args, ref i, arg, "a finite number (degrees)", out var yawDegrees,
                            out error))
                    {
                        return Fail(out options);
                    }

                    captureYawDegrees = yawDegrees;
                    break;

                case "--capture-motion-frames":
                    if (!TryReadPositiveInt(args, ref i, arg, out captureMotionFrames, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-motion-yaw-step":
                    if (!TryReadFiniteFloat(args, ref i, arg, "a finite number (degrees per frame)",
                            out captureMotionYawStepDegrees, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-motion-live-frames":
                    if (!TryReadNonNegativeInt(args, ref i, arg, out captureMotionLiveFrames, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-motion-pitch-step":
                    if (!TryReadFiniteFloat(args, ref i, arg, "a finite number (degrees per frame)",
                            out captureMotionPitchStepDegrees, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-motion-orbit-degrees":
                    if (!TryReadFiniteFloat(args, ref i, arg, "a finite number (degrees)",
                            out captureMotionOrbitDegrees, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-motion-forward-step":
                    if (!TryReadFiniteFloat(args, ref i, arg, "a finite number (world units per frame)",
                            out captureMotionForwardStep, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--capture-fov":
                    if (!TryReadFiniteFloat(args, ref i, arg, "a finite number (degrees)", out var fovDegrees,
                            out error))
                    {
                        return Fail(out options);
                    }

                    captureFovDegrees = fovDegrees;
                    break;

                case "--width":
                    if (!TryReadPositiveInt(args, ref i, arg, out width, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                case "--height":
                    if (!TryReadPositiveInt(args, ref i, arg, out height, out error))
                    {
                        return Fail(out options);
                    }

                    break;

                default:
                    error = $"Unknown argument: {arg}";
                    return Fail(out options);
            }
        }

        if (string.IsNullOrWhiteSpace(input) && string.IsNullOrWhiteSpace(dataDir))
        {
            error = "Either --input or --data-dir is required.";
            return Fail(out options);
        }

        if (!string.IsNullOrWhiteSpace(input) && !File.Exists(input))
        {
            error = $"Input file not found: {input}";
            return Fail(out options);
        }

        if (!string.IsNullOrWhiteSpace(dataDir) && !Directory.Exists(dataDir))
        {
            error = $"Data directory not found: {dataDir}";
            return Fail(out options);
        }

        foreach (var path in loadOrder)
        {
            if (!File.Exists(path))
            {
                error = $"Load-order file not found: {path}";
                return Fail(out options);
            }
        }

        foreach (var dir in assetDataDirs)
        {
            if (!Directory.Exists(dir))
            {
                error = $"Asset data directory not found: {dir}";
                return Fail(out options);
            }
        }

        // Both write a top-down PNG but frame it completely differently (fixed window around a
        // point vs. fit-to-extent per subject), and each owns process exit. Accepting both would
        // silently run only one.
        if (!string.IsNullOrWhiteSpace(captureTopDownBatch) && !string.IsNullOrWhiteSpace(captureTopDown))
        {
            error = "--capture-topdown-batch cannot be combined with --capture-topdown.";
            return Fail(out options);
        }

        if (!string.IsNullOrWhiteSpace(captureTopDownBatch) && !string.IsNullOrWhiteSpace(captureFrame))
        {
            error = "--capture-topdown-batch cannot be combined with --capture-frame.";
            return Fail(out options);
        }

        string? normalizedScenarioName = null;
        if (!string.IsNullOrWhiteSpace(scenarioName) &&
            !RendererProfilerScenarioCatalog.TryNormalizeName(scenarioName, out normalizedScenarioName))
        {
            error = $"Unknown scenario: {scenarioName}. Expected one of: " +
                    string.Join(", ", RendererProfilerScenarioCatalog.Names) + ".";
            return Fail(out options);
        }

        if (!string.IsNullOrWhiteSpace(poseList))
        {
            if (normalizedScenarioName is not null)
            {
                error = "--pose-list is its own scenario and cannot be combined with --scenario.";
                return Fail(out options);
            }

            if (string.IsNullOrWhiteSpace(poseGame))
            {
                error = "--pose-list requires --pose-game (mw, ob, fo3, fnv, sk, sse, fo4, fo76, sf or dmp).";
                return Fail(out options);
            }

            // Read the list now, so a malformed list or a game without captures fails before any data loads.
            try
            {
                normalizedScenarioName = RendererProfilerPoseList.Read(poseList, poseGame, poseWorldspace).Plan.Name;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or
                                                  InvalidDataException or System.Text.Json.JsonException)
            {
                error = $"--pose-list '{poseList}': {exception.Message}";
                return Fail(out options);
            }
        }
        else if (!string.IsNullOrWhiteSpace(poseGame) || !string.IsNullOrWhiteSpace(poseWorldspace))
        {
            error = "--pose-game and --pose-worldspace require --pose-list.";
            return Fail(out options);
        }

        if (!string.IsNullOrWhiteSpace(scenarioOutput) && normalizedScenarioName is null)
        {
            error = "--scenario-output requires --scenario or --pose-list.";
            return Fail(out options);
        }

        if (normalizedScenarioName is not null &&
            (!string.IsNullOrWhiteSpace(captureFrame) || !string.IsNullOrWhiteSpace(captureTopDown)))
        {
            error = "--scenario cannot be combined with --capture-frame or --capture-topdown.";
            return Fail(out options);
        }

        if (normalizedScenarioName is not null && !string.IsNullOrWhiteSpace(captureInterior))
        {
            error = "--scenario cannot be combined with --capture-interior.";
            return Fail(out options);
        }

        if (adaptiveRenderDistance &&
            (durationSeconds is null || profileSettleTimeoutSeconds is null ||
             !string.IsNullOrWhiteSpace(captureFrame) || !string.IsNullOrWhiteSpace(captureTopDown) ||
             !string.IsNullOrWhiteSpace(captureTopDownBatch) || normalizedScenarioName is not null ||
             profileEndCaptureSpecified || captureExportTileSpecified))
        {
            error = "--adaptive-render-distance requires a timed, settled live profile; exact captures, exports and scenarios cannot opt in.";
            return Fail(out options);
        }

        if (normalizedScenarioName is not null && durationSeconds is not null)
        {
            error = "--scenario owns process completion and cannot be combined with --duration-seconds.";
            return Fail(out options);
        }

        if (profileEndCaptureSpecified && string.IsNullOrWhiteSpace(profileEndCapture))
        {
            error = "--profile-end-capture requires a non-empty path.";
            return Fail(out options);
        }

        if (profileEndCaptureSpecified && durationSeconds is null)
        {
            error = "--profile-end-capture requires --duration-seconds.";
            return Fail(out options);
        }

        if (profileEndCaptureSpecified && profileSettleTimeoutSeconds is null)
        {
            error = "--profile-end-capture requires --profile-settle-timeout-seconds.";
            return Fail(out options);
        }

        if (profileEndCaptureSpecified &&
            (!string.IsNullOrWhiteSpace(captureFrame) ||
             !string.IsNullOrWhiteSpace(captureTopDown) ||
             !string.IsNullOrWhiteSpace(captureTopDownBatch) ||
             normalizedScenarioName is not null))
        {
            error = "--profile-end-capture is valid only for the live profile loop.";
            return Fail(out options);
        }

        if (profileEndCaptureSpecified &&
            cameraMotion != RendererCameraMotionKind.Static)
        {
            error = "--profile-end-capture requires deterministic static camera motion.";
            return Fail(out options);
        }

        if (profileEndCaptureSpecified && captureAnimationTimeSeconds is null)
        {
            error = "--profile-end-capture requires --capture-animation-time to pin animated pixels.";
            return Fail(out options);
        }

        // The back-buffer epilogue shares the end capture's scored-state contract, minus the animation pin: the frame
        // it reads back is a LIVE frame, which runs the live clocks.
        if (profileEndBackBufferSpecified && string.IsNullOrWhiteSpace(profileEndBackBuffer))
        {
            error = "--profile-end-backbuffer requires a non-empty path.";
            return Fail(out options);
        }

        if (profileEndBackBufferSpecified && durationSeconds is null)
        {
            error = "--profile-end-backbuffer requires --duration-seconds.";
            return Fail(out options);
        }

        if (profileEndBackBufferSpecified && profileSettleTimeoutSeconds is null)
        {
            error = "--profile-end-backbuffer requires --profile-settle-timeout-seconds.";
            return Fail(out options);
        }

        if (profileEndBackBufferSpecified &&
            (!string.IsNullOrWhiteSpace(captureFrame) ||
             !string.IsNullOrWhiteSpace(captureTopDown) ||
             !string.IsNullOrWhiteSpace(captureTopDownBatch) ||
             normalizedScenarioName is not null))
        {
            error = "--profile-end-backbuffer is valid only for the live profile loop.";
            return Fail(out options);
        }

        if (profileEndBackBufferSpecified && cameraMotion != RendererCameraMotionKind.Static)
        {
            error = "--profile-end-backbuffer requires deterministic static camera motion.";
            return Fail(out options);
        }

        if (profileEndBackBufferSpecified && profileEndCaptureSpecified &&
            string.Equals(
                Path.GetFullPath(profileEndBackBuffer!),
                Path.GetFullPath(profileEndCapture!),
                StringComparison.OrdinalIgnoreCase))
        {
            error = "--profile-end-backbuffer and --profile-end-capture must name different files.";
            return Fail(out options);
        }

        if (profileEndBackBufferClockSeconds is not null && !profileEndBackBufferSpecified)
        {
            error = "--profile-end-backbuffer-clock requires --profile-end-backbuffer.";
            return Fail(out options);
        }

        // The export-tile route is a one-shot mode of its own: the live loop settles the scene at the pose exactly as
        // before a live profile, then the Export tab's pipeline runs and the process exits.
        if (captureExportTileSpecified && string.IsNullOrWhiteSpace(captureExportTile))
        {
            error = "--capture-export-tile requires a non-empty path.";
            return Fail(out options);
        }

        if (captureExportTileSpecified &&
            !string.Equals(Path.GetExtension(captureExportTile), ".png", StringComparison.OrdinalIgnoreCase))
        {
            error = "--capture-export-tile expects a .png path.";
            return Fail(out options);
        }

        if (captureExportSettingSpecified && !captureExportTileSpecified)
        {
            error = "--capture-export-projection, --capture-export-direction, --capture-export-scale and " +
                    "--capture-export-cells require --capture-export-tile.";
            return Fail(out options);
        }

        if (captureExportTileSpecified && profileSettleTimeoutSeconds is null)
        {
            error = "--capture-export-tile requires --profile-settle-timeout-seconds.";
            return Fail(out options);
        }

        if (captureExportTileSpecified &&
            (durationSeconds is not null ||
             profileEndCaptureSpecified ||
             profileEndBackBufferSpecified ||
             normalizedScenarioName is not null ||
             !string.IsNullOrWhiteSpace(captureFrame) ||
             !string.IsNullOrWhiteSpace(captureTopDown) ||
             !string.IsNullOrWhiteSpace(captureTopDownBatch)))
        {
            error = "--capture-export-tile is a one-shot route; it cannot be combined with --duration-seconds, " +
                    "--profile-end-capture, --profile-end-backbuffer, --scenario or another capture mode.";
            return Fail(out options);
        }

        if (captureExportTileSpecified && cameraMotion != RendererCameraMotionKind.Static)
        {
            error = "--capture-export-tile requires deterministic static camera motion.";
            return Fail(out options);
        }

        if (normalizedScenarioName is not null && cameraMotion != RendererCameraMotionKind.Static)
        {
            error = "--scenario requires deterministic static camera motion.";
            return Fail(out options);
        }

        if (!string.IsNullOrWhiteSpace(captureInterior) && string.IsNullOrWhiteSpace(captureFrame) && durationSeconds is null)
        {
            error = "--capture-interior requires --capture-frame or --duration-seconds.";
            return Fail(out options);
        }

        if (!string.IsNullOrWhiteSpace(captureInterior) && !string.IsNullOrWhiteSpace(captureWorldspaceName))
        {
            error = "--capture-interior cannot be combined with --capture-worldspace-name.";
            return Fail(out options);
        }

        if (!string.IsNullOrWhiteSpace(captureInterior) && !string.IsNullOrWhiteSpace(captureTopDown))
        {
            error = "--capture-interior cannot be combined with --capture-topdown.";
            return Fail(out options);
        }

        if (captureTopDownTerrainColor && string.IsNullOrWhiteSpace(captureTopDown))
        {
            // Fail closed like the sibling capture flags: the batch path already renders colored
            // terrain unconditionally and the perspective path always does — accepting the flag
            // there would silently produce a differently-shaped artifact than the user asked for.
            error = "--capture-topdown-terrain-color requires --capture-topdown.";
            return Fail(out options);
        }

        if (trimWorkingSetBeforeSettle && string.IsNullOrWhiteSpace(captureFrame))
        {
            error = "--trim-working-set-before-settle requires one-shot --capture-frame.";
            return Fail(out options);
        }

        if (captureNoFog && string.IsNullOrWhiteSpace(captureFrame))
        {
            error = "--capture-no-fog requires standalone one-shot --capture-frame.";
            return Fail(out options);
        }

        if (captureNoFog &&
            (!string.IsNullOrWhiteSpace(captureTopDown) ||
             !string.IsNullOrWhiteSpace(captureTopDownBatch) ||
             normalizedScenarioName is not null ||
             durationSeconds is not null ||
             captureMotionFrames != 1 ||
             cameraMotion != RendererCameraMotionKind.Static))
        {
            error = "--capture-no-fog is valid only with a standalone static one-shot --capture-frame.";
            return Fail(out options);
        }

        if (captureLocalRadiusCells is not null && string.IsNullOrWhiteSpace(captureFrame))
        {
            error = "--capture-local-radius-cells requires standalone one-shot --capture-frame.";
            return Fail(out options);
        }

        if (captureLocalRadiusCells is not null && renderDistanceCells is not null)
        {
            error = "--capture-local-radius-cells cannot be combined with --render-distance.";
            return Fail(out options);
        }

        if (captureLocalRadiusCells is not null &&
            (!string.IsNullOrWhiteSpace(captureTopDown) ||
             !string.IsNullOrWhiteSpace(captureTopDownBatch) ||
             normalizedScenarioName is not null ||
             durationSeconds is not null))
        {
            error = "--capture-local-radius-cells is valid only with standalone one-shot --capture-frame.";
            return Fail(out options);
        }

        if (captureLocalRadiusCells is not null &&
            (captureMotionFrames != 1 || cameraMotion != RendererCameraMotionKind.Static))
        {
            error = "--capture-local-radius-cells requires a static single-frame capture.";
            return Fail(out options);
        }

        if (trimWorkingSetBeforeSettle &&
            (!string.IsNullOrWhiteSpace(captureTopDown) ||
             !string.IsNullOrWhiteSpace(captureTopDownBatch) ||
             normalizedScenarioName is not null ||
             durationSeconds is not null))
        {
            error = "--trim-working-set-before-settle is valid only with standalone one-shot --capture-frame.";
            return Fail(out options);
        }

        if (profileSettleTimeoutSeconds is not null &&
            (!string.IsNullOrWhiteSpace(captureFrame) ||
             !string.IsNullOrWhiteSpace(captureTopDown) ||
             !string.IsNullOrWhiteSpace(captureTopDownBatch) ||
             normalizedScenarioName is not null))
        {
            error = "--profile-settle-timeout-seconds is valid only for the live profile loop.";
            return Fail(out options);
        }

        var defaultProfileOutput = CreateDefaultProfileOutputPath();
        string? resolvedScenarioOutput;
        if (normalizedScenarioName is null)
        {
            resolvedScenarioOutput = null;
        }
        else if (string.IsNullOrWhiteSpace(scenarioOutput))
        {
            resolvedScenarioOutput = Path.Combine(
                Path.GetDirectoryName(defaultProfileOutput)!,
                Path.GetFileNameWithoutExtension(defaultProfileOutput) + "-" + normalizedScenarioName);
        }
        else
        {
            resolvedScenarioOutput = Path.GetFullPath(scenarioOutput);
        }

        string resolvedProfileOutput;
        if (!string.IsNullOrWhiteSpace(profileOutput))
        {
            resolvedProfileOutput = Path.GetFullPath(profileOutput);
        }
        else if (resolvedScenarioOutput is null)
        {
            resolvedProfileOutput = defaultProfileOutput;
        }
        else
        {
            resolvedProfileOutput = Path.Combine(resolvedScenarioOutput, "scenario.log");
        }

        string resolvedProfileJsonl;
        if (!string.IsNullOrWhiteSpace(profileJsonl))
        {
            resolvedProfileJsonl = Path.GetFullPath(profileJsonl);
        }
        else if (resolvedScenarioOutput is null)
        {
            resolvedProfileJsonl = CreateDefaultProfileJsonlOutputPath(resolvedProfileOutput);
        }
        else
        {
            resolvedProfileJsonl = Path.Combine(resolvedScenarioOutput, "scenario.jsonl");
        }

        options = new RendererProfilerOptions
        {
            InputPath = input is null ? null : Path.GetFullPath(input),
            DataDirectory = dataDir is null ? null : Path.GetFullPath(dataDir),
            LoadOrderPaths = loadOrder.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            // Distinct() preserves first occurrence, so a folder listed twice keeps its HIGHER
            // priority — dedup must never demote a donor.
            AssetDataDirectories = assetDataDirs.Select(Path.GetFullPath)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            ProfileOutputPath = resolvedProfileOutput,
            ProfileJsonlOutputPath = resolvedProfileJsonl,
            ProfileIntervalMilliseconds = profileIntervalMs,
            DurationSeconds = durationSeconds,
            ProfileEndCapturePath = profileEndCaptureSpecified
                ? Path.GetFullPath(profileEndCapture!)
                : null,
            ProfileEndBackBufferPath = profileEndBackBufferSpecified
                ? Path.GetFullPath(profileEndBackBuffer!)
                : null,
            ProfileEndBackBufferClockSeconds = profileEndBackBufferClockSeconds,
            CaptureExportTilePath = captureExportTileSpecified
                ? Path.GetFullPath(captureExportTile!)
                : null,
            CaptureExportProjection = captureExportProjection,
            CaptureExportDirection = captureExportDirection,
            CaptureExportScale = captureExportScale,
            CaptureExportCells = captureExportCells,
            TraceInheritedState = traceInheritedState,
            ProfileSettleTimeoutSeconds = profileSettleTimeoutSeconds,
            // An explicit worldspace is a complete scene selection. Do not silently follow it with
            // the profiler's historical FNV-heavy default, which scans/materializes the selected
            // world's placement cache before moving the camera. An explicitly supplied stress scene
            // still wins, preserving intentional FNV stress runs in either argument order.
            StressScene = normalizedScenarioName is not null ||
                          (!stressSceneWasExplicit && !string.IsNullOrWhiteSpace(worldspaceName))
                ? null
                : stressScene,
            CameraMotion = cameraMotion,
            CameraSpeed = cameraSpeed,
            RenderDistanceCells = renderDistanceCells,
            AdaptiveRenderDistance = adaptiveRenderDistance,
            CaptureLocalRadiusCells = captureLocalRadiusCells,
            StallThresholdMilliseconds = stallThresholdMs,
            ForceGpuTimestamps = forceGpuTimestamps,
            ShowFrameStats = showFrameStats,
            Verbose = verbose,
            FillMissingTerrain = fillMissingTerrain,
            WindowWidth = Math.Max(width, 640),
            WindowHeight = Math.Max(height, 480),
            CaptureTopDownPath = string.IsNullOrWhiteSpace(captureTopDown) ? null : Path.GetFullPath(captureTopDown),
            CaptureSpanCells = captureSpanCells,
            CaptureTopDownBatchDirectory = string.IsNullOrWhiteSpace(captureTopDownBatch)
                ? null
                : Path.GetFullPath(captureTopDownBatch),
            CaptureNamePrefix = captureNamePrefix,
            CaptureBatchScale = captureBatchScale,
            CaptureBatchMaxPixels = captureBatchMaxPixels,
            CaptureBatchFullBright = captureBatchFullBright,
            CaptureBatchAngles = captureBatchAngles,
            CaptureBatchFilter = captureBatchFilter,
            CaptureBatchFilterFile = captureBatchFilterFile,
            CaptureBatchListOnly = captureBatchListOnly,
            CaptureBatchTimeoutSeconds = captureBatchTimeoutSeconds,
            CaptureBatchResume = captureBatchResume,
            ResolveRenames = resolveRenames,
            CaptureBatchProjection = captureBatchProjection,
            CaptureWorldspaceIndex = captureWorldspaceIndex,
            CaptureCenterX = captureCenterX,
            CaptureCenterY = captureCenterY,
            CaptureZ = captureZ,
            CaptureFramePath = string.IsNullOrWhiteSpace(captureFrame) ? null : Path.GetFullPath(captureFrame),
            CaptureNoFog = captureNoFog,
            TrimWorkingSetBeforeSettle = trimWorkingSetBeforeSettle,
            CaptureWorldspaceName = captureWorldspaceName,
            CaptureInterior = captureInterior?.Trim(),
            WorldspaceName = worldspaceName,
            CaptureWeatherName = captureWeatherName,
            CaptureHour = captureHour,
            CaptureDay = captureDay,
            CaptureAnimationTimeSeconds = captureAnimationTimeSeconds,
            CapturePitchDegrees = capturePitchDegrees,
            CaptureYawDegrees = captureYawDegrees,
            CaptureMotionFrames = captureMotionFrames,
            CaptureMotionYawStepDegrees = captureMotionYawStepDegrees,
            CaptureMotionForwardStep = captureMotionForwardStep,
            CaptureMotionPitchStepDegrees = captureMotionPitchStepDegrees,
            CaptureMotionLiveFrames = captureMotionLiveFrames,
            CaptureMotionOrbitDegrees = captureMotionOrbitDegrees,
            CaptureFovDegrees = captureFovDegrees,
            CaptureWidth = captureWidth,
            CaptureHeight = captureHeight,
            CaptureTopDownTerrainColor = captureTopDownTerrainColor,
            CaptureSettleTimeoutSeconds = captureSettleTimeoutSeconds,
            ScenarioName = normalizedScenarioName,
            ScenarioOutputDirectory = resolvedScenarioOutput,
            PoseListPath = string.IsNullOrWhiteSpace(poseList) ? null : Path.GetFullPath(poseList),
            PoseListGame = string.IsNullOrWhiteSpace(poseList) ? null : poseGame!.Trim(),
            PoseListWorldspace = string.IsNullOrWhiteSpace(poseWorldspace) ? null : poseWorldspace.Trim()
        };
        error = null;
        return true;
    }

    private static bool Fail(out RendererProfilerOptions options)
    {
        options = Default;
        return false;
    }

    private static string? NormalizeStressScene(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (string.Equals(trimmed, "none", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "off", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "disabled", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return string.Equals(trimmed, "WastelandNV", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, DefaultStressScene, StringComparison.OrdinalIgnoreCase)
            ? DefaultStressScene
            : trimmed;
    }

    private static RendererProfilerOptions CreateDefault()
    {
        var profileOutputPath = CreateDefaultProfileOutputPath();
        return new RendererProfilerOptions
        {
            ProfileOutputPath = profileOutputPath,
            ProfileJsonlOutputPath = CreateDefaultProfileJsonlOutputPath(profileOutputPath)
        };
    }

    private static string? RequireValue(string[] args, ref int index, string option, out string? error)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
        {
            error = $"{option} requires a value.";
            return null;
        }

        error = null;
        index++;
        return args[index];
    }

    private static bool TryReadPositiveInt(
        string[] args,
        ref int index,
        string option,
        out int value,
        out string? error)
    {
        var raw = RequireValue(args, ref index, option, out error);
        if (error != null)
        {
            value = 0;
            return false;
        }

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) || value <= 0)
        {
            error = $"{option} requires a positive integer.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>
    ///     As <see cref="TryReadPositiveInt" /> but admits 0, which is a meaningful setting for
    ///     counts that mean "none" (e.g. driving no live frames between motion poses).
    /// </summary>
    private static bool TryReadNonNegativeInt(
        string[] args,
        ref int index,
        string option,
        out int value,
        out string? error)
    {
        var raw = RequireValue(args, ref index, option, out error);
        if (error != null)
        {
            value = 0;
            return false;
        }

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) || value < 0)
        {
            error = $"{option} requires a non-negative integer.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryReadCaptureDimension(
        string[] args,
        ref int index,
        string option,
        out int value,
        out string? error)
    {
        if (!TryReadPositiveInt(args, ref index, option, out value, out error))
        {
            return false;
        }

        // D3D12's maximum Texture2D dimension is 16384. Rejecting larger requests here avoids
        // turning a typo into an opaque GPU allocation/capture failure later in the run.
        if (value > 16384)
        {
            error = $"{option} must be between 1 and 16384 (inclusive).";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryReadPositiveFloat(
        string[] args,
        ref int index,
        string option,
        out float value,
        out string? error)
    {
        var raw = RequireValue(args, ref index, option, out error);
        if (error != null)
        {
            value = 0;
            return false;
        }

        if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            value <= 0 ||
            float.IsNaN(value) ||
            float.IsInfinity(value))
        {
            error = $"{option} must be a positive number.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryReadNonNegativeDouble(
        string[] args,
        ref int index,
        string option,
        out double value,
        out string? error)
    {
        var raw = RequireValue(args, ref index, option, out error);
        if (error != null)
        {
            value = 0;
            return false;
        }

        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            value < 0 ||
            double.IsNaN(value) ||
            double.IsInfinity(value))
        {
            error = $"{option} must be a non-negative number.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryReadNonNegativeFloat(
        string[] args,
        ref int index,
        string option,
        out float value,
        out string? error)
    {
        // Read directly so a negative value reaches validation instead of being mistaken for an option.
        if (index + 1 >= args.Length)
        {
            value = 0f;
            error = $"{option} requires a value.";
            return false;
        }

        var raw = args[++index];
        if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            value < 0f ||
            !float.IsFinite(value))
        {
            error = $"{option} must be a finite non-negative number.";
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryReadFiniteFloat(
        string[] args,
        ref int index,
        string option,
        string requirement,
        out float value,
        out string? error)
    {
        // Read directly so a negative value reaches validation instead of being mistaken for an option.
        if (index + 1 >= args.Length)
        {
            value = 0f;
            error = $"{option} requires a value.";
            return false;
        }

        var raw = args[++index];
        if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            !float.IsFinite(value))
        {
            error = $"{option} must be {requirement}.";
            return false;
        }

        error = null;
        return true;
    }

    private static void AddPathList(List<string> paths, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        foreach (var piece in value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            paths.Add(piece);
        }
    }

    private static string CreateDefaultProfileOutputPath()
    {
        var dir = Path.Combine(Path.GetTempPath(), "BethesdaRendererProfiler");
        var name = string.Create(
            CultureInfo.InvariantCulture,
            $"profile-{DateTime.Now:yyyyMMdd-HHmmss}.log");
        return Path.Combine(dir, name);
    }

    private static string CreateDefaultProfileJsonlOutputPath(string profileOutputPath)
    {
        var directory = Path.GetDirectoryName(profileOutputPath);
        var fileName = Path.GetFileNameWithoutExtension(profileOutputPath);
        return Path.Combine(
            string.IsNullOrEmpty(directory) ? Directory.GetCurrentDirectory() : directory,
            fileName + ".jsonl");
    }
}
