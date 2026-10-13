using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.Media.Video;

/// <summary>
///     The decoded-media contract shared by BMT's classic movie adapters (Daggerfall VID, Smacker, Bink and Interplay
///     MVE): one supported video track whose frames a format decoder renders, at most one selected PCM track, exact
///     timestamps from a <see cref="ClassicFrameTimeline" />, and one coordinated seek for both cursors.
/// </summary>
/// <remarks>
///     <para>
///         The movie starts at zero: the video's first frame and the audio's first sample frame share that origin. A
///         seek floors to the video frame on screen at the requested position (clamped to the duration) and puts the
///         audio cursor on the first sample frame starting at or after that frame's start, so both tracks resume
///         together; past the last video frame the requested position itself is kept for the audio. The track
///         selection is fixed: another selection needs a newly prepared input, as Shared's native bridge requires.
///     </para>
///     <para>
///         Shared's session serializes calls; this base also takes one gate in every call and in
///         <see cref="DisposeAsync" />, so retirement never overlaps a frame being rendered. Cancellation is honored
///         between frames and between PCM runs and never consumes a frame or sample. A failed read, a failed seek and a
///         canceled seek require a later successful seek before reads resume; a failed decode also makes that seek
///         discard the format decoder's state and start again.
///     </para>
///     <para>
///         Construction transfers the retained input only when it succeeds; a failing constructor leaves it with the
///         caller. Disposal publishes one terminal task, drops the decoder state, and only then releases the retained
///         input, keeping a failed release observable without retrying it.
///     </para>
/// </remarks>
internal abstract class ClassicDecodedMediaDecoder : IClassicMovieDecoder
{
    private readonly Lock _gate = new();
    private readonly ClassicFrameTimeline _timeline;
    private readonly int _width;
    private readonly int _height;
    private readonly int _frameBytes;
    private readonly TimeSpan _end;
    private ClassicPcmTrack? _audio;
    private IAsyncDisposable? _retainedInput;
    private Task? _retirement;
    private int _nextFrame;
    private long _nextAudioFrame;
    private bool _seekRequired;
    private bool _decoderStateLost;

    /// <summary>Publishes the prepared tracks and takes the retained input; nothing here can fail after validation.</summary>
    /// <param name="layout">The prepared tracks, timeline and selected PCM.</param>
    /// <param name="retainedInput">A source lease or other prerequisite released only after retirement.</param>
    protected ClassicDecodedMediaDecoder(ClassicVideoLayout layout, IAsyncDisposable? retainedInput)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(layout.Audio);
        if (layout.Video is not { Kind: DecodedMediaKind.Video, IsSupported: true, Video: { } video })
        {
            throw new ArgumentException("A classic movie needs one supported video track with its geometry.", nameof(layout));
        }

        if (layout is { SelectedAudioTrackId: { } audioId, SelectedAudio: { } pcm })
        {
            var selected = layout.Audio.SingleOrDefault(track => string.Equals(track.Id, audioId, StringComparison.Ordinal));
            if (selected is not { Kind: DecodedMediaKind.Audio, IsSupported: true } || selected.Audio != pcm.Format)
            {
                throw new ArgumentException("The selected audio track must be supported and match its PCM.", nameof(layout));
            }
        }
        else if (layout.SelectedAudioTrackId is not null || layout.SelectedAudio is not null)
        {
            throw new ArgumentException("An audio selection needs both its track and its PCM.", nameof(layout));
        }

        var tracks = new DecodedMediaTrack[layout.Audio.Count + 1];
        tracks[0] = layout.Video;
        for (var index = 0; index < layout.Audio.Count; index++)
        {
            tracks[index + 1] = layout.Audio[index];
        }

