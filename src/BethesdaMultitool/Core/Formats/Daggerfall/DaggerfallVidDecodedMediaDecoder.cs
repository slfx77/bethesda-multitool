using System.Globalization;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Video;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Plays a Daggerfall <c>.VID</c> through <see cref="DaggerfallVidFile" />: its frames, materialized at open (an
///     incremental frame exists only by replaying every frame before it), timed by the movie's own audio clock, and its
///     interleaved audio placed on the frames it precedes. The browser's player and the gallery's poster both use it.
/// </summary>
/// <remarks>
///     <para>
///         The timing is MEASURED, not read from FALL.EXE. Frame k shows for (header delay + its own delay) units of
///         <see cref="SamplesPerDelayUnit" /> samples at 11,025 Hz, and the audio blocks just before frame k hold exactly
///         that many samples: on the 17 retail movies, 4,470 of 4,661 frames are preceded by exactly their span, and the
///         other 191 follow the end of an audio segment (169 with no audio before them, 22 after a segment's shorter last
///         block). Audio sample frame 0 plays with frame 0 at time zero. The retired frame-timer clip and the old poster
///         read the header delay as milliseconds (4 to 7 ms a frame on retail) and so ran these movies 16.8 to 35.5 times
///         too fast; no timestamp here comes from that reading.
///     </para>
///     <para>
///         The audio track is the blocks placed on that clock: each frame's blocks start at the frame's first sample, and
///         a gap between segments (ANIM0001.VID restarts its audio twice) is silence, unsigned 8-bit 128. Audio that will
///         not fit (a frame's blocks longer than its span, or a block after the last frame) is described as unsupported
///         rather than shifted; no retail movie has either. Neither the delays' meaning nor the audio origin has been
///         confirmed against the game's player.
///     </para>
///     <para>
///         The strict profile requires the stream to end on its end-of-file block, decode exactly its declared frame
///         count, give every frame a positive span and fit the limits. Frames convert through the palette in force when
///         each was painted. Every frame and sample is addressable, so seeking is Indexed.
///     </para>
/// </remarks>
internal sealed class DaggerfallVidDecodedMediaDecoder : ClassicDecodedMediaDecoder
{
    /// <summary>
    ///     Samples of 11,025 Hz audio per unit of a frame's delay: every retail audio block that precedes a frame holds
    ///     (header delay + frame delay) x 185 samples (740, 925, 1,110 and 1,295 for the header delays 4 to 7). One unit is
    ///     185 / 11,025 seconds, about 16.8 milliseconds.
    /// </summary>
    internal const int SamplesPerDelayUnit = 185;

    private (byte[] Indices, Palette Palette)[] _frames;
    private byte[] _rgba;

    /// <summary>Validates, paints and times a VID before taking ownership of the optional retained input.</summary>
    /// <param name="encoded">The whole file; frames and audio are copied out of it, so it is not retained.</param>
    /// <param name="name">The source label used in diagnostics and the track label.</param>
    /// <param name="occurrenceId">The caller's stable identity of this movie occurrence.</param>
    /// <param name="limits">Admission limits, or the defaults.</param>
    /// <param name="retainedInput">A source lease transferred only when construction succeeds.</param>
    /// <param name="cancellationToken">Cancels preparation, between painted frames, before ownership is transferred.</param>
    /// <exception cref="InvalidDataException">The bytes are not a VID or its block stream does not walk.</exception>
    /// <exception cref="NotSupportedException">The stream or a limit is outside the strict profile.</exception>
    internal DaggerfallVidDecodedMediaDecoder(byte[] encoded, string name, string occurrenceId,
        ClassicVideoDecodeLimits? limits = null, IAsyncDisposable? retainedInput = null,
        CancellationToken cancellationToken = default)
        : this(Prepare(encoded, name, occurrenceId, limits ?? new ClassicVideoDecodeLimits(), cancellationToken),
            retainedInput)
    {
    }

    private DaggerfallVidDecodedMediaDecoder(Prepared prepared, IAsyncDisposable? retainedInput)
        : base(prepared.Layout, retainedInput)
    {
        _frames = prepared.Frames;
        _rgba = new byte[checked(prepared.Width * prepared.Height * 4)];
    }

    /// <inheritdoc />
    protected override ReadOnlyMemory<byte> RenderFrame(int frame, CancellationToken cancellationToken)
    {
        var (indices, palette) = _frames[frame];
        var rgba = palette.Rgba;
        for (var pixel = 0; pixel < indices.Length; pixel++)
        {
            rgba.Slice(indices[pixel] * 4, 4).CopyTo(_rgba.AsSpan(pixel * 4, 4));
        }

        return _rgba;
    }

    /// <inheritdoc />
    /// <remarks>Every frame is already painted, so nothing is replayed.</remarks>
    protected override void Reposition(int frame, bool discardState, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <inheritdoc />
    protected override void ReleaseDecoder()
    {
        _frames = [];
        _rgba = [];
    }

    /// <summary>Applies the strict profile, times and paints every frame, and places the audio.</summary>
    private static Prepared Prepare(byte[] encoded, string name, string occurrenceId, ClassicVideoDecodeLimits limits,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(encoded);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(occurrenceId);
        ArgumentNullException.ThrowIfNull(limits);
        limits.Validate();
        cancellationToken.ThrowIfCancellationRequested();
        if (encoded.Length > limits.MaximumEncodedBytes)
        {
            throw new NotSupportedException($"'{name}' exceeds the encoded VID limit.");
        }

        if (!DaggerfallVidFile.IsVid(encoded))
        {
            throw new InvalidDataException($"'{name}' does not open with the VID tag.");
        }

        var vid = DaggerfallVidFile.Parse(encoded, name);
        if (!vid.EndOfFileSeen)
        {
            throw new NotSupportedException($"'{name}' does not end on its end-of-file block.");
        }

        if (vid.FrameCount == 0 || vid.FrameCount != vid.DeclaredFrameCount)
        {
            throw new NotSupportedException(
                $"'{name}' decodes {vid.FrameCount} frames where its header declares {vid.DeclaredFrameCount}.");
        }

        var pixels = (long)vid.Width * vid.Height;
        if (vid.FrameCount > limits.MaximumFrames || pixels > limits.MaximumCanvasPixels ||
            pixels * vid.FrameCount > limits.MaximumMaterializedFrameBytes)
        {
            throw new NotSupportedException($"'{name}' exceeds the VID frame, canvas or materialized-frame limit.");
        }

        var positions = new long[vid.FrameCount + 1];
        for (var frame = 0; frame < vid.FrameCount; frame++)
        {
            var units = vid.GlobalDelay + vid.FrameDelays[frame];
            if (units <= 0)
            {
                throw new NotSupportedException($"'{name}' frame {frame} has no positive delay.");
            }

            positions[frame + 1] = positions[frame] + (long)units * SamplesPerDelayUnit;
        }

        var timeline = ClassicFrameTimeline.FromSamplePositions(positions, DaggerfallVidFile.SampleRate);
        var frames = new (byte[] Indices, Palette Palette)[vid.FrameCount];
        var painted = 0;
        foreach (var frame in vid.EnumerateFrames())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (painted == frames.Length)
            {
                throw new InvalidDataException($"'{name}' painted more frames than it counted.");
            }

            frames[painted++] = (frame.Bitmap.Indices, frame.Palette);
        }

        if (painted != frames.Length)
        {
            throw new InvalidDataException($"'{name}' painted {painted} of its {frames.Length} frames.");
        }

        var video = new DecodedMediaTrack(ClassicVideoTrackIds.Video(occurrenceId), DecodedMediaKind.Video,
            "Daggerfall.VID", true, NativeIndex: 0, Label: name,
            Video: new DecodedVideoFormat(vid.Width, vid.Height, vid.Width, vid.Height,
                NominalFrameRate: timeline.NominalFrameRate));
        DecodedMediaTrack[] audio = [];
        string? selectedId = null;
        MaterializedPcmTrack? selected = null;
        if (vid.AudioBlocks.Count > 0)
        {
            var id = ClassicVideoTrackIds.Audio(occurrenceId, 0);
            var reason = PlaceAudio(vid, positions, limits, out var pcm);
            if (reason is null)
            {
                selected = new MaterializedPcmTrack(pcm, DaggerfallVidFile.SampleRate, 1, PcmSampleEncoding.Unsigned8);
                selectedId = id;
                audio = [new DecodedMediaTrack(id, DecodedMediaKind.Audio, "Daggerfall.VID.Audio", true, NativeIndex: 0,
                    Revision: "pcm/8-bit", Audio: selected.Format)];
            }
            else
            {
                audio = [new DecodedMediaTrack(id, DecodedMediaKind.Audio, "Daggerfall.VID.Audio", false,
                    UnsupportedReason: reason, NativeIndex: 0, Revision: "pcm/8-bit")];
            }
        }

        var layout = new ClassicVideoLayout(video, audio, selectedId, selected, timeline, DecodedMediaSeekKind.Indexed);
        return new Prepared(layout, frames, vid.Width, vid.Height);
    }

    /// <summary>
    ///     Places every audio block at the first sample of the frame it precedes, after the earlier blocks before that
    ///     frame, with silence elsewhere; or explains why the audio does not fit that clock.
    /// </summary>
    /// <param name="vid">The parsed movie.</param>
    /// <param name="positions">Each frame's first sample and, last, the end.</param>
    /// <param name="limits">The admission limits; the placed track is bounded by the audio limit.</param>
    /// <param name="pcm">The placed unsigned 8-bit mono samples, or empty with a reason.</param>
    /// <returns>Null when placed, else why the audio is not decoded.</returns>
    private static string? PlaceAudio(DaggerfallVidFile vid, long[] positions, ClassicVideoDecodeLimits limits,
        out byte[] pcm)
    {
        pcm = [];
        long end = 0;
        var frame = -1;
        long before = 0;
        foreach (var block in vid.AudioBlocks)
        {
            if (block.FrameIndex >= vid.FrameCount)
            {
                return "An audio block follows the last video frame, where no frame's span can hold it.";
            }

            if (block.FrameIndex != frame)
            {
                frame = block.FrameIndex;
                before = 0;
            }

            var span = positions[frame + 1] - positions[frame];
            if (before + block.Length > span)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"The audio before frame {frame} holds {before + block.Length} samples, more than the frame's {span}.");
            }

            before += block.Length;
            end = Math.Max(end, positions[frame] + before);
        }

        if (end > limits.MaximumAudioBytes)
        {
            return "The placed audio exceeds the decoded audio limit.";
        }

        pcm = new byte[checked((int)end)];
        Array.Fill(pcm, (byte)128);
        var audio = vid.Audio.Span;
        frame = -1;
        before = 0;
        foreach (var block in vid.AudioBlocks)
        {
            if (block.FrameIndex != frame)
            {
                frame = block.FrameIndex;
                before = 0;
            }

            audio.Slice(block.AudioOffset, block.Length).CopyTo(pcm.AsSpan(checked((int)(positions[frame] + before))));
            before += block.Length;
        }

        return null;
    }

    /// <summary>The prepared layout, the painted frames with their palettes, and the canvas size.</summary>
    private sealed record Prepared(ClassicVideoLayout Layout, (byte[] Indices, Palette Palette)[] Frames, int Width,
        int Height);
}
