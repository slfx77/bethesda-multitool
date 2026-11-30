using BethesdaMultitool.Core.Actors.Preview;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Localization;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media.Imaging;

namespace BethesdaMultitool;

/// <summary>
///     The centered live view of one sprite actor (see the XAML). It owns the actor's <see cref="ActorSpritePlayback" />,
///     reads each selected clip on a worker (<see cref="IActorSpriteSource.LoadClip" />), composes the frame on screen on
///     its clip's canvas (<see cref="ActorSpriteCanvas" />), enlarges it by the largest whole factor that fits the stage
///     (at most <see cref="MaximumScale" />, point-sampled as the classic pictures always were), and steps frames by
///     elapsed time while the Actors view is presented. Dragging across the stage turns the actor one direction every
///     <see cref="DragPixelsPerTurn" /> pixels, the figure following the pointer (a drag to the right turns a figure
///     that faces the viewer to face right).
/// </summary>
public sealed partial class SpriteActorPreview : UserControl
{
    /// <summary>The largest whole enlargement.</summary>
    internal const int MaximumScale = 8;

    /// <summary>The drag, in view pixels, that turns the actor one direction.</summary>
    internal const double DragPixelsPerTurn = 40;

    /// <summary>The most the shown clip's enlarged bitmaps may hold; past it, frames are drawn uncached.</summary>
    private const long MaximumCachedBytes = 64L * 1024 * 1024;

    private readonly Dictionary<(int Direction, int Frame), WriteableBitmap> _bitmaps = [];
    private IActorSpriteSource? _source;
    private ActorSpritePlayback? _playback;
    private ActorSpriteCanvas? _canvas;
    private CancellationTokenSource? _clipLoad;
    private DispatcherQueueTimer? _timer;
    private TimeSpan _timerInterval;
    private bool _presentationActive = true;
    private long _bitmapBytes;
    private int _bitmapScale;
    private uint? _dragPointer;
    private double _dragOrigin;

