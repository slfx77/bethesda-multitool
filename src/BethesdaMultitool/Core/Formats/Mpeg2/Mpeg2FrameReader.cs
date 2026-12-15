using System.ComponentModel;
using System.Diagnostics;

namespace BethesdaMultitool.Core.Formats.Mpeg2;

/// <summary>
///     One FFmpeg process decoding an MPEG-2 video elementary stream from memory, read one planar 4:2:0 picture at a
///     time in display order.
/// </summary>
/// <remarks>
///     The stream goes in through the process's input and the pictures come out through its output, so nothing is
///     written to disk and nothing is decoded ahead of the reader beyond what the pipes hold: a reader that stops
///     reading stops the process. FFmpeg gets no timing to apply (<c>-fps_mode passthrough</c>), so it neither repeats
///     nor drops a picture. The process belongs to this object and ends with it.
/// </remarks>
internal sealed class Mpeg2FrameReader : IDisposable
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
    private bool _disposed;

    private Mpeg2FrameReader(Process process, ReadOnlyMemory<byte> stream, int firstFrame)
    {
        _process = process;
        NextFrame = firstFrame;
        _pictures = process.StandardOutput.BaseStream;
        _errors = process.StandardError.ReadToEndAsync();

        // The writer waits whenever FFmpeg does, for as long as the player is paused, so it gets a thread of its own.
        var input = process.StandardInput.BaseStream;
        _feed = Task.Factory.StartNew(() => Feed(input, stream), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    /// <summary>The frame index the next <see cref="Read" /> returns.</summary>
    internal int NextFrame { get; private set; }

    /// <summary>Starts decoding at a segment.</summary>
    /// <param name="ffmpegPath">The FFmpeg program.</param>
    /// <param name="stream">The stream from a segment's sequence header on.</param>
    /// <param name="firstFrame">The frame index of that segment's first picture.</param>
    /// <returns>The reader, before its first picture.</returns>
    /// <exception cref="IOException">The process cannot be started.</exception>
    internal static Mpeg2FrameReader Start(string ffmpegPath, ReadOnlyMemory<byte> stream, int firstFrame)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ffmpegPath);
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
            "-hide_banner", "-v", "error", "-threads", "1", "-f", "mpegvideo", "-i", "pipe:0", "-map", "0:v:0",
            "-fps_mode", "passthrough", "-f", "rawvideo", "-pix_fmt", "yuv420p", "pipe:1"
        ];
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        var process = new Process { StartInfo = start };
        try
        {
            process.Start();
            return new Mpeg2FrameReader(process, stream, firstFrame);
        }
        catch (Exception failure) when (failure is Win32Exception or InvalidOperationException)
        {
            process.Dispose();
            throw new IOException("FFmpeg could not be started: " + failure.Message, failure);
        }
    }

    /// <summary>Reads the next picture whole.</summary>
    /// <param name="planar">The destination, one 4:2:0 picture without row padding.</param>
    /// <param name="cancellationToken">
    ///     Cancels the wait by ending the process, so a canceled reader must be replaced, never read again.
    /// </param>
    /// <exception cref="InvalidDataException">FFmpeg ended before the picture was complete.</exception>
    /// <exception cref="IOException">The picture did not arrive in time.</exception>
    internal void Read(Span<byte> planar, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(FrameTimeout);
        int read;
        using (limit.Token.UnsafeRegister(static state => Kill((Process)state!), _process))
        {
            read = ReadWhole(planar);
        }

        if (read == planar.Length)
        {
            NextFrame++;
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (limit.IsCancellationRequested)
        {
            throw new IOException(
                $"FFmpeg delivered no frame {NextFrame} within {FrameTimeout.TotalSeconds:F0} seconds.");
        }

        throw new InvalidDataException($"FFmpeg ended before frame {NextFrame}: {ErrorText()}");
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

    /// <summary>Writes the stream in pieces and closes the input, so FFmpeg sees its end.</summary>
    private static void Feed(Stream input, ReadOnlyMemory<byte> stream)
    {
        try
        {
            using (input)
            {
                for (var at = 0; at < stream.Length; at += FeedChunkBytes)
                {
                    input.Write(stream.Span.Slice(at, Math.Min(FeedChunkBytes, stream.Length - at)));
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
    private int ReadWhole(Span<byte> planar)
    {
        var total = 0;
        try
        {
            while (total < planar.Length)
            {
                var read = _pictures.Read(planar[total..]);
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
