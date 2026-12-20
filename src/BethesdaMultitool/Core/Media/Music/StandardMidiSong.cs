using System.Buffers.Binary;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Audio;
using MeltySynth;

namespace BethesdaMultitool.Core.Media.Music;

/// <summary>A Standard MIDI sequence using metrical time, as shipped in the Chinese Oblivion Mobile releases.</summary>
internal sealed class StandardMidiSong
{
    private const int WaveHeaderBytes = 44;
    private const int BytesPerFrame = sizeof(short) * GmRenderer.Channels;

    private readonly MidiFile _sequence;

    private StandardMidiSong(MidiFile sequence, ushort format, ushort tracks, ushort division)
    {
        _sequence = sequence;
        Format = format;
        Tracks = tracks;
        TicksPerQuarterNote = division;
    }

    public ushort Format { get; }
    public ushort Tracks { get; }
    public ushort TicksPerQuarterNote { get; }
    public TimeSpan Duration => _sequence.Length;

    public static bool IsMidi(ReadOnlySpan<byte> bytes) => bytes.StartsWith("MThd"u8);

    public static StandardMidiSong Read(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var data = bytes.AsSpan();
        if (!IsMidi(data) || data.Length < 14 || BinaryPrimitives.ReadUInt32BigEndian(data[4..]) != 6)
            throw new InvalidDataException("Invalid Standard MIDI header.");
        var format = BinaryPrimitives.ReadUInt16BigEndian(data[8..]);
        var tracks = BinaryPrimitives.ReadUInt16BigEndian(data[10..]);
        var division = BinaryPrimitives.ReadUInt16BigEndian(data[12..]);
        if (format > 1 || tracks == 0 || (format == 0 && tracks != 1) || division is 0 or >= 0x8000)
            throw new InvalidDataException("Expected a format 0 or 1 MIDI sequence with a metrical time division.");

        var rest = data[14..];
        for (var index = 0; index < tracks; index++)
        {
            if (rest.Length < 8 || !rest.StartsWith("MTrk"u8))
                throw new InvalidDataException("Missing Standard MIDI track header.");
            var size = BinaryPrimitives.ReadUInt32BigEndian(rest[4..]);
            if (size == 0 || size > rest.Length - 8)
                throw new InvalidDataException("Invalid Standard MIDI track length.");
            rest = rest[(8 + (int)size)..];
        }
        if (!rest.IsEmpty)
            throw new InvalidDataException("Unexpected bytes after the declared Standard MIDI tracks.");

        using var input = new MemoryStream(bytes, writable: false);
        return new StandardMidiSong(new MidiFile(input), format, tracks, division);
    }

    public static SoundFont LoadSoundFont(GeneralMidiBank bank)
    {
        ArgumentNullException.ThrowIfNull(bank);
        using var stream = bank.OpenRead();
        return new SoundFont(stream);
    }

    /// <summary>Renders a bounded preview with the same PCM and release as the command-line export.</summary>
    public byte[] RenderPreview(Lazy<SoundFont> bank, int maxWaveBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var frames = RenderedFrames;
        var waveBytes = WaveHeaderBytes + frames * BytesPerFrame;
        if (frames < 0 || waveBytes > maxWaveBytes)
        {
            throw new NotSupportedException($"The rendered MIDI exceeds the {maxWaveBytes / (1024 * 1024)} MiB preview limit.");
        }

        var wave = new byte[(int)waveBytes];
        using var output = new MemoryStream(wave, writable: true);
        WriteWave(output, bank, frames, token);
        return wave;
    }

    private long RenderedFrames => (long)Math.Ceiling((Duration.TotalSeconds + 1) * GmRenderer.SampleRate);

    /// <summary>Play once through the shared General MIDI bank with the same one-second release as Assets extraction.</summary>
    public void WriteWave(Stream output, Lazy<SoundFont> bank, CancellationToken token)
        => WriteWave(output, bank, RenderedFrames, token);

    private void WriteWave(Stream output, Lazy<SoundFont> bank, long remaining, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(bank);
        token.ThrowIfCancellationRequested();
        const int rate = GmRenderer.SampleRate;
        if (remaining < 0 || remaining > (uint.MaxValue - 36L) / BytesPerFrame)
            throw new InvalidDataException("The rendered MIDI exceeds the stereo PCM RIFF size limit.");
        var header = WavWriter.BuildPcm([], rate, 16, GmRenderer.Channels);
        var size = (uint)(remaining * BytesPerFrame);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), size + 36);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(40), size);
        var sequencer = new MidiFileSequencer(new Synthesizer(bank.Value, rate));
        sequencer.Play(_sequence, loop: false);
        output.Write(header);
        var samples = new short[8192];
        while (remaining > 0)
        {
            token.ThrowIfCancellationRequested();
            var count = (int)Math.Min(remaining, samples.Length / 2);
            var block = samples.AsSpan(0, 2 * count);
            sequencer.RenderInterleavedInt16(block);
            if (!BitConverter.IsLittleEndian)
                BinaryPrimitives.ReverseEndianness(block, block);
            output.Write(MemoryMarshal.AsBytes(block));
            remaining -= count;
        }
    }
}
