using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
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
        Height = 320, Visibility = Visibility.Collapsed,
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        VerticalContentAlignment = VerticalAlignment.Stretch
    };
    private LoadOrderSelectionView? _speechSelection;
    private string? _speechPrimaryPath;
    private string? _speechDataDirectory;
    private CancellationTokenSource? _speechRequest;
    private readonly RetiredResourceDisposal _speechRetirements = new();
    private BethesdaSceneViewerControl? _speechViewer;
    private long _speechEpoch;
    private long _speechExpansionCallback;
    private bool _speechPresentationActive;
    private LipTimeline? _preparedEmbeddedLip;
    private string? _preparedEmbeddedLipError;
    private int _preparedEmbeddedLipGeneration = -1;

    /// <summary>Adds a virtualized speaker selector and a lazily created native actor surface.</summary>
    private void InitializeSpeechControls(StackPanel body)
    {
        RuntimeLocalization.Set(_speakers, ComboBox.HeaderProperty, "DialogueSpeech_Speaker");
        RuntimeLocalization.Set(_speakers, AutomationProperties.NameProperty, "DialogueSpeech_Speaker");
        RuntimeLocalization.Set(_speakers, ComboBox.PlaceholderTextProperty, "DialogueSpeech_ChooseSpeaker");
        AutomationProperties.SetAutomationId(_speakers, "DialogueSpeech.Speaker");
        AutomationProperties.SetAutomationId(_speechStatus, "DialogueSpeech.Status");
        AutomationProperties.SetAutomationId(_speechHost, "DialogueSpeech.Actor");
        _speakers.SelectionChanged += Speaker_Changed;
        body.Children.Add(_speakers);
        body.Children.Add(_speechHost);
        body.Children.Add(_speechStatus);
    }

    /// <summary>Captures the same explicit original sources as the selected INFO and actor records.</summary>
    private void SetSpeechContext(LoadOrderSelectionView? selection, string? primaryPath,
        string? dataDirectory, uint? speakerFormId)
    {
        _speechSelection = selection;
        _speechPrimaryPath = primaryPath;
        _speechDataDirectory = dataDirectory;
        _speakers.IsEnabled = selection?.Records.Game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas &&
                              !string.IsNullOrEmpty(primaryPath);
        if (!_speakers.IsEnabled)
        {
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty,
                selection?.Records.Game == BethesdaGame.Skyrim
                    ? "DialogueSpeech_SkyrimUnsupported" : "DialogueSpeech_SelectionRequired");
            return;
        }

        var speakers = selection!.Records.Npcs.Select(npc => new DialogueSpeakerOption(npc.FormId,
                $"{npc.FullName ?? npc.EditorId ?? Strings.Get("DialogueSpeech_Unnamed")} [{npc.FormId:X8}]"))
            .OrderBy(speaker => speaker.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToArray();
        _speakers.ItemsSource = speakers;
        // Voice type alone never identifies a speaker. A record's explicit speaker may seed the selection.
        _speakers.SelectedItem = speakers.FirstOrDefault(speaker => speaker.FormId == speakerFormId);
        RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_ChooseSpeaker");
    }

    /// <summary>Changes only facial preparation; selecting another actor does not restart the audio.</summary>
    private void Speaker_Changed(object sender, SelectionChangedEventArgs args)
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
        if (DialogueAudioPayload.IsFuz(candidate.Audio.Path))
        {
            if (_preparedEmbeddedLipGeneration == generation && _preparedEmbeddedLipError is { } error)
            {
                RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueLip_ReadFailed", error);
            }
            else
            {
                RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_SkyrimUnsupported");
            }
            return;
        }
        if (_speechSelection is not { } selection || _speechPrimaryPath is not { } primaryPath ||
            _speakers.SelectedItem is not DialogueSpeakerOption speaker) return;
        if (candidate.LipCompanions.Count != 1)
        {
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty,
                candidate.LipCompanions.Count == 0 ? "DialogueLip_Missing" : "DialogueLip_Ambiguous",
                candidate.LipCompanions.Count);
            return;
        }

        var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, snapshot.CancellationToken);
        _speechRequest = request;
        var epoch = _speechEpoch;
        RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_Preparing");
        _ = TrackSourceWorkAsync(() => PrepareSpeechAsync(snapshot, candidate, generation, epoch,
            selection, primaryPath, _speechDataDirectory, speaker.FormId, request));
    }

    /// <summary>Reads under a source lease and composes the selected actor through the ordinary NPC pipeline.</summary>
    private async Task PrepareSpeechAsync(BrowserSnapshot snapshot, DialogueAudioCandidate candidate,
        int generation, long epoch, LoadOrderSelectionView selection, string primaryPath,
        string? dataDirectory, uint speakerFormId, CancellationTokenSource request)
    {
        var token = request.Token;
        NpcBrowserService? service = null;
        try
        {
            _speechRetirements.Dispose();
            await using var lease = snapshot.AcquireLease();
            var source = (BethesdaBrowseSource)snapshot.Source;
            // This branch cannot admit live Skyrim yet. When its carrier gate is qualified, the only FUZ
            // timeline offered here is the one decoded alongside this generation's retained audio input.
            var timeline = DialogueAudioPayload.IsFuz(candidate.Audio.Path)
                ? _preparedEmbeddedLipGeneration == generation && _preparedEmbeddedLip is { } embedded
                    ? embedded
                    : throw new InvalidOperationException(Strings.Get("DialogueLip_Missing"))
                : await Task.Run(() => DialogueLipInspector.ReadTimeline(source,
                    candidate.LipCompanions[0], token), token);
            var assets = await Task.Run(() => AssetSourceDiscovery.Discover(
                dataDirectory is null ? primaryPath : Path.Combine(dataDirectory, Path.GetFileName(primaryPath)),
                selection.Order.Entries.Select(entry => entry.Path), includeLooseFiles: true,
                cancellationToken: token), token);
            service = await NpcBrowserWorkflowService.CreateFromSelectedViewAsync(
                selection, primaryPath, assets, cancellationToken: token)
                ?? throw new InvalidOperationException(Strings.Get("DialogueSpeech_NoActorSource"));
            var prepared = await Task.Run(() => service.BuildSpeechViewerScene(speakerFormId, epoch,
                FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, cancellationToken: token), token)
                ?? throw new InvalidOperationException(Strings.Get("DialogueSpeech_NoActorSource"));
            var playback = await Task.Run(() => ActorSpeechPlayback.Prepare(epoch, selection, timeline, prepared.Rig,
                SpeechPreviewUpdatesPerSecond, token), token);
            token.ThrowIfCancellationRequested();
            if (!IsSpeechCurrent(snapshot, generation, epoch)) return;

            if (_speechViewer is null)
            {
                _speechViewer = new BethesdaSceneViewerControl();
                _speechViewer.AttachRenderSession(new BethesdaViewerRenderSession12());
                _speechHost.Content = _speechViewer;
            }
            _speechHost.Visibility = Visibility.Visible;
            _speechViewer.SetScene(prepared.Scene);
            var lastAudioPosition = TimeSpan.Zero;
            _speechViewer.AttachSpeechPlayback(prepared.Scene, playback, prepared.Bindings,
                () =>
                {
                    if (!IsSpeechCurrent(snapshot, generation, epoch)) return null;
                    // Shared may replace its native player during same-source recovery. Hold the last observed
                    // audio position until the replacement exists; never extrapolate a second clock.
                    if (_nativeSession.Player is { } player) lastAudioPosition = player.PlaybackSession.Position;
                    return lastAudioPosition;
                });
            UpdateSpeechPresentation();
            RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_Ready",
                SpeechPreviewUpdatesPerSecond, playback.SpeechDelay.Value,
                string.Join(Environment.NewLine, prepared.Issues));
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

    /// <summary>Drops only decoded FUZ metadata when its audio candidate/source is retired, not when the actor changes.</summary>
    private void ClearEmbeddedSpeech()
    {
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
        _speechSelection = null;
        _speechPrimaryPath = null;
        _speechDataDirectory = null;
        _speakers.ItemsSource = null;
        _speakers.IsEnabled = false;
    }

    /// <summary>Only the visible Dialogue destination presents native frames.</summary>
    internal void SetPresentationActive(bool active)
    {
        _speechPresentationActive = active;
        UpdateSpeechPresentation();
    }

    /// <summary>A collapsed response or hidden destination must not keep rendering.</summary>
    private void UpdateSpeechPresentation() => _speechViewer?.SetPresentationActive(
        _speechPresentationActive && _expander.IsExpanded && _speechHost.Visibility == Visibility.Visible);

    /// <summary>Disposes the native surface after outstanding preparations have drained.</summary>
    private void DisposeSpeechControls()
    {
        _speakers.SelectionChanged -= Speaker_Changed;
        _expander.UnregisterPropertyChangedCallback(Expander.IsExpandedProperty, _speechExpansionCallback);
        _speechViewer?.Dispose();
        _speechViewer = null;
        _speechHost.Content = null;
        _speechRetirements.Dispose();
    }
}
