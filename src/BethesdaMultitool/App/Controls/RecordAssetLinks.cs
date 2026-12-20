using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.WinUI.Playback;

namespace BethesdaMultitool;

internal sealed class RecordAssetLinks(AssetBrowserTab assets, Action activateAssets, Action activateMaps)
{
    private BrowserSnapshot? _source;
    private event Action? SourceChanged;
    private NativeMediaSession? _audio;
    private NativeMediaPreview? _player;
    private StackPanel? _playingRow;
    private CancellationTokenSource? _pendingReveal;
    internal bool IsPlaying => _playingRow is not null;

    internal void OpenPspPlacement(OblivionPspMapPlacement placement)
    {
        if (_source is { } snapshot && assets.OpenPspPlacement(snapshot, placement)) activateMaps();
    }

    internal void SetSource(BrowserSnapshot? source)
    {
        if (ReferenceEquals(source, _source)) return;
        _source = source;
        SourceChanged?.Invoke();
    }

    internal FrameworkElement? Create(string label, string value, BethesdaGame game)
    {
        if (RecordAssetPath.FromField(label, value, game) is not { } asset) return null;
        var row = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Left };
        var link = new HyperlinkButton
        {
            Content = new TextBlock { Text = value, TextWrapping = TextWrapping.Wrap },
            HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(0), MinWidth = 0, MinHeight = 0
        };
        AutomationProperties.SetName(link, value);
        ToolTipService.SetToolTip(link, Strings.Get("Records_OpenAsset"));
        // A texture's picture is not drawn, and its file not read, until the chevron beside its path is pressed.
        var picture = new PropertyRowExpansion(false);
        Button? pictureToggle = null;
        if (asset.Kind is AssetNodeKind.Texture or AssetNodeKind.Sprite)
        {
            pictureToggle = PictureToggle();
            ShowToggleState(pictureToggle, picture, value);
            row.Children.Add(PathLine(link, pictureToggle));
        }
        else
        {
            row.Children.Add(link);
        }
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        status.Visibility = Visibility.Collapsed;
        row.Children.Add(status);
        Image? image = null;
        if (asset.Kind is AssetNodeKind.Texture or AssetNodeKind.Sprite)
        {
            image = new Image
            {
                MaxWidth = 256, MaxHeight = 256, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed
            };
            AutomationProperties.SetName(image, value);
            row.Children.Add(image);
        }
        CancellationTokenSource? lifetime = null;

        void Refresh()
        {
            var previous = lifetime;
            lifetime = null;
            previous?.Cancel();
            previous?.Dispose();
            status.Visibility = Visibility.Collapsed;
            if (image is not null) { image.Source = null; image.Visibility = Visibility.Collapsed; }
            link.IsEnabled = _source is not null;
            if (pictureToggle is not null) pictureToggle.IsEnabled = _source is not null;
            if (_source is not { } source || !row.IsLoaded) return;
            lifetime = CancellationTokenSource.CreateLinkedTokenSource(source.CancellationToken);
            if (image is not null && picture.IsExpanded) _ = LoadImageAsync(source, image, lifetime.Token);
        }

        Task LoadImageAsync(BrowserSnapshot source, Image target, CancellationToken token) =>
            LoadPictureAsync(source, asset, value, target, row, ShowStatus, token);

