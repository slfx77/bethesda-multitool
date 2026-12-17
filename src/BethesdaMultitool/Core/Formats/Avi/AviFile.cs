using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Avi;

/// <summary>
///     The index of a RIFF AVI file, read by the public layout of Microsoft's AVI RIFF reference: the first video
///     stream and the first sound stream of the header list, and the chunks of the movie list in file order. FFmpeg
///     decodes the pictures (<see cref="AviVideoDecoder" />); the PCM sound is read here.
/// </summary>
/// <remarks>
///     <para>
///         The Daggerfall CDs' trailers are AVI (the 1.0 CD's <c>DEMOS\SKYNET.AVI</c>, the 1997 re-press's
///         <c>DAGGER.AVI</c>, <c>SKYNET.AVI</c> and <c>xcar.avi</c>): Indeo 3 or Cinepak pictures with unsigned 8-bit
///         PCM, made for Video for Windows and played by the CD's media player, not by the game.
///     </para>
///     <para>
///         A video chunk of no bytes is a frame that repeats the picture before it, as Video for Windows draws it:
///         <c>xcar.avi</c> holds 657 frames and 635 pictures, its frames 1 to 14 and 649 to 656 repeating the picture
///         before them. The frames run at the stream header's exact rate, scale over rate seconds each.
///     </para>
///     <para>
///         The strict profile: one RIFF <c>AVI </c> list (an OpenDML continuation or super index is refused), a
///         video stream that starts at 0 and whose first frame is a key picture, and no palette change chunk. Key
///         pictures come from the <c>idx1</c> index when its video entries match the movie list's chunks one for one;
///         otherwise only the first picture counts as one, which makes a jump decode from the start but never shows a
///         wrong picture.
///     </para>
/// </remarks>
internal sealed class AviFile
{
    private const uint KeyFrameFlag = 0x10;

    private readonly byte[] _bytes;
    private readonly int _moviListStart;
    private readonly (int Start, int Length)[] _pictures;
    private readonly int[] _framePictures;
    private readonly int[] _keyPictures;

    private AviFile(byte[] bytes, string name, AviVideoStream video, AviSound? sound, int moviListStart,
        (int Start, int Length)[] pictures, int[] framePictures, int[] keyPictures, bool keysFromIndex)
    {
        _bytes = bytes;
        Name = name;
        Video = video;
        Sound = sound;
        _moviListStart = moviListStart;
        _pictures = pictures;
        _framePictures = framePictures;
        _keyPictures = keyPictures;
        KeysFromIndex = keysFromIndex;
    }

    /// <summary>The file name the caller gave.</summary>
    internal string Name { get; }

    /// <summary>The first video stream.</summary>
    internal AviVideoStream Video { get; }

    /// <summary>The first sound stream, or null when there is none.</summary>
    internal AviSound? Sound { get; }

    /// <summary>The frames: one a video chunk, an empty one repeating the picture before it.</summary>
    internal int FrameCount => _framePictures.Length;

    /// <summary>The pictures: the video chunks that hold bytes.</summary>
    internal int PictureCount => _pictures.Length;

    /// <summary>The pictures FFmpeg can start decoding at.</summary>
    internal int KeyPictureCount => _keyPictures.Length;

    /// <summary>True when the key pictures come from the file's index, false when only the first counts.</summary>
    internal bool KeysFromIndex { get; }

    /// <summary>The frames that repeat the picture before them.</summary>
    internal int RepeatedFrameCount => FrameCount - PictureCount;

    /// <summary>The length of the frames at the stream's rate, in seconds.</summary>
    internal double DurationSeconds => (double)FrameCount * Video.Scale / Video.Rate;

    /// <summary>True when the bytes begin as a RIFF AVI file.</summary>
    /// <param name="data">The file, or at least its first 12 bytes.</param>
    /// <returns>True for <c>RIFF</c> followed by <c>AVI </c>.</returns>
    internal static bool IsAvi(ReadOnlySpan<byte> data) =>
        data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data.Slice(8, 4).SequenceEqual("AVI "u8);

    /// <summary>Reads the index of a file.</summary>
    /// <param name="bytes">The whole file; retained, not copied, and never changed by the caller.</param>
    /// <param name="name">The file name, for messages.</param>
    /// <param name="cancellationToken">Observed between chunks.</param>
    /// <returns>The index.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a well-formed AVI file.</exception>
    /// <exception cref="NotSupportedException">The file is outside the strict profile.</exception>
    internal static AviFile Parse(byte[] bytes, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!IsAvi(bytes))
        {
            throw new InvalidDataException($"'{name}' is not a RIFF AVI file.");
        }

