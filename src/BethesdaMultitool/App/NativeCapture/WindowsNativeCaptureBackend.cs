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

namespace BethesdaMultitool;

/// <summary>
///     The Windows executable's native captures for the command line (CORE-SPLIT): each member runs the text that was
///     its command's <c>#if WINDOWS_GUI</c> branch, here or in the runner beside it, with the same arguments.
///     <c>Program.Main</c> registers one instance in <see cref="WindowsNativeCapture.Backend" /> before any command
///     or window runs.
/// </summary>
internal sealed class WindowsNativeCaptureBackend : IWindowsNativeCapture
{
    /// <inheritdoc />
    public Task<ActorThumbnailBatchResult> GenerateActorThumbnailsAsync(ActorThumbnailBatchOptions options,
        GameSourceResolution install, CancellationToken token) =>
        ActorThumbnailNativeBatch.RunAsync(options, install, token);

    /// <inheritdoc />
    public Task<int> DialogueSpeakAsync(DialogueSpeakRequest request, (byte[] Bytes, string Locator) lip,
        LipTimeline timeline, TextWriter output, TextWriter error,
        (DialogueAudioCandidate Candidate, byte[] Bytes)? fuz, CancellationToken cancellationToken) =>
        DialogueSpeakNativeRunner.RunAsync(request, lip, timeline, output, error, cancellationToken, fuz);

    /// <inheritdoc />
    public Task<int> ClassicModelAsync(string source, string selector, string output, int size,
        CancellationToken token) =>
        ClassicModelCaptureRunner.RunAsync(source, selector, output, size, token);

    /// <inheritdoc />
    public Task<int> ClassicWorldAsync(ClassicWorldNativeCaptureOptions options, CancellationToken token) =>
        ClassicWorldNativeCaptureRunner.ExecuteAsync(options, token);

    /// <inheritdoc />
    public Task<int> NativeModelAsync(string source, string selector, string output, int size, string? animation,
        float time, int clipIndex, CancellationToken token) =>
        NativeModelCaptureRunner.RunAsync(source, selector, output, size, animation, time, clipIndex, token);

    /// <inheritdoc />
    public Task<int> ShadowkeyAsync(ShadowkeyNativeCaptureOptions options, CancellationToken token) =>
        ShadowkeyNativeCaptureRunner.ExecuteAsync(options, token);

    /// <inheritdoc />
    public Task<int> WorldTerrainAsync(string input, string output, string selector, int x, int y, int cells,
        int imageSize, string[]? textureArchives, string[]? loadOrder, bool allowMissing, string imageSpaceSelector,
        bool includeReferences, string[]? meshArchives, bool includeWater, float? hour, string? weatherSelector,
        DetailView view, DetailMode detailMode, IViewerDetailSettingsSource detailSettings, CancellationToken token) =>
        WorldTerrainNativeCaptureRunner.RunAsync(input, output, selector, x, y, cells, imageSize, textureArchives,
            loadOrder, allowMissing, imageSpaceSelector, token, includeReferences, meshArchives, includeWater, hour,
            weatherSelector, view, detailMode, detailSettings);

    /// <inheritdoc />
    public int MorrowindActors(NpcRenderSettings settings, CancellationToken cancellationToken)
    {
        return MorrowindActorCapture.Render(settings,
            scene => NpcNativeCapture12.CapturePrepared(scene, settings.SpriteSize, portrait: false, cancellationToken),
            cancellationToken);
    }

    /// <inheritdoc />
    public int NpcNativeActors(NpcRenderSettings settings, NpcAppearanceResolver resolver, string[] texturePaths,
        ActorInventoryGeneration? generation, LoadOrderSelectionView? selectedSources,
        CancellationToken cancellationToken) =>
        NpcNativeActorsRunner.RenderNativeActors(settings, resolver, texturePaths, generation, cancellationToken,
            selectedSources);

    /// <inheritdoc />
    public ActorTileResult CaptureRedguardRestMesh(BethesdaViewerScene scene, int cellPixels,
        Action retirementFailed, CancellationToken token) =>
        ClassicActorThumbnailRunner.CaptureRestMesh(scene, cellPixels, retirementFailed, token);
}
