using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.WorldData.Detail;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>
///     The Windows native captures the command line reaches, implemented by the Windows executable (the backend
///     <c>Program.Main</c> registers in <see cref="WindowsNativeCapture.Backend" />). Each member runs the code that
///     was the command's <c>#if WINDOWS_GUI</c> branch before CORE-SPLIT, with the arguments that branch passed, and
///     returns what that branch returned; a command without a backend (the portable build, the test host) takes its
///     unchanged portable path.
/// </summary>
internal interface IWindowsNativeCapture
{
    /// <summary><c>generate-actor-thumbnails</c>: the Actors tab's native tile producer over the batch.</summary>
    /// <param name="options">The parsed batch request.</param>
    /// <param name="install">The installation the command resolved from the request.</param>
    /// <param name="token">Command cancellation.</param>
    /// <returns>The batch result; the command prints its report path and counts.</returns>
    Task<ActorThumbnailBatchResult> GenerateActorThumbnailsAsync(ActorThumbnailBatchOptions options,
        GameSourceResolution install, CancellationToken token);

    /// <summary><c>dialogue speak --gpu</c>: one native full-actor speech sample, its PNG and JSON report.</summary>
    /// <param name="request">The validated request.</param>
    /// <param name="lip">The speech input's bytes and locator.</param>
    /// <param name="timeline">The decoded speech timeline.</param>
    /// <param name="output">Standard output.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="fuz">The original cataloged Skyrim FUZ and its bytes, or null for a LIP.</param>
    /// <param name="cancellationToken">Command cancellation.</param>
    /// <returns>Zero for a written sample, one for a failure, the command's canceled code on cancellation.</returns>
    Task<int> DialogueSpeakAsync(DialogueSpeakRequest request, (byte[] Bytes, string Locator) lip,
        LipTimeline timeline, TextWriter output, TextWriter error,
        (DialogueAudioCandidate Candidate, byte[] Bytes)? fuz, CancellationToken cancellationToken);

    /// <summary><c>render classic-model</c>: a classic mesh drawn as its Explore &gt; Assets tile, a new PNG.</summary>
    /// <param name="source">The archive or folder.</param>
    /// <param name="selector">The validated relative selector.</param>
    /// <param name="output">The new PNG path.</param>
    /// <param name="size">The square pixel extent.</param>
    /// <param name="token">Command cancellation.</param>
    /// <returns>Zero for a written PNG.</returns>
    Task<int> ClassicModelAsync(string source, string selector, string output, int size, CancellationToken token);

    /// <summary><c>render classic-world</c>: the listing, or one classic world's native capture.</summary>
    /// <param name="options">The validated request.</param>
    /// <param name="token">Command cancellation.</param>
    /// <returns>Zero, one on failure, two when unsupported, three on cancellation.</returns>
    Task<int> ClassicWorldAsync(ClassicWorldNativeCaptureOptions options, CancellationToken token);

    /// <summary><c>render model</c>: one NIF drawn as its Explore &gt; Assets tile draws it, as a new PNG.</summary>
    /// <param name="source">The archive or folder.</param>
    /// <param name="selector">The validated virtual model path.</param>
    /// <param name="output">The new PNG path.</param>
    /// <param name="size">The square pixel extent.</param>
    /// <param name="animation">The selected family animation, or null.</param>
    /// <param name="time">The validated material and animation time.</param>
    /// <param name="clipIndex">The selected clip of the animation.</param>
    /// <param name="token">Command cancellation.</param>
    /// <returns>Zero for a written PNG.</returns>
    Task<int> NativeModelAsync(string source, string selector, string output, int size, string? animation, float time,
        int clipIndex, CancellationToken token);

    /// <summary><c>capture-shadowkey-native</c>: one Shadowkey native capture, its PNG and receipt.</summary>
    /// <param name="options">The validated request.</param>
    /// <param name="token">Command cancellation.</param>
    /// <returns>Zero, one on failure, two when unsupported, three on cancellation.</returns>
    Task<int> ShadowkeyAsync(ShadowkeyNativeCaptureOptions options, CancellationToken token);

