using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>A render's WAV sample format.</summary>
internal enum MusicSampleFormat
{
    /// <summary>16-bit integer PCM: each sample rounded (to even at a tie, no dither) and clipped, the clips counted.</summary>
    Pcm16,

    /// <summary>32-bit IEEE float: the samples as rendered, nothing clipped (<c>--float</c>).</summary>
    Float32
}

/// <summary>
///     Writes a render as a stereo RIFF/WAVE file while it is rendered (<see cref="IGmRenderSink" />), to a seekable
///     stream whose header it completes at the end (<see cref="Complete" />). <see cref="MusicSampleFormat.Pcm16" />
///     writes the canonical 44-byte header <see cref="WavWriter" /> writes (format 1), the form the Assets preview's
///     converted-PCM route plays: a sample s becomes round(s x 32,768), half to even, clipped to -32,768..32,767, each
///     clip counted (<see cref="ClippedSamples" />). <see cref="MusicSampleFormat.Float32" /> writes WAVE_FORMAT_IEEE_FLOAT
///     (format 3) with an 18-byte fmt chunk and a fact chunk, the samples unchanged; a sample beyond full scale is
///     counted (<see cref="SamplesBeyondFullScale" />) and kept. Nothing is normalized or dithered, so two runs write
///     the same bytes.
/// </summary>
internal sealed class MusicWaveWriter : IGmRenderSink
{
    /// <summary>The PCM header: RIFF, WAVE, a 16-byte fmt chunk and the data chunk's header.</summary>
    public const int Pcm16HeaderLength = WavWriter.HeaderLength;

    /// <summary>The float header: RIFF, WAVE, an 18-byte fmt chunk, a fact chunk and the data chunk's header.</summary>
    public const int Float32HeaderLength = 58;

    private const ushort FormatIeeeFloat = 3;
    private const double PcmScale = 32_768;

    private readonly Stream _output;
    private readonly MusicSampleFormat _format;
    private readonly int _sampleRate;
    private readonly long _start;
    private byte[] _buffer = [];
    private bool _completed;

