using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using BethesdaMultitool.Core.Diagnostics;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Media.Playback;
using Slfx77.Multitool.WinUI.Playback;
using DialoguePluginIdentity = BethesdaMultitool.Core.Formats.Esm.Parsing.DialoguePluginIdentity;

namespace BethesdaMultitool;

/// <summary>Resolves and plays original Fallout voice responses from the current Explore snapshot.</summary>
public sealed partial class DialogueAudioControl : UserControl, IDisposable, IAsyncDisposable
{
    private readonly TextBlock _identityText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _selectionStatus = new() { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
    private readonly InfoBar _missingRecording = new() { Severity = InfoBarSeverity.Warning, IsClosable = false };
    private readonly DialogueAudioPluginList _plugins = new();
    private readonly ComboBox _matches = new() { MinWidth = 0, MaxWidth = 800, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _resolve = new();
    private readonly NativeMediaPreview _preview = new() { IsAudioOnly = true, ShowAudioWaveform = true, Volume = 0.8 };
    private readonly NativeMediaSession _nativeSession;
    private readonly DialogueSpeakerPicturePresenter _picturePresenter = new();
    private Action? _cancelPictureRequest;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly HashSet<Task> _sourceWork = [];
    private readonly Expander _expander;
    private BrowserSnapshot? _snapshot;
    private Task<DialogueAudioIndex>? _index;
    private DialogueAudioIdentity? _identity;
    // The response's owner plugin and the voice types its speaker establishes (DialogueVoiceTypes; empty for any).
    private string? _owner;
    private IReadOnlyList<string> _voiceTypes = [];
    // The source's voice folders, once its index is built: the Plugins list when the load order names no plugin.
    private IReadOnlyList<string> _indexPlugins = [];
    private Task? _disposeTask;
    private int _audioFailureGeneration = -1;
    private int _generation;
    private bool _disposed;
    private bool _applyingSearchSelection;
    private DialogueAudioCandidate? _userChoice;
    private DialogueAudioSearchResult? _searchResult;

    /// <summary>Creates explicit identity, candidate selection, and playback transport controls.</summary>
    public DialogueAudioControl()
    {
        _nativeSession = new NativeMediaSession(_preview);
        _nativeSession.Failed += Player_Failed;
        _nativeSession.PlayerReplaced += SpeechPlayerReplaced;
        _preview.NativeStopRequested += SpeechStopped;
        _preview.NativeSeekRequested += SpeechSeeked;
        RuntimeLocalization.Set(_resolve, ContentControl.ContentProperty, "DialogueAudio_Find");
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_ChooseResponse");
        AutomationProperties.SetAutomationId(_matches, "DialogueAudio.Matches");
        AutomationProperties.SetAutomationId(_preview, "DialogueAudio.Playback");
        AutomationProperties.SetAutomationId(_status, "DialogueAudio.Status");
        AutomationProperties.SetAutomationId(_identityText, "DialogueAudio.Identity");
        AutomationProperties.SetAutomationId(_resolve, "DialogueAudio.Find");
        RuntimeLocalization.Set(_matches, AutomationProperties.NameProperty, "DialogueAudio_Matches");
        AutomationProperties.SetAutomationId(_selectionStatus, "DialogueAudio.SelectionStatus");
        AutomationProperties.SetAutomationId(_missingRecording, "DialogueAudio.MissingRecording");
        _resolve.Click += Resolve_Click;
        _plugins.ChecksChanged += Plugins_Changed;
        _matches.SelectionChanged += Match_Changed;
        _expander = new Expander
        {
            Content = CreatePlaybackLayout(),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            // The stock Expander style leaves its content at Control's Center, so a box that fills its pane showed the
            // speaker, waveform and transport mid-box (look of 2026-12-09, maximized: 235 px empty above and below).
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        _speechExpansionCallback = _expander.RegisterPropertyChangedCallback(Expander.IsExpandedProperty,
            (_, _) => UpdateSpeechPresentation());
        RuntimeLocalization.Set(_expander, Expander.HeaderProperty, "DialogueAudio_Title");
        Content = _expander;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Publishes a source reference while active work retains its own explicit lease.</summary>
    internal void SetSource(BrowserSnapshot? snapshot)
    {
        if (_disposed) return;
        ResetResponse();
        if (ReferenceEquals(_snapshot, snapshot)) return;
        // A new source offers its plugins all checked again, and builds its own speaker actor source.
        _plugins.Set([]);
        _indexPlugins = [];
        _actorSource.Retire(TrackSourceWorkAsync);
        _snapshot = snapshot;
        _index = null;
    }

    /// <summary>Stops obsolete playback and requests while retaining a same-source metadata index.</summary>
    internal void ResetResponse()
    {
        if (_disposed) return;
        _generation++;
        _ = ClearAudioAsync();
        _identity = null;
        _owner = null;
        _voiceTypes = [];
        _userChoice = null;
        _searchResult = null;
        _selectionStatus.Visibility = Visibility.Collapsed;
        _missingRecording.IsOpen = false;
        RuntimeLocalization.Set(_matches, ComboBox.PlaceholderTextProperty, "DialogueAudio_ChooseRecording", 0);
        ClearSpeechContext();
        _matches.Items.Clear();
        _sourceDetails.IsExpanded = false;
        RuntimeLocalization.SetRaw(_speechStatus, TextBlock.TextProperty, string.Empty);
        SetLineLayout(Core.Ui.DialogueVoiceSource.PluginVoiceFile);
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Prepare one classic line and its speaker. A newer selection retires this source and its audio together.</summary>
    internal async Task ShowPictureLineAsync(Func<CancellationToken, Task<DialoguePictureLine>> load)
    {
        if (_disposed) return;
        ResetResponse();
        SetLineLayout(Core.Ui.DialogueVoiceSource.ClassicLine);
        var generation = _generation;
        Visibility = Visibility.Visible;
        _expander.IsExpanded = true;
        _resolve.IsEnabled = false;
        SetClassicMediaStatus(_classicVoiceStatus, "DialogueAudio_Loading");
        _status.Visibility = Visibility.Collapsed;
        using var request = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        Action cancel = request.Cancel;
        _cancelPictureRequest = cancel;
        DialoguePictureLine? line = null;
        try
        {
            line = await TrackMetadataAsync(() => load(request.Token));
            if (_disposed || generation != _generation || request.IsCancellationRequested) return;
            SetClassicMediaStatus(_classicVoiceStatus, UnavailableReason(line.Recording.State));
            SetClassicMediaStatus(_classicPictureStatus, UnavailableReason(line.Visual.State));
            SetClassicMediaDetails(_status, line.Recording.State, "DialogueMedia_VoiceDetail");
            SetClassicMediaDetails(_speechStatus, line.Visual.State, "DialogueMedia_PictureDetail");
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
                var pictureFailure = line.Visual.State with { Availability = DialogueMediaAvailability.Unreadable, Detail = pictureError.Message };
                SetClassicMediaStatus(_classicPictureStatus, pictureFailure.ReasonKey);
                SetClassicMediaDetails(_speechStatus, pictureFailure, "DialogueMedia_PictureDetail");
                ShowSourceDetails();
            }
            if (line.Voice.IsEmpty || line.VoiceName is not { } voiceName) return;
            var voice = line.Voice;
            await _nativeSession.ReplaceAsync(token => AudioPreviewInput.CreateAsync(voice, voiceName,
                false, new Slfx77.Multitool.Core.Media.MediaInputOwner(), token), autoPlay: false,
                cancellationToken: request.Token);
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception error)
        {
            if (!_disposed && generation == _generation)
            {
                _audioFailureGeneration = generation;
                SetClassicMediaStatus(_classicVoiceStatus, "DialogueMedia_Voice_Unreadable");
                if (line is null)
                {
                    SetClassicMediaStatus(_classicPictureStatus, "DialogueMedia_Picture_Unreadable");
                }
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

    private static string? UnavailableReason(DialogueMediaState state) =>
        state.Availability == DialogueMediaAvailability.Available ? null : state.ReasonKey;

    private static void SetClassicMediaStatus(TextBlock text, string? key)
    {
        if (key is not null) RuntimeLocalization.SetText(text, key);
        text.Visibility = ShownWhen(key is not null);
    }

    private static void SetClassicMediaDetails(TextBlock text, DialogueMediaState state, string label)
    {
        var shown = state.File is not null || state.Detail is not null || state.DetailKey is not null;
        if (shown)
        {
            RuntimeLocalization.Bind(text, TextBlock.TextProperty, strings => strings.Format(label, state.Describe(strings)));
        }
        text.Visibility = ShownWhen(shown);
    }

    /// <summary>
    ///     Shows a selected original response, uses a complete plugin header to resolve its owner when possible, reads
    ///     the voice types its speaker establishes (<see cref="DialogueVoiceTypes" />) and finds its voice files in the
    ///     checked plugins' folders. Nothing is typed: the voice types come from the speaker, and the plugins are the
    ///     load order's, in the Plugins list (owner, 2026-12-08).
    /// </summary>
    /// <param name="loadOrderPlugins">The load order's plugin file names, the Plugins list's choices.</param>
    /// <param name="speakerRecords">The records the INFO and its speakers come from; null when none are loaded.</param>
    /// <param name="oblivionSpeech">Oblivion's speaker source (the opened plugin's records and actors); null otherwise.</param>
    /// <param name="mountedAnalysis">The mounted INFO owner’s parsed header, when the source is an installer.</param>
    internal async Task ShowResponseAsync(uint originalInfo, byte response, string? recordPath,
        bool usePluginHeader, IReadOnlyList<string> loadOrderPlugins,
        Core.Formats.Esm.Models.RecordCollection? speakerRecords,
        Core.Semantic.LoadOrder.LoadOrderSelectionView? selectedSources = null,
        string? primaryPath = null, string? configuredDataDirectory = null, uint? speakerFormId = null,
        DialogueRecord? selectedInfo = null, DialogueOblivionSpeechSource? oblivionSpeech = null,
        uint? responseSpeakerIdle = null, Core.Analysis.AnalysisResult? mountedAnalysis = null)
    {
        if (_disposed) return;
        ResetResponse();
        _responseSpeakerIdle = responseSpeakerIdle;
        SetSpeechContext(selectedSources, primaryPath, configuredDataDirectory, speakerFormId, selectedInfo,
            oblivionSpeech);
        var generation = _generation;
        Visibility = Visibility.Visible;
        _expander.IsExpanded = true;
        _identity = new DialogueAudioIdentity(string.Empty, originalInfo, response);
        RuntimeLocalization.Set(_identityText, TextBlock.TextProperty, "DialogueAudio_Identity", $"{originalInfo:X8}", response);
        // Automatic and explicit searches wait until the response owner and voice types are known.
        _resolve.IsEnabled = false;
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
            IReadOnlyList<string> voiceTypes = speakerRecords is null || selectedInfo is null ? []
                : await TrackMetadataAsync(() => ReadVoiceTypesAsync(speakerRecords, selectedInfo));
            if (generation != _generation || _disposed) return;
            _owner = string.IsNullOrEmpty(plugin) ? null : plugin;
            _voiceTypes = voiceTypes;
            // The same list keeps the user's checks from one response to the next.
            var choices = DialogueAudioSearch.PluginChoices(loadOrderPlugins, _owner);
            _plugins.Set(choices.Count > 0 ? choices : _indexPlugins);
            _speechInfoIdentity = _owner is null ? null : new DialogueAudioIdentity(_owner, originalInfo, response);
            _resolve.IsEnabled = true;
            await ResolveAsync();
        }
        catch (OperationCanceledException)
        {
            // Closing the pane retires pending header work without publishing obsolete status.
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
        {
            if (generation == _generation && !_disposed)
            {
                // Without the owner, Find audio still searches the load order's folders for any voice. Nothing searches
                // until it is clicked, so no speaker picture follows yet.
                var choices = DialogueAudioSearch.PluginChoices(loadOrderPlugins, null);
                _plugins.Set(choices.Count > 0 ? choices : _indexPlugins);
                _resolve.IsEnabled = true;
                ReleaseSpeechPicture();
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, exception.Message);
                ShowSourceDetails();
            }
        }
    }

    /// <summary>
    ///     The voice types the response's speaker establishes, read on a worker. Any failure but cancellation is logged
    ///     and establishes none, so Find audio searches every voice instead of staying disabled on "Loading".
    /// </summary>
    private async Task<IReadOnlyList<string>> ReadVoiceTypesAsync(Core.Formats.Esm.Models.RecordCollection records,
        DialogueRecord info)
    {
        try
        {
            return await Task.Run(() => DialogueVoiceTypes.Resolve(records, info, _lifetime.Token), _lifetime.Token);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            Logger.Instance.Warn("[DialogueAudio] Voice types could not be read: {0}", exception);
            return [];
        }
    }

    /// <summary>
    ///     Plays a Morrowind INFO's voice line from its stored path (MW-XBOX-VOICE): Core's MorrowindVoiceLine finds
    ///     the file in the Explore source (Data Files\Sound on the PC, the folder above Data Files on the Xbox discs),
    ///     and an Xbox IMA ADPCM .wav is decoded by Shared. No plugin, voice type or speaker is resolved, and no actor
    ///     speaks the line: the speech preview stays the Fallout and Skyrim route's. Source details holds one line,
    ///     the path of the file found (owner, 2026-12-07: no second path line and no sentence about what is missing).
    /// </summary>
    internal async Task ShowVoiceLineAsync(string storedPath)
    {
        if (_disposed) return;
        ResetResponse();
        SetLineLayout(Core.Ui.DialogueVoiceSource.StoredPath);
        var generation = _generation;
        Visibility = Visibility.Visible;
        _expander.IsExpanded = true;
        // Nothing to find by plugin or voice type: ShowResponseAsync enables Find again for the Fallout route.
        _resolve.IsEnabled = false;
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

    /// <summary>Searches the checked plugins' voice folders for the selected response's voice types.</summary>
    private async void Resolve_Click(object sender, RoutedEventArgs args) => await ResolveAsync();

    private async void Plugins_Changed()
    {
        if (_resolve.IsEnabled) await ResolveAsync();
    }

    /// <summary>
    ///     Reuses one metadata index for a source and lists the response's voice files in the checked plugins'
    ///     folders (DialogueAudioSearch.Find): the owner's folder's files in the voice types its speaker establishes
    ///     (any when none is established), every voice when those hold none, and other plugins' files with the same
    ///     local id only when the owner's folder holds none. Only the line's single file is chosen; otherwise one has
    ///     to be picked from the list.
    /// </summary>
    private async Task ResolveAsync()
    {
        if (_identity is null || _disposed) return;
        _ = ClearAudioAsync();
        _matches.Items.Clear();
        _searchResult = null;
        _selectionStatus.Visibility = Visibility.Collapsed;
        _missingRecording.IsOpen = false;
        RuntimeLocalization.Set(_matches, ComboBox.PlaceholderTextProperty, "DialogueAudio_ChooseRecording", 0);
        // Every lookup retires the prior playback, including an excluded or invalid selection.
        var generation = ++_generation;
        RetireSpeech();
        if (_snapshot is null)
        {
            ReleaseSpeechPicture();
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_SourceRequired");
            ShowSourceDetails();
            return;
        }
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_Loading");
        var identity = _identity;
        var owner = _owner;
        var voiceTypes = _voiceTypes;
        try
        {
            var snapshot = _snapshot;
            _index ??= TrackMetadataAsync(() => BuildIndexAsync(snapshot, _lifetime.Token));
            var index = await _index;
            if (generation != _generation || _disposed) return;
            // Without a load order or an owner (a capture), the plugins are the source's own voice folders.
            _indexPlugins = index.Plugins;
            if (_plugins.Count == 0) _plugins.Set(index.Plugins);
            var plugins = _plugins.Checked;
            if (plugins.Count == 0)
            {
                ReleaseSpeechPicture();
                RuntimeLocalization.Set(_status, TextBlock.TextProperty,
                    _plugins.Count == 0 ? "DialogueAudio_Missing" : "DialogueAudio_NoPluginChecked");
                ShowSourceDetails();
                return;
            }
            var result = DialogueAudioSearch.Find(index, identity.OriginalInfoFormId, identity.ResponseNumber,
                plugins, voiceTypes, owner);
            _searchResult = result;
            RuntimeLocalization.Set(_matches, ComboBox.PlaceholderTextProperty,
                "DialogueAudio_ChooseRecording", result.Candidates.Count);
            foreach (var candidate in result.Candidates)
            {
                _matches.Items.Add(new ComboBoxItem
                {
                    Content = $"{candidate.VoiceType}: {candidate.Audio.Path} [{candidate.Audio.Source}]",
                    Tag = candidate
                });
            }
            RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, string.Empty);
            var selected = result.SelectionFor(_userChoice);
            if (selected >= 0)
            {
                _applyingSearchSelection = true;
                try { _matches.SelectedIndex = selected; }
                finally { _applyingSearchSelection = false; }
            }
            else
            {
                ReleaseSpeechPicture();
                ShowSourceDetails();
                if (result.Candidates.Count == 0)
                {
                    RuntimeLocalization.Set(_missingRecording, InfoBar.TitleProperty, "DialogueAudio_NoRecording");
                    var sources = index.SourcesForPlugins(plugins);
                    RuntimeLocalization.Set(_missingRecording, InfoBar.MessageProperty,
                        sources.Count > 0 ? "DialogueAudio_CheckedVoiceSources" : "DialogueAudio_CheckedPluginsOnly",
                        string.Join(", ", plugins), string.Join(Environment.NewLine, sources));
                    _missingRecording.IsOpen = true;
                }
                else
                {
                    var voiceCount = result.Candidates.Select(candidate => candidate.VoiceType)
                        .Distinct(StringComparer.OrdinalIgnoreCase).Count();
                    var statusKey = _userChoice is not null ? "DialogueAudio_PreviousChoiceExcluded"
                        : !result.OtherPluginsOnly && !result.VoiceFallback && voiceCount > 1
                            ? "DialogueAudio_MultipleVoiceTypes" : result.StatusKey;
                    RuntimeLocalization.Set(_selectionStatus, TextBlock.TextProperty, statusKey,
                        result.Candidates.Count, owner ?? string.Empty, string.Join(", ", voiceTypes), voiceCount);
                    _selectionStatus.Visibility = Visibility.Visible;
                }
            }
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
                ReleaseSpeechPicture();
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

    /// <summary>Retains active header, voice type, index and speaker operations until their owners have retired.</summary>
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

    /// <summary>Prepares the selected recording without starting native playback.</summary>
    private void Match_Changed(object sender, SelectionChangedEventArgs args)
    {
        if (_disposed) return;
        var generation = ++_generation;
        RetireSpeech();
        InvalidateFalloutSpeakers();
        ClearEmbeddedSpeech();
        if (_snapshot is not { } snapshot ||
            _matches.SelectedItem is not ComboBoxItem { Tag: DialogueAudioCandidate candidate })
        {
            _ = ClearAudioAsync();
            return;
        }
        if (!_applyingSearchSelection) _userChoice = candidate;
        var chosenByUser = _userChoice is not null;
        var searchResult = _searchResult;
        var owner = _owner ?? string.Empty;
        var voiceTypes = string.Join(", ", _voiceTypes);
        RuntimeLocalization.Bind(_selectionStatus, TextBlock.TextProperty, catalog =>
        {
            var reason = chosenByUser ? catalog.GetString("DialogueAudio_ChosenByUser")
                : catalog.Format("DialogueAudio_ChosenAutomatically", candidate.VoiceType);
            if (searchResult is { OtherPluginsOnly: true } or { VoiceFallback: true })
            {
                return reason + Environment.NewLine + catalog.Format(searchResult.StatusKey,
                    searchResult.Candidates.Count, owner, voiceTypes);
            }
            return reason;
        });
        _selectionStatus.Visibility = Visibility.Visible;
        if (Path.GetExtension(candidate.Audio.Path).Equals(".xma", StringComparison.OrdinalIgnoreCase))
        {
            _ = ClearAudioAsync();
            ReleaseSpeechPicture();
            RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_UnsupportedContainer");
            ShowSourceDetails();
            return;
        }
        RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_Loading");
        _speechTransport = new Core.Actors.Dialogue.ActorSpeechTransportState();
        _ = PrepareAudioAsync(snapshot, candidate, generation);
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
                ReleaseSpeechPicture();
                if (exception is MediaDecoderProvidersDeclinedException { IsFinalChainDecline: true } &&
                    Path.GetExtension(candidate.Audio.Path).Equals(".ogg", StringComparison.OrdinalIgnoreCase))
                {
                    RuntimeLocalization.Set(_status, TextBlock.TextProperty, "DialogueAudio_OggDecoderUnavailable");
                }
                else
                {
                    RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, exception.Message);
                }
                ShowSourceDetails();
            }
        }
    }

    /// <summary>Detaches obsolete playback immediately and observes asynchronous input cleanup.</summary>
    private async Task ClearAudioAsync()
    {
        ClearEmbeddedSpeech();
        RetireSpeech();
        try { await _nativeSession.ClearAsync(); }
        catch (Exception exception) { Logger.Instance.Warn("[DialogueAudio] Cleanup failed: {0}", exception); }
    }

    /// <summary>Clears response/source identity and releases current native input before source replacement.</summary>
    /// <returns>Completion after current native media and its source lease have retired.</returns>
    internal async ValueTask ClearAsync()
    {
        ResetResponse();
        _actorSource.Retire(TrackSourceWorkAsync);
        _snapshot = null;
        _index = null;
        await _nativeSession.ClearAsync();
    }

    /// <summary>Reports an actual failure only from the shared session's current native player.</summary>
    private void Player_Failed(object? sender, string message)
    {
        if (_disposed) return;
        _audioFailureGeneration = _generation;
        if (_voiceSource == Core.Ui.DialogueVoiceSource.ClassicLine)
        {
            SetClassicMediaStatus(_classicVoiceStatus, "DialogueMedia_Voice_Unreadable");
        }
        else
        {
            ReleaseSpeechPicture();
        }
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
        ClearSpeechContext();
        // Tracked, so the drain below waits for its borrowers to leave and for the service's disposal.
        _actorSource.Retire(TrackSourceWorkAsync);
        _matches.SelectionChanged -= Match_Changed;
        _plugins.ChecksChanged -= Plugins_Changed;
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
