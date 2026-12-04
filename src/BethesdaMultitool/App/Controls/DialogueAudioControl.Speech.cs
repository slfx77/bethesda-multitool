using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Lifetime;
using Windows.Media.Playback;

namespace BethesdaMultitool;

/// <summary>Coordinates the existing actor renderer with the current native voice transport.</summary>
public sealed partial class DialogueAudioControl
{
    // The engine's progressive update depends on cadence. This is an explicit deterministic preview policy.
    private const int SpeechPreviewUpdatesPerSecond = 60;
    private readonly ComboBox _speakers = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        DisplayMemberPath = nameof(DialogueSpeakerOption.DisplayName)
    };
    private readonly TextBlock _speechStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ContentControl _speechHost = new()
    {
        Visibility = Visibility.Collapsed,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch
    };
    private uint? _responseSpeakerIdle;
    private LoadOrderSelectionView? _speechSelection;
    private string? _speechPrimaryPath;
    private string? _speechDataDirectory;
    private CancellationTokenSource? _speechRequest;
    private readonly RetiredResourceDisposal _speechRetirements = new();
    private BethesdaSceneViewerControl? _speechViewer;
    private long _speechEpoch;
    private long _speechContextEpoch;
    private CancellationTokenSource? _speechContextRequest;
    private Task<NpcAppearanceResolver>? _speechResolver;
    private uint? _speechDeclaredSpeaker;
    private DialogueRecord? _speechSelectedInfo;
    private uint? _speechChosenSpeaker;
    private int _falloutSpeakersGeneration = -1;
    private DialogueAudioIdentity? _speechInfoIdentity;
    private bool _speechPresentationActive;
    private LipTimeline? _preparedEmbeddedLip;
    private string? _preparedEmbeddedLipError;
    private int _preparedEmbeddedLipGeneration = -1;
    private ActorSpeechTransportState? _speechTransport;
    private MediaPlaybackSession? _speechObservedSession;
    // Oblivion's speaker route (no selection view): the chosen actor is shown, its face never moves.
    private DialogueOblivionSpeechSource? _oblivionSpeech;

    /// <summary>Holds this audio opening at authored rest after the stock transport's explicit Stop.</summary>
    private void SpeechStopped(object? sender, EventArgs args)
    {
        if (!_disposed && ReferenceEquals(sender, _preview) && _speechTransport is { } transport &&
            _nativeSession.Player is { } player)
            transport.Stop(player.PlaybackSession.PlaybackState == MediaPlaybackState.Paused);
    }

    /// <summary>Distinguishes a real seek to zero from Stop's own zero-position update.</summary>
    private void SpeechSeeked(object? sender, EventArgs args)
    {
        if (!_disposed && ReferenceEquals(sender, _preview) && _nativeSession.Player is not null)
            _speechTransport?.Seek();
    }

    /// <summary>Moves observation to the replacement native player without replacing the audio opening's intent.</summary>
    private void SpeechPlayerReplaced(object? sender, EventArgs args)
    {
        StopObservingSpeechPlayer();
        UpdateMediaAvailability();
        if (_disposed || _nativeSession.Player is not { } player) return;
        _speechObservedSession = player.PlaybackSession;
        _speechObservedSession.PlaybackStateChanged += SpeechPlaybackStateChanged;
    }

    /// <summary>Captures actual native transitions, excluding queued observations from before Stop or replacement.</summary>
    private void SpeechPlaybackStateChanged(MediaPlaybackSession sender, object args)
    {
        if (!ReferenceEquals(sender, _speechObservedSession)) return;
        var transport = _speechTransport;
        var revision = transport?.Revision ?? 0;
        MediaPlaybackState state;
        try { state = sender.PlaybackState; }
        catch (Exception error) when (error is ObjectDisposedException or InvalidOperationException or
            System.Runtime.InteropServices.COMException)
        {
            // A native callback already in flight can outlive unsubscription and its player's disposal.
            return;
        }
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_disposed && ReferenceEquals(transport, _speechTransport) &&
                ReferenceEquals(sender, _speechObservedSession) &&
                ReferenceEquals(sender, _nativeSession.Player?.PlaybackSession))
            {
                UpdateMediaAvailability();
                // A queued pre-Pause Playing snapshot must not undo a Pause observed by a render tick.
                if (state == MediaPlaybackState.Playing && sender.PlaybackState != MediaPlaybackState.Playing) return;
                transport?.ObservePlayback(state == MediaPlaybackState.Playing,
                    state == MediaPlaybackState.Paused, revision);
            }
        });
    }

    /// <summary>Detaches the exact native observer before its source or control is retired.</summary>
    private void StopObservingSpeechPlayer()
    {
        if (_speechObservedSession is not { } session) return;
        session.PlaybackStateChanged -= SpeechPlaybackStateChanged;
        _speechObservedSession = null;
    }

    /// <summary>Adds a virtualized speaker selector and a lazily created native actor surface.</summary>
    private void InitializeSpeechControls()
    {
        RuntimeLocalization.Set(_speakers, ComboBox.HeaderProperty, "DialogueSpeech_Speaker");
        RuntimeLocalization.Set(_speakers, AutomationProperties.NameProperty, "DialogueSpeech_Speaker");
        RuntimeLocalization.Set(_speakers, ComboBox.PlaceholderTextProperty, "DialogueSpeech_ChooseSpeaker");
        AutomationProperties.SetAutomationId(_speakers, "DialogueSpeech.Speaker");
        AutomationProperties.SetAutomationId(_speechStatus, "DialogueSpeech.Status");
        AutomationProperties.SetAutomationId(_speechHost, "DialogueSpeech.Actor");
        _speakers.SelectionChanged += Speaker_Changed;
    }

    /// <summary>Captures the same explicit original sources as the selected INFO and actor records.</summary>
    /// <param name="oblivionSpeech">The opened Oblivion plugin's records and actor composition; Oblivion has no
    /// selection view, so this is its only speaker source (null for every other game).</param>
    private void SetSpeechContext(LoadOrderSelectionView? selection, string? primaryPath,
        string? dataDirectory, uint? speakerFormId, DialogueRecord? selectedInfo,
        DialogueOblivionSpeechSource? oblivionSpeech = null, uint? chosenSpeaker = null)
    {
        var previousRequest = _speechContextRequest;
        _speechContextRequest = null;
        previousRequest?.Cancel();
        _speechResolver = null;
        _speechInfoIdentity = null;
        _speakers.ItemsSource = null;
        _speechChosenSpeaker = chosenSpeaker;
        _speechSelection = selection;
        _speechPrimaryPath = primaryPath;
        _speechDataDirectory = dataDirectory;
        _speechDeclaredSpeaker = speakerFormId is > 0 ? speakerFormId : null;
        _speechSelectedInfo = selectedInfo;
        UpdateSpeechHeadSettingsControls();
        var contextEpoch = ++_speechContextEpoch;
        // Oblivion never has a selection view: its speaker comes from the opened plugin's records, and the actor is
        // shown without facial animation (how Oblivion plays a LIP file is not read; DialogueSpeech_OblivionReady).
        _oblivionSpeech = selection is null ? oblivionSpeech : null;
        _speakers.IsEnabled = (selection?.Records.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim ||
                               _oblivionSpeech is not null) && !string.IsNullOrEmpty(primaryPath);
        if (!_speakers.IsEnabled)
        {
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty,
                selection?.Records.Game == BethesdaGame.Skyrim
                    ? "DialogueSpeech_SkyrimUnsupported" : "DialogueSpeech_SelectionRequired");
            ShowSourceDetails();
            return;
        }

        if (selection is { Records.Game: BethesdaGame.Skyrim })
        {
            _speakers.IsEnabled = false;
            if (_snapshot is not { } snapshot) return;
            var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, snapshot.CancellationToken);
            _speechContextRequest = request;
            var resolverTask = TrackMetadataAsync(async () =>
            {
                await using var lease = snapshot.AcquireLease();
                return await Task.Run(() => NpcAppearanceResolver.Build(selection.Order, selection.Index, request.Token), request.Token);
            });
            _speechResolver = resolverTask;
            _ = TrackSourceWorkAsync(() => PublishSkyrimSpeakersAsync(resolverTask, selection, snapshot,
                contextEpoch, speakerFormId, request));
            return;
        }
        _speakers.IsEnabled = false;
        RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_ChooseSpeaker");
    }

    /// <summary>Retires only candidate-dependent Fallout (and Oblivion) filtering while retaining a possible compatible manual choice.</summary>
    private void InvalidateFalloutSpeakers()
    {
        if (_speechSelection?.Records.Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) &&
            _oblivionSpeech is null) { return; }
        _falloutSpeakersGeneration = -1;
        _speakers.IsEnabled = false;
        var request = _speechContextRequest;
        _speechContextRequest = null;
        request?.Cancel();
    }

    /// <summary>Resolves compatible actors only after the exact voice candidate is ready, under its source lease.</summary>
    private async Task PrepareFalloutSpeakersAsync(BrowserSnapshot snapshot, DialogueAudioCandidate candidate, int generation)
    {
        if (_speechSelection is not { } selection || _speechSelectedInfo is not { } info ||
            selection.Records.Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)) { return; }
        var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, snapshot.CancellationToken);
        _speechContextRequest = request;
        try
        {
            var unnamed = Strings.Get("DialogueSpeech_Unnamed");
            await using var lease = snapshot.AcquireLease();
            var choices = await Task.Run(() => DialogueFalloutSpeakerChoices.Resolve(selection, candidate, info,
                unnamed, request.Token), request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (_disposed || generation != _generation || _audioFailureGeneration == generation ||
                !ReferenceEquals(snapshot, _snapshot) || _nativeSession.Player is null) { return; }
            PublishSpeakers(choices.Speakers, choices.Select(_speechChosenSpeaker));
            _speechDeclaredSpeaker = choices.DeclaredSpeaker;
            _falloutSpeakersGeneration = generation;
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, _speakers.IsEnabled
                ? "DialogueSpeech_ChooseSpeaker" : "DialogueSpeech_NoCompatibleSpeaker");
        }
        finally
        {
            if (ReferenceEquals(_speechContextRequest, request)) { _speechContextRequest = null; }
            request.Dispose();
        }
    }

    /// <summary>
    ///     Oblivion's counterpart of <see cref="PrepareFalloutSpeakersAsync" />: the opened plugin's actors whose voice race
    ///     and sex fit the exact voice file, with the INFO's declared speaker selected automatically.
    /// </summary>
    private async Task PrepareOblivionSpeakersAsync(BrowserSnapshot snapshot, DialogueAudioCandidate candidate, int generation)
    {
        if (_oblivionSpeech is not { } oblivion || _speechSelectedInfo is not { } info) { return; }
        var owner = _speechInfoIdentity?.Plugin;
        var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, snapshot.CancellationToken);
        _speechContextRequest = request;
        try
        {
            var unnamed = Strings.Get("DialogueSpeech_Unnamed");
            await using var lease = snapshot.AcquireLease();
            var choices = await Task.Run(() => DialogueOblivionSpeakerChoices.Resolve(oblivion.Records, candidate, info,
                owner, unnamed, request.Token), request.Token);
            request.Token.ThrowIfCancellationRequested();
            if (_disposed || generation != _generation || _audioFailureGeneration == generation ||
                !ReferenceEquals(snapshot, _snapshot) || !ReferenceEquals(oblivion, _oblivionSpeech) ||
                _nativeSession.Player is null) { return; }
            PublishSpeakers(choices.Speakers, choices.Select(_speechChosenSpeaker));
            _speechDeclaredSpeaker = choices.DeclaredSpeaker;
            _falloutSpeakersGeneration = generation;
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, _speakers.IsEnabled
                ? "DialogueSpeech_ChooseSpeaker" : "DialogueSpeech_NoCompatibleSpeaker");
        }
        finally
        {
            if (ReferenceEquals(_speechContextRequest, request)) { _speechContextRequest = null; }
            request.Dispose();
        }
    }

    /// <summary>Publishes the existing typed appearance inventory under the same source lease and context.</summary>
    private async Task PublishSkyrimSpeakersAsync(Task<NpcAppearanceResolver> resolverTask,
        LoadOrderSelectionView selection, BrowserSnapshot snapshot, long contextEpoch, uint? selectedSpeaker,
        CancellationTokenSource request)
    {
        try
        {
            var resolver = await resolverTask;
            request.Token.ThrowIfCancellationRequested();
            if (_disposed || contextEpoch != _speechContextEpoch || !ReferenceEquals(selection, _speechSelection) ||
                !ReferenceEquals(snapshot, _snapshot)) return;
            var speakers = resolver.GetAllNpcs().Select(pair => new DialogueSpeakerOption(pair.Key,
                    $"{pair.Value.FullName ?? pair.Value.EditorId ?? Strings.Get("DialogueSpeech_Unnamed")} [{pair.Key:X8}]"))
                .OrderBy(speaker => speaker.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_ChooseSpeaker");
            var chosen = speakers.FirstOrDefault(speaker => speaker.FormId == _speechChosenSpeaker)
                ?? speakers.FirstOrDefault(speaker => speaker.FormId == selectedSpeaker);
            PublishSpeakers(speakers, chosen);
            RefreshSpeakerPreview();
        }
        catch (OperationCanceledException) { }
        catch (Exception exception)
        {
            if (!_disposed && contextEpoch == _speechContextEpoch && ReferenceEquals(snapshot, _snapshot))
            {
                RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_Failed", exception.Message);
                ShowSourceDetails();
            }
        }
        finally
        {
            if (ReferenceEquals(_speechContextRequest, request)) _speechContextRequest = null;
            request.Dispose();
        }
    }

    private void PublishSpeakers(IReadOnlyList<DialogueSpeakerOption> speakers, DialogueSpeakerOption? selected)
    {
        // Replacing ItemsSource can synchronously clear the old selection. Publish only the compatible result.
        _speakers.IsEnabled = false;
        _speakers.ItemsSource = speakers;
        _speakers.SelectedItem = selected;
        _speakers.IsEnabled = speakers.Count != 0;
        _speechChosenSpeaker = selected?.FormId;
        _saveChoice?.Invoke(_historyVoice, _speechChosenSpeaker);
    }

    /// <summary>Changes only facial preparation; selecting another actor does not restart the audio.</summary>
    private void Speaker_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (!_speakers.IsEnabled) { return; }
        _speechChosenSpeaker = (_speakers.SelectedItem as DialogueSpeakerOption)?.FormId;
        _saveChoice?.Invoke(_historyVoice, _speechChosenSpeaker);
        RefreshSpeakerPreview();
    }

    private void RefreshSpeakerPreview()
    {
        RetireSpeech();
        if (_disposed || _snapshot is not { } snapshot || _nativeSession.Player is null ||
            _matches.SelectedItem is not ComboBoxItem { Tag: DialogueAudioCandidate candidate }) return;
        StartSpeechPreparation(snapshot, candidate, _generation);
    }

    /// <summary>Starts one cancelable preparation after the current response's native input is ready.</summary>
    private void StartSpeechPreparation(BrowserSnapshot snapshot, DialogueAudioCandidate candidate, int generation)
    {
        RetireSpeech();
        if (_oblivionSpeech is { } oblivion)
        {
            // No LIP companion is read: Oblivion shows the chosen actor and moves nothing on the face.
            if (_falloutSpeakersGeneration != generation ||
                _speakers.SelectedItem is not DialogueSpeakerOption chosen) { return; }
            var oblivionRequest = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, snapshot.CancellationToken);
            _speechRequest = oblivionRequest;
            var oblivionEpoch = _speechEpoch;
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_OblivionPreparing");
            _ = TrackSourceWorkAsync(() => PrepareOblivionSpeakerAsync(snapshot, generation, oblivionEpoch, oblivion,
                chosen.FormId, oblivionRequest));
            return;
        }
        if (_speechSelection?.Records.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas &&
            _falloutSpeakersGeneration != generation) { return; }
        var fallout = _speechSelection?.Records.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
        string? facialIssue = null;
        if (_speechSelection?.Records.Game == BethesdaGame.FalloutNewVegas && _speechHeadSettingsInvalid)
            facialIssue = Strings.Get(_speechHeadSettingsRequest is null
                ? "DialogueSpeech_HeadSettingsRequired" : "DialogueSpeech_HeadSettingsLoading");
        var isFuz = DialogueAudioPayload.IsFuz(candidate.Audio.Path);
        var embeddedTimeline = _preparedEmbeddedLipGeneration == generation ? _preparedEmbeddedLip : null;
        if (isFuz && _preparedEmbeddedLipGeneration == generation && _preparedEmbeddedLipError is { } error)
        {
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueLip_ReadFailed", error);
            ShowSourceDetails();
            return;
        }
        if (isFuz && embeddedTimeline is null)
        {
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueLip_FuzEmpty");
            ShowSourceDetails();
            return;
        }
        if (_speechSelection is not { } selection || _speechPrimaryPath is not { } primaryPath ||
            _speakers.SelectedItem is not DialogueSpeakerOption speaker) return;
        if (!isFuz && candidate.LipCompanions.Count != 1)
        {
            var message = candidate.LipCompanions.Count == 0 ? Strings.Get("DialogueLip_Missing")
                : Strings.GetFormat("DialogueLip_Ambiguous", candidate.LipCompanions.Count);
            if (!fallout)
            {
                _speechStatus.Text = message;
                ShowSourceDetails();
                return;
            }
            facialIssue ??= message;
        }

        var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, snapshot.CancellationToken);
        _speechRequest = request;
        var epoch = _speechEpoch;
        RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_Preparing");
        _ = TrackSourceWorkAsync(() => PrepareSpeechAsync(snapshot, candidate, generation, epoch,
            selection, primaryPath, _speechDataDirectory, speaker.FormId, _speechDeclaredSpeaker,
            _speechInfoIdentity, _speechResolver, embeddedTimeline, _responseSpeakerIdle, facialIssue,
            selection.Records.Game == BethesdaGame.FalloutNewVegas ? _speechHeadSettings : null, request));
    }

    /// <summary>Reads under a source lease and composes the selected actor through the ordinary NPC pipeline.</summary>
    private async Task PrepareSpeechAsync(BrowserSnapshot snapshot, DialogueAudioCandidate candidate,
        int generation, long epoch, LoadOrderSelectionView selection, string primaryPath,
        string? dataDirectory, uint speakerFormId, uint? declaredSpeaker, DialogueAudioIdentity? responseIdentity,
        Task<NpcAppearanceResolver>? resolverTask, LipTimeline? embeddedTimeline, uint? responseSpeakerIdle, string? facialIssue,
        FnvSpeechHeadSettings? headSettings, CancellationTokenSource request)
    {
        var token = request.Token;
        NpcBrowserService? service = null;
        try
        {
            var transport = _speechTransport ?? throw new InvalidOperationException("The speech audio opening has retired.");
            _speechRetirements.Dispose();
            await using var lease = snapshot.AcquireLease();
            var source = (BethesdaBrowseSource)snapshot.Source;
            var originalSkyrim = selection.Records.Game == BethesdaGame.Skyrim;
            var resolver = originalSkyrim && resolverTask is not null ? await resolverTask : null;
            if (DialogueAudioPayload.IsFuz(candidate.Audio.Path) != originalSkyrim)
                throw new NotSupportedException(Strings.Get("DialogueSpeech_SkyrimUnsupported"));
            if (originalSkyrim)
            {
                if (resolver is null || responseIdentity is null)
                    throw new NotSupportedException(Strings.Get("DialogueSpeech_SelectionRequired"));
                ActorSpeechScenePreparation.ValidateOriginalSkyrimVoice(candidate, responseIdentity, speakerFormId,
                    declaredSpeaker, resolver.GetOriginalSkyrimSpeechVoice(speakerFormId, selection));
            }
            LipTimeline? timeline = embeddedTimeline;
            if (!originalSkyrim && facialIssue is null)
            {
                try
                {
                    timeline = await Task.Run(() => DialogueLipInspector.ReadTimeline(source, candidate.LipCompanions[0], token), token);
                }
                catch (Exception failure) when (selection.Records.Game is (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas) &&
                    DialogueActorPreview.IsFacialDataFailure(failure))
                {
                    facialIssue = Strings.GetFormat("DialogueLip_ReadFailed", failure.Message);
                }
            }
            var assets = await Task.Run(() => AssetSourceDiscovery.Discover(
                dataDirectory is null ? primaryPath : Path.Combine(dataDirectory, Path.GetFileName(primaryPath)),
                selection.Order.Entries.Select(entry => entry.Path), includeLooseFiles: true,
                cancellationToken: token), token);
            service = originalSkyrim
                ? await Task.Run(() => NpcBrowserService.TryCreateFromResolver(resolver!, primaryPath, assets,
                    cancellationToken: token, selectedSources: selection), token)
                : await NpcBrowserWorkflowService.CreateFromSelectedViewAsync(
                    selection, primaryPath, assets, cancellationToken: token);
            if (service is null) throw new InvalidOperationException(Strings.Get("DialogueSpeech_NoActorSource"));
            var prepared = await Task.Run(() => DialogueActorPreview.Prepare(service, selection, assets.MeshPlan,
                speakerFormId, epoch, timeline, responseSpeakerIdle, headSettings, SpeechPreviewUpdatesPerSecond, facialIssue, token), token);
            token.ThrowIfCancellationRequested();
            if (!IsSpeechCurrent(snapshot, generation, epoch)) return;

            if (_speechViewer is null)
            {
                _speechViewer = new BethesdaSceneViewerControl { UsesDialogueTransport = true };
                _speechViewer.AttachRenderSession(new BethesdaViewerRenderSession12());
                _speechHost.Content = _speechViewer;
            }
            _speechHost.Visibility = Visibility.Visible;
            _speechViewer.SetScene(prepared.Scene);
            var lastAudioPosition = TimeSpan.Zero;
            TimeSpan? AudioPosition()
            {
                if (!IsSpeechCurrent(snapshot, generation, epoch)) return null;
                if (_nativeSession.Player is { } player)
                {
                    var revision = transport.Revision;
                    var state = player.PlaybackSession.PlaybackState;
                    transport?.ObservePlayback(state == MediaPlaybackState.Playing, state == MediaPlaybackState.Paused, revision);
                    lastAudioPosition = player.PlaybackSession.Position;
                }
                return lastAudioPosition;
            }
            void ReportIssue(string detail)
            {
                if (!IsSpeechCurrent(snapshot, generation, epoch)) return;
                _speechStatus.Text = detail;
                ShowSourceDetails();
            }
            UpdateSpeechPresentation();
            if (prepared.Face is { } face && prepared.Playback is { } playback)
            {
                var statusKey = (originalSkyrim, face.HeadTarget is not null, headSettings is not null) switch
                {
                    (true, _, _) => "DialogueSpeech_SkyrimReady",
                    (_, false, _) => "DialogueSpeech_Ready",
                    (_, _, false) => "DialogueSpeech_HeadReady",
                    _ => "DialogueSpeech_HeadSettingsReady"
                };
                RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, statusKey,
                    SpeechPreviewUpdatesPerSecond, playback.SpeechDelay.Value, string.Join(Environment.NewLine, face.Issues));
                _speechViewer.AttachSpeechPlayback(prepared.Scene, playback, face.Bindings, AudioPosition,
                    face.HeadTarget, transport, prepared.Idle, originalSkyrim ? null : ReportIssue);
            }
            else
            {
                if (prepared.FacialIssue is { } detail) ReportIssue(detail);
                if (prepared.Idle is { } idle)
                    _speechViewer.AttachResponseIdle(prepared.Scene, idle, AudioPosition, transport, ReportIssue);
            }
        }
        catch (OperationCanceledException)
        {
            // Replaced responses and sources have no right to publish a pose or an error.
        }
        catch (Exception exception)
        {
            if (IsSpeechCurrent(snapshot, generation, epoch))
            {
                RetireSpeech();
                RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_Failed", exception.Message);
                ShowSourceDetails();
            }
        }
        finally
        {
            if (service is not null)
            {
                _speechRetirements.Add(service, "Dialogue actor preparation");
                try { _speechRetirements.Dispose(); }
                catch (Exception exception)
                {
                    // Keep the exact failed service reachable for a later preparation or pane shutdown retry.
                    Logger.Instance.Warn("[DialogueAudio] Actor source cleanup remains pending: {0}", exception);
                    if (IsSpeechCurrent(snapshot, generation, epoch))
                    {
                        RetireSpeech();
                        RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty,
                            "DialogueSpeech_CleanupFailed", exception.Message);
                        ShowSourceDetails();
                    }
                }
            }
            if (ReferenceEquals(_speechRequest, request)) _speechRequest = null;
            request.Dispose();
        }
    }

    /// <summary>
    ///     Shows the chosen Oblivion actor as the Actors tab composes it, still. Nothing here reads a LIP or attaches
    ///     speech playback: how Oblivion plays its LIP files is not read, so the face is never moved.
    /// </summary>
    private async Task PrepareOblivionSpeakerAsync(BrowserSnapshot snapshot, int generation, long epoch,
        DialogueOblivionSpeechSource oblivion, uint speakerFormId, CancellationTokenSource request)
    {
        var token = request.Token;
        NpcBrowserService? service = null;
        try
        {
            _speechRetirements.Dispose();
            await using var lease = snapshot.AcquireLease();
            var composed = await Task.Run(() => oblivion.Compose(speakerFormId, token), token);
            service = composed.Service;
            token.ThrowIfCancellationRequested();
            if (!IsSpeechCurrent(snapshot, generation, epoch)) return;
            var scene = composed.Scene ?? throw new InvalidOperationException(Strings.Get("DialogueSpeech_NoActorSource"));
            if (_speechViewer is null)
            {
                _speechViewer = new BethesdaSceneViewerControl { UsesDialogueTransport = true };
                _speechViewer.AttachRenderSession(new BethesdaViewerRenderSession12());
                _speechHost.Content = _speechViewer;
            }
            _speechHost.Visibility = Visibility.Visible;
            _speechViewer.SetScene(scene);
            UpdateSpeechPresentation();
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_OblivionReady");
        }
        catch (OperationCanceledException)
        {
            // A replaced response, actor or source has no right to publish a scene or an error.
        }
        catch (Exception exception)
        {
            if (IsSpeechCurrent(snapshot, generation, epoch))
            {
                RetireSpeech();
                RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_Failed", exception.Message);
                ShowSourceDetails();
            }
        }
        finally
        {
            if (service is not null)
            {
                _speechRetirements.Add(service, "Dialogue Oblivion actor preparation");
                try { _speechRetirements.Dispose(); }
                catch (Exception exception)
                {
                    // As PrepareSpeechAsync: the failed service stays reachable for a later retry.
                    Logger.Instance.Warn("[DialogueAudio] Actor source cleanup remains pending: {0}", exception);
                    if (IsSpeechCurrent(snapshot, generation, epoch))
                    {
                        RetireSpeech();
                        RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty,
                            "DialogueSpeech_CleanupFailed", exception.Message);
                        ShowSourceDetails();
                    }
                }
            }
            if (ReferenceEquals(_speechRequest, request)) _speechRequest = null;
            request.Dispose();
        }
    }

    /// <summary>Checks response and source identity before every publication or native-clock read.</summary>
    private bool IsSpeechCurrent(BrowserSnapshot snapshot, int generation, long epoch) =>
        !_disposed && generation == _generation && epoch == _speechEpoch &&
        _audioFailureGeneration != generation && ReferenceEquals(snapshot, _snapshot) &&
        !snapshot.CancellationToken.IsCancellationRequested;

    /// <summary>Drops audio-bound metadata and transport intent when its candidate retires, not when the actor changes.</summary>
    private void ClearEmbeddedSpeech()
    {
        _speechTransport?.Retire();
        _speechTransport = null;
        StopObservingSpeechPlayer();
        _preparedEmbeddedLip = null;
        _preparedEmbeddedLipError = null;
        _preparedEmbeddedLipGeneration = -1;
    }

    /// <summary>Detaches deformation before retiring the voice input or replacing the source.</summary>
    private void RetireSpeech()
    {
        _speechEpoch++;
        var request = _speechRequest;
        _speechRequest = null;
        request?.Cancel(); // Its tracked operation owns disposal after all readers have returned.
        _speechViewer?.DetachSpeechPlayback();
        _speechViewer?.SetScene(null);
        _speechHost.Visibility = Visibility.Collapsed;
    }

    /// <summary>Releases the old record selection and speaker choice as well as active rendering.</summary>
    private void ClearSpeechContext()
    {
        RetireSpeech();
        _cancelPictureRequest?.Invoke();
        _cancelPictureRequest = null;
        _picturePresenter.Set(null);
        _speechContextEpoch++;
        var contextRequest = _speechContextRequest;
        _speechContextRequest = null;
        contextRequest?.Cancel(); // The tracked publisher owns disposal after its source reader returns.
        _speechResolver = null;
        _speechInfoIdentity = null;
        _speechDeclaredSpeaker = null;
        _speechSelectedInfo = null;
        _responseSpeakerIdle = null;
        _speechChosenSpeaker = null;
        _falloutSpeakersGeneration = -1;
        _speechSelection = null;
        _oblivionSpeech = null;
        _speechPrimaryPath = null;
        _speechDataDirectory = null;
        _speakers.ItemsSource = null;
        _speakers.IsEnabled = false;
        UpdateSpeechHeadSettingsControls();
    }

    /// <summary>Only the visible Dialogue destination presents native frames.</summary>
    internal void SetPresentationActive(bool active)
    {
        _speechPresentationActive = active;
        UpdateSpeechPresentation();
    }

    /// <summary>A collapsed response or hidden destination must not keep rendering.</summary>
    private void UpdateSpeechPresentation()
    {
        var active = _speechPresentationActive && !_folded && Visibility == Visibility.Visible;
        _speechViewer?.SetPresentationActive(active && _speechHost.Visibility == Visibility.Visible);
        _picturePresenter.SetPresentationActive(active);
    }

    /// <summary>Disposes the native surface after outstanding preparations have drained.</summary>
    private void DisposeSpeechControls()
    {
        _speakers.SelectionChanged -= Speaker_Changed;
        _speechHeadSettingsApply.Click -= SpeechHeadSettingsApply_Click;
        _speechHeadSettingsDefaults.Click -= SpeechHeadSettingsDefaults_Click;
        _speechViewer?.Dispose();
        _speechViewer = null;
        _speechHost.Content = null;
        _speechRetirements.Dispose();
    }
}