    /// <summary>Writes the header (its sizes completed by <see cref="Complete" />) at the stream's position.</summary>
    /// <param name="output">A writable, seekable stream; the writer does not dispose it.</param>
    /// <param name="format">The sample format.</param>
    /// <param name="sampleRate">The rate (Hz).</param>
    /// <exception cref="ArgumentException">The stream cannot be written or cannot seek.</exception>
    public MusicWaveWriter(Stream output, MusicSampleFormat format, int sampleRate = GmRenderer.SampleRate)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sampleRate);
        if (!output.CanWrite || !output.CanSeek)
        {
            throw new ArgumentException("A WAV file is written to a writable, seekable stream.", nameof(output));
        }

        _output = output;
        _format = format;
        _sampleRate = sampleRate;
        _start = output.Position;
        output.Write(Header(0));
    }

    /// <summary>The frames written.</summary>
    public long Frames { get; private set; }

    /// <summary>16-bit PCM: samples clipped to the 16-bit range (0 for float).</summary>
    public long ClippedSamples { get; private set; }

    /// <summary>Float: samples whose magnitude is above 1, written as they are (0 for 16-bit PCM).</summary>
    public long SamplesBeyondFullScale { get; private set; }

    /// <summary>The format's header length.</summary>
    public int HeaderLength => _format == MusicSampleFormat.Pcm16 ? Pcm16HeaderLength : Float32HeaderLength;

    /// <summary>The bytes one stereo frame takes.</summary>
    public int BytesPerFrame => _format == MusicSampleFormat.Pcm16 ? 4 : 8;

    /// <summary>The most frames a WAV of <paramref name="format" /> holds: its RIFF size is an unsigned 32-bit field.</summary>
    /// <param name="format">The sample format.</param>
    /// <returns>The frame count.</returns>
    public static long MaximumFrames(MusicSampleFormat format)
    {
        var header = format == MusicSampleFormat.Pcm16 ? Pcm16HeaderLength : Float32HeaderLength;
        var frame = format == MusicSampleFormat.Pcm16 ? 4 : 8;
        return (uint.MaxValue - (header - 8L)) / frame;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The file is complete, or it would pass its format's size limit.</exception>
    public void Write(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
    {
        if (left.Length != right.Length)
        {
            throw new ArgumentException("The left and right channels hold the same number of frames.", nameof(right));
        }

        if (_completed)
        {
            throw new InvalidOperationException("The WAV file is already complete.");
        }

        if (Frames + left.Length > MaximumFrames(_format))
        {
            throw new InvalidOperationException(
                $"A {_format} WAV holds at most {MaximumFrames(_format):N0} frames (its RIFF size is a 32-bit field).");
        }

        var length = left.Length * BytesPerFrame;
        if (_buffer.Length < length)
        {
            _buffer = new byte[length];
        }

        var bytes = _buffer.AsSpan(0, length);
        for (var i = 0; i < left.Length; i++)
        {
            if (_format == MusicSampleFormat.Pcm16)
            {
                BinaryPrimitives.WriteInt16LittleEndian(bytes[(i * 4)..], Quantize(left[i]));
                BinaryPrimitives.WriteInt16LittleEndian(bytes[((i * 4) + 2)..], Quantize(right[i]));
            }
            else
            {
                BinaryPrimitives.WriteSingleLittleEndian(bytes[(i * 8)..], Keep(left[i]));
                BinaryPrimitives.WriteSingleLittleEndian(bytes[((i * 8) + 4)..], Keep(right[i]));
            }
        }

        _output.Write(bytes);
        Frames += left.Length;
    }

    /// <summary>Writes the header's sizes and leaves the stream at the file's end.</summary>
    public void Complete()
    {
        if (_completed)
        {
            return;
        }

        var end = _output.Position;
        _output.Position = _start;
        _output.Write(Header(Frames));
        _output.Position = end;
        _output.Flush();
        _completed = true;
    }

    private short Quantize(float sample)
    {
        var value = Math.Round(sample * PcmScale, MidpointRounding.ToEven);
        if (value > short.MaxValue)
        {
            ClippedSamples++;
            return short.MaxValue;
        }

        if (value < short.MinValue)
        {
            ClippedSamples++;
            return short.MinValue;
        }

        return (short)value;
    }

    private float Keep(float sample)
    {
        if (Math.Abs(sample) > 1)
        {
            SamplesBeyondFullScale++;
        }

        return sample;
    }

    private byte[] Header(long frames)
    {
        var data = checked((uint)(frames * BytesPerFrame));
        if (_format == MusicSampleFormat.Pcm16)
        {
            var header = WavWriter.BuildPcm(ReadOnlySpan<byte>.Empty, _sampleRate, 16, GmRenderer.Channels);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), checked(Pcm16HeaderLength - 8 + data));
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), data);
            return header;
        }

        var span = new byte[Float32HeaderLength];
        "RIFF"u8.CopyTo(span);
        BinaryPrimitives.WriteUInt32LittleEndian(span.AsSpan(4), checked(Float32HeaderLength - 8 + data));
        "WAVEfmt "u8.CopyTo(span.AsSpan(8));
        BinaryPrimitives.WriteUInt32LittleEndian(span.AsSpan(16), 18);
        BinaryPrimitives.WriteUInt16LittleEndian(span.AsSpan(20), FormatIeeeFloat);
        BinaryPrimitives.WriteUInt16LittleEndian(span.AsSpan(22), GmRenderer.Channels);
        BinaryPrimitives.WriteUInt32LittleEndian(span.AsSpan(24), (uint)_sampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(span.AsSpan(28), (uint)(_sampleRate * 8));
        BinaryPrimitives.WriteUInt16LittleEndian(span.AsSpan(32), 8);
        BinaryPrimitives.WriteUInt16LittleEndian(span.AsSpan(34), 32);
        BinaryPrimitives.WriteUInt16LittleEndian(span.AsSpan(36), 0);
        "fact"u8.CopyTo(span.AsSpan(38));
        BinaryPrimitives.WriteUInt32LittleEndian(span.AsSpan(42), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(span.AsSpan(46), checked((uint)frames));
        "data"u8.CopyTo(span.AsSpan(50));
        BinaryPrimitives.WriteUInt32LittleEndian(span.AsSpan(54), data);
        return span;
    }
}
