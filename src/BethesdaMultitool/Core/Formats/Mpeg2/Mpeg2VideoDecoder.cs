using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Mpeg2;

/// <summary>
///     Renders any frame of an <see cref="Mpeg2VideoFile" /> through FFmpeg: forward reads continue one process, and a
///     jump starts a new one at the segment that holds the frame.
/// </summary>
/// <remarks>
///     FFmpeg decodes MPEG-2 itself, so BMT owns no MPEG-2 decoder; without FFmpeg the constructor declines the movie
///     with the sentence every other FFmpeg-backed feature states. The pixels come from
///     <see cref="Mpeg2ColorConverter" />.
/// </remarks>
internal sealed class Mpeg2VideoDecoder : IDisposable
{
    private readonly Mpeg2VideoFile _file;
    private readonly string _ffmpegPath;
    private readonly byte[] _planar;
    private readonly byte[] _rgba;
    private FfmpegPictureReader? _reader;
    private bool _disposed;

    /// <summary>Prepares a decoder; no process starts before the first frame is asked for.</summary>
    /// <param name="file">The indexed stream.</param>
    /// <exception cref="NotSupportedException">FFmpeg is not installed.</exception>
    internal Mpeg2VideoDecoder(Mpeg2VideoFile file)
        : this(file, FfmpegLocator.FfmpegPath)
    {
    }

    /// <summary>Prepares a decoder over a stated FFmpeg program.</summary>
    /// <param name="file">The indexed stream.</param>
    /// <param name="ffmpegPath">The program, or null when there is none.</param>
    /// <exception cref="NotSupportedException">There is no program.</exception>
    internal Mpeg2VideoDecoder(Mpeg2VideoFile file, string? ffmpegPath)
    {
        ArgumentNullException.ThrowIfNull(file);
        _file = file;
        _ffmpegPath = ffmpegPath ?? throw new NotSupportedException(
            $"'{file.Name}' is MPEG-2 video, which plays through FFmpeg: {FfmpegRunner.MissingFfmpegMessage}");
        _planar = new byte[Mpeg2ColorConverter.PlanarBytes(file.Width, file.Height)];
        _rgba = new byte[checked(file.Width * file.Height * 4)];
    }

    /// <summary>Decodes a frame.</summary>
    /// <param name="frame">A frame below the stream's count.</param>
    /// <param name="cancellationToken">
    ///     Cancels between and during pictures; the next call then starts again at the frame's segment.
    /// </param>
    /// <returns>Opaque RGBA at the stored size, borrowed until the next call.</returns>
    internal ReadOnlyMemory<byte> DecodeFrameRgba(int frame, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, _file.FrameCount);
        try
        {
            Seek(frame, cancellationToken);
            ReaderAt(frame).Read(_planar, cancellationToken);
        }
        catch
        {
            // A canceled or failed read leaves the process ended or out of step; the next frame starts a new one.
            Reset();
            throw;
        }

        Mpeg2ColorConverter.ToRgba(_planar, _file.Width, _file.Height, _rgba);
        return _rgba;
    }

    /// <summary>Brings the process to a frame without converting it, so the next decode of it is one read.</summary>
    /// <param name="frame">A frame below the stream's count.</param>
    /// <param name="cancellationToken">Cancels between and during pictures.</param>
    internal void Seek(int frame, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        try
        {
            var reader = ReaderAt(frame);
            while (reader.NextFrame < frame)
            {
                reader.Read(_planar, cancellationToken);
            }
        }
        catch
        {
            Reset();
            throw;
        }
    }

    /// <summary>Ends the running process; the next frame starts a new one at its segment.</summary>
    internal void Reset()
    {
        _reader?.Dispose();
        _reader = null;
    }

    /// <summary>Ends the running process and refuses further frames.</summary>
    public void Dispose()
    {
        _disposed = true;
        Reset();
    }

    /// <summary>
    ///     The running process when it can reach the frame by reading on within the frame's segment, else a new one
    ///     started at that segment.
    /// </summary>
    private FfmpegPictureReader ReaderAt(int frame)
    {
        var segment = _file.SegmentOf(frame);
        if (_reader is { } running && running.NextFrame <= frame && running.NextFrame >= segment.FirstFrame)
        {
            return running;
        }

        Reset();
        _reader = Mpeg2FrameReader.Start(_ffmpegPath, _file.DataFrom(segment), segment.FirstFrame);
        return _reader;
    }
}
