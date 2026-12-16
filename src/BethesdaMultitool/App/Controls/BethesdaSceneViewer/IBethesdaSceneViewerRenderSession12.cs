using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Actors.Dialogue;
using Vortice.Direct3D12;

namespace BethesdaMultitool;

/// <summary>
///     Observable readiness of the native viewer's mandatory direct-render session. A tab may retain
///     its compatibility WebView while this is <see cref="Initializing" /> or
///     <see cref="Faulted" /> and remove that fallback only after <see cref="Ready" />.
/// </summary>
internal enum BethesdaSceneViewerRenderState
{
    Initializing,
    Ready,
    Faulted
}

internal sealed class BethesdaSceneViewerRenderStateChangedEventArgs(
    BethesdaSceneViewerRenderState state,
    string? message) : EventArgs
{
    internal BethesdaSceneViewerRenderState State { get; } = state;

    internal string? Message { get; } = message;
}

/// <summary>
///     One fully prepared native-viewer frame. The host has already selected and cleared the HDR
///     scene target, bound the shared bindless heap/root signature, and begun the command recorder.
///     Implementations record authored Bethesda passes only; the host owns resolve, submit, present,
///     resize, and panel lifetime.
/// </summary>
internal readonly record struct BethesdaSceneViewerFrame12(
    BethesdaViewerScene Scene,
    BethesdaSceneViewerGraphicsContext12 Graphics,
    ID3D12GraphicsCommandList CommandList,
    BethesdaSceneViewerCameraFrame Camera,
    int FrameIndex,
    float DeltaSeconds,
    bool Wireframe = false,
    IReadableSceneDepth12? SceneDepth = null);

/// <summary>
///     Mandatory bridge between the shared WinUI host and a direct Bethesda D3D12 renderer. The
///     initial implementation may assemble/upload asynchronously, but it must not report
///     <see cref="BethesdaSceneViewerRenderState.Ready" /> until <see cref="Render" /> can issue the
///     scene's real geometry/material passes.
/// </summary>
internal interface IBethesdaSceneViewerRenderSession12 : IDisposable
{
    BethesdaSceneViewerRenderState State { get; }

    string? StatusMessage { get; }

    /// <summary>
    ///     True while streaming, controllers, or animation require another frame without a camera or
    ///     scene invalidation. Static settled scenes should return false.
    /// </summary>
    bool RequiresContinuousFrames { get; }

    /// <summary>True once the appearance can be presented with its resolved materials.</summary>
    bool AppearanceTexturesSettled => true;

    /// <summary>
    ///     True when the session may overwrite persistent shader-visible descriptors while recording
    ///     the next frame. The host must drain earlier direct-queue frames before beginning that
    ///     recording; D3D12 does not snapshot descriptors referenced by an in-flight command list.
    /// </summary>
    bool RequiresGpuIdleBeforeFrame { get; }

    /// <summary>Names of independently selectable native animation clips on the current scene.</summary>
    IReadOnlyList<string> AnimationClipNames { get; }

    int SelectedAnimationClipIndex { get; }

    bool IsAnimationPlaying { get; }

    /// <summary>Whether the viewer repeats the selected preview; independent of authored controller cycles.</summary>
    bool IsAnimationLooping { get; }

    float AnimationTimeSeconds { get; }

    float AnimationDurationSeconds { get; }

    /// <summary>Whether absolute-time seeking is faithful for the selected source; history-dependent generators return false.</summary>
    bool CanSeekAnimation => true;

    /// <summary>Optional authored display-resource key; source-provided clip names remain untranslated.</summary>
    string? GetAnimationClipResourceKey(int clipIndex) => null;

    /// <summary>Optional localized transport explanation for the selected source capability or stopped boundary.</summary>
    string? AnimationStatusResourceKey => null;
    event EventHandler? StateChanged;

    /// <summary>Receives the app-scoped D3D stack once, on the WinUI thread.</summary>
    void Initialize(BethesdaSceneViewerGraphicsContext12 graphics);

    /// <summary>Publishes or clears the renderer-neutral scene without projecting it through GLB.</summary>
    void SetScene(BethesdaViewerScene? scene);

    /// <summary>Selects a clip and resets its playback clock to the authored start.</summary>
    void SelectAnimationClip(int clipIndex);

    void SetAnimationPlaying(bool playing);

    /// <summary>Changes preview repetition without modifying the authored animation.</summary>
    void SetAnimationLooping(bool looping);

    /// <summary>Seeks in seconds relative to the selected clip's authored start.</summary>
    void SeekAnimation(float timeSeconds);

    /// <summary>Attaches source-bound facial speech to this exact scene; the caller retains the native audio/source owners.</summary>
    void AttachSpeechPlayback(BethesdaViewerScene expectedScene, ActorSpeechPlayback playback,
        IReadOnlyDictionary<int, ActorSpeechGeometryBinding> bindings, Func<TimeSpan?> audioPosition,
        ActorSpeechHeadTarget? headTarget = null, ActorSpeechTransportState? transport = null,
        BethesdaViewerAnimationClip? responseIdle = null);

    void AttachResponseIdle(BethesdaViewerScene expectedScene, BethesdaViewerAnimationClip responseIdle,
        Func<TimeSpan?> audioPosition, ActorSpeechTransportState transport);

    /// <summary>Removes speech and restores the authored/body-clip pose without changing the body transport clock.</summary>
    void DetachSpeechPlayback();

    /// <summary>Records real Bethesda scene passes into the host's current command list.</summary>
    void Render(in BethesdaSceneViewerFrame12 frame);
}
