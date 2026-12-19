using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Localization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Playback;

namespace BethesdaMultitool;

/// <summary>
///     Explore &gt; Data &gt; Records' Play for a Daggerfall song record (DMUS; slice S2): the same preview the Assets
///     pane gives the song's MIDI.BSA entry (<see cref="AssetMusicSource" />), read from Explore's source, rendered on
///     the shipped General MIDI renderer for a General MIDI song or one FALL.EXE does not name, and refused by name for
///     an FM song; the same status line, restated when the player's volume moves. Each selection retires the previous
///     song's player first; reselecting the shown record prepares it again unless its preview is ready. Hidden for
///     every other record. A collaborator of <see cref="SingleFileTab" />. Use on the UI thread.
///     <para>
///         A Redguard voice line plays here too (RG-RTX-VOICE-GUI): a voiced <c>RTXT</c> record's line is read from
///         the text database in Explore's source (<see cref="RedguardVoiceSource" />, one record through the index) and
///         handed to the same transport as a mono PCM WAV under the heading Voice line, with its rate, depth and length
///         on the status line. A text-only line hides the control as any other record does.
///     </para>
///     <para>
///         A Daggerfall sound plays here too (DF-AUDIO-1): a <c>DSND</c> record's DAGGER.SND record is read by its
///         directory index from the DAGGER.SND layer of Explore's source, loose or inside the 1.0 CD's PACKED.DAT
///         (<see cref="DaggerfallSoundSource" />), and handed to the same transport as an 8-bit unsigned mono PCM WAV
///         under the heading Sound, with the index, the sound id, the rate, the depth and the length on the status
///         line. A quest page's sound row opens this record.
///     </para>
/// </summary>
public sealed class MusicRecordControl : UserControl, IDisposable, IAsyncDisposable
{
    private readonly TextBlock _heading = new() { FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly NativeMediaPreview _preview = new() { IsAudioOnly = true, ShowAudioWaveform = true, Volume = 0.8 };
    private readonly NativeMediaSession _session;
    private BrowserSnapshot? _snapshot;

    /// <summary>
    ///     The shown record's sound: "song:" and the song's name, "voice:" and the line's tag, or "sound:" and the
    ///     DAGGER.SND directory index.
    /// </summary>
    private string? _selection;
    private long _generation;
    private long _failureGeneration = -1;
    private AssetMusicStatus? _shown;
    private bool _ready;
    private bool _disposed;

    /// <summary>Creates the heading, the transport and the status line; the control stays hidden until a song record.</summary>
    public MusicRecordControl()
    {
        _session = new NativeMediaSession(_preview);
        _session.Failed += Session_Failed;
        _preview.VolumeChanged += Preview_VolumeChanged;
        RuntimeLocalization.Set(_heading, TextBlock.TextProperty, "MusicRecord_Heading");
        AutomationProperties.SetAutomationId(_heading, "Records.Music.Heading");
        AutomationProperties.SetHeadingLevel(_heading, AutomationHeadingLevel.Level3);
        AutomationProperties.SetAutomationId(_preview, "Records.Music.Playback");
        AutomationProperties.SetAutomationId(_status, "Records.Music.Status");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        var body = new StackPanel { Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        body.Children.Add(_heading);
        body.Children.Add(_preview);
        body.Children.Add(_status);
        Content = body;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>Shares Explore's source; the control never owns it, and a preparation holds its own lease.</summary>
    /// <param name="snapshot">The source opening, or null when there is none.</param>
    internal void SetSource(BrowserSnapshot? snapshot)
    {
        if (_disposed || ReferenceEquals(_snapshot, snapshot))
        {
            return;
        }

        Leave();
        _snapshot = snapshot;
    }

    /// <summary>
    ///     Shows a selected record: a DMUS record's song preview, a voiced RTXT record's voice line, a DSND record's
    ///     sound, or nothing for any other record.
    /// </summary>
    /// <param name="record">The record node's data object.</param>
    internal void Select(object? record)
    {
        if (_disposed)
        {
            return;
        }

        var song = AssetMusicSource.SongNameOf(record);
        var voice = song is null ? RedguardVoiceSource.TagOf(record) : null;
        var sound = song is null && voice is null ? DaggerfallSoundSource.IndexOf(record) : null;
        if ((song is null && voice is null && sound is null) || _snapshot is not { } snapshot)
        {
            Leave();
            return;
        }

        var selection = song is not null ? "song:" + song
            : voice is not null ? "voice:" + voice
            : "sound:" + sound!.Value.ToString(CultureInfo.InvariantCulture);
        if (string.Equals(selection, _selection, StringComparison.Ordinal) && Visibility == Visibility.Visible &&
            _ready)
        {
            return;
        }

        var generation = ++_generation;
        _selection = selection;
        _shown = null;
        _ready = false;
        Visibility = Visibility.Visible;
        RuntimeLocalization.SetText(_heading, song is not null ? "MusicRecord_Heading"
            : voice is not null ? "VoiceRecord_Heading"
            : DaggerfallSoundSource.HeadingKey);
        RuntimeLocalization.SetText(_status, "Status_LoadingFile");
        _ = song is not null ? PrepareAsync(snapshot, song, generation)
            : voice is not null ? PrepareVoiceAsync(snapshot, voice, generation)
            : PrepareSoundAsync(snapshot, sound!.Value, generation);
    }

    /// <summary>
    ///     Whether a record has something to play here (a DMUS record's song, a voiced RTXT record's voice line, a DSND
    ///     record's sound) while a source is open: the Records page offers its Audio page then.
    /// </summary>
    /// <param name="record">The record node's data object.</param>
    /// <returns>Whether <see cref="Select" /> would show a player.</returns>
    internal bool Offers(object? record) =>
        !_disposed && _snapshot is not null && (AssetMusicSource.SongNameOf(record) is not null ||
                                                RedguardVoiceSource.TagOf(record) is not null ||
                                                DaggerfallSoundSource.IndexOf(record) is not null);

    /// <summary>Hides the control and retires its playback.</summary>
    internal void Leave()
    {
        if (_disposed)
        {
            return;
        }

        _generation++;
        _selection = null;
        _shown = null;
        _ready = false;
        Visibility = Visibility.Collapsed;
        _ = ClearAudioAsync();
    }

    /// <summary>Retires playback and the source reference before Explore replaces its source.</summary>
    /// <returns>Completion after the current native input and its lease have retired.</returns>
    internal async ValueTask ClearAsync()
    {
        Leave();
        _snapshot = null;
        await _session.ClearAsync();
    }

    /// <summary>Retires the callbacks, the playback and the native presentation.</summary>
    /// <returns>Completion after every owner has retired.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _generation++;
        _session.Failed -= Session_Failed;
        _preview.VolumeChanged -= Preview_VolumeChanged;
        _snapshot = null;
        List<Exception>? failures = null;
        try { await _session.DisposeAsync(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        try { _preview.Dispose(); }
        catch (Exception exception) { (failures ??= []).Add(exception); }
        if (failures is { Count: > 0 })
        {
            throw new AggregateException("Song preview cleanup failed.", failures);
        }
    }

    /// <summary>Starts the cleanup <see cref="DisposeAsync" /> performs without waiting for it; a failure is logged.</summary>
    public void Dispose() => _ = DisposeAndLogAsync();

    private async Task DisposeAndLogAsync()
    {
        try { await DisposeAsync(); }
        catch (Exception exception) { Logger.Instance.Warn("[MusicRecord] Disposal failed: {0}", exception.Message); }
    }

    /// <summary>
    ///     Retires the previous song's player, reads and classifies the record's song from the source, then renders a
    ///     song the preview admits and hands the render to the converted-PCM route; the next selection cancels it.
    /// </summary>
    private async Task PrepareAsync(BrowserSnapshot snapshot, string songName, long generation)
    {
        try
        {
            await ClearAudioAsync();
            if (!IsCurrent(snapshot, generation))
            {
                return;
            }

            AssetMusicSong song;
            await using (var lease = snapshot.AcquireLease())
            {
                var source = (BethesdaBrowseSource)snapshot.Source;
                song = await Task.Run(() => AssetMusicSource.Read(source.Session.FileSystem, songName,
                    snapshot.CancellationToken), snapshot.CancellationToken);
            }

            if (!IsCurrent(snapshot, generation))
            {
                return;
            }

            if (!song.CanPreview)
            {
                RuntimeLocalization.Bind(_status, TextBlock.TextProperty,
                    strings => AssetMusicSource.FmRefusal(song, strings));
                _ready = true;
                return;
            }

            RuntimeLocalization.SetText(_status, "AssetMusic_Rendering", song.Name);
            AssetMusicStatus? shown = null;
            await _session.ReplaceAsync(async cancellationToken =>
            {
                BrowserLease? lease = snapshot.AcquireLease();
                try
                {
                    var rendered = await Task.Run(
                        () => AssetMusicSource.RenderPlaybackPreview(song, ShippedGmRenderer.Get, cancellationToken),
                        cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    shown = rendered.Status;
                    var retained = lease;
                    lease = null;
                    return await AudioPreviewInput.CreateAsync(rendered.Audio.Riff, song.Name, true, retained,
                        cancellationToken);
                }
                finally
                {
                    if (lease is not null)
                    {
                        await lease.DisposeAsync();
                    }
                }
            }, autoPlay: false, cancellationToken: snapshot.CancellationToken);
            if (!IsCurrent(snapshot, generation) || _session.Player is null || _failureGeneration == generation ||
                shown is not { } status)
            {
                return;
            }

            ShowStatus(status, _preview.Volume);
            _ready = true;
        }
        catch (OperationCanceledException)
        {
            // A replaced record or source publishes nothing.
        }
        catch (Exception exception)
        {
            if (IsCurrent(snapshot, generation))
            {
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, exception.Message);
            }
        }
    }

    /// <summary>
    ///     Retires the previous player, reads the record's voice line from Explore's source (the text database
    ///     SYSTEM.INI names, one record through its index: <see cref="RedguardVoiceSource" />) and hands its WAV to the
    ///     converted-PCM route; a source without the database, or a database without the voiced line, is stated on the
    ///     status line. The next selection cancels it.
    /// </summary>
    private async Task PrepareVoiceAsync(BrowserSnapshot snapshot, string tag, long generation)
    {
        try
        {
            await ClearAudioAsync();
            if (!IsCurrent(snapshot, generation))
            {
                return;
            }

            RedguardVoiceLine? prepared = null;
            await _session.ReplaceAsync(async cancellationToken =>
            {
                BrowserLease? lease = snapshot.AcquireLease();
                try
                {
                    var source = (BethesdaBrowseSource)snapshot.Source;
                    var line = await Task.Run(
                        () => RedguardVoiceSource.Read(source.Session.FileSystem, tag, cancellationToken),
                        cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (line.Audio is not { } audio)
                    {
                        throw new InvalidDataException(line.Refusal == RedguardVoiceRefusal.NoDatabase
                            ? Strings.GetFormat("VoiceRecord_NoDatabase", line.Database)
                            : Strings.GetFormat("VoiceRecord_NoLine", line.Database, tag));
                    }

                    prepared = line;
                    var retained = lease;
                    lease = null;
                    return await AudioPreviewInput.CreateAsync(audio.Riff, line.Tag, true, retained,
                        cancellationToken);
                }
                finally
                {
                    if (lease is not null)
                    {
                        await lease.DisposeAsync();
                    }
                }
            }, autoPlay: false, cancellationToken: snapshot.CancellationToken);
            if (!IsCurrent(snapshot, generation) || _session.Player is null || _failureGeneration == generation ||
                prepared is not { Audio: { } played } voice)
            {
                return;
            }

            RuntimeLocalization.SetText(_status, "VoiceRecord_Ready", voice.Database, voice.Tag, played.SampleRate,
                played.BitsPerSample, voice.DurationSeconds);
            _ready = true;
        }
        catch (OperationCanceledException)
        {
            // A replaced record or source publishes nothing.
        }
        catch (Exception exception)
        {
            if (IsCurrent(snapshot, generation))
            {
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, exception.Message);
            }
        }
    }

    /// <summary>
    ///     Retires the previous player, reads the record's sound from Explore's source by its DAGGER.SND directory
    ///     index (<see cref="DaggerfallSoundSource" />) and hands its WAV to the converted-PCM route; a source without
    ///     the archive, an index past its directory and an empty record are stated on the status line
    ///     (<see cref="DaggerfallSoundSource.StatusOf" />). The next selection cancels it.
    /// </summary>
    private async Task PrepareSoundAsync(BrowserSnapshot snapshot, int index, long generation)
    {
        try
        {
            await ClearAudioAsync();
            if (!IsCurrent(snapshot, generation))
            {
                return;
            }

            DaggerfallSoundClip? prepared = null;
            await _session.ReplaceAsync(async cancellationToken =>
            {
                BrowserLease? lease = snapshot.AcquireLease();
                try
                {
                    var source = (BethesdaBrowseSource)snapshot.Source;
                    var clip = await Task.Run(
                        () => DaggerfallSoundSource.Read(source.Session.FileSystem, index, cancellationToken),
                        cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    if (clip.Audio is not { } audio)
                    {
                        var (key, arguments) = DaggerfallSoundSource.StatusOf(clip);
                        throw new InvalidDataException(Strings.GetFormat(key, arguments));
                    }

                    prepared = clip;
                    var retained = lease;
                    lease = null;
                    // Named as its record is (SOUND19): a basename for display only, the bytes being converted PCM.
                    var name = string.Create(CultureInfo.InvariantCulture, $"SOUND{clip.SoundId}");
                    return await AudioPreviewInput.CreateAsync(audio.Riff, name, true, retained, cancellationToken);
                }
                finally
                {
                    if (lease is not null)
                    {
                        await lease.DisposeAsync();
                    }
                }
            }, autoPlay: false, cancellationToken: snapshot.CancellationToken);
            if (!IsCurrent(snapshot, generation) || _session.Player is null || _failureGeneration == generation ||
                prepared is not { Audio: not null } sound)
            {
                return;
            }

            var (readyKey, readyArguments) = DaggerfallSoundSource.StatusOf(sound);
            RuntimeLocalization.SetText(_status, readyKey, readyArguments);
            _ready = true;
        }
        catch (OperationCanceledException)
        {
            // A replaced record or source publishes nothing.
        }
        catch (Exception exception)
        {
            if (IsCurrent(snapshot, generation))
            {
                RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, exception.Message);
            }
        }
    }

    /// <summary>
    ///     Shows the song's status line at the player's volume and keeps what it states for a volume change (the line
    ///     holds no audio: <see cref="AssetMusicStatus" />).
    /// </summary>
    private void ShowStatus(AssetMusicStatus status, double volume)
    {
        _shown = status;
        RuntimeLocalization.Bind(_status, TextBlock.TextProperty,
            strings => AssetMusicSource.StatusLine(status, volume, strings));
    }

    /// <summary>Restates the shown song's status line when the player's volume moves.</summary>
    private void Preview_VolumeChanged(object? sender, double volume)
    {
        if (!_disposed && ReferenceEquals(sender, _preview) && _shown is { } status)
        {
            ShowStatus(status, volume);
        }
    }

    private bool IsCurrent(BrowserSnapshot snapshot, long generation)
    {
        return !_disposed && generation == _generation && ReferenceEquals(snapshot, _snapshot);
    }

    private async Task ClearAudioAsync()
    {
        try { await _session.ClearAsync(); }
        catch (Exception exception) { Logger.Instance.Warn("[MusicRecord] Cleanup failed: {0}", exception.Message); }
    }

    private void Session_Failed(object? sender, string message)
    {
        if (!_disposed)
        {
            _failureGeneration = _generation;
            _shown = null;
            _ready = false;
            RuntimeLocalization.SetRaw(_status, TextBlock.TextProperty, message);
        }
    }
}