    /// <summary><c>render world-terrain</c> and <c>render world</c>: the windowless native world capture.</summary>
    /// <param name="input">The primary original plugin source.</param>
    /// <param name="output">The new PNG path.</param>
    /// <param name="selector">The world selector.</param>
    /// <param name="x">The minimum cell X.</param>
    /// <param name="y">The minimum cell Y.</param>
    /// <param name="cells">The square's side in cells.</param>
    /// <param name="imageSize">The square output resolution.</param>
    /// <param name="textureArchives">Explicit ordered texture archives, or null for discovery.</param>
    /// <param name="loadOrder">Explicit load-order specifications, or null.</param>
    /// <param name="allowMissing">Whether the explicit order permits missing masters.</param>
    /// <param name="imageSpaceSelector">None, automatic, or an exact IMGS identity.</param>
    /// <param name="includeReferences">Whether this is <c>render world</c> (placed objects).</param>
    /// <param name="meshArchives">Explicit ordered mesh archives, or null.</param>
    /// <param name="includeWater">Whether <c>--water</c> was given.</param>
    /// <param name="hour">The <c>--hour</c> value, if any.</param>
    /// <param name="weatherSelector">The <c>--weather</c> value, if any.</param>
    /// <param name="view">The parsed <c>--view</c>.</param>
    /// <param name="detailMode">The parsed <c>--detail</c> mode.</param>
    /// <param name="detailSettings">The saved settings, read only under <c>--detail saved</c>.</param>
    /// <param name="token">Command cancellation.</param>
    /// <returns>Zero for a published PNG, one for failure, two for unsupported input, 130 for cancellation.</returns>
    Task<int> WorldTerrainAsync(string input, string output, string selector, int x, int y, int cells, int imageSize,
        string[]? textureArchives, string[]? loadOrder, bool allowMissing, string imageSpaceSelector,
        bool includeReferences, string[]? meshArchives, bool includeWater, float? hour, string? weatherSelector,
        DetailView view, DetailMode detailMode, IViewerDetailSettingsSource detailSettings, CancellationToken token);

    /// <summary><c>render npc --gpu</c> for a Morrowind master: each named actor through the native capture.</summary>
    /// <param name="settings">An admitted request.</param>
    /// <param name="cancellationToken">Stops before the next actor.</param>
    /// <returns>Zero when every named actor was written; one otherwise.</returns>
    int MorrowindActors(NpcRenderSettings settings, CancellationToken cancellationToken);

    /// <summary><c>render npc --gpu</c>: admitted actors and creatures through the live native renderer.</summary>
    /// <param name="settings">Command options admitted by the native capture policy.</param>
    /// <param name="resolver">The decoded source-aware appearance index.</param>
    /// <param name="texturePaths">Validated texture archives in resolution order.</param>
    /// <param name="generation">The selected NPC's concrete inventory, or null.</param>
    /// <param name="selectedSources">Original setting records retained with the appearance source, or null.</param>
    /// <param name="cancellationToken">Command cancellation.</param>
    /// <returns>The batch result of the native route.</returns>
    int NpcNativeActors(NpcRenderSettings settings, NpcAppearanceResolver resolver, string[] texturePaths,
        ActorInventoryGeneration? generation, LoadOrderSelectionView? selectedSources,
        CancellationToken cancellationToken);

    /// <summary>
    ///     <c>generate-actor-thumbnails</c> on a Redguard install: one actor's prepared rest mesh through the native
    ///     model capture, retrying native retirement on the capture thread when the capture fails.
    /// </summary>
    /// <param name="scene">The prepared rest-mesh scene, with drawable geometry.</param>
    /// <param name="cellPixels">The square tile extent.</param>
    /// <param name="retirementFailed">Called before the throw when that retry fails too: the producer stops.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>The drawn tile.</returns>
    ActorTileResult CaptureRedguardRestMesh(BethesdaViewerScene scene, int cellPixels, Action retirementFailed,
        CancellationToken token);
}