    /// <summary>Creates an empty preview.</summary>
    public SpriteActorPreview()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateTimer();
        Unloaded += (_, _) => StopTimer();
    }

    /// <summary>Raised when a new actor's catalog is shown, so the details panel can show its variants and notes.</summary>
    internal event EventHandler? CatalogShown;

    /// <summary>The shown actor's catalog, or null.</summary>
    internal ActorSpriteCatalog? Catalog => _playback?.Catalog;

    /// <summary>The selected variant's index.</summary>
    internal int Variant => _playback?.Variant ?? 0;

    /// <summary>Shows an actor, opening on its catalog's default clip and direction, playing.</summary>
    /// <param name="source">The actor's source; the preview borrows it until the next Show or Clear.</param>
    internal void Show(IActorSpriteSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Clear();
        var playback = new ActorSpritePlayback(source.Catalog, TimeProvider.System);
        _source = source;
        _playback = playback;
        playback.Changed += Playback_Changed;
        playback.ClipRequested += Playback_ClipRequested;
        PlaybackBar.Attach(playback);
        CatalogShown?.Invoke(this, EventArgs.Empty);
        if (source.Catalog.Clips.Count == 0)
        {
            ShowMessage(string.Join(" ", source.Catalog.Notes));
            return;
        }

        _ = LoadRequestedClipAsync(playback, source);
    }

    /// <summary>Shows a line in place of the actor (a refusal, a read failure, or no art).</summary>
    /// <param name="text">The line.</param>
    internal void ShowMessage(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        FrameImage.Source = null;
        FrameImage.Visibility = Visibility.Collapsed;
        StageText.Text = text;
        StageText.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Shows the ring while an actor's source is opened.</summary>
    internal void ShowLoading()
    {
        Clear();
        SetLoading(true);
    }

    /// <summary>Selects a variant of the shown actor (Fallout's weapon code).</summary>
    /// <param name="variant">The variant's index in the catalog.</param>
    internal void SelectVariant(int variant) => _playback?.SelectVariant(variant);

    /// <summary>Starts or stops frame stepping with the Actors view's presentation; the frame on screen stays.</summary>
    /// <param name="active">Whether the view is presented.</param>
    internal void SetPresentationActive(bool active)
    {
        _presentationActive = active;
        UpdateTimer();
    }

    /// <summary>Cancels a clip read, stops playback and forgets the actor and its bitmaps.</summary>
    internal void Clear()
    {
        CancelClipLoad();
        StopTimer();
        if (_playback is { } playback)
        {
            playback.Changed -= Playback_Changed;
            playback.ClipRequested -= Playback_ClipRequested;
        }

        _playback = null;
        _source = null;
        _canvas = null;
        ResetBitmaps(0);
        PlaybackBar.Attach(null);
        SetLoading(false);
        ShowMessage(string.Empty);
    }

    private void Playback_ClipRequested(object? sender, EventArgs e)
    {
        if (sender is ActorSpritePlayback playback && ReferenceEquals(playback, _playback) && _source is { } source)
        {
            _canvas = null;
            ResetBitmaps(0);
            _ = LoadRequestedClipAsync(playback, source);
        }
    }

    private void Playback_Changed(object? sender, EventArgs e)
    {
        if (!ReferenceEquals(sender, _playback))
        {
            return;
        }

        Draw();
        UpdateTimer();
    }

    /// <summary>Reads the requested clip on a worker and attaches it unless a newer request replaced it.</summary>
    private async Task LoadRequestedClipAsync(ActorSpritePlayback playback, IActorSpriteSource source)
    {
        var clip = playback.RequestedClip;
        if (clip < 0)
        {
            return;
        }

        CancelClipLoad();
        var cancellation = new CancellationTokenSource();
        _clipLoad = cancellation;
        var token = cancellation.Token;
        SetLoading(true);
        try
        {
            var (loaded, canvas) = await Task.Run(() =>
            {
                var read = source.LoadClip(clip, token);
                return (read, ActorSpriteCanvas.For(read));
            }, token);
            if (!ReferenceEquals(playback, _playback) || playback.RequestedClip != clip)
            {
                return;
            }

            if (canvas is null)
            {
                playback.Fail(clip, Strings.GetFormat("Viewer_ActorClipTooLarge", ActorSpriteCanvas.MaximumClipBytes));
                return;
            }

            _canvas = canvas;
            ResetBitmaps(0);
            playback.Attach(loaded);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer clip, actor or source replaced this one.
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or UnauthorizedAccessException
                                            or NotSupportedException or ObjectDisposedException)
        {
            if (ReferenceEquals(playback, _playback))
            {
                playback.Fail(clip, failure.Message);
            }

            Logger.Instance.Warn("[Actors] An actor animation could not be read: {0}", failure.Message);
        }
        finally
        {
            if (ReferenceEquals(cancellation, _clipLoad))
            {
                SetLoading(false);
            }
        }
    }

    /// <summary>Shows the playback's frame on screen, or the stated reason while no frame is loaded.</summary>
    private void Draw()
    {
        if (_playback is not { } playback || _canvas is not { } canvas ||
            playback.CurrentRun is not { } run || playback.CurrentFrame is not { } frame)
        {
            if (_playback?.Status is { } status)
            {
                ShowMessage(status);
            }

            return;
        }

        var factor = ScaleFactor(canvas);
        if (factor != _bitmapScale)
        {
            ResetBitmaps(factor);
        }

        var key = (playback.SelectedDirection, playback.Frame);
        if (!_bitmaps.TryGetValue(key, out var bitmap))
        {
            var composed = canvas.Compose(frame, run.Mirrored);
            var scaled = factor == 1 ? composed : TravelsScreenPlaces.Scale(composed, canvas.Width, canvas.Height, factor);
            bitmap = AssetBitmapFactory.FromPremultipliedBgra(canvas.Width * factor, canvas.Height * factor,
                PremultipliedBgra.FromRgba(scaled));
            if (_bitmapBytes + scaled.LongLength <= MaximumCachedBytes)
            {
                _bitmaps[key] = bitmap;
                _bitmapBytes += scaled.LongLength;
            }
        }

        var rasterization = XamlRoot?.RasterizationScale ?? 1.0;
        FrameImage.Source = bitmap;
        FrameImage.Width = canvas.Width * factor / rasterization;
        FrameImage.Height = canvas.Height * factor / rasterization;
        AutomationProperties.SetName(FrameImage,
            Strings.GetFormat("Viewer_ActorFrameName", run.Source, playback.Frame + 1, run.Frames.Count));
        FrameImage.Visibility = Visibility.Visible;
        StageText.Visibility = Visibility.Collapsed;
    }

    /// <summary>The largest whole factor at which the canvas fits the stage in device pixels, 1 to the maximum.</summary>
    private int ScaleFactor(ActorSpriteCanvas canvas)
    {
        var rasterization = XamlRoot?.RasterizationScale ?? 1.0;
        var width = Stage.ActualWidth * rasterization;
        var height = Stage.ActualHeight * rasterization;
        if (width <= 0 || height <= 0)
        {
            return 1;
        }

        var fit = Math.Floor(Math.Min(width / canvas.Width, height / canvas.Height));
        return (int)Math.Clamp(fit, 1, MaximumScale);
    }

    private void ResetBitmaps(int scale)
    {
        _bitmaps.Clear();
        _bitmapBytes = 0;
        _bitmapScale = scale;
    }

    /// <summary>Runs the frame timer while something plays and the view is presented, at the run's own interval.</summary>
    private void UpdateTimer()
    {
        if (!_presentationActive || _playback?.TimerInterval is not { } interval)
        {
            StopTimer();
            return;
        }

        if (_timer is null)
        {
            _timer = DispatcherQueue.CreateTimer();
            _timer.IsRepeating = true;
            _timer.Tick += Timer_Tick;
        }

        if (_timerInterval != interval)
        {
            _timer.Interval = interval;
            _timerInterval = interval;
        }

        if (!_timer.IsRunning)
        {
            _timer.Start();
        }
    }

    private void StopTimer() => _timer?.Stop();

    private void Timer_Tick(DispatcherQueueTimer sender, object args)
    {
        if (_playback is not { } playback)
        {
            sender.Stop();
            return;
        }

        playback.Advance();
    }

    private void CancelClipLoad()
    {
        if (_clipLoad is null)
        {
            return;
        }

        _clipLoad.Cancel();
        _clipLoad.Dispose();
        _clipLoad = null;
    }

    private void SetLoading(bool loading)
    {
        LoadingRing.IsActive = loading;
        LoadingRing.Visibility = loading ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Stage_SizeChanged(object sender, SizeChangedEventArgs e) => Draw();

    private void Stage_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(Stage);
        if (_playback is null || !point.Properties.IsLeftButtonPressed || !Stage.CapturePointer(e.Pointer))
        {
            return;
        }

        _dragPointer = e.Pointer.PointerId;
        _dragOrigin = point.Position.X;
        e.Handled = true;
    }

    private void Stage_PointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (_dragPointer != e.Pointer.PointerId || _playback is not { } playback)
        {
            return;
        }

        var x = e.GetCurrentPoint(Stage).Position.X;
        var turns = (int)((x - _dragOrigin) / DragPixelsPerTurn);
        if (turns != 0)
        {
            // Positive turns are clockwise from above; a figure facing the viewer that follows a rightward drag turns
            // counterclockwise.
            playback.Turn(-turns);
            _dragOrigin += turns * DragPixelsPerTurn;
        }

        e.Handled = true;
    }

    private void Stage_PointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (_dragPointer != e.Pointer.PointerId)
        {
            return;
        }

        Stage.ReleasePointerCapture(e.Pointer);
        _dragPointer = null;
        e.Handled = true;
    }

    private void Stage_PointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (_dragPointer == e.Pointer.PointerId)
        {
            _dragPointer = null;
        }
    }
}
