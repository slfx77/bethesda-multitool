using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Mp4;

/// <summary>
///     Renders any picture of an <see cref="Mp4File" /> through FFmpeg: forward reads continue one process, and a jump
///     starts a new one at the key picture before the picture, from the H.264 stream from there on
///     (<see cref="Mp4File.InputFrom" />).
/// </summary>
/// <remarks>
///     FFmpeg decodes the pictures and returns them in display order, so BMT owns no H.264 decoder; without FFmpeg the
///     constructor declines the movie with the sentence every other FFmpeg-backed feature states. The pixels are
///     FFmpeg's <c>rgba</c> output, converted from the stream's YUV by FFmpeg's default conversion.
/// </remarks>
internal sealed class Mp4VideoDecoder : IDisposable
{
    private readonly Mp4File _file;
    private readonly string _ffmpegPath;
    private readonly byte[] _rgba;
    private FfmpegPictureReader? _reader;

    /// <summary>The picture <see cref="_rgba" /> holds, or -1.</summary>
    private int _held = -1;

    private bool _disposed;

    /// <summary>Prepares a decoder; no process starts before the first picture is asked for.</summary>
    /// <param name="file">The indexed file.</param>
    /// <exception cref="NotSupportedException">FFmpeg is not installed.</exception>
    internal Mp4VideoDecoder(Mp4File file)
        : this(file, FfmpegLocator.FfmpegPath)
    {
    }

    /// <summary>Prepares a decoder over a stated FFmpeg program.</summary>
    /// <param name="file">The indexed file.</param>
    /// <param name="ffmpegPath">The program, or null when there is none.</param>
    /// <exception cref="NotSupportedException">There is no program.</exception>
    internal Mp4VideoDecoder(Mp4File file, string? ffmpegPath)
    {
        ArgumentNullException.ThrowIfNull(file);
        _file = file;
        _ffmpegPath = ffmpegPath ?? throw new NotSupportedException(
            $"'{file.Name}' is an MP4 movie, which plays through FFmpeg: {FfmpegRunner.MissingFfmpegMessage}");
        _rgba = new byte[checked(file.Video.Width * file.Video.Height * 4)];
    }

    /// <summary>Decodes a picture.</summary>
    /// <param name="picture">A picture below the file's count.</param>
    /// <param name="cancellationToken">
    ///     Cancels between and during pictures; the next call then starts again at a key picture.
    /// </param>
    /// <returns>RGBA at the stored size, borrowed until the next call.</returns>
    internal ReadOnlyMemory<byte> DecodeFrameRgba(int picture, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(picture);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(picture, _file.PictureCount);
        if (picture == _held)
        {
            return _rgba;
        }

        try
        {
            Seek(picture, cancellationToken);
            ReaderAt(picture).Read(_rgba, cancellationToken);
            _held = picture;
        }
        catch
        {
            // A canceled or failed read leaves the process ended or out of step; the next picture starts a new one.
            Reset();
            throw;
        }

        return _rgba;
    }

    /// <summary>Brings the process to a picture without reading it, so the next decode of it is one read.</summary>
    /// <param name="picture">A picture below the file's count.</param>
    /// <param name="cancellationToken">Cancels between and during pictures.</param>
    internal void Seek(int picture, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(picture);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(picture, _file.PictureCount);
        if (picture == _held)
        {
            return;
        }

        try
        {
            var reader = ReaderAt(picture);
            while (reader.NextFrame < picture)
            {
                _held = -1;
                reader.Read(_rgba, cancellationToken);
                _held = reader.NextFrame - 1;
            }
        }
        catch
        {
            Reset();
            throw;
        }
    }

    /// <summary>Ends the running process; the next picture starts a new one at a key picture.</summary>
    internal void Reset()
    {
        _reader?.Dispose();
        _reader = null;
        _held = -1;
    }

    /// <summary>Ends the running process and refuses further pictures.</summary>
    public void Dispose()
    {
        _disposed = true;
        Reset();
    }

    /// <summary>
    ///     The running process when reading on reaches the picture no later than a new one would, else a new one
    ///     started at the key picture before it.
    /// </summary>
    private FfmpegPictureReader ReaderAt(int picture)
    {
        var key = _file.KeyPictureAtOrBefore(picture);
        if (_reader is { } running && running.NextFrame <= picture && running.NextFrame >= key)
        {
            return running;
        }

        _reader?.Dispose();
        _reader = FfmpegPictureReader.Start(_ffmpegPath, "h264", "rgba", _file.InputFrom(key), key, "picture");
        return _reader;
    }
}
