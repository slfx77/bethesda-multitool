using Slfx77.Multitool.Media.Audio;

namespace BethesdaMultitool.Core.Formats.Audio;

/// <summary>
///     What an Advanced Systems Format file (Windows Media Audio, <c>.wma</c>) declares about its audio, for
///     <c>audio info</c>. Shared's <see cref="AsfAudioContainerReader" /> admits the file (the header objects, the
///     file properties, an audio stream, the data object that matches them) and gives its duration (play duration less
///     preroll), length and first audio stream's literal base format: codec tag, channels, rate, average byte rate,
///     block align and bits. This adapter retains CLI names and numeric widths without walking the header again.
///     <para>
///         BMT decodes no ASF. Windows Media Foundation does, in the Assets pane, once the prepared file carries the
///         .wma name <see cref="AudioContainerFormat" /> gives these bytes; the cross-platform CLI has no WMA decoder.
///         The Morrowind Xbox discs store their 18 music tracks so (Data Files\Music on both discs): codec 0x0161 (WMA
///         version 2), stereo, 44,100 Hz, at 96,000 (6), 128,000 (11) or 160,000 (1) bits a second. Morrowind
///         Title.wma declares 114.380 s; Media Foundation decodes it to 5,036,032 frames (114.196 s).
///     </para>
/// </summary>
internal sealed class AsfAudioHeader
{
    private AsfAudioHeader(string name, AsfAudioContainerInfo container)
    {
        var format = container.FirstAudioStream;
        Name = name;
        FormatTag = format.FormatTag;
        Channels = format.Channels;
        SampleRate = format.SampleRate;
        AverageBytesPerSecond = format.AverageBytesPerSecond;
        BlockAlign = format.BlockAlign;
        BitsPerSample = format.BitsPerSample;
        DurationSeconds = container.DurationSeconds;
        TotalLength = container.TotalLength;
    }

    /// <summary>The ASF header object's GUID, 75B22630-668E-11CF-A6D9-00AA0062CE6C, as stored.</summary>
    public static ReadOnlySpan<byte> HeaderObjectId =>
        [0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11, 0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C];

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    /// <summary>The WAVEFORMATEX format tag: 0x0161 is WMA version 2.</summary>
    public int FormatTag { get; }

    /// <summary>Channel count.</summary>
    public int Channels { get; }

    /// <summary>Sample rate in Hz.</summary>
    public long SampleRate { get; }

    /// <summary>The average byte rate the format declares.</summary>
    public long AverageBytesPerSecond { get; }

    /// <summary>The bit rate: eight times <see cref="AverageBytesPerSecond" />.</summary>
    public long BitRate => AverageBytesPerSecond * 8;

    /// <summary>The block align the format declares (one codec packet for WMA).</summary>
    public int BlockAlign { get; }

    /// <summary>The bits per sample the format declares.</summary>
    public int BitsPerSample { get; }

    /// <summary>Play duration less preroll, in seconds, as Shared reads it; null when the file declares none.</summary>
    public double? DurationSeconds { get; }

    /// <summary>The file's length in bytes, as Shared verified it.</summary>
    public long TotalLength { get; }

    /// <summary>True when the bytes open with the ASF header object's GUID.</summary>
    public static bool IsAsf(ReadOnlySpan<byte> bytes)
    {
        return bytes.StartsWith(HeaderObjectId);
    }

    /// <summary>Admits the file through Shared and reads its first audio stream's format.</summary>
    /// <exception cref="InvalidDataException">Shared does not admit the bytes as ASF audio.</exception>
    public static AsfAudioHeader Read(byte[] bytes, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(name);
        using var stream = new MemoryStream(bytes, false);
        var container = AsfAudioContainerReader.ReadAsync(stream, bytes.Length, cancellationToken).GetAwaiter().GetResult()
                        ?? throw new InvalidDataException(
                            $"'{name}' is not an ASF audio file: Shared's ASF reader does not admit its header or data.");

        return new AsfAudioHeader(name, container);
    }
}
