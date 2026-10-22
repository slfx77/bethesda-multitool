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
/// </summary>
public sealed class MusicRecordControl : UserControl, IDisposable, IAsyncDisposable
{
    private readonly TextBlock _heading = new() { FontWeight = FontWeights.SemiBold };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly NativeMediaPreview _preview = new() { IsAudioOnly = true, ShowAudioWaveform = true, Volume = 0.8 };
    private readonly NativeMediaSession _session;
    private BrowserSnapshot? _snapshot;
    private string? _song;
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

    /// <summary>Shows a selected record: a DMUS record's song preview, or nothing for any other record.</summary>
    /// <param name="record">The record node's data object.</param>
    internal void Select(object? record)
    {
        if (_disposed)
        {
            return;
        }

        if (AssetMusicSource.SongNameOf(record) is not { } song || _snapshot is not { } snapshot)
        {
            Leave();
            return;
        }

        if (string.Equals(song, _song, StringComparison.Ordinal) && Visibility == Visibility.Visible && _ready)
        {
            return;
        }

        var generation = ++_generation;
        _song = song;
        _shown = null;
        _ready = false;
        Visibility = Visibility.Visible;
        RuntimeLocalization.SetText(_status, "Status_LoadingFile");
        _ = PrepareAsync(snapshot, song, generation);
    }

    /// <summary>Hides the control and retires its playback.</summary>
    internal void Leave()
    {
        if (_disposed)
        {
            return;
        }

        _generation++;
        _song = null;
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
                        () => AssetMusicSource.RenderPreview(song, ShippedGmRenderer.Get(), cancellationToken),
                        cancellationToken);
                    cancellationToken.ThrowIfCancellationRequested();
                    shown = AssetMusicSource.StatusOf(rendered);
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
