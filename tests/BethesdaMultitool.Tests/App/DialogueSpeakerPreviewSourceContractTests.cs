using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Dialogue tab's speaker preview and its playback rows (New Vegas, Arcade Gannon Dialogue, 2026-12-08): the
///     speaker was shown in the white stand-in textures before his own were in, as the Actors tab once was, and the
///     transport sat 12 px right of the Speaker preview row, its Stop button cut off at the panel's right edge. On
///     2026-12-09 (same line, response 3) the picture came 11.3 s after the row's selection, the waveform and transport
///     jumped down by its height when it did, and each response built the appearance index again (2.9 s of it).
///     App/** is compiled by no test, so these pin the source.
/// </summary>
public sealed class DialogueSpeakerPreviewSourceContractTests
{
    /// <summary>
    ///     Both speaker routes (Fallout 3, New Vegas and Skyrim; Oblivion) set the Actors tab's flag on their viewer
    ///     before it takes its render session and its scene, so the one present gate holds their frames until the
    ///     appearance textures settle (the gate's own order is pinned in NativeBethesdaViewerHostSourceContractTests).
    ///     Near miss: a second readiness wait written in the dialogue control.
    /// </summary>
    [Fact]
    public void TheSpeakerViewerUsesTheActorsTabsPresentGate()
    {
        var speech = SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs");
        Assert.Equal(1, SourceContract.CountOccurrences(speech, "new BethesdaSceneViewerControl"));
        Assert.Equal(1, SourceContract.CountOccurrences(speech, "_speechViewer.IsActorBrowserPreview = true;"));
        var ensure = SourceContract.Extract(speech, "private void EnsureSpeechViewer()",
            "private void ReleaseSpeechPicture()");
        SourceContract.AssertOrder(ensure, "if (_speechViewer is not null) return;",
            "_speechViewer = new BethesdaSceneViewerControl { UsesDialogueTransport = true };",
            "_speechViewer.IsActorBrowserPreview = true;", "_speechViewer.AttachRenderSession(");
        foreach (var route in new[]
                 {
                     "private async Task PrepareSpeechAsync(", "private async Task PrepareOblivionSpeakerAsync("
                 })
        {
            var body = SourceContract.Extract(speech, route, "catch (OperationCanceledException)");
            SourceContract.AssertOrder(body, "EnsureSpeechViewer();", "_speechViewer.SetScene(");
        }

        Assert.Contains("var presentFrame = !owner.IsActorBrowserPreview || session.AppearanceTexturesSettled;",
            SourceContract.ReadAppSource("BethesdaNativeViewportRenderer.cs"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The transport and the waveform start at the Speaker preview row's left edge, which keeps its own place: the
    ///     transport's stock 12 px side margins and 296 px least width are taken back, its 12 px above and below stay
    ///     (NativeMediaPreview's 72 px audio strip counts them), and the waveform's matching 12 px inset in Shared is
    ///     offset. Near miss: a zero margin on all four sides, which leaves the strip shorter than the 72 px reserved.
    /// </summary>
    [Fact]
    public void ThePlaybackRowsStartAtTheSpeakerRowsEdge()
    {
        var layout = SourceContract.ReadAppSource("DialogueAudioControl.Layout.cs");
        var create = SourceContract.Extract(layout, "private ScrollViewer CreatePlaybackLayout()",
            "private void SetLineLayout(");
        SourceContract.AssertOrder(create, "_preview.TransportControls.Margin = new Thickness(0, 12, 0, 12);",
            "_preview.TransportControls.MinWidth = 0;", "_preview.AudioWaveform.Margin = new Thickness(-12, 0, -12, 0);",
            "body.Children.Add(_preview);", "body.Children.Add(_speakers);");

        var speakers = SourceContract.Extract(SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs"),
            "private readonly ComboBox _speakers = new()", "};");
        Assert.DoesNotContain("Margin", speakers, StringComparison.Ordinal);

        // The -12 above offsets exactly this inset; a change to it in Shared must change the offset with it.
        var waveform = SourceContract.ReadSource("shared", "Multitool.Shared", "src", "Slfx77.Multitool.WinUI",
            "Playback", "NativeAudioWaveform.cs");
        Assert.Contains(
            "private readonly StackPanel _layout = new() { Spacing = 4, Margin = new Thickness(12, 0, 12, 0) };",
            waveform, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The picture's place (320 DIP) is held from the row's selection, before the voice file is searched, and given
    ///     back only where no picture will follow, so the waveform and transport stay where they are when it is drawn.
    ///     The steps between selection and scene retire the previous speech many times; none of them gives the place
    ///     back. Near miss: the collapse left in RetireSpeech, which every one of those steps calls.
    /// </summary>
    [Fact]
    public void ThePicturesPlaceIsHeldFromTheRowsSelection()
    {
        var speech = SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs");
        Assert.Equal(1, SourceContract.CountOccurrences(speech, "_speechHost.Visibility = Visibility.Collapsed;"));
        var release = SourceContract.Extract(speech, "private void ReleaseSpeechPicture()",
            "private void ShowSpeechViewer(bool shown)");
        SourceContract.AssertOrder(release, "RetireSpeech();", "_speechHost.Visibility = Visibility.Collapsed;",
            "UpdateSpeechPresentation();");
        var retire = SourceContract.Extract(speech, "private void RetireSpeech()",
            "private void ReserveSpeechPicture()");
        Assert.DoesNotContain("_speechHost.Visibility", retire, StringComparison.Ordinal);
        SourceContract.AssertOrder(retire, "_speechViewer?.SetScene(null);", "ShowSpeechViewer(false);");

        var context = SourceContract.Extract(speech, "private void SetSpeechContext(",
            "private void InvalidateFalloutSpeakers()");
        SourceContract.AssertOrder(context, "if (!_speakers.IsEnabled)", "return;", "ReserveSpeechPicture();",
            "if (selection is { Records.Game: BethesdaGame.Skyrim })");
        var start = SourceContract.Extract(speech, "private void StartSpeechPreparation(",
            "private async Task PrepareSpeechAsync(");
        SourceContract.AssertOrder(start, "ReserveSpeechPicture();", "\"DialogueSpeech_OblivionPreparing\"",
            "ReleaseSpeechPicture();", "ReserveSpeechPicture();", "\"DialogueSpeech_Preparing\"");
        Assert.Contains("ReleaseSpeechPicture();", SourceContract.Extract(speech,
            "private void ClearSpeechContext()", "internal void SetPresentationActive("), StringComparison.Ordinal);

        // The control itself never hides the place: only the speech part reserves and releases it.
        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        Assert.DoesNotContain("_speechHost", control, StringComparison.Ordinal);
        var failed = SourceContract.Extract(control, "private void Player_Failed(",
            "RuntimeLocalization.SetRaw(_status,");
        Assert.Contains("ReleaseSpeechPicture();", failed, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Until the viewer presents its first frame of the actor, which the Actors tab's gate holds until the textures
    ///     settle, the held place shows the panel's background, not the viewer's initializing status. The viewer is
    ///     hidden by Opacity: a collapsed viewer stops presenting and would never reach that frame. Near miss: shown
    ///     on a Ready raised for the cleared scene of the previous response.
    /// </summary>
    [Fact]
    public void TheViewerAppearsWithItsFirstPresentedFrame()
    {
        var speech = SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs");
        Assert.Equal(1, SourceContract.CountOccurrences(speech,
            "_speechViewer.RenderStateChanged += SpeechViewer_RenderStateChanged;"));
        var ensure = SourceContract.Extract(speech, "private void EnsureSpeechViewer()",
            "private void ReleaseSpeechPicture()");
        SourceContract.AssertOrder(ensure, "_speechViewer.IsActorBrowserPreview = true;",
            "_speechViewer.RenderStateChanged += SpeechViewer_RenderStateChanged;", "ShowSpeechViewer(false);",
            "_speechViewer.AttachRenderSession(", "_speechHost.Content = _speechViewer;");
        // Mounted, hidden, when the picture's place is first held (the row's selection), so the device and the
        // surface are made beside the actor's preparation; each route only sets its scene on it.
        SourceContract.AssertOrder(SourceContract.Extract(speech, "private void ReserveSpeechPicture()",
                "private void EnsureSpeechViewer()"), "EnsureSpeechViewer();",
            "_speechHost.Visibility = Visibility.Visible;");
        Assert.DoesNotContain("_speechHost.Visibility = Visibility.Collapsed;", SourceContract.Extract(speech,
            "private void EnsureSpeechViewer()", "private void ReleaseSpeechPicture()"), StringComparison.Ordinal);

        var show = SourceContract.Extract(speech, "private void ShowSpeechViewer(bool shown)",
            "private void SpeechViewer_RenderStateChanged(");
        SourceContract.AssertOrder(show, "viewer.Opacity = shown ? 1 : 0;", "viewer.IsHitTestVisible = shown;");
        Assert.DoesNotContain("viewer.Visibility", show, StringComparison.Ordinal);
        var handler = SourceContract.Extract(speech, "private void SpeechViewer_RenderStateChanged(",
            "private void ClearSpeechContext()");
        SourceContract.AssertOrderIgnoringWhitespace(handler, "!ReferenceEquals(viewer, _speechViewer)) return;",
            "ShowSpeechViewer(args.State == BethesdaSceneViewerRenderState.Faulted ||",
            "(args.State == BethesdaSceneViewerRenderState.Ready && viewer.Scene is not null));");
        var dispose = SourceContract.Extract(speech, "private void DisposeSpeechControls()",
            "_speechRetirements.Dispose();");
        SourceContract.AssertOrder(dispose, "_speechViewer.RenderStateChanged -= SpeechViewer_RenderStateChanged;",
            "_speechViewer?.Dispose();");

        // Ready is raised for a scene only after its first Present, and each SetScene opens that gate again.
        var lifecycle = SourceContract.ReadAppSource("BethesdaSceneViewerControl.Lifecycle.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "if (_renderState == BethesdaSceneViewerRenderState.Ready && _scene is not null && " +
            "(_surface is null || !_hasPresentedFrame)) { return; }", lifecycle);
        var setScene = SourceContract.Extract(SourceContract.ReadAppSource("BethesdaSceneViewerControl.xaml.cs"),
            "internal void SetScene(", "SynchronizeRenderState();");
        Assert.Contains("ResetPresentedFrameGate();", setScene, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Fallout 3, New Vegas and original Skyrim build the speaker's actor source (asset sources, the appearance
    ///     resolver and the Actors tab's service) once per selected load order, from the row's selection, beside the
    ///     voice-file search and the audio read, and every row and response of that selection reuses it: Skyrim's
    ///     speaker list and voice check read its resolver. Retiring it cancels the build and waits for every borrower
    ///     before the service is disposed. Near misses: the service built inside the preparation after the audio is
    ///     open, as it was for every response; Skyrim's resolver built again for every row; disposal while a
    ///     preparation still composes with it.
    /// </summary>
    [Fact]
    public void SpeakerActorSourceIsBuiltOncePerSelection()
    {
        var speech = SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs");
        Assert.DoesNotContain("CreateFromSelectedViewAsync", speech, StringComparison.Ordinal);
        Assert.DoesNotContain("NpcAppearanceResolver.Build(", speech, StringComparison.Ordinal);
        Assert.DoesNotContain("NpcBrowserService.TryCreateFromResolver(", speech, StringComparison.Ordinal);
        Assert.Contains("private readonly DialogueSpeakerActorSource _actorSource = new();", speech,
            StringComparison.Ordinal);
        var context = SourceContract.Extract(speech, "private void SetSpeechContext(",
            "private void InvalidateFalloutSpeakers()");
        SourceContract.AssertOrderIgnoringWhitespace(context, "ReserveSpeechPicture();",
            "selection is { Records.Game: BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas }",
            "_actorSource.Request(source, selection, plugin, dataDirectory, TrackSourceWorkAsync, _lifetime.Token);");
        SourceContract.AssertOrderIgnoringWhitespace(context, "ReserveSpeechPicture();",
            "if (selection is { Records.Game: BethesdaGame.Skyrim })",
            "_actorSource.ResolverFor(snapshot, selection, skyrimPlugin, dataDirectory, TrackSourceWorkAsync, _lifetime.Token);",
            "_speechResolver = resolverTask;", "PublishSkyrimSpeakersAsync(resolverTask,");
        Assert.Contains("await resolverTask.WaitAsync(request.Token);", SourceContract.Extract(speech,
            "private async Task PublishSkyrimSpeakersAsync(", "private void Speaker_Changed("), StringComparison.Ordinal);
        var prepare = SourceContract.Extract(speech, "private async Task PrepareSpeechAsync(",
            "private async Task PrepareOblivionSpeakerAsync(");
        SourceContract.AssertOrder(prepare, "await resolverTask.WaitAsync(token)",
            "ActorSpeechScenePreparation.ValidateOriginalSkyrimVoice(", "borrowed = await _actorSource.BorrowAsync(",
            "DialogueActorPreview.Prepare(actors,", "borrowed?.Dispose();", "finally", "borrowed?.Dispose();");
        Assert.DoesNotContain("_speechRetirements.Add(", prepare, StringComparison.Ordinal);

        var source = SourceContract.ReadAppSource("DialogueSpeakerActorSource.cs");
        Assert.Contains("internal sealed class DialogueSpeakerActorSource", source, StringComparison.Ordinal);
        Assert.DoesNotContain("partial", source, StringComparison.Ordinal);
        var build = SourceContract.Extract(source, "private static async Task<(BsaDiscoveryResult Assets",
            "private static async Task ObserveAsync(");
        SourceContract.AssertOrder(build, "build.Snapshot.AcquireLease()", "AssetSourceDiscovery.Discover(",
            "includeLooseFiles: true", "await build.Resolver.WaitAsync(token);",
            "NpcBrowserService.TryCreateFromResolver(resolver, build.PrimaryPath",
            "selectedSources: build.Selection");
        // The Actors tab's own steps (NpcBrowserWorkflowService.CreateFromSelectedViewAsync), the resolver kept.
        var resolve = SourceContract.Extract(source, "private static async Task<NpcAppearanceResolver> ResolveAsync(",
            "private static async Task<(BsaDiscoveryResult Assets");
        SourceContract.AssertOrder(resolve, "build.Snapshot.AcquireLease()",
            "NpcAppearanceResolver.Build(build.Selection.Order, build.Selection.Index, token)");
        var request = SourceContract.Extract(source, "internal void Request(", "internal Task<NpcAppearanceResolver> ResolverFor(");
        SourceContract.AssertOrder(request, "!current.Failed", "Retire(track);", "build.Resolver = ResolveAsync(build);",
            "build.Work = BuildAsync(build);", "ObserveAsync(build.Resolver)", "ObserveAsync(build.Work)");
        var retire = SourceContract.Extract(source, "private async Task RetireAsync(Build build)",
            "private sealed class Build");
        SourceContract.AssertOrder(retire, "await build.Cancellation.CancelAsync();",
            "await build.Users.RetireAsync();", "await build.Work", "_retirements.Add(service,",
            "_retirements.Dispose();");
        var borrow = SourceContract.Extract(source, "internal async Task<Lease> BorrowAsync(",
            "internal void Retire(");
        SourceContract.AssertOrder(borrow, "cancellationToken.ThrowIfCancellationRequested();", "Request(",
            "build.Users.TryEnter()", "build.Work.WaitAsync(cancellationToken)", "new Lease(build.Users,", "catch",
            "build.Users.Exit();");

        // Another source, a cleared pane or the control's disposal retires it under the tracked source work.
        var control = SourceContract.ReadAppSource("DialogueAudioControl.cs");
        Assert.Equal(3, SourceContract.CountOccurrences(control, "_actorSource.Retire(TrackSourceWorkAsync);"));
        Assert.Contains("_actorSource.Retire(TrackSourceWorkAsync);",
            SourceContract.Extract(control, "internal void SetSource(", "internal void ResetResponse()"),
            StringComparison.Ordinal);
        SourceContract.AssertOrder(SourceContract.Extract(control, "private async Task DisposeCoreAsync()",
                "await Task.WhenAll(_sourceWork.ToArray());"), "ClearSpeechContext();",
            "_actorSource.Retire(TrackSourceWorkAsync);");
    }

    [Fact]
    public void TheStatusLineDoesNotRepeatTheSpeakerPlaceholder()
    {
        // "Choose the actor to preview with this response." is the speaker box's placeholder; the Source details
        // status under Find audio repeated it (December 8 look). Only the placeholder uses it now.
        var speech = SourceContract.ReadAppSource("DialogueAudioControl.Speech.cs");
        Assert.Equal(1, SourceContract.CountOccurrences(speech, "\"DialogueSpeech_ChooseSpeaker\""));
        Assert.Contains("RuntimeLocalization.Set(_speakers, ComboBox.PlaceholderTextProperty, \"DialogueSpeech_ChooseSpeaker\");",
            speech, StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(speech,
            "else RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, \"DialogueSpeech_NoCompatibleSpeaker\");"));
    }
}