        var riffEnd = 8L + BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4));
        if (riffEnd > bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}' ends {riffEnd - bytes.Length:N0} bytes before its RIFF list does.");
        }

        if (riffEnd + 12 <= bytes.Length && bytes.AsSpan((int)riffEnd, 4).SequenceEqual("RIFF"u8))
        {
            throw new NotSupportedException($"'{name}' continues in a second RIFF list (OpenDML), which is not read.");
        }

        List<StreamHeader> streams = [];
        (int ListStart, int Start, int End)? movi = null;
        (int Start, int End)? index = null;
        foreach (var chunk in Chunks(bytes, 12, (int)riffEnd, name))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (chunk.Id == "LIST" && chunk.Length >= 4)
            {
                var kind = FourCc(bytes, chunk.Data);
                if (kind == "hdrl")
                {
                    ReadHeaderList(bytes, chunk.Data + 4, chunk.Data + chunk.Length, name, streams);
                }
                else if (kind == "movi" && movi is null)
                {
                    movi = (chunk.Start, chunk.Data + 4, chunk.Data + chunk.Length);
                }
            }
            else if (chunk.Id == "idx1" && index is null)
            {
                index = (chunk.Data, chunk.Data + chunk.Length);
            }
        }

        var videoNumber = streams.FindIndex(stream => stream.Type == "vids");
        if (videoNumber < 0 || movi is not { } list)
        {
            throw new InvalidDataException($"'{name}' has no video stream or no movie list.");
        }

        var video = ReadVideo(streams[videoNumber], name);
        var soundNumber = streams.FindIndex(stream => stream.Type == "auds");
        var videoId = StreamPrefix(videoNumber);
        var soundId = soundNumber < 0 ? null : StreamPrefix(soundNumber);
        List<(int Start, int Length)> videoChunks = [];
        List<(int Start, int Length)> soundChunks = [];
        WalkMovieList(bytes, list.Start, list.End, videoId, soundId, videoChunks, soundChunks, name, cancellationToken);
        if (videoChunks.Count == 0)
        {
            throw new InvalidDataException($"'{name}' holds no video chunk.");
        }

        var (pictures, framePictures) = MapFrames(videoChunks, name);
        var keyFlags = index is { } entries
            ? ReadKeyFlags(bytes, entries.Start, entries.End, videoId, videoChunks)
            : null;
        var keyPictures = KeyPictures(videoChunks, keyFlags, name);
        var sound = soundNumber < 0 ? null : ReadSound(streams[soundNumber], soundChunks);
        return new AviFile(bytes, name, video, sound, list.ListStart, pictures, framePictures, keyPictures,
            keyFlags is not null);
    }

    /// <summary>The picture a frame shows: its own, or for an empty frame the last one before it.</summary>
    /// <param name="frame">A frame below <see cref="FrameCount" />.</param>
    /// <returns>The picture index.</returns>
    internal int PictureOf(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
        return _framePictures[frame];
    }

    /// <summary>The last key picture at or before a picture: where decoding to it starts.</summary>
    /// <param name="picture">A picture below <see cref="PictureCount" />.</param>
    /// <returns>The key picture's index.</returns>
    internal int KeyPictureAtOrBefore(int picture)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(picture);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(picture, PictureCount);
        var at = Array.BinarySearch(_keyPictures, picture);
        return _keyPictures[at >= 0 ? at : ~at - 1];
    }

    /// <summary>
    ///     An AVI file FFmpeg decodes from a key picture on: the stored header list and the video chunks from that
    ///     picture to the end, with the RIFF and list sizes made to fit and no index.
    /// </summary>
    /// <param name="keyPicture">A key picture (<see cref="KeyPictureAtOrBefore" />).</param>
    /// <returns>The file in pieces, most of them the stored chunks themselves.</returns>
    internal IReadOnlyList<ReadOnlyMemory<byte>> InputFrom(int keyPicture)
    {
        if (Array.BinarySearch(_keyPictures, keyPicture) < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(keyPicture), keyPicture, "Decoding starts at a key picture.");
        }

        List<ReadOnlyMemory<byte>> pieces = [ReadOnlyMemory<byte>.Empty, ReadOnlyMemory<byte>.Empty];
        long body = 4;
        for (var picture = keyPicture; picture < _pictures.Length; picture++)
        {
            var (start, length) = _pictures[picture];
            pieces.Add(_bytes.AsMemory(start, 8 + length));
            body += 8 + length;
            if ((length & 1) != 0)
            {
                pieces.Add(new byte[1]);
                body++;
            }
        }

        var total = _moviListStart + 8 + body;
        if (total > uint.MaxValue)
        {
            throw new NotSupportedException($"'{Name}' is too large to pass on.");
        }

        var header = _bytes.AsSpan(0, _moviListStart).ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)(total - 8));
        var listHeader = new byte[12];
        "LIST"u8.CopyTo(listHeader);
        BinaryPrimitives.WriteUInt32LittleEndian(listHeader.AsSpan(4), (uint)body);
        "movi"u8.CopyTo(listHeader.AsSpan(8));
        pieces[0] = header;
        pieces[1] = listHeader;
        return pieces;
    }

    /// <summary>The sound stream's data chunks joined in file order: its PCM, for a PCM stream.</summary>
    /// <returns>A new array.</returns>
    /// <exception cref="InvalidOperationException">The file has no sound stream.</exception>
    internal byte[] ReadSoundBytes()
    {
        var sound = Sound ?? throw new InvalidOperationException($"'{Name}' has no sound stream.");
        var joined = new byte[sound.ByteCount];
        var at = 0;
        foreach (var (start, length) in sound.Chunks)
        {
            _bytes.AsSpan(start + 8, length).CopyTo(joined.AsSpan(at));
            at += length;
        }

        return joined;
    }

    /// <summary>Reads the stream lists of the header list.</summary>
    private static void ReadHeaderList(byte[] bytes, int start, int end, string name, List<StreamHeader> streams)
    {
        foreach (var chunk in Chunks(bytes, start, end, name))
        {
            if (chunk.Id != "LIST" || chunk.Length < 4 || FourCc(bytes, chunk.Data) != "strl")
            {
                continue;
            }

            byte[]? header = null;
            byte[]? format = null;
            foreach (var part in Chunks(bytes, chunk.Data + 4, chunk.Data + chunk.Length, name))
            {
                switch (part.Id)
                {
                    case "strh":
                        header ??= bytes.AsSpan(part.Data, part.Length).ToArray();
                        break;
                    case "strf":
                        format ??= bytes.AsSpan(part.Data, part.Length).ToArray();
                        break;
                    case "indx":
                        throw new NotSupportedException($"'{name}' has an OpenDML super index, which is not read.");
                }
            }

            if (header is null || header.Length < 36)
            {
                throw new InvalidDataException($"'{name}' stream {streams.Count} has no complete stream header.");
            }

            streams.Add(new StreamHeader(Encoding.Latin1.GetString(header, 0, 4),
                Encoding.Latin1.GetString(header, 4, 4), BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(20)),
                BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(24)),
                BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(28)), format ?? []));
        }
    }

    /// <summary>The video stream's rate and its bitmap header's size and compression.</summary>
    private static AviVideoStream ReadVideo(StreamHeader stream, string name)
    {
        if (stream.Format.Length < 40)
        {
            throw new InvalidDataException($"'{name}' has no complete bitmap header for its video stream.");
        }

        if (stream.Scale == 0 || stream.Rate == 0 || stream.Scale > int.MaxValue || stream.Rate > int.MaxValue)
        {
            throw new NotSupportedException($"'{name}' states a video rate of {stream.Rate}/{stream.Scale}.");
        }

        if (stream.Start != 0)
        {
            throw new NotSupportedException(
                $"'{name}' starts its video {stream.Start} frames late, which is not read.");
        }

        var width = BinaryPrimitives.ReadInt32LittleEndian(stream.Format.AsSpan(4));
        var height = BinaryPrimitives.ReadInt32LittleEndian(stream.Format.AsSpan(8));
        if (width <= 0 || height == 0 || height == int.MinValue)
        {
            throw new InvalidDataException($"'{name}' states a {width} x {height} picture.");
        }

        var compression = BinaryPrimitives.ReadUInt32LittleEndian(stream.Format.AsSpan(16)) switch
        {
            0 => "RGB",
            1 => "RLE8",
            2 => "RLE4",
            _ => Encoding.Latin1.GetString(stream.Format, 16, 4)
        };
        return new AviVideoStream(width, Math.Abs(height), compression, stream.Handler, (int)stream.Rate,
            (int)stream.Scale);
    }

    /// <summary>The sound stream's format and data chunks.</summary>
    private static AviSound ReadSound(StreamHeader stream, List<(int Start, int Length)> chunks)
    {
        var format = stream.Format;
        int tag = 0, channels = 0, rate = 0, align = 0, bits = 0;
        if (format.Length >= 16)
        {
            tag = BinaryPrimitives.ReadUInt16LittleEndian(format);
            channels = BinaryPrimitives.ReadUInt16LittleEndian(format.AsSpan(2));
            rate = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(format.AsSpan(4)), int.MaxValue);
            align = BinaryPrimitives.ReadUInt16LittleEndian(format.AsSpan(12));
            bits = BinaryPrimitives.ReadUInt16LittleEndian(format.AsSpan(14));
        }

        var total = chunks.Sum(chunk => (long)chunk.Length);
        return new AviSound(tag, channels, rate, align, bits, stream.Start, total, chunks.ToArray());
    }

    /// <summary>Walks the movie list, inside its <c>rec </c> lists too, and collects the two streams' chunks.</summary>
    private static void WalkMovieList(byte[] bytes, int start, int end, string videoId, string? soundId,
        List<(int Start, int Length)> video, List<(int Start, int Length)> sound, string name,
        CancellationToken cancellationToken)
    {
        foreach (var chunk in Chunks(bytes, start, end, name))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (chunk.Id == "LIST")
            {
                if (chunk.Length >= 4 && FourCc(bytes, chunk.Data) == "rec ")
                {
                    WalkMovieList(bytes, chunk.Data + 4, chunk.Data + chunk.Length, videoId, soundId, video, sound,
                        name, cancellationToken);
                }

                continue;
            }

            if (chunk.Id.StartsWith(videoId, StringComparison.Ordinal))
            {
                var type = chunk.Id[2..];
                if (type == "pc")
                {
                    throw new NotSupportedException(
                        $"'{name}' changes its palette during the movie, which is not read.");
                }

                if (type is "dc" or "db")
                {
                    video.Add((chunk.Start, chunk.Length));
                }
            }
            else if (soundId is not null && chunk.Id == soundId + "wb")
            {
                sound.Add((chunk.Start, chunk.Length));
            }
        }
    }

    /// <summary>The pictures (the video chunks with bytes) and the picture each frame shows.</summary>
    private static ((int Start, int Length)[] Pictures, int[] FramePictures) MapFrames(
        List<(int Start, int Length)> chunks, string name)
    {
        if (chunks[0].Length == 0)
        {
            throw new NotSupportedException($"'{name}' begins with a frame that holds no picture.");
        }

        List<(int Start, int Length)> pictures = [];
        var framePictures = new int[chunks.Count];
        for (var frame = 0; frame < chunks.Count; frame++)
        {
            if (chunks[frame].Length > 0)
            {
                pictures.Add(chunks[frame]);
            }

            framePictures[frame] = pictures.Count - 1;
        }

        return (pictures.ToArray(), framePictures);
    }

    /// <summary>
    ///     The key flag of each video chunk from the <c>idx1</c> index, or null when its video entries do not match the
    ///     chunks one for one in order and size.
    /// </summary>
    private static bool[]? ReadKeyFlags(byte[] bytes, int start, int end, string videoId,
        List<(int Start, int Length)> chunks)
    {
        var flags = new bool[chunks.Count];
        var next = 0;
        for (var at = start; at + 16 <= end; at += 16)
        {
            var id = FourCc(bytes, at);
            if (!id.StartsWith(videoId, StringComparison.Ordinal) || id[2..] is not ("dc" or "db"))
            {
                continue;
            }

            var size = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 12));
            if (next == chunks.Count || size != chunks[next].Length)
            {
                return null;
            }

            flags[next++] = (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 4)) & KeyFrameFlag) != 0;
        }

        return next == chunks.Count ? flags : null;
    }

    /// <summary>The key pictures: from the index's flags, else only the first picture.</summary>
    private static int[] KeyPictures(List<(int Start, int Length)> chunks, bool[]? keyFlags, string name)
    {
        if (keyFlags is null)
        {
            return [0];
        }

        if (!keyFlags[0])
        {
            throw new NotSupportedException($"'{name}' begins with a picture that is not a key picture.");
        }

        List<int> keys = [];
        var picture = -1;
        for (var frame = 0; frame < chunks.Count; frame++)
        {
            if (chunks[frame].Length == 0)
            {
                continue;
            }

            picture++;
            if (keyFlags[frame])
            {
                keys.Add(picture);
            }
        }

        return keys.ToArray();
    }

    /// <summary>The chunks between two offsets, each checked to fit.</summary>
    private static IEnumerable<(string Id, int Start, int Data, int Length)> Chunks(byte[] bytes, int start, int end,
        string name)
    {
        var at = start;
        while (at + 8 <= end)
        {
            var length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 4));
            if (length > end - at - 8)
            {
                throw new InvalidDataException(
                    $"'{name}' has a {FourCc(bytes, at)} chunk at {at:N0} that runs past its list.");
            }

            yield return (FourCc(bytes, at), at, at + 8, (int)length);
            at += 8 + (int)length + (int)(length & 1);
        }
    }

    /// <summary>The two-digit chunk id prefix of a stream.</summary>
    private static string StreamPrefix(int stream) =>
        stream < 100 ? stream.ToString("D2", System.Globalization.CultureInfo.InvariantCulture) : "??";

    private static string FourCc(byte[] bytes, int at) => Encoding.Latin1.GetString(bytes, at, 4);

    /// <summary>A stream header's fields this reader uses, and its format chunk.</summary>
    private sealed record StreamHeader(string Type, string Handler, uint Scale, uint Rate, uint Start, byte[] Format);
}
