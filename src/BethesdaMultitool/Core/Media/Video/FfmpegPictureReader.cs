using System.ComponentModel;
using System.Diagnostics;

namespace BethesdaMultitool.Core.Media.Video;

/// <summary>
///     One FFmpeg process decoding a movie's first video stream from memory, read one picture at a time in display
///     order, in the pixel format the caller names.
/// </summary>
/// <remarks>
///     The input goes in through the process's input and the pictures come out through its output, so nothing is
///     written to disk and nothing is decoded ahead of the reader beyond what the pipes hold: a reader that stops
///     reading stops the process. FFmpeg gets no timing to apply (<c>-fps_mode passthrough</c>), so it neither repeats
///     nor drops a picture: one coded picture is one picture read. The process belongs to this object and ends with
///     it. MPEG-2 video streams (<c>Mpeg2FrameReader</c>), AVI files (<c>AviVideoDecoder</c>) and the H.264 streams of
///     MP4 files (<c>Mp4VideoDecoder</c>) are read through it.
/// </remarks>
internal sealed class FfmpegPictureReader : IDisposable
{
    private const int FeedChunkBytes = 1 << 16;

    /// <summary>
    ///     How long one picture may take. FFmpeg decodes hundreds of these pictures a second; this ends a hang.
    /// </summary>
    private static readonly TimeSpan FrameTimeout = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(2);

    private readonly Process _process;
    private readonly Stream _pictures;
    private readonly Task _feed;
    private readonly Task<string> _errors;
    private readonly string _unit;
    private bool _disposed;

    private FfmpegPictureReader(Process process, IReadOnlyList<ReadOnlyMemory<byte>> input, int firstPicture,
        string unit)
    {
        _process = process;
        _unit = unit;
        NextFrame = firstPicture;
        _pictures = process.StandardOutput.BaseStream;
        _errors = process.StandardError.ReadToEndAsync();

        // The writer waits whenever FFmpeg does, for as long as the player is paused, so it gets a thread of its own.
        var stream = process.StandardInput.BaseStream;
        _feed = Task.Factory.StartNew(() => Feed(stream, input), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>The picture index the next <see cref="Read" /> returns.</summary>
    internal int NextFrame { get; private set; }

    /// <summary>Starts decoding.</summary>
    /// <param name="ffmpegPath">The FFmpeg program.</param>
    /// <param name="inputFormat">FFmpeg's name of the input's format, such as <c>mpegvideo</c> or <c>avi</c>.</param>
    /// <param name="pixelFormat">FFmpeg's name of the pictures' pixel format, such as <c>rgba</c>.</param>
    /// <param name="input">The input, in pieces written one after another; retained until the process ends.</param>
    /// <param name="firstPicture">The picture index of the input's first picture.</param>
    /// <param name="unit">
    ///     What the caller's index counts, named in a failure: <c>frame</c> for MPEG-2, whose frames are its pictures,
    ///     <c>picture</c> for AVI, whose frames may repeat one, and for MP4.
    /// </param>
    /// <returns>The reader, before its first picture.</returns>
    /// <exception cref="IOException">The process cannot be started.</exception>
    internal static FfmpegPictureReader Start(string ffmpegPath, string inputFormat, string pixelFormat,
        IReadOnlyList<ReadOnlyMemory<byte>> input, int firstPicture, string unit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ffmpegPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(inputFormat);
        ArgumentException.ThrowIfNullOrWhiteSpace(pixelFormat);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(unit);
        var start = new ProcessStartInfo(ffmpegPath)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        string[] arguments =
        [
            "-hide_banner", "-v", "error", "-threads", "1", "-f", inputFormat, "-i", "pipe:0", "-map", "0:v:0",
            "-fps_mode", "passthrough", "-f", "rawvideo", "-pix_fmt", pixelFormat, "pipe:1"
        ];
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = start };
        try
        {
            process.Start();
            return new FfmpegPictureReader(process, input, firstPicture, unit);
        }
        catch (Exception failure) when (failure is Win32Exception or InvalidOperationException)
        {
            process.Dispose();
            throw new IOException("FFmpeg could not be started: " + failure.Message, failure);
        }
    }

    /// <summary>Reads the next picture whole.</summary>
    /// <param name="picture">The destination, one picture in the reader's pixel format without row padding.</param>
    /// <param name="cancellationToken">
    ///     Cancels the wait by ending the process, so a canceled reader must be replaced, never read again.
    /// </param>
    /// <exception cref="InvalidDataException">FFmpeg ended before the picture was complete.</exception>
    /// <exception cref="IOException">The picture did not arrive in time.</exception>
    internal void Read(Span<byte> picture, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(FrameTimeout);
        int read;
        using (limit.Token.UnsafeRegister(static state => Kill((Process)state!), _process))
        {
            read = ReadWhole(picture);
        }

        if (read == picture.Length)
        {
            NextFrame++;
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (limit.IsCancellationRequested)
        {
            throw new IOException(
                $"FFmpeg delivered no {_unit} {NextFrame} within {FrameTimeout.TotalSeconds:F0} seconds.");
        }

        throw new InvalidDataException($"FFmpeg ended before {_unit} {NextFrame}: {ErrorText()}");
    }

    /// <summary>Ends the process and releases its pipes.</summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Kill(_process);
        try
        {
            // The killed process closes both pipes, which ends the writer; a writer still waiting is left to the pipe.
            Task.WaitAll([_feed, _errors], ExitTimeout);
        }
        catch (AggregateException)
        {
            // The pipes broke because the process was ended; there is nothing left to report.
        }

        _process.Dispose();
    }

    /// <summary>Writes the input in pieces and closes it, so FFmpeg sees its end.</summary>
    private static void Feed(Stream stream, IReadOnlyList<ReadOnlyMemory<byte>> input)
    {
        try
        {
            using (stream)
            {
                foreach (var piece in input)
                {
                    for (var at = 0; at < piece.Length; at += FeedChunkBytes)
                    {
                        stream.Write(piece.Span.Slice(at, Math.Min(FeedChunkBytes, piece.Length - at)));
                    }
                }
            }
        }
        catch (Exception failure) when (failure is IOException or ObjectDisposedException)
        {
            // FFmpeg ended first: the reader sees the end of its output and reports what FFmpeg said.
        }
    }

    /// <summary>Ends the process and what it started; one that already ended is left alone.</summary>
    private static void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception failure) when (failure is InvalidOperationException or Win32Exception or NotSupportedException
                                            or AggregateException)
        {
            // It ended between the test and the call, or Windows is already ending it.
        }
    }

    /// <summary>Fills the buffer or stops at the end of the output.</summary>
    private int ReadWhole(Span<byte> picture)
    {
        var total = 0;
        try
        {
            while (total < picture.Length)
            {
                var read = _pictures.Read(picture[total..]);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }
        }
        catch (IOException)
        {
            // A process ended in the middle of a write breaks its pipe; the count already says the picture is short.
        }

        return total;
    }

    /// <summary>What FFmpeg wrote to its error output, once it has ended.</summary>
    private string ErrorText()
    {
        try
        {
            return _errors.Wait(ExitTimeout) && _errors.Result.Trim() is { Length: > 0 } text
                ? text
                : "it stated no error.";
        }
        catch (AggregateException)
        {
            return "its error output broke off.";
        }
    }
}
