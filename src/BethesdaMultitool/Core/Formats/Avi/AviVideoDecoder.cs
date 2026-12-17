using BethesdaMultitool.Core.Media;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Avi;

/// <summary>
///     Renders any frame of an <see cref="AviFile" /> through FFmpeg: forward reads continue one process, and a jump
///     starts a new one at the key picture before the frame's picture, from a file made of the stored header and the
///     video chunks from there on (<see cref="AviFile.InputFrom" />).
/// </summary>
/// <remarks>
///     FFmpeg decodes the pictures (Indeo 3 and Cinepak in Daggerfall's trailers), so BMT owns no AVI codec; without
///     FFmpeg the constructor declines the movie with the sentence every other FFmpeg-backed feature states. The pixels
///     are FFmpeg's <c>rgba</c> output: Cinepak decodes to RGB, and Indeo 3's 4:1:0 YUV goes through FFmpeg's default
///     conversion; the Indeo codec's own conversion under Video for Windows has not been measured. A frame that holds
///     no picture shows the one before it, which is read once.
/// </remarks>
internal sealed class AviVideoDecoder : IDisposable
{
    private readonly AviFile _file;
    private readonly string _ffmpegPath;
    private readonly byte[] _rgba;
    private FfmpegPictureReader? _reader;

    /// <summary>The picture <see cref="_rgba" /> holds, or -1.</summary>
    private int _held = -1;

    private bool _disposed;

    /// <summary>Prepares a decoder; no process starts before the first frame is asked for.</summary>
    /// <param name="file">The indexed file.</param>
    /// <exception cref="NotSupportedException">FFmpeg is not installed.</exception>
    internal AviVideoDecoder(AviFile file)
        : this(file, FfmpegLocator.FfmpegPath)
    {
    }

    /// <summary>Prepares a decoder over a stated FFmpeg program.</summary>
    /// <param name="file">The indexed file.</param>
    /// <param name="ffmpegPath">The program, or null when there is none.</param>
    /// <exception cref="NotSupportedException">There is no program.</exception>
    internal AviVideoDecoder(AviFile file, string? ffmpegPath)
    {
        ArgumentNullException.ThrowIfNull(file);
        _file = file;
        _ffmpegPath = ffmpegPath ?? throw new NotSupportedException(
            $"'{file.Name}' is an AVI movie, which plays through FFmpeg: {FfmpegRunner.MissingFfmpegMessage}");
        _rgba = new byte[checked(file.Video.Width * file.Video.Height * 4)];
    }

    /// <summary>Decodes a frame.</summary>
    /// <param name="frame">A frame below the file's count.</param>
    /// <param name="cancellationToken">
    ///     Cancels between and during pictures; the next call then starts again at a key picture.
    /// </param>
    /// <returns>RGBA at the stored size, borrowed until the next call.</returns>
    internal ReadOnlyMemory<byte> DecodeFrameRgba(int frame, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var picture = _file.PictureOf(frame);
        if (picture == _held)
        {
            return _rgba;
        }

        try
        {
            Seek(frame, cancellationToken);
            ReaderAt(picture).Read(_rgba, cancellationToken);
            _held = picture;
        }
        catch
        {
            // A canceled or failed read leaves the process ended or out of step; the next frame starts a new one.
            Reset();
            throw;
        }

        return _rgba;
    }

    /// <summary>
    ///     Brings the process to a frame's picture without reading it, so the next decode of that frame is one read.
    /// </summary>
    /// <param name="frame">A frame below the file's count.</param>
    /// <param name="cancellationToken">Cancels between and during pictures.</param>
    internal void Seek(int frame, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var picture = _file.PictureOf(frame);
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

    /// <summary>Ends the running process; the next frame starts a new one at a key picture.</summary>
    internal void Reset()
    {
        _reader?.Dispose();
        _reader = null;
        _held = -1;
    }

    /// <summary>Ends the running process and refuses further frames.</summary>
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
        _reader = FfmpegPictureReader.Start(_ffmpegPath, "avi", "rgba", _file.InputFrom(key), key, "picture");
        return _reader;
    }
}
