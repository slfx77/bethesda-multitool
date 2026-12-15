using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Mpeg2;

/// <summary>
///     The index of an MPEG-2 video elementary stream (ISO/IEC 13818-2): its picture size and rate, its frame count and
///     the points a decoder can start from, read from the stream's start codes without decoding a picture.
/// </summary>
/// <remarks>
///     <para>
///         Fallout: Brotherhood of Steel's PlayStation 2 disc keeps its movies so, with no container around them:
///         MOVIES.CLP holds 59 streams (<c>.m2v</c> for a menu loop or a movie's opening piece, <c>.smg</c> for the rest
///         of that movie). A long movie is a run of short complete streams, each closed by a sequence end code and opening with
///         a sequence header and a closed group of pictures; the file ends in zero padding. The bytes state no sound
///         and no timestamps: a frame's time is its index over the header's rate.
///     </para>
///     <para>
///         The profile is strict, and all 59 streams fit it: one picture size, aspect code and rate from end to end,
///         4:2:0 chroma, frame pictures only, no repeated field (so every picture is one frame of the stated rate), and
///         a closed first group in every segment. Anything else is refused with its reason, never shown at a guessed
///         pace.
///     </para>
/// </remarks>
internal sealed class Mpeg2VideoFile
{
    private const byte PictureCode = 0x00;
    private const byte LastSliceCode = 0xAF;
    private const byte SequenceHeaderCode = 0xB3;
    private const byte ExtensionCode = 0xB5;
    private const byte SequenceEndCode = 0xB7;
    private const byte GroupCode = 0xB8;

    /// <summary>The bytes of a sequence header before its optional matrices, start code included.</summary>
    private const int SequenceHeaderBytes = 12;

    private const int QuantizerMatrixBytes = 64;
    private const int SequenceExtensionBytes = 10;
    private const int PictureCodingExtensionBytes = 9;

    private readonly byte[] _data;

    /// <summary>The three bytes every start code opens with.</summary>
    private static ReadOnlySpan<byte> StartCodePrefix => [0, 0, 1];

    private Mpeg2VideoFile(byte[] data, string name, int dataLength, SequenceFacts facts,
        IReadOnlyList<Mpeg2Segment> segments)
    {
        _data = data;
        Name = name;
        DataLength = dataLength;
        Width = facts.Width;
        Height = facts.Height;
        AspectCode = facts.AspectCode;
        FrameRateNumerator = facts.RateNumerator;
        FrameRateDenominator = facts.RateDenominator;
        Segments = segments;
        var last = segments[^1];
        FrameCount = last.FirstFrame + last.FrameCount;
    }

    /// <summary>The source label used in diagnostics.</summary>
    internal string Name { get; }

    /// <summary>The stored picture width in pixels.</summary>
    internal int Width { get; }

    /// <summary>The stored picture height in pixels.</summary>
    internal int Height { get; }

    /// <summary>The header's aspect code: 1 square pixels, 2 a 4:3 picture, 3 a 16:9 one, 4 a 2.21:1 one.</summary>
    internal int AspectCode { get; }

    /// <summary>The numerator of the frame rate in frames a second.</summary>
    internal int FrameRateNumerator { get; }

    /// <summary>The denominator of the frame rate in frames a second.</summary>
    internal int FrameRateDenominator { get; }

    /// <summary>How many pictures the stream holds, in every segment together.</summary>
    internal int FrameCount { get; }

    /// <summary>The points a decoder can start from, in stream order; at least one.</summary>
    internal IReadOnlyList<Mpeg2Segment> Segments { get; }

    /// <summary>The bytes up to the end of the last sequence, without the zero padding that follows it.</summary>
    internal int DataLength { get; }

    /// <summary>The movie's length in seconds: its frames over its rate.</summary>
    internal double DurationSeconds => (double)FrameCount * FrameRateDenominator / FrameRateNumerator;

    /// <summary>Whether bytes open an MPEG-2 video elementary stream.</summary>
    /// <param name="head">
    ///     The leading bytes. The test reads a sequence header (a picture size, an aspect and a rate code the standard
    ///     defines, the marker bit) and the sequence extension the header's own length leads to, which MPEG-1 lacks: 17
    ///     bytes when the header carries no quantizer matrix, as every stream of the Brotherhood of Steel disc, and
    ///     145 when it carries both.
    /// </param>
    /// <returns>True for an MPEG-2 stream.</returns>
    internal static bool IsMpeg2Video(ReadOnlySpan<byte> head) => TryReadExtensionOffset(head, out _);