        async Task OpenAsync(bool audio)
        {
            if (_source is not { } source || lifetime is null) return;
            var token = lifetime.Token;
            try
            {
                if (!audio)
                {
                    if (await RevealAsync(source, asset, token)) return;
                    if (!token.IsCancellationRequested) ShowStatus(Strings.Get("Records_AssetUnavailable"));
                    return;
                }
                foreach (var path in asset.Candidates)
                {
                    token.ThrowIfCancellationRequested();
                    if (await assets.ResolveRecordAssetAsync(source, path, token) is { } node && AssetAudioSource.CanPlay(node))
                    {
                        await PlayAsync(source, node, row, token);
                        return;
                    }
                }
                if (!token.IsCancellationRequested) ShowStatus(Strings.Get("Records_AssetUnavailable"));
            }
            catch (OperationCanceledException) { }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                if (!token.IsCancellationRequested) ShowStatus(failure.Message);
            }
        }

        void ShowStatus(string message)
        {
            status.Text = message;
            status.Visibility = Visibility.Visible;
        }
        link.Click += async (_, _) => await OpenAsync(audio: false);
        if (pictureToggle is { } toggle)
        {
            // Shows or hides the picture: Refresh drops what was drawn and reads the file only while it is shown.
            toggle.Click += (_, _) =>
            {
                picture.TrySet(!picture.IsExpanded, out _);
                ShowToggleState(toggle, picture, value);
                Refresh();
            };
        }
        if (asset.Kind == AssetNodeKind.Audio)
        {
            var play = new Button { Content = new FontIcon { Glyph = "\uE768", FontSize = 14 }, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(play, Strings.Get("Records_PlayAsset"));
            ToolTipService.SetToolTip(play, Strings.Get("Records_PlayAsset"));
            play.Click += async (_, _) => await OpenAsync(audio: true);
            row.Children.Add(play);
        }
        row.Loaded += (_, _) => { SourceChanged += Refresh; Refresh(); };
        row.Unloaded += async (_, _) =>
        {
            SourceChanged -= Refresh;
            var previous = lifetime;
            lifetime = null;
            previous?.Cancel();
            previous?.Dispose();
            if (ReferenceEquals(_playingRow, row)) await StopAudioAsync();
        };
        return row;
    }

    /// <summary>
    ///     Opens a file field in Assets (the Records page's link): true when Assets took it or a newer click did, false
    ///     when no source is open or the source holds none of the field's candidate paths.
    /// </summary>
    internal async Task<bool> OpenAsync(string label, string value, BethesdaGame game, bool musicRecord = false)
    {
        if (RecordAssetPath.FromField(label, value, game, musicRecord) is not { } asset || _source is not { } source) return false;
        try
        {
            return await RevealAsync(source, asset, CancellationToken.None);
        }
        catch (OperationCanceledException)
        {
            // A newer click or the source's retirement took over: nothing to report for this one.
            return true;
        }
    }

    /// <summary>
    ///     What a file field shows under its row when the row is opened on the Records page: a texture's or sprite's
    ///     picture, drawn while it is shown, or a sound's Play button and player; null for any other file, whose link
    ///     opens it in Assets.
    /// </summary>
    internal FrameworkElement? Detail(string label, string value, BethesdaGame game, bool musicRecord = false)
    {
        if (RecordAssetPath.FromField(label, value, game, musicRecord) is not { } asset ||
            asset.Kind is not (AssetNodeKind.Texture or AssetNodeKind.Sprite or AssetNodeKind.Audio)) return null;
        var row = new StackPanel { Spacing = 4, HorizontalAlignment = HorizontalAlignment.Left };
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed };
        Image? image = null;
        CancellationTokenSource? lifetime = null;

        void ShowStatus(string message)
        {
            status.Text = message;
            status.Visibility = Visibility.Visible;
        }

        if (asset.Kind == AssetNodeKind.Audio)
        {
            var play = new Button { Content = new FontIcon { Glyph = "\uE768", FontSize = 14 }, HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(play, Strings.Get("Records_PlayAsset"));
            ToolTipService.SetToolTip(play, Strings.Get("Records_PlayAsset"));
            play.Click += async (_, _) =>
            {
                if (_source is not { } source || lifetime is null) return;
                var token = lifetime.Token;
                try
                {
                    status.Visibility = Visibility.Collapsed;
                    // As the row's own Play does: the first candidate that plays, not only the first that exists.
                    foreach (var path in asset.Candidates)
                    {
                        token.ThrowIfCancellationRequested();
                        if (await assets.ResolveRecordAssetAsync(source, path, token) is { } node && AssetAudioSource.CanPlay(node))
                        {
                            await PlayAsync(source, node, row, token);
                            return;
                        }
                    }
                    if (!token.IsCancellationRequested) ShowStatus(Strings.Get("Records_AssetUnavailable"));
                }
                catch (OperationCanceledException) { }
                catch (Exception failure) when (failure is not OutOfMemoryException)
                {
                    if (!token.IsCancellationRequested) ShowStatus(failure.Message);
                }
            };
            row.Children.Add(play);
            row.Children.Add(status);
        }
        else
        {
            image = new Image
            {
                MaxWidth = 256,
                MaxHeight = 256,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left,
                Visibility = Visibility.Collapsed
            };
            AutomationProperties.SetName(image, value);
            row.Children.Add(status);
            row.Children.Add(image);
        }

        // The picture is read while the opened row is shown: a closed row, another record or another source drops it.
        void Refresh()
        {
            var previous = lifetime;
            lifetime = null;
            previous?.Cancel();
            previous?.Dispose();
            status.Visibility = Visibility.Collapsed;
            if (image is not null) { image.Source = null; image.Visibility = Visibility.Collapsed; }
            if (_source is not { } source || !row.IsLoaded) return;
            lifetime = CancellationTokenSource.CreateLinkedTokenSource(source.CancellationToken);
            if (image is not null) _ = LoadPictureAsync(source, asset, value, image, row, ShowStatus, lifetime.Token);
        }

        row.Loaded += (_, _) => { SourceChanged += Refresh; Refresh(); };
        row.Unloaded += async (_, _) =>
        {
            SourceChanged -= Refresh;
            var previous = lifetime;
            lifetime = null;
            previous?.Cancel();
            previous?.Dispose();
            if (ReferenceEquals(_playingRow, row)) await StopAudioAsync();
        };
        return row;
    }

    // Draws a texture's or sprite's picture at 256 epx into its row; a path the source does not hold says so.
    private async Task LoadPictureAsync(BrowserSnapshot source, RecordAssetPath asset, string value, Image target,
        FrameworkElement row, Action<string> showStatus, CancellationToken token)
    {
        try
        {
            if (await ResolveFirstAsync(source, asset.Candidates, token) is not { } node)
            {
                // The picture was asked for: a path the source does not hold says so, as the link does.
                if (!token.IsCancellationRequested) showStatus(Strings.Get("Records_AssetUnavailable"));
                return;
            }
            if (!AssetThumbnailSource.IsPicture(node)) return;
            token.ThrowIfCancellationRequested();
            await using var lease = source.AcquireLease();
            var session = ((BethesdaBrowseSource)source.Source).Session;
            var scale = row.XamlRoot?.RasterizationScale ?? 1;
            var pixels = (int)Math.Ceiling(256 * scale);
            var data = await Task.Run(() =>
            {
                var thumbnail = AssetThumbnailSource.TryRender(session, node, pixels, deviceScale: scale, cancellationToken: token);
                return thumbnail is { } t ? (t.Width, t.Height, Bgra: PremultipliedBgra.FromRgba(t.Rgba)) : default;
            }, token);
            if (token.IsCancellationRequested || data.Bgra is null) return;
            target.Source = AssetBitmapFactory.FromPremultipliedBgra(data.Width, data.Height, data.Bgra);
            target.Visibility = Visibility.Visible;
        }
        catch (OperationCanceledException) { }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Debug("Record image {0}: {1}", value, failure.Message);
        }
    }

    // The first of a field's candidate paths the source holds, or null.
    private async Task<AssetNode?> ResolveFirstAsync(BrowserSnapshot source, IReadOnlyList<string> paths, CancellationToken token)
    {
        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            if (await assets.ResolveRecordAssetAsync(source, path, token) is { } node) return node;
        }
        return null;
    }

    // The chevron and, after it, its path. The path's column takes what the chevron leaves, so a long path wraps.
    // The chevron sits to the left of the path, as a tree's does (owner, review page, December 7); it comes first in
    // the tree too, so Tab reaches it before the link. The path starts 5 epx after the chevron: the chevron is
    // narrower than 24 epx, so WCAG 2.2's 2.5.8 counts its spacing instead, and a 24 epx circle on its middle ends
    // 12 - 14 / 2 = 5 epx past its right edge, where the path starts. Touching passes, as in W3C's example of a
    // 16 px target 4 px from a larger one.
    private static Grid PathLine(HyperlinkButton link, Button toggle)
    {
        var line = new Grid { ColumnSpacing = 5, HorizontalAlignment = HorizontalAlignment.Left };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        link.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(link, 1);
        line.Children.Add(toggle);
        line.Children.Add(link);
        return line;
    }

    // The chevron of a picture: the panel's expand glyphs in a subtle button; Tab reaches it, Enter or Space press it.
    // Its box hugs the glyph across (owner, review page update 141, December 8: "its hotbox is too wide"): the
    // glyph's 12 epx advance, no padding at the sides and SubtleButtonStyle's 1 epx border on each,
    // 12 + 0 + 0 + 1 + 1 = 14 epx wide. It was 24: MinWidth 24 over 12 + 4 + 4 + 1 + 1 = 22 (the style sets no
    // MinWidth). It stays 24 epx tall, and the style's system focus visual, drawn 3 epx outside the box, is kept.
    private static Button PictureToggle()
    {
        var toggle = new Button
        {
            Content = new FontIcon { FontSize = 12 },
            Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
            Padding = new Thickness(0, 2, 0, 2), MinWidth = 14, MinHeight = 24,
            VerticalAlignment = VerticalAlignment.Top
        };
        AutomationProperties.SetAutomationId(toggle, "Records.AssetPicture.Toggle");
        return toggle;
    }

    // The chevron's glyph, and its name and tooltip: what a press does and for which file (RecordPictureToggle).
    private static void ShowToggleState(Button toggle, PropertyRowExpansion picture, string value)
    {
        ((FontIcon)toggle.Content).Glyph = picture.Glyph;
        var name = Strings.GetFormat(RecordPictureToggle.NameKey(picture.IsExpanded), value);
        AutomationProperties.SetName(toggle, name);
        ToolTipService.SetToolTip(toggle, name);
    }

    private async Task<bool> RevealAsync(BrowserSnapshot source, RecordAssetPath asset, CancellationToken rowToken)
    {
        _pendingReveal?.Cancel();
        using var request = CancellationTokenSource.CreateLinkedTokenSource(source.CancellationToken);
        _pendingReveal = request;
        // Changing the selected record cancels lookup. Once Assets accepts it, switching panes unloads
        // our own row; source retirement and a newer click still cancel the outstanding navigation.
        using var beforeNavigation = rowToken.Register(request.Cancel);
        try
        {
            foreach (var path in asset.Candidates)
            {
                request.Token.ThrowIfCancellationRequested();
                if (await assets.RevealRecordAssetAsync(source, path, () =>
                    {
                        beforeNavigation.Dispose();
                        request.Token.ThrowIfCancellationRequested();
                        activateAssets();
                    }, request.Token, asset.IsModelAddress)) return true;
            }
            return false;
        }
        finally
        {
            if (ReferenceEquals(_pendingReveal, request)) _pendingReveal = null;
        }
    }

    private async Task PlayAsync(BrowserSnapshot source, AssetNode node, StackPanel row, CancellationToken token)
    {
        if (_playingRow is not null && _player is not null) _playingRow.Children.Remove(_player);
        _player ??= new NativeMediaPreview { IsAudioOnly = true, Volume = 0.8, MinWidth = 180 };
        _audio ??= new NativeMediaSession(_player);
        _playingRow = row;
        row.Children.Add(_player);
        await _audio.ReplaceAsync(async cancellation =>
        {
            BrowserLease? lease = source.AcquireLease();
            try
            {
                var session = ((BethesdaBrowseSource)source.Source).Session;
                var playable = await AssetAudioSource.LoadAsync(session, node, cancellation) ??
                    throw new InvalidDataException(Strings.Get("AssetAudio_NotPlayable"));
                var retained = lease;
                lease = null;
                return await AudioPreviewInput.CreateAsync(playable.Riff, node.Name, playable.SampleRate > 0, retained, cancellation);
            }
            finally { if (lease is not null) await lease.DisposeAsync(); }
        }, autoPlay: true, cancellationToken: token);
    }

    internal async Task StopAudioAsync()
    {
        if (_playingRow is not null && _player is not null) _playingRow.Children.Remove(_player);
        _playingRow = null;
        if (_audio is not null) await _audio.ClearAsync();
    }

    internal async Task DisposeAsync()
    {
        SetSource(null);
        await StopAudioAsync();
        if (_audio is not null) await _audio.DisposeAsync();
    }
}