        _timeline = layout.Timeline;
        _width = video.StoredWidth;
        _height = video.StoredHeight;
        _frameBytes = checked(_width * _height * 4);
        _end = layout.SelectedAudio is { } audio && audio.End > _timeline.End ? audio.End : _timeline.End;
        Description = new DecodedMediaDescription(Array.AsReadOnly(tracks), TimeSpan.Zero, _end, layout.SeekKind);
        Selection = new DecodedMediaTrackSelection(layout.Video.Id, layout.SelectedAudioTrackId);
        _audio = layout.SelectedAudio;
        _retainedInput = retainedInput;
    }

    /// <inheritdoc />
    /// <remarks>The video track comes first; the duration is the later of the last frame's end and the selected audio's end.</remarks>
    public DecodedMediaDescription Description { get; }

    /// <inheritdoc />
    public DecodedMediaTrackSelection Selection { get; }

    /// <inheritdoc />
    /// <remarks>The timeline's frame count, fixed at construction; it stays readable after retirement.</remarks>
    public int FrameCount => _timeline.FrameCount;

    /// <summary>Renders the frame at the video cursor; the borrowed pixels expire at the next decoder call.</summary>
    /// <param name="cancellationToken">Cancels before the frame and between replayed frames, without consuming it.</param>
    /// <returns>The frame with its exact timestamp and duration, or null after the last frame.</returns>
    public ValueTask<VideoFrame?> ReadVideoAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_retirement is not null, this);
            cancellationToken.ThrowIfCancellationRequested();
            RequireAligned();
            if (_nextFrame == _timeline.FrameCount)
            {
                return ValueTask.FromResult<VideoFrame?>(null);
            }

            ReadOnlyMemory<byte> pixels;
            try
            {
                pixels = RenderFrame(_nextFrame, cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                _seekRequired = true;
                _decoderStateLost = true;
                throw;
            }

            if (pixels.Length != _frameBytes)
            {
                _seekRequired = true;
                _decoderStateLost = true;
                throw new InvalidDataException("The format decoder rendered a frame of another size.");
            }

            var frame = new VideoFrame(new DecodedImage(_width, _height, pixels), _timeline.Start(_nextFrame),
                _timeline.Length(_nextFrame));
            _nextFrame++;
            return ValueTask.FromResult<VideoFrame?>(frame);
        }
    }

    /// <summary>Converts whole sample frames at the audio cursor into the caller's buffer.</summary>
    /// <param name="samples">The caller-owned interleaved float destination, a positive multiple of the channel count.</param>
    /// <param name="cancellationToken">Cancels between decoded PCM runs without consuming a sample.</param>
    /// <returns>The first sample frame, the count written (zero at the end) and its exact timestamp.</returns>
    public ValueTask<DecodedAudioReadResult> ReadAudioAsync(Memory<float> samples,
        CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_retirement is not null, this);
            cancellationToken.ThrowIfCancellationRequested();
            RequireAligned();
            if (_audio is not { } audio)
            {
                return ValueTask.FromResult(new DecodedAudioReadResult(0, 0, _timeline.Start(_nextFrame)));
            }

            if (samples.Length < audio.Channels || samples.Length % audio.Channels != 0)
            {
                throw new ArgumentException("PCM output requires a positive whole-frame buffer.", nameof(samples));
            }

            var start = _nextAudioFrame;
            var frames = (int)Math.Min(samples.Length / audio.Channels, audio.FrameCount - start);
            if (frames > 0)
            {
                try
                {
                    audio.Read(start, samples.Span[..(frames * audio.Channels)], cancellationToken);
                }
                catch (Exception failure) when (failure is not OperationCanceledException)
                {
                    _seekRequired = true;
                    throw;
                }

                _nextAudioFrame = start + frames;
            }

            return ValueTask.FromResult(new DecodedAudioReadResult(start, frames,
                MediaSampleTime.FromFrames(start, audio.SampleRate)));
        }
    }

    /// <summary>Floors to the video frame on screen at the position and aligns the audio cursor with that frame's start.</summary>
    /// <param name="request">A nonnegative position and the unchanged selection.</param>
    /// <param name="cancellationToken">Cancels a replay between frames; the canceled seek then requires another seek.</param>
    /// <returns>The frame's start, or the clamped position once the video has ended.</returns>
    public ValueTask<DecodedMediaPosition> SeekAsync(DecodedMediaSeekRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_retirement is not null, this);
            cancellationToken.ThrowIfCancellationRequested();
            if (request.Selection != Selection)
            {
                throw new NotSupportedException("A classic movie's track selection is fixed; another selection needs a newly prepared input.");
            }

            ArgumentOutOfRangeException.ThrowIfLessThan(request.Position, TimeSpan.Zero);
            var position = request.Position < _end ? request.Position : _end;
            var frame = _timeline.FrameAt(position);
            var aligned = frame < _timeline.FrameCount ? _timeline.Start(frame) : position;
            var audioFrame = _audio is { } audio ? AudioFrameAt(audio, aligned) : 0;
            _seekRequired = true;
            if (frame < _timeline.FrameCount)
            {
                try
                {
                    Reposition(frame, _decoderStateLost, cancellationToken);
                }
                catch (Exception failure) when (failure is not OperationCanceledException)
                {
                    _decoderStateLost = true;
                    throw;
                }

                _decoderStateLost = false;
            }

            _nextFrame = frame;
            _nextAudioFrame = audioFrame;
            _seekRequired = false;
            return ValueTask.FromResult(new DecodedMediaPosition(aligned, Selection));
        }
    }

    /// <summary>Rejects new calls, drops the decoder state, then releases the retained input once.</summary>
    /// <returns>The same terminal retirement on every call, including a retained failure.</returns>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion;
        lock (_gate)
        {
            if (_retirement is not null)
            {
                return new ValueTask(_retirement);
            }

            completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _retirement = completion.Task;
            ReleaseDecoder();
            _audio?.Release();
            _audio = null;
        }

        _ = RetireInputAsync(completion);
        return new ValueTask(completion.Task);
    }

    /// <summary>
    ///     Renders a frame as tightly packed straight-alpha RGBA at the video track's stored size. Frames arrive in
    ///     increasing order after each <see cref="Reposition" />, but an implementation renders any frame correctly,
    ///     replaying as the format requires and checking cancellation only between whole frames.
    /// </summary>
    /// <param name="frame">A frame below the timeline's frame count.</param>
    /// <param name="cancellationToken">Cancels between replayed frames.</param>
    /// <returns>Pixels borrowed until the next call.</returns>
    protected abstract ReadOnlyMemory<byte> RenderFrame(int frame, CancellationToken cancellationToken);

    /// <summary>Prepares the format decoder so the next <see cref="RenderFrame" /> of <paramref name="frame" /> is cheap.</summary>
    /// <param name="frame">A frame below the timeline's frame count.</param>
    /// <param name="discardState">True after a failed decode: start again from the decoder's initial state.</param>
    /// <param name="cancellationToken">Cancels between replayed frames.</param>
    protected abstract void Reposition(int frame, bool discardState, CancellationToken cancellationToken);

    /// <summary>Drops the format decoder and its buffers at retirement, under the gate; no other call follows.</summary>
    protected abstract void ReleaseDecoder();

    /// <summary>
    ///     The first sample frame starting at or after a position, or the track's end at or past it. Ticks floor a sample
    ///     boundary (a Daggerfall frame starting on sample 1,850 starts at tick 1,678,004 of 1,678,004.5), so flooring the
    ///     position back to a sample would land one sample early; this lands on the frame's own first sample.
    /// </summary>
    private static long AudioFrameAt(ClassicPcmTrack audio, TimeSpan position)
    {
        if (position >= audio.End)
        {
            return audio.FrameCount;
        }

        var frame = MediaSampleTime.ToFrame(position, audio.SampleRate);
        return MediaSampleTime.FromFrames(frame, audio.SampleRate) < position ? frame + 1 : frame;
    }

    /// <summary>Refuses reads until a failed read or a failed or canceled seek is followed by a successful seek.</summary>
    private void RequireAligned()
    {
        if (_seekRequired)
        {
            throw new InvalidOperationException("A failed read or an unfinished seek requires a successful seek before reads resume.");
        }
    }

    /// <summary>Releases the prerequisite after the decoder state is gone; a failure keeps its owner reachable.</summary>
    /// <param name="completion">The already published terminal retirement.</param>
    private async Task RetireInputAsync(TaskCompletionSource completion)
    {
        try
        {
            if (_retainedInput is { } input)
            {
                await input.DisposeAsync().ConfigureAwait(false);
            }

            _retainedInput = null;
            completion.TrySetResult();
        }
        catch (OperationCanceledException failure)
        {
            completion.TrySetCanceled(failure.CancellationToken);
        }
        catch (Exception failure)
        {
            completion.TrySetException(failure);
        }
    }
}