    /// <summary>Indexes a stream.</summary>
    /// <param name="data">The whole file; retained, not copied, and never changed.</param>
    /// <param name="name">The source label used in diagnostics.</param>
    /// <param name="cancellationToken">Observed between segments.</param>
    /// <returns>The index.</returns>
    /// <exception cref="InvalidDataException">The bytes are not an MPEG-2 video stream or break its order.</exception>
    /// <exception cref="NotSupportedException">The stream is outside the strict profile.</exception>
    internal static Mpeg2VideoFile Parse(byte[] data, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!IsMpeg2Video(data))
        {
            throw new InvalidDataException($"'{name}' does not open with an MPEG-2 sequence header.");
        }

        var segments = new List<Mpeg2Segment>();
        SequenceFacts? stream = null;
        var segmentOffset = -1;
        var segmentFirstFrame = 0;
        var frames = 0;
        var groupSeen = false;
        var end = 0;
        for (var at = NextStartCode(data, 0); at >= 0; at = NextStartCode(data, at + 4))
        {
            var code = data[at + 3];
            if (code is > PictureCode and <= LastSliceCode)
            {
                continue;
            }

            end = at + 4;
            if (code == SequenceHeaderCode)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var facts = ReadSequence(data.AsSpan(at), name, at);
                if (stream is { } first && first != facts)
                {
                    throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                        $"'{name}' changes its picture size, aspect or rate at byte {at}."));
                }

                stream = facts;
                if (segmentOffset < 0)
                {
                    (segmentOffset, segmentFirstFrame, groupSeen) = (at, frames, false);
                }

                continue;
            }

            if (segmentOffset < 0)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"'{name}' holds start code 0x{code:X2} at byte {at}, outside any sequence."));
            }

            switch (code)
            {
                case PictureCode:
                    if (!groupSeen)
                    {
                        throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                            $"'{name}' opens a sequence at byte {segmentOffset} without a group of pictures."));
                    }

                    frames++;
                    break;

                case GroupCode:
                    RequireClosedFirstGroup(data, at, groupSeen, name);
                    groupSeen = true;
                    break;

                case ExtensionCode:
                    RequireWholeFramePicture(data, at, name);
                    break;

                case SequenceEndCode:
                    segments.Add(CloseSegment(segmentOffset, segmentFirstFrame, frames, name));
                    segmentOffset = -1;
                    break;
            }
        }

        if (segmentOffset >= 0)
        {
            // A stream may stop without an end code; its last picture then runs to the end of the file.
            segments.Add(CloseSegment(segmentOffset, segmentFirstFrame, frames, name));
            end = data.Length;
        }

        return new Mpeg2VideoFile(data, name, end, stream!.Value, segments);
    }

    /// <summary>The segment that holds a frame.</summary>
    /// <param name="frame">A frame below <see cref="FrameCount" />.</param>
    /// <returns>The last segment starting at or before it.</returns>
    internal Mpeg2Segment SegmentOf(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        var low = 0;
        var high = Segments.Count - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (Segments[middle].FirstFrame <= frame)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return Segments[low];
    }

    /// <summary>The stream from a segment to the end of the last sequence, without the padding.</summary>
    /// <param name="segment">One of <see cref="Segments" />.</param>
    /// <returns>The retained bytes a decoder started at the segment reads.</returns>
    internal ReadOnlyMemory<byte> DataFrom(Mpeg2Segment segment) =>
        _data.AsMemory(segment.Offset, DataLength - segment.Offset);

    /// <summary>The offset of the next start code that names itself, or -1.</summary>
    private static int NextStartCode(byte[] data, int from)
    {
        if (from >= data.Length)
        {
            return -1;
        }

        var found = data.AsSpan(from).IndexOf(StartCodePrefix);
        return found < 0 || from + found + 3 >= data.Length ? -1 : from + found;
    }

    /// <summary>Ends a segment, refusing one without a picture.</summary>
    private static Mpeg2Segment CloseSegment(int offset, int firstFrame, int frames, string name)
    {
        return frames > firstFrame
            ? new Mpeg2Segment(offset, firstFrame, frames - firstFrame)
            : throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' holds a sequence without a picture at byte {offset}."));
    }

    /// <summary>
    ///     Refuses a segment whose first group leans on pictures before it: a decoder started there would drop some.
    /// </summary>
    private static void RequireClosedFirstGroup(byte[] data, int at, bool groupSeen, string name)
    {
        if (groupSeen)
        {
            return;
        }

        // After the start code a group header holds a 25-bit time code, then the closed_gop bit: bit 6 of byte 7.
        if (at + 7 >= data.Length || (data[at + 7] & 0x40) == 0)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' opens a sequence with an open group of pictures at byte {at}."));
        }
    }

    /// <summary>
    ///     Refuses a field picture and a repeated field; every other extension says nothing about the pace.
    /// </summary>
    private static void RequireWholeFramePicture(byte[] data, int at, string name)
    {
        // extension_start_code_identifier 8 is the picture coding extension.
        if (at + PictureCodingExtensionBytes > data.Length || data[at + 4] >> 4 != 8)
        {
            return;
        }

        var structure = data[at + 6] & 3;
        var repeatsField = (data[at + 7] & 2) != 0;
        if (structure != 3 || repeatsField)
        {
            var facts = string.Create(CultureInfo.InvariantCulture,
                $"structure {structure}, repeated field {repeatsField}");
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' holds a picture at byte {at} that is not one whole frame ({facts})."));
        }
    }

    /// <summary>Reads a sequence header and the extension behind it.</summary>
    private static SequenceFacts ReadSequence(ReadOnlySpan<byte> sequence, string name, int at)
    {
        if (!TryReadExtensionOffset(sequence, out var extension) ||
            extension + SequenceExtensionBytes > sequence.Length)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"'{name}' holds a sequence header at byte {at} without its MPEG-2 extension."));
        }

        var width = (sequence[4] << 4) | (sequence[5] >> 4);
        var height = ((sequence[5] & 0x0F) << 8) | sequence[6];
        width |= (((sequence[extension + 5] & 1) << 1) | (sequence[extension + 6] >> 7)) << 12;
        height |= ((sequence[extension + 6] >> 5) & 3) << 12;
        var chroma = (sequence[extension + 5] >> 1) & 3;
        if (chroma != 1)
        {
            throw new NotSupportedException($"'{name}' does not store 4:2:0 chroma (chroma format {chroma}).");
        }

        var (numerator, denominator) = BaseRate(sequence[7] & 0x0F);
        numerator *= ((sequence[extension + 9] >> 5) & 3) + 1;
        denominator *= (sequence[extension + 9] & 0x1F) + 1;
        return new SequenceFacts(width, height, sequence[7] >> 4, numerator, denominator);
    }

    /// <summary>Checks a sequence header and finds the extension its own length leads to.</summary>
    private static bool TryReadExtensionOffset(ReadOnlySpan<byte> head, out int offset)
    {
        offset = 0;
        if (head.Length < SequenceHeaderBytes || !head.StartsWith<byte>([0, 0, 1, SequenceHeaderCode]))
        {
            return false;
        }

        var width = (head[4] << 4) | (head[5] >> 4);
        var height = ((head[5] & 0x0F) << 8) | head[6];
        var marker = (head[10] & 0x20) != 0;
        if (width == 0 || height == 0 || !marker || head[7] >> 4 is < 1 or > 4 || (head[7] & 0x0F) is < 1 or > 8)
        {
            return false;
        }

        // The last byte holds load_intra_quantiser_matrix in bit 1; after that matrix its own last bit is the flag of
        // the second one, so the second flag is always the last bit read before the extension.
        offset = SequenceHeaderBytes;
        if ((head[offset - 1] & 2) != 0)
        {
            offset += QuantizerMatrixBytes;
        }

        if (offset > head.Length)
        {
            return false;
        }

        if ((head[offset - 1] & 1) != 0)
        {
            offset += QuantizerMatrixBytes;
        }

        // extension_start_code_identifier 1 is the sequence extension.
        return offset + 5 <= head.Length && head[offset..].StartsWith<byte>([0, 0, 1, ExtensionCode]) &&
               head[offset + 4] >> 4 == 1;
    }

    /// <summary>The frame rate a header's rate code names, before the extension's multiplier.</summary>
    private static (int Numerator, int Denominator) BaseRate(int code) => code switch
    {
        1 => (24000, 1001),
        2 => (24, 1),
        3 => (25, 1),
        4 => (30000, 1001),
        5 => (30, 1),
        6 => (50, 1),
        7 => (60000, 1001),
        _ => (60, 1)
    };

    /// <summary>What a sequence header and its extension state about every picture behind them.</summary>
    private readonly record struct SequenceFacts(int Width, int Height, int AspectCode, int RateNumerator,
        int RateDenominator);
}
