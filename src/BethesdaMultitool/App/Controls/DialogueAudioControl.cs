using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using BethesdaMultitool.Core.Diagnostics;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Playback;
using DialoguePluginIdentity = BethesdaMultitool.Core.Formats.Esm.Parsing.DialoguePluginIdentity;

namespace BethesdaMultitool;

/// <summary>Resolves and plays original Fallout voice responses from the current Explore snapshot.</summary>
public sealed partial class DialogueAudioControl : UserControl, IDisposable, IAsyncDisposable
{
    private readonly TextBlock _identityText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _plugin = new() { MinWidth = 0 };
    private readonly TextBox _voice = new() { MinWidth = 0 };
    private readonly ComboBox _matches = new() { MinWidth = 0, MaxWidth = 800, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _resolve = new();
    private readonly NativeMediaPreview _preview = new() { IsAudioOnly = true, ShowAudioWaveform = true, Volume = 0.8 };
    private readonly NativeMediaSession _nativeSession;
    private readonly DialogueSpeakerPicturePresenter _picturePresenter = new();
    private Action? _cancelPictureRequest;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly HashSet<Task> _sourceWork = [];
    private readonly Button _inspectLip = new() { IsEnabled = false };
    private BrowserSnapshot? _snapshot;
    private Task<DialogueAudioIndex>? _index;
    private DialogueAudioIdentity? _identity;
    private DialogueVoiceChoice? _historyVoice;
    private Action<DialogueVoiceChoice?, uint?>? _saveChoice;
    private Task? _disposeTask;
    private int _audioFailureGeneration = -1;
    private int _generation;
    private bool _disposed;

    /// <summary>Creates explicit identity, candidate selection, and playback transport controls.</summary>
    public DialogueAudioControl()
    {
        _nativeSession = new NativeMediaSession(_preview);
        _nativeSession.Failed += Player_Failed;
        _nativeSession.PlayerReplaced += SpeechPlayerReplaced;
        _preview.NativeStopRequested += SpeechStopped;
        _preview.NativeSeekRequested += SpeechSeeked;
        RuntimeLocalization.Set(_plugin, TextBox.HeaderProperty, "DialogueAudio_Plugin");
        RuntimeLocalization.Set(_voice, TextBox.HeaderProperty, "DialogueAudio_Voice");
        RuntimeLocalization.Set(_voice, TextBox.PlaceholderTextProperty, "DialogueAudio_AllVoices");
        RuntimeLocalization.Set(_resolve, ContentControl.ContentProperty, "DialogueAudio_Find");
        RuntimeLocalization.Set(_inspectLip, ContentControl.ContentProperty, "DialogueAudio_InspectLip");
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_ChooseResponse");
        AutomationProperties.SetAutomationId(_plugin, "DialogueAudio.Plugin");
        AutomationProperties.SetAutomationId(_voice, "DialogueAudio.Voice");
        AutomationProperties.SetAutomationId(_matches, "DialogueAudio.Matches");
        AutomationProperties.SetAutomationId(_preview, "DialogueAudio.Playback");
        AutomationProperties.SetAutomationId(_status, "DialogueAudio.Status");
        AutomationProperties.SetAutomationId(_identityText, "DialogueAudio.Identity");
        AutomationProperties.SetAutomationId(_resolve, "DialogueAudio.Find");
        AutomationProperties.SetAutomationId(_inspectLip, "DialogueAudio.InspectLip");
        RuntimeLocalization.Set(_matches, AutomationProperties.NameProperty, "DialogueAudio_Matches");
        _resolve.Click += Resolve_Click;
        _inspectLip.Click += InspectLip_Click;
        _matches.SelectionChanged += Match_Changed;
        HorizontalContentAlignment = HorizontalAlignment.Stretch;
        VerticalContentAlignment = VerticalAlignment.Stretch;
        Content = CreatePlaybackLayout();
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Publishes a source reference while active work retains its own explicit lease.</summary>
    internal void SetSource(BrowserSnapshot? snapshot)
    {
        if (_disposed) return;
        ResetResponse();
        if (ReferenceEquals(_snapshot, snapshot)) return;
        ClearSpeechHeadSettings();
        _snapshot = snapshot;
        _index = null;
    }

    /// <summary>Stops obsolete playback and requests while retaining a same-source metadata index.</summary>
    internal void ResetResponse()
    {
        _card = null;
        ResetMedia();
    }

    /// <summary>Retires the previous source and displays this row before any media request can publish.</summary>
    internal void ShowCard(Core.EsmView.Dialogue.DialogueSpeakerCard card, bool gameChoosesPortrait, bool talkAnimation)
    {
        if (_card?.Key != card.Key)
        {
            _card = card;
            ResetMedia();
            _emptyPortraitKey = gameChoosesPortrait ? "DialogueAudio_GamePortrait" : "DialogueAudio_NoPortrait";
            RuntimeLocalization.SetText(_portraitReason, _emptyPortraitKey);
            var kind = talkAnimation ? "DialogueAudio_TalkAnimationName" : "DialogueAudio_PortraitName";
            RuntimeLocalization.Bind(_picturePresenter.View, AutomationProperties.NameProperty,
                strings => strings.Format(kind, card.Title.Resolve(strings)));
            RuntimeLocalization.Bind(_speechHost, AutomationProperties.NameProperty,
                strings => strings.Format("DialogueAudio_ActorName", card.Title.Resolve(strings)));
        }
    }

    internal void ResetMedia()
    {
        if (_disposed) return;
        _saveChoice = null;
        _historyVoice = null;
        _generation++;
        _classicVoiceReason = null;
        RuntimeLocalization.SetText(_portraitReason, _emptyPortraitKey);
        _ = ClearAudioAsync();
        _identity = null;
        ClearSpeechContext();
        _matches.Items.Clear();
        _inspectLip.IsEnabled = false;
        _sourceDetails.IsExpanded = false;
        RuntimeLocalization.SetRaw(_speechStatus, TextBlock.TextProperty, string.Empty);
        SetClassicLineLayout(true);
        _sourceDetails.Visibility = Visibility.Collapsed;
        RuntimeLocalization.SetRaw(_identityText, TextBlock.TextProperty, string.Empty);
        RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, string.Empty);
        Visibility = _card is null ? Visibility.Collapsed : Visibility.Visible;
        UpdateMediaAvailability();
    }

    /// <summary>Prepare one classic line and its speaker. A newer selection retires this source and its audio together.</summary>
    internal async Task ShowPictureLineAsync(Func<CancellationToken, Task<Core.Actors.Dialogue.DialoguePictureLine>> load)
    {
        if (_disposed) return;
        ResetMedia();
        _sourceDetails.Visibility = Visibility.Visible;
        SetClassicLineLayout(true);
        var generation = _generation;
        Visibility = Visibility.Visible;
        _plugin.Text = _voice.Text = string.Empty;
        _resolve.IsEnabled = false;
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_Loading");
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        Action cancel = request.Cancel;
        _cancelPictureRequest = cancel;
        try
        {
            var line = await TrackMetadataAsync(() => load(request.Token));
            if (_disposed || generation != _generation || request.IsCancellationRequested) return;
            _classicVoiceReason = line.Recording.State.ReasonKey;
            RuntimeLocalization.SetText(_portraitReason, line.Visual.State.ReasonKey);
            SetChannelDetails(_status, line.Recording.State, "DialogueMedia_VoiceDetail");
            SetChannelDetails(_speechStatus, line.Visual.State, "DialogueMedia_PictureDetail");
            UpdateMediaAvailability();
            var transport = new Core.Actors.Dialogue.ActorSpeechTransportState();
            _speechTransport = transport;
            var lastPosition = TimeSpan.Zero;
            TimeSpan? ReadPicturePosition()
            {
                if (_disposed || _generation != generation || transport.IsRetired) return null;
                if (_nativeSession.Player is { } player)
                {
                    var state = player.PlaybackSession.PlaybackState;
                    transport.ObservePlayback(state == Windows.Media.Playback.MediaPlaybackState.Playing,
                        state == Windows.Media.Playback.MediaPlaybackState.Paused, transport.Revision);
                    if (transport.SamplesResponseIdle) lastPosition = player.PlaybackSession.Position;
                }
                return transport.SamplesResponseIdle ? lastPosition : null;
            }

            try
            {
                _picturePresenter.Set(line.Picture, ReadPicturePosition);
                UpdateSpeechPresentation();
            }
            catch (Exception pictureError) when (!_disposed && generation == _generation && !request.IsCancellationRequested)
            {
                // Set assigns the source before presenting its rest bitmap. Retire that partial picture.
                _picturePresenter.Set(null);
                RuntimeLocalization.SetText(_portraitReason, "DialogueMedia_Picture_Unreadable");
                RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueSpeech_Failed",
                    pictureError.Message);
                _speechStatus.Visibility = Visibility.Visible;
                ShowSourceDetails();
            }
            if (line.Voice.IsEmpty) return;
            await _nativeSession.ReplaceAsync(token => AudioPreviewInput.CreateAsync(line.Voice, line.VoiceName!,
                false, new Slfx77.Multitool.Core.Media.MediaInputOwner(), token), autoPlay: false,
                cancellationToken: request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!_disposed && generation == _generation)
            {
                _audioFailureGeneration = _generation;
                UpdateMediaAvailability();
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, error.Message);
                _status.Visibility = Visibility.Visible;
                ShowSourceDetails();
            }
        }
        finally
        {
            if (ReferenceEquals(_cancelPictureRequest, cancel)) _cancelPictureRequest = null;
        }
    }

    private static void SetChannelDetails(TextBlock text, DialogueMediaState state, string label)
    {
        if (state.File is null && state.Detail is null && state.DetailKey is null)
        {
            RuntimeLocalization.SetRaw(text, TextBlock.TextProperty, string.Empty);
            text.Visibility = Visibility.Collapsed;
            return;
        }
        RuntimeLocalization.Bind(text, TextBlock.TextProperty, strings => strings.Format(label, state.Describe(strings)));
        text.Visibility = Visibility.Visible;
    }

    /// <summary>Shows a selected original response and uses a complete plugin header to resolve its owner when possible.</summary>
    /// <param name="oblivionSpeech">Oblivion's speaker source (the opened plugin's records and actors); null otherwise.</param>
    /// <param name="mountedAnalysis">The mounted INFO owner’s parsed header, when the source is an installer.</param>
    /// <param name="chosenVoice">The recorded file, including the plugin and archive in which it was selected.</param>
    /// <param name="chosenSpeaker">A previously chosen actor to check against the available actors.</param>
    /// <param name="saveChoice">Updates the owning response and part while they are still current.</param>
    internal async Task ShowResponseAsync(uint originalInfo, byte response, string? recordPath,
        bool usePluginHeader, string? voiceType,
        Core.Semantic.LoadOrder.LoadOrderSelectionView? selectedSources = null,
        string? primaryPath = null, string? configuredDataDirectory = null, uint? speakerFormId = null,
        DialogueRecord? selectedInfo = null, DialogueOblivionSpeechSource? oblivionSpeech = null,
        uint? responseSpeakerIdle = null, Core.Analysis.AnalysisResult? mountedAnalysis = null,
        DialogueVoiceChoice? chosenVoice = null, uint? chosenSpeaker = null, Action<DialogueVoiceChoice?, uint?>? saveChoice = null)
    {
        if (_disposed) return;
        ResetMedia();
        _sourceDetails.Visibility = Visibility.Visible;
        SetClassicLineLayout(false);
        _responseSpeakerIdle = responseSpeakerIdle;
        _historyVoice = chosenVoice;
        _saveChoice = saveChoice;
        SetSpeechContext(selectedSources, primaryPath, configuredDataDirectory, speakerFormId, selectedInfo,
            oblivionSpeech, chosenSpeaker);
        var generation = _generation;
        Visibility = Visibility.Visible;
        _identity = new DialogueAudioIdentity(string.Empty, originalInfo, response, voiceType);
        RuntimeLocalization.Set(_identityText, TextBlock.TextProperty, "DialogueAudio_Identity", $"{originalInfo:X8}", response);
        _voice.Text = chosenVoice?.VoiceType ?? voiceType ?? string.Empty;
        _resolve.IsEnabled = true;
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_Loading");
        try
        {
            string? plugin = null;
            if (usePluginHeader && mountedAnalysis is not null)
            {
                plugin = mountedAnalysis.ResolveMountedPluginOwner(originalInfo);
            }
            else if (usePluginHeader && recordPath is not null)
            {
                plugin = await TrackMetadataAsync(() => Task.Run(() => DialoguePluginIdentity.ResolveOwner(recordPath, originalInfo),
                    _lifetime.Token));
            }
            if (generation != _generation || _disposed) return;
            plugin = chosenVoice?.Plugin ?? plugin;
            _plugin.Text = plugin ?? string.Empty;
            _speechInfoIdentity = string.IsNullOrEmpty(plugin) ? null
                : new DialogueAudioIdentity(plugin, originalInfo, response, voiceType);
            if (string.IsNullOrEmpty(plugin))
            {
                RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_PluginRequired");
                ShowSourceDetails();
                return;
            }
            await ResolveAsync(chosenVoice);
        }
        catch (OperationCanceledException)
        {
            // Closing the pane retires pending header work without publishing obsolete status.
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            if (generation == _generation && !_disposed)
            {
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, exception.Message);
                ShowSourceDetails();
            }
        }
    }

    /// <summary>
    ///     Plays a Morrowind INFO's voice line from its stored path (MW-XBOX-VOICE): Core's MorrowindVoiceLine finds
    ///     the file in the Explore source (Data Files\Sound on the PC, the folder above Data Files on the Xbox discs),
    ///     and an Xbox IMA ADPCM .wav is decoded by Shared. No plugin, voice type or speaker is resolved, and no actor
    ///     speaks the line: the speech preview stays the Fallout and Skyrim route's.
    /// </summary>
    internal async Task ShowVoiceLineAsync(string storedPath)
    {
        if (_disposed) return;
        ResetMedia();
        _sourceDetails.Visibility = Visibility.Visible;
        SetClassicLineLayout(true);
        var generation = _generation;
        Visibility = Visibility.Visible;
        _plugin.Text = string.Empty;
        _voice.Text = string.Empty;
        // Nothing to find by plugin or voice type: ShowResponseAsync enables Find again for the Fallout route.
        _resolve.IsEnabled = false;
        RuntimeLocalization.Set(_identityText, TextBlock.TextProperty, "DialogueAudio_VoiceLine", storedPath);
        RuntimeLocalization.Set(_speechStatus, TextBlock.TextProperty, "DialogueAudio_VoiceLineAudioOnly");
        if (_snapshot is not { } snapshot)
        {
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_SourceRequired");
            ShowSourceDetails();
            return;
        }

        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_Loading");
        try
        {
            // Found and decoded first by a tracked worker holding its own lease, as the index and LIP work are, so
            // disposal drains it; the player's input then takes a lease of its own, as the Fallout route's does.
            MorrowindVoiceAudio voice;
            using (var cancellation =
                   CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token, snapshot.CancellationToken))
            {
                var token = cancellation.Token;
                voice = await TrackMetadataAsync(async () =>
                {
                    await using var lease = snapshot.AcquireLease();
                    var session = ((BethesdaBrowseSource)snapshot.Source).Session;
                    return await Task.Run(() => PrepareVoiceLine(session, storedPath, token), token);
                });
            }

            if (generation != _generation || _disposed) return;
            await _nativeSession.ReplaceAsync(async cancellationToken =>
            {
                BrowserLease? lease = snapshot.AcquireLease();
                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var retained = lease;
                    lease = null;
                    return await AudioPreviewInput.CreateAsync(voice.Audio, Path.GetFileName(voice.Location.Path),
                        voice.ConvertedPcm, retained, cancellationToken);
                }
                finally
                {
                    if (lease is not null)
                    {
                        await lease.DisposeAsync();
                    }
                }
            }, autoPlay: false, cancellationToken: snapshot.CancellationToken);
            if (generation == _generation && !_disposed && ReferenceEquals(snapshot, _snapshot) &&
                !snapshot.CancellationToken.IsCancellationRequested && _nativeSession.Player is not null &&
                _audioFailureGeneration != generation)
            {
                if (voice.ConvertedPcm)
                {
                    RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_VoiceLineDecoded",
                        voice.Location.Path, voice.SampleRate, voice.DurationSeconds);
                }
                else
                {
                    RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, voice.Location.Path);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // A replaced line or source owns no playable result or status publication.
        }
        catch (Exception exception)
        {
            if (generation == _generation && !_disposed)
            {
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, exception.Message);
                ShowSourceDetails();
            }
        }
    }

    /// <summary>
    ///     Finds and prepares a Morrowind voice line on a worker (MorrowindVoiceLine.Locate, then Read); a file that
    ///     neither layout holds, or that cannot be read, is refused with what was looked for.
    /// </summary>
    private static MorrowindVoiceAudio PrepareVoiceLine(AssetBrowseSession session, string storedPath,
        CancellationToken cancellationToken)
    {
        var dataFiles = session.FileSystem;
        if (MorrowindVoiceLine.Locate(dataFiles, session.SourcePath, storedPath) is not { } location)
        {
            var pc = MorrowindVoiceLine.DataFilesPath(storedPath);
            throw new FileNotFoundException(MorrowindVoiceLine.XboxDiscPath(storedPath) is { } disc
                ? Strings.GetFormat("DialogueAudio_VoiceLineMissing", pc, disc)
                : Strings.GetFormat("DialogueAudio_VoiceLineMissingPc", pc));
        }

        cancellationToken.ThrowIfCancellationRequested();
        return MorrowindVoiceLine.Read(dataFiles, session.SourcePath, location, cancellationToken)
            ?? throw new InvalidDataException(Strings.Get("DialogueAudio_ReadFailed"));
    }

    /// <summary>Resolves the explicitly entered plugin and optional voice type for the selected response.</summary>
    private async void Resolve_Click(object sender, RoutedEventArgs args) => await ResolveAsync(editedLookup: true);

    /// <summary>Reuses one metadata index for a source and reports every remaining candidate.</summary>
    private async Task ResolveAsync(DialogueVoiceChoice? restore = null, bool editedLookup = false)
    {
        if (_identity is null || _disposed) return;
        _ = ClearAudioAsync();
        _matches.Items.Clear();
        if (editedLookup)
        {
            _historyVoice = null;
            _saveChoice?.Invoke(null, null);
        }
        // Every explicit lookup retires the prior candidate, including invalid input.
        var generation = ++_generation;
        RetireSpeech();
        if (_snapshot is null)
        {
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_SourceRequired");
            ShowSourceDetails();
            return;
        }
        if (string.IsNullOrWhiteSpace(_plugin.Text))
        {
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_PluginRequired");
            ShowSourceDetails();
            return;
        }
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_Loading");
        var identity = _identity with { Plugin = _plugin.Text.Trim(), VoiceType = _voice.Text.Trim() };
        try
        {
            var snapshot = _snapshot;
            _index ??= TrackMetadataAsync(() => BuildIndexAsync(snapshot, _lifetime.Token));
            var index = await _index;
            if (generation != _generation || _disposed) return;
            var result = index.Resolve(identity);
            foreach (var candidate in result.Candidates)
            {
                _matches.Items.Add(new ComboBoxItem
                {
                    Content = $"{candidate.VoiceType}: {candidate.Audio.Path} [{candidate.Audio.Source}]",
                    Tag = candidate
                });
            }
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_" + result.State, result.Candidates.Count);
            var match = restore?.Find(result.Candidates);
            if (match.HasValue) _matches.SelectedIndex = match.Value;
            else if (restore is null && result.State == DialogueAudioMatchState.Resolved) _matches.SelectedIndex = 0;
            else if (restore is not null)
            {
                _historyVoice = null;
                _speechChosenSpeaker = null;
                _speakers.SelectedItem = null;
                _saveChoice?.Invoke(null, null);
                ShowSourceDetails();
            }
            else ShowSourceDetails();
        }
        catch (OperationCanceledException)
        {
            // The retired source or pane owns no current metadata result.
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (generation == _generation && !_disposed)
            {
                _index = null;
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, exception.Message);
                ShowSourceDetails();
            }
        }
    }

    /// <summary>Retains the archive until metadata indexing finishes, including after source replacement.</summary>
    private static async Task<DialogueAudioIndex> BuildIndexAsync(BrowserSnapshot snapshot, CancellationToken cancellationToken)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(snapshot.CancellationToken, cancellationToken);
        await using var lease = snapshot.AcquireLease();
        if (snapshot.Source is not BethesdaBrowseSource source)
            throw new InvalidOperationException("The selected source does not provide Bethesda voice metadata.");
        return await Task.Run(() => DialogueAudioIndex.Create(source.Session.FileSystem.EnumerateFiles("sound/voice/"),
            cancellation.Token), cancellation.Token);
    }

    /// <summary>Tracks every active metadata owner, including indexes superseded by source replacement.</summary>
    /// <typeparam name="T">The resolved header or metadata index.</typeparam>
    /// <param name="start">Starts metadata work only after its lifetime has been registered.</param>
    /// <returns>The original result or failure after removing the completed operation from the active set.</returns>
    private async Task<T> TrackMetadataAsync<T>(Func<Task<T>> start)
    {
        Task<T>? work = null;
        await TrackSourceWorkAsync(() => work = start());
        return await work!;
    }

    /// <summary>Retains active header, index and LIP inspection operations until their owners have retired.</summary>
    /// <param name="start">Starts an operation after its lifetime is visible to any reentrant shutdown.</param>
    /// <returns>Completion or failure after removing the operation from the active set.</returns>
    private async Task TrackSourceWorkAsync(Func<Task> start)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _sourceWork.Add(completion.Task);
        try { await start(); }
        finally
        {
            _sourceWork.Remove(completion.Task);
            // The awaited caller observes errors; this marker only records completed resource retirement.
            completion.SetResult();
        }
    }

    /// <summary>Prepares only the explicitly selected supported candidate without starting native playback.</summary>
    private void Match_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (_disposed) return;
        var generation = ++_generation;
        RetireSpeech();
        InvalidateFalloutSpeakers();
        ClearEmbeddedSpeech();
        _inspectLip.IsEnabled = _matches.SelectedItem is ComboBoxItem { Tag: DialogueAudioCandidate };
        if (_snapshot is not { } snapshot ||
            _matches.SelectedItem is not ComboBoxItem { Tag: DialogueAudioCandidate candidate })
        {
            _ = ClearAudioAsync();
            return;
        }
        var voice = DialogueVoiceChoice.From(candidate);
        var keepSpeaker = voice == _historyVoice || _speechSelection?.Records.Game == Core.Games.BethesdaGame.Skyrim;
        _historyVoice = voice;
        _saveChoice?.Invoke(voice, keepSpeaker ? _speechChosenSpeaker : null);
        if (Path.GetExtension(candidate.Audio.Path).Equals(".xma", StringComparison.OrdinalIgnoreCase))
        {
            _ = ClearAudioAsync();
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_UnsupportedContainer");
            ShowSourceDetails();
            return;
        }
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_Loading");
        _speechTransport = new Core.Actors.Dialogue.ActorSpeechTransportState();
        _ = PrepareAudioAsync(snapshot, candidate, generation);
        UpdateMediaAvailability();
    }

    /// <summary>Inspects a selected voice candidate's LIP companions with explicit source ownership.</summary>
    private async void InspectLip_Click(object sender, RoutedEventArgs args)
    {
        if (_disposed || _snapshot is not { } snapshot ||
            _matches.SelectedItem is not ComboBoxItem { Tag: DialogueAudioCandidate candidate }) return;
        var generation = _generation;
        _inspectLip.IsEnabled = false;
        try { await TrackSourceWorkAsync(() => DialogueLipInspector.ShowAsync(XamlRoot, snapshot, candidate, _lifetime.Token)); }
        catch (OperationCanceledException)
        {
            // Source retirement closes the independent inspection dialog.
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
        {
            if (!_disposed && generation == _generation)
            {
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, exception.Message);
                ShowSourceDetails();
            }
        }
        finally { if (!_disposed && generation == _generation) _inspectLip.IsEnabled = true; }
    }

    /// <summary>Retains the exact source through bounded reading and transfers ownership with a unique native input.</summary>
    /// <param name="snapshot">The selected Explore opening, retained until native input disposal.</param>
    /// <param name="candidate">The original plugin/INFO/response/voice match and exact source provenance.</param>
    /// <param name="generation">The candidate generation allowed to publish status.</param>
    private async Task PrepareAudioAsync(BrowserSnapshot snapshot, DialogueAudioCandidate candidate, int generation)
    {
        (LipTimeline? Timeline, string? Error) embeddedLip = default;
        try
        {
            await _nativeSession.ReplaceAsync(async cancellationToken =>
            {
                BrowserLease? lease = snapshot.AcquireLease();
                try
                {
                    var source = (BethesdaBrowseSource)snapshot.Source;
                    var prepared = await Task.Run(() =>
                    {
                        var read = source.Session.FileSystem.TryReadAllBytesBounded(candidate.Audio.Path,
                            DialogueAudioPayload.ReadLimit(candidate.Audio.Path))
                            ?? throw new InvalidDataException(Strings.Get(DialogueAudioPayload.IsFuz(candidate.Audio.Path)
                                ? "DialogueAudio_FuzReadFailed" : "DialogueAudio_ReadFailed"));
                        cancellationToken.ThrowIfCancellationRequested();
                        if (!DialogueAudioPayload.MatchesSource(candidate.Audio, read))
                        {
                            throw new InvalidDataException(Strings.Get("DialogueAudio_ProvenanceChanged"));
                        }
                        // Decode only this same validated FUZ's embedded grid. An unsupported grid must not
                        // turn otherwise valid audio into a playback failure or select an external companion.
                        var payload = DialogueAudioPayload.Create(candidate.Audio, read, cancellationToken);
                        return (Payload: payload, Lip: payload.ReadEmbeddedLip(cancellationToken));
                    }, cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    embeddedLip = prepared.Lip;
                    // Entry.Size can be the stored compressed BSA size, not the expanded payload length.
                    var retained = lease;
                    lease = null;
                    return await AudioPreviewInput.CreateAsync(prepared.Payload.Audio, Path.GetFileName(candidate.Audio.Path),
                        convertedPcm: false, retained, cancellationToken);
                }
                finally
                {
                    if (lease is not null)
                    {
                        await lease.DisposeAsync();
                    }
                }
            }, autoPlay: false, cancellationToken: snapshot.CancellationToken);
            if (generation == _generation && !_disposed && ReferenceEquals(snapshot, _snapshot) &&
                !snapshot.CancellationToken.IsCancellationRequested &&
                _nativeSession.Player is not null && _audioFailureGeneration != generation)
            {
                _preparedEmbeddedLip = embeddedLip.Timeline;
                _preparedEmbeddedLipError = embeddedLip.Error;
                _preparedEmbeddedLipGeneration = generation;
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, candidate.Audio.Source);
                await TrackSourceWorkAsync(() => PrepareFalloutSpeakersAsync(snapshot, candidate, generation));
                await TrackSourceWorkAsync(() => PrepareOblivionSpeakersAsync(snapshot, candidate, generation));
                if (_disposed || generation != _generation || _audioFailureGeneration == generation ||
                    snapshot.CancellationToken.IsCancellationRequested || !ReferenceEquals(snapshot, _snapshot) ||
                    _nativeSession.Player is null) { return; }
                StartSpeechPreparation(snapshot, candidate, generation);
            }
        }
        catch (OperationCanceledException)
        {
            // A replaced candidate/source owns no playable result or status publication.
        }
        catch (Exception exception)
        {
            if (generation == _generation && !_disposed)
            {
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, exception.Message);
                ShowSourceDetails();
            }
        }
    }

    /// <summary>Detaches obsolete playback immediately and observes asynchronous input cleanup.</summary>
    private async Task ClearAudioAsync()
    {
        ClearEmbeddedSpeech();
        RetireSpeech();
        try
        {
            var retired = _nativeSession.ClearAsync();
            UpdateMediaAvailability();
            await retired;
        }
        catch (Exception exception) { Logger.Instance.Warn("[DialogueAudio] Cleanup failed: {0}", exception); }
    }

    /// <summary>Clears response/source identity and releases current native input before source replacement.</summary>
    /// <returns>Completion after current native media and its source lease have retired.</returns>
    internal async ValueTask ClearAsync()
    {
        ResetResponse();
        _snapshot = null;
        _index = null;
        await _nativeSession.ClearAsync();
    }

    /// <summary>Reports an actual failure only from the shared session's current native player.</summary>
    private void Player_Failed(object? sender, string message)
    {
        if (_disposed) return;
        _audioFailureGeneration = _generation;
        UpdateMediaAvailability();
        RetireSpeech();
        RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, message);
        _status.Visibility = Visibility.Visible;
        ShowSourceDetails();
    }

    /// <summary>Begins observed cleanup for legacy synchronous owners.</summary>
    public void Dispose() => _ = DisposeAndReportAsync();

    /// <summary>Drains native input and preparation ownership before the window retires its source.</summary>
    /// <returns>The same cleanup operation for all callers.</returns>
    public ValueTask DisposeAsync()
    {
        if (_disposeTask is null)
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _disposeTask = completion.Task;
            _ = CompleteDisposalAsync(completion);
        }
        return new ValueTask(_disposeTask);
    }

    /// <summary>Publishes one cleanup result after the retained task is visible to reentrant disposal callers.</summary>
    /// <param name="completion">The already-published completion marker shared by every disposal caller.</param>
    private async Task CompleteDisposalAsync(TaskCompletionSource completion)
    {
        try
        {
            await DisposeCoreAsync();
            completion.SetResult();
        }
        catch (Exception exception)
        {
            completion.SetException(exception);
        }
    }

    /// <summary>Logs cleanup failures when invoked through the legacy synchronous interface.</summary>
    private async Task DisposeAndReportAsync()
    {
        try { await DisposeAsync(); }
        catch (Exception exception) { Logger.Instance.Warn("[DialogueAudio] Teardown failed: {0}", exception); }
    }

    /// <summary>Retires callbacks and prepared owners before disposing the borrowed native presentation.</summary>
    private async Task DisposeCoreAsync()
    {
        _disposed = true;
        _generation++;
        ClearEmbeddedSpeech();
        ClearSpeechHeadSettings();
        ClearSpeechContext();
        _matches.SelectionChanged -= Match_Changed;
        _nativeSession.Failed -= Player_Failed;
        _nativeSession.PlayerReplaced -= SpeechPlayerReplaced;
        _preview.NativeStopRequested -= SpeechStopped;
        _preview.NativeSeekRequested -= SpeechSeeked;
        _snapshot = null;
        _index = null;
        List<Exception>? failures = null;
        try { await _lifetime.CancelAsync(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { await _nativeSession.DisposeAsync(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { await Task.WhenAll(_sourceWork.ToArray()); }
        catch (OperationCanceledException)
        {
            // Canceled metadata tasks are expected; WhenAll has still drained every retained owner.
        }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { _preview.Dispose(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { DisposeSpeechControls(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        _lifetime.Dispose();
        if (failures is { Count: > 0 })
        {
            throw new AggregateException("Dialogue owner cleanup failed.", failures);
        }
    }
}
