using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Sprite;

namespace BethesdaMultitool.Core.Actors.Preview;

/// <summary>
///     The playback of one sprite actor: the selected variant, clip and direction, the frame shown and the clock. The
///     frame shown is the one whose time span holds the elapsed playback time at the run's own rate
///     (<see cref="SpritePlaybackClock" />, the Assets pane's discipline), so a late tick skips frames and never slows
///     the game's rate. Turning keeps the clock: a walk continues in the new direction at the same point of its cycle.
///     The host reads a requested clip off the UI thread (<see cref="ClipRequested" />) and hands it back through
///     <see cref="Attach" />; a clip that arrives after another was selected is dropped.
/// </summary>
internal sealed class ActorSpritePlayback : IActorPlaybackModel
{
    private readonly ActorSpriteCatalog _catalog;
    private readonly TimeProvider _time;
    private readonly string[] _directionLabels;
    private int[] _visibleClips;
    private string[] _clipLabels;
    private int _clip;
    private int _variant;
    private int _direction;
    private ActorSpriteClip? _loaded;
    private int _frame;
    private int _anchorFrame;
    private long _anchorTimestamp;
    private bool _playing = true;
    private bool _looping = true;
    private string? _status;

    /// <summary>Opens on the catalog's default clip and direction, playing once the clip arrives.</summary>
    /// <param name="catalog">The actor's catalog.</param>
    /// <param name="time">The clock (the system's in the App, a manual one in tests).</param>
    internal ActorSpritePlayback(ActorSpriteCatalog catalog, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(time);
        _catalog = catalog;
        _time = time;
        _directionLabels = catalog.Directions.Select(static direction => direction.Label).ToArray();
        _clip = catalog.DefaultClip;
        _variant = _clip >= 0 ? catalog.Clips[_clip].Variant : 0;
        _direction = catalog.DefaultDirection;
        (_visibleClips, _clipLabels) = VisibleClips(catalog, _variant);
        _anchorTimestamp = time.GetTimestamp();
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <summary>Raised when a clip is selected whose frames the host must read (<see cref="RequestedClip" />).</summary>
    internal event EventHandler? ClipRequested;

    /// <summary>The catalog.</summary>
    internal ActorSpriteCatalog Catalog => _catalog;

    /// <summary>The selected clip's index in the catalog, or -1.</summary>
    internal int RequestedClip => _clip;

    /// <summary>The selected variant's index.</summary>
    internal int Variant => _variant;

    /// <summary>The selected clip once its frames arrived, or null.</summary>
    internal ActorSpriteClip? LoadedClip => _loaded;

    /// <summary>The shown direction's run, or null (nothing loaded).</summary>
    internal ActorSpriteRun? CurrentRun => _loaded?.Runs[_direction];

    /// <summary>The frame on screen, or null.</summary>
    internal ActorSpriteFrame? CurrentFrame => CurrentRun?.Frames[_frame];

    /// <summary>The host timer's wait before the next <see cref="Advance" />, or null when nothing plays.</summary>
    internal TimeSpan? TimerInterval =>
        IsPlaying && CurrentRun is { } run ? SpritePlaybackClock.TimerInterval(run.Rate.FrameDuration) : null;

    /// <inheritdoc />
    public IReadOnlyList<string> ClipLabels => _clipLabels;

    /// <inheritdoc />
    public int SelectedClip => Array.IndexOf(_visibleClips, _clip);

    /// <inheritdoc />
    public IReadOnlyList<string> DirectionLabels => _directionLabels;

    /// <inheritdoc />
    public int SelectedDirection => _direction;

    /// <inheritdoc />
    public bool CanPlay => CurrentRun is { Frames.Count: > 1 };

    /// <inheritdoc />
    public bool IsPlaying => _playing && CanPlay;

    /// <inheritdoc />
    public bool IsLooping => _looping;

    /// <inheritdoc />
    public int FrameCount => CurrentRun?.Frames.Count ?? 0;

    /// <inheritdoc />
    public int Frame => _frame;

    /// <inheritdoc />
    public SpriteFrameRate? Rate => CurrentRun?.Rate;

    /// <inheritdoc />
    public int? ActionFrame => _loaded?.ActionFrame;

    /// <inheritdoc />
    public string? Source => CurrentRun?.Source;

    /// <inheritdoc />
    public string? Status => _status;

    /// <inheritdoc />
    public void SelectClip(int index)
    {
        if ((uint)index >= (uint)_visibleClips.Length)
        {
            return;
        }

        RequestClip(_visibleClips[index]);
    }

    /// <summary>
    ///     Selects a variant: the clip with the same label in it when there is one (a walk stays a walk), else its first
    ///     clip. A variant without clips, or one outside the list, is ignored.
    /// </summary>
    /// <param name="variant">The variant's index in <see cref="ActorSpriteCatalog.Variants" />.</param>
    internal void SelectVariant(int variant)
    {
        if (variant == _variant || (uint)variant >= (uint)_catalog.Variants.Count)
        {
            return;
        }

        var (visible, labels) = VisibleClips(_catalog, variant);
        if (visible.Length == 0)
        {
            return;
        }

        var label = _clip >= 0 ? _catalog.Clips[_clip].Label : null;
        var match = Array.FindIndex(visible, clip => _catalog.Clips[clip].Label == label);
        _variant = variant;
        (_visibleClips, _clipLabels) = (visible, labels);
        RequestClip(visible[match >= 0 ? match : 0]);
    }

    /// <summary>
    ///     Shows a clip whose frames the host read. The frame starts at 0 and the clock restarts; a direction the clip
    ///     has no art for moves to the next that has.
    /// </summary>
    /// <param name="clip">The clip read for <see cref="RequestedClip" />.</param>
    /// <returns>False when the clip is not the selected one (a newer selection replaced it).</returns>
    internal bool Attach(ActorSpriteClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        if (_clip < 0 || !ReferenceEquals(clip.Entry, _catalog.Clips[_clip]) ||
            clip.Runs.Count != _catalog.Directions.Count)
        {
            return false;
        }

        _loaded = clip;
        _direction = clip.DirectionWithArt(_direction);
        _frame = 0;
        _status = null;
        Anchor();
        Raise();
        return true;
    }

    /// <summary>States why the selected clip cannot be shown; a reason for a clip no longer selected is dropped.</summary>
    /// <param name="clip">The catalog index the reason is for.</param>
    /// <param name="reason">The reason.</param>
    internal void Fail(int clip, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (clip != _clip)
        {
            return;
        }

        _status = reason;
        Raise();
    }

    /// <inheritdoc />
    public void SelectDirection(int index)
    {
        if ((uint)index >= (uint)_directionLabels.Length || index == _direction)
        {
            return;
        }

        if (_loaded is not null && _loaded.Runs[index] is null)
        {
            return;
        }

        FaceDirection(index);
    }

    /// <inheritdoc />
    public void Turn(int steps)
    {
        var count = _directionLabels.Length;
        if (steps == 0 || count < 2)
        {
            return;
        }

        var step = Math.Sign(steps);
        var direction = _direction;
        for (var turned = 0; turned < Math.Abs(steps); turned++)
        {
            var next = direction;
            for (var probe = 0; probe < count; probe++)
            {
                next = ((next + step) % count + count) % count;
                if (_loaded is null || _loaded.Runs[next] is not null)
                {
                    break;
                }
            }

            direction = next;
        }

        if (direction != _direction)
        {
            FaceDirection(direction);
        }
    }

    /// <inheritdoc />
    public void SetPlaying(bool playing)
    {
        if (playing && !_looping && FrameCount > 0 && _frame == FrameCount - 1)
        {
            _frame = 0;
        }

        _playing = playing;
        Anchor();
        Raise();
    }

    /// <inheritdoc />
    public void SetLooping(bool looping)
    {
        _looping = looping;
        Anchor();
        Raise();
    }

    /// <inheritdoc />
    public void Step(int frames)
    {
        var count = FrameCount;
        if (count == 0)
        {
            return;
        }

        _playing = false;
        _frame = ((_frame + frames) % count + count) % count;
        Anchor();
        Raise();
    }

    /// <inheritdoc />
    public void Seek(int frame)
    {
        var count = FrameCount;
        if (count == 0)
        {
            return;
        }

        _frame = Math.Clamp(frame, 0, count - 1);
        Anchor();
        Raise();
    }

    /// <summary>
    ///     Moves to the frame the elapsed time names; a non-looping clip stops on its last frame. Raises
    ///     <see cref="Changed" /> only when the frame or the playing state changed.
    /// </summary>
    /// <returns>True when something the view shows changed.</returns>
    internal bool Advance()
    {
        if (!IsPlaying || CurrentRun is not { } run)
        {
            return false;
        }

        var length = run.Frames.Count;
        var duration = run.Rate.FrameDuration;
        var elapsed = _time.GetElapsedTime(_anchorTimestamp);
        int next;
        if (_looping)
        {
            next = SpritePlaybackClock.PositionAt(_anchorFrame, length, duration, elapsed);
        }
        else
        {
            var advanced = Math.Max(0L, elapsed.Ticks) / duration.Ticks;
            next = (int)Math.Min(_anchorFrame + advanced, length - 1L);
            if (next == length - 1)
            {
                _playing = false;
            }
        }

        if (next == _frame && _playing)
        {
            return false;
        }

        _frame = next;
        Raise();
        return true;
    }

    private void RequestClip(int clip)
    {
        if (clip == _clip && _loaded is not null)
        {
            Raise();
            return;
        }

        _clip = clip;
        _loaded = null;
        _frame = 0;
        _status = null;
        Anchor();
        ClipRequested?.Invoke(this, EventArgs.Empty);
        Raise();
    }

    private void FaceDirection(int direction)
    {
        _direction = direction;
        var count = FrameCount;
        _frame = count == 0 ? 0 : _frame % count;
        Anchor();
        Raise();
    }

    /// <summary>Restarts the clock at the frame shown.</summary>
    private void Anchor()
    {
        _anchorFrame = _frame;
        _anchorTimestamp = _time.GetTimestamp();
    }

    private void Raise() => Changed?.Invoke(this, EventArgs.Empty);

    private static (int[] Clips, string[] Labels) VisibleClips(ActorSpriteCatalog catalog, int variant)
    {
        var clips = Enumerable.Range(0, catalog.Clips.Count)
            .Where(index => catalog.Clips[index].Variant == variant)
            .ToArray();
        return (clips, clips.Select(index => catalog.Clips[index].Label).ToArray());
    }
}
