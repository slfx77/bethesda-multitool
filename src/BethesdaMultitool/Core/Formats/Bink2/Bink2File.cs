// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 1 (container).
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     A Bink 2 movie container: the header, the sound track tables and the frame offset table. Parsing
///     reads only those, so a large movie opens at once; frames are read one at a time. The file object
///     does not own its stream.
/// </summary>
internal sealed class Bink2File
{
    /// <summary>Bytes of the fixed header of version <c>g</c>; the later versions have one word more.</summary>
    internal const int BaseHeaderSize = 44;

    private const int SoundTrackLimit = 256;
    private const int SideLimit = Bink2PictureLayout.SideLimit;
    private const int FrameLimit = 1 << 24;
    private const int FrameSizeLimit = Bink2PictureHeader.PictureSizeLimit;
    private const uint KeyFrameBit = 1;

    private readonly Stream _stream;
    private readonly uint[] _offsets;
    private readonly Bink2SoundTrack[] _soundTracks;
    private readonly Lock _streamGate = new();

    private Bink2File(Stream stream, string name, uint[] offsets, Bink2SoundTrack[] soundTracks)
    {
        _stream = stream;
        Name = name;
        _offsets = offsets;
        _soundTracks = soundTracks;
    }

    /// <summary>The name given to the parser, for messages and display.</summary>
    internal string Name { get; }

    /// <summary>The header facts for the picture decoder.</summary>
    internal Bink2VideoFormat Format { get; private init; }

    /// <summary>The version letter: <c>g</c>, <c>j</c> or <c>n</c>.</summary>
    internal char Version => Format.Version;

    /// <summary>The four letters the file starts with.</summary>
    internal string Magic => "KB2" + Version;

    /// <summary>Width of the picture in pixels.</summary>
    internal int Width => Format.Width;

    /// <summary>Height of the picture in pixels.</summary>
    internal int Height => Format.Height;

    /// <summary>The header flags.</summary>
    internal uint Flags => Format.Flags;

    /// <summary>Length of the file in bytes.</summary>
    internal long FileLength { get; private init; }

    /// <summary>Number of frames.</summary>
    internal int FrameCount => _offsets.Length - 1;

    /// <summary>Size in bytes of the largest frame, as the header declares it.</summary>
    internal uint LargestFrameSize { get; private init; }

    /// <summary>Frames per second: the dividend.</summary>
    internal uint FrameRateDividend { get; private init; }

    /// <summary>Frames per second: the divisor.</summary>
    internal uint FrameRateDivisor { get; private init; }

    /// <summary>Frames per second.</summary>
    internal double FramesPerSecond => (double)FrameRateDividend / FrameRateDivisor;

    /// <summary>Run time in seconds.</summary>
    internal double DurationSeconds => FrameCount / FramesPerSecond;

    /// <summary>The sound tracks in file order.</summary>
    internal IReadOnlyList<Bink2SoundTrack> SoundTracks => _soundTracks;

    /// <summary>
    ///     Tells whether the bytes are the start of a supported Bink 2 movie of the given total length.
    ///     Checks the magic, the length word, the repeated frame count, the size and rate, and as much of
    ///     the offset table as the bytes hold, at least its first entry: the first frame starts right after
    ///     the table and is a key frame, the entries rise strictly, and the last is the file length.
    /// </summary>
    internal static bool IsBink2(ReadOnlySpan<byte> bytes, long fileLength)
    {
        if (bytes.Length < BaseHeaderSize
            || !bytes.StartsWith("KB2"u8)
            || !IsSupportedVersion((char)bytes[3])
            || CheckHeader(bytes, fileLength, out var table) is not null)
        {
            return false;
        }

        if (table.Offset + 4 > bytes.Length)
        {
            return false;
        }

        var previous = 0u;
        for (var i = 0; i <= table.FrameCount; i++)
        {
            var position = table.Offset + (4L * i);
            if (position + 4 > bytes.Length)
            {
                return true;
            }

            var entry = ReadWord(bytes, (int)position);
            if (!IsValidEntry(entry, previous, i, table, fileLength))
            {
                return false;
            }

            previous = entry & ~KeyFrameBit;
        }

        return true;
    }

    /// <summary>Tells whether the bytes are a whole supported Bink 2 movie.</summary>
    internal static bool IsBink2(ReadOnlySpan<byte> bytes) => IsBink2(bytes, bytes.Length);

    /// <summary>Parses a movie held in memory.</summary>
    /// <exception cref="InvalidDataException">The bytes are not a well-formed Bink 2 movie.</exception>
    /// <exception cref="NotSupportedException">The movie's version is not supported.</exception>
    internal static Bink2File Parse(byte[] bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return Parse(new MemoryStream(bytes, writable: false), name);
    }

    /// <summary>
    ///     Parses a movie from a stream that can seek, whose position 0 is the first byte of the movie.
    ///     The stream must stay open while frames are read.
    /// </summary>
    /// <exception cref="InvalidDataException">The stream is not a well-formed Bink 2 movie.</exception>
    /// <exception cref="NotSupportedException">The movie's version is not supported.</exception>
    internal static Bink2File Parse(Stream stream, string name)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(name);
        if (!stream.CanSeek)
        {
            throw new ArgumentException("The stream must be able to seek.", nameof(stream));
        }

        var fileLength = stream.Length;
        var header = new byte[(int)Math.Min(fileLength, BaseHeaderSize)];
        ReadAt(stream, name, 0, header);
        if (header.Length < BaseHeaderSize || !header.AsSpan().StartsWith("KB2"u8))
        {
            throw new InvalidDataException($"{name}: not a Bink 2 movie (the file does not start with KB2).");
        }

        var version = (char)header[3];
        if (!IsSupportedVersion(version))
        {
            var letter = char.IsAsciiLetterOrDigit(version) ? $"KB2{version}" : $"KB2 and byte 0x{header[3]:X2}";
            throw new NotSupportedException(
                $"{name}: Bink 2 version {letter} is not supported (only KB2g, KB2j and KB2n are).");
        }

        if (CheckHeader(header, fileLength, out var table) is { } problem)
        {
            throw new InvalidDataException($"{name}: {problem}");
        }

        return new Bink2File(
            stream, name, ReadOffsets(stream, name, table, fileLength), ReadSoundTracks(stream, name, table))
        {
            Format = new Bink2VideoFormat(
                version, (int)ReadWord(header, 20), (int)ReadWord(header, 24), ReadWord(header, 36)),
            FileLength = fileLength,
            LargestFrameSize = ReadWord(header, 12),
            FrameRateDividend = ReadWord(header, 28),
            FrameRateDivisor = ReadWord(header, 32)
        };
    }

    /// <summary>Tells whether a frame can be decoded without the frames before it.</summary>
    internal bool IsKeyFrame(int frame)
    {
        CheckFrameNumber(frame);
        return (_offsets[frame] & KeyFrameBit) != 0;
    }

    /// <summary>The nearest key frame at or before the given frame.</summary>
    internal int FindKeyFrame(int frame)
    {
        CheckFrameNumber(frame);
        while ((_offsets[frame] & KeyFrameBit) == 0)
        {
            frame--;
        }

        return frame;
    }

    /// <summary>The bytes of a whole frame: the sound packets and the picture.</summary>
    internal Bink2ByteRange GetFrameRange(int frame)
    {
        CheckFrameNumber(frame);
        var start = _offsets[frame] & ~KeyFrameBit;
        var end = _offsets[frame + 1] & ~KeyFrameBit;
        return new Bink2ByteRange(start, (int)(end - start));
    }

    /// <summary>The bytes of one sound packet of a frame, without its size word.</summary>
    internal Bink2ByteRange GetSoundRange(int frame, int track)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(track);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(track, _soundTracks.Length);
        var range = GetFrameRange(frame);
        var packet = new Bink2ByteRange(range.Offset, 0);
        for (var i = 0; i <= track; i++)
        {
            packet = ReadPacketRange(frame, i, packet.End, range.End);
        }

        return packet;
    }

    /// <summary>The bytes of a frame's picture.</summary>
    internal Bink2ByteRange GetPictureRange(int frame)
    {
        var range = GetFrameRange(frame);
        var position = range.Offset;
        for (var i = 0; i < _soundTracks.Length; i++)
        {
            position = ReadPacketRange(frame, i, position, range.End).End;
        }

        return new Bink2ByteRange(position, (int)(range.End - position));
    }

    /// <summary>Reads a run of the file's bytes into the start of a buffer.</summary>
    internal void Read(Bink2ByteRange range, Span<byte> destination)
    {
        lock (_streamGate)
        {
            ReadAt(_stream, Name, range.Offset, destination[..range.Length]);
        }
    }

    /// <summary>Reads a frame's picture into a new array.</summary>
    internal byte[] ReadPicture(int frame)
    {
        var range = GetPictureRange(frame);
        var bytes = new byte[range.Length];
        Read(range, bytes);
        return bytes;
    }

    /// <summary>
    ///     Reads a frame's picture into a buffer that is reused, and made larger when it is too small.
    /// </summary>
    /// <returns>The picture's bytes inside the buffer.</returns>
    internal ReadOnlyMemory<byte> ReadPicture(int frame, ref byte[] buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        var range = GetPictureRange(frame);
        if (buffer.Length < range.Length)
        {
            buffer = new byte[Math.Max(range.Length, (int)Math.Min(LargestFrameSize, 2L * range.Length))];
        }

        Read(range, buffer);
        return buffer.AsMemory(0, range.Length);
    }

    private static bool IsSupportedVersion(char version) => version is 'g' or 'j' or 'n';

    private static string? CheckHeader(ReadOnlySpan<byte> header, long fileLength, out TableFacts table)
    {
        table = default;
        if (fileLength > uint.MaxValue || ReadWord(header, 4) != fileLength - 8)
        {
            return $"the header declares {ReadWord(header, 4) + 8L} bytes, the file has {fileLength}.";
        }

        var frames = ReadWord(header, 8);
        if (frames is 0 or > FrameLimit || frames != ReadWord(header, 16))
        {
            return $"the two frame counts, {frames} and {ReadWord(header, 16)}, are not valid.";
        }

        var width = ReadWord(header, 20);
        var height = ReadWord(header, 24);
        if (width is 0 or > SideLimit || height is 0 or > SideLimit)
        {
            return $"the picture size {width} x {height} is out of range.";
        }

        if (ReadWord(header, 28) == 0 || ReadWord(header, 32) == 0)
        {
            return $"the frame rate {ReadWord(header, 28)} / {ReadWord(header, 32)} is not valid.";
        }

        var tracks = ReadWord(header, 40);
        if (tracks > SoundTrackLimit)
        {
            return $"{tracks} sound tracks are more than a movie can have.";
        }

        var trackTable = BaseHeaderSize + (header[3] == (byte)'g' ? 0 : 4);
        var offset = trackTable + (12 * (int)tracks);
        if (offset + (4 * (frames + 1L)) > fileLength)
        {
            return $"the table of {frames} frames does not fit in the file.";
        }

        table = new TableFacts(trackTable, (int)tracks, offset, (int)frames);
        return null;
    }

    private static bool IsValidEntry(uint entry, uint previous, int index, TableFacts table, long fileLength)
    {
        var offset = entry & ~KeyFrameBit;
        if (index == 0)
        {
            return entry == ((table.Offset + (4L * (table.FrameCount + 1L))) | KeyFrameBit);
        }

        return offset > previous
               && offset - previous <= FrameSizeLimit
               && (index == table.FrameCount ? offset == fileLength : offset < fileLength);
    }

    private static uint[] ReadOffsets(Stream stream, string name, TableFacts table, long fileLength)
    {
        var bytes = new byte[4 * (table.FrameCount + 1)];
        ReadAt(stream, name, table.Offset, bytes);
        var offsets = new uint[table.FrameCount + 1];
        var previous = 0u;
        for (var i = 0; i < offsets.Length; i++)
        {
            offsets[i] = ReadWord(bytes, 4 * i);
            if (!IsValidEntry(offsets[i], previous, i, table, fileLength))
            {
                throw new InvalidDataException(
                    $"{name}: entry {i} of the frame offset table (0x{offsets[i]:X8}) is not valid.");
            }

            previous = offsets[i] & ~KeyFrameBit;
        }

        return offsets;
    }

    private static Bink2SoundTrack[] ReadSoundTracks(Stream stream, string name, TableFacts table)
    {
        var bytes = new byte[12 * table.SoundTrackCount];
        ReadAt(stream, name, table.SoundTrackOffset, bytes);
        var tracks = new Bink2SoundTrack[table.SoundTrackCount];
        for (var i = 0; i < tracks.Length; i++)
        {
            tracks[i] = new Bink2SoundTrack(
                i,
                ReadWord(bytes, 4 * ((2 * tracks.Length) + i)),
                ReadWord(bytes, 4 * (tracks.Length + i)),
                ReadWord(bytes, 4 * i));
        }

        return tracks;
    }

    private static uint ReadWord(ReadOnlySpan<byte> bytes, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);

    private static void ReadAt(Stream stream, string name, long offset, Span<byte> destination)
    {
        stream.Position = offset;
        if (stream.ReadAtLeast(destination, destination.Length, throwOnEndOfStream: false) < destination.Length)
        {
            throw new InvalidDataException(
                $"{name}: the file ends inside the {destination.Length} bytes at offset {offset}.");
        }
    }

    private Bink2ByteRange ReadPacketRange(int frame, int track, long position, long frameEnd)
    {
        Span<byte> word = stackalloc byte[4];
        if (position + 4 <= frameEnd)
        {
            Read(new Bink2ByteRange(position, 4), word);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(word);
            if (size <= frameEnd - position - 4)
            {
                return new Bink2ByteRange(position + 4, (int)size);
            }
        }

        throw new InvalidDataException(
            $"{Name}: the packet of sound track {track} does not fit in frame {frame}.");
    }

    private void CheckFrameNumber(int frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(frame, FrameCount);
    }

    private readonly record struct TableFacts(int SoundTrackOffset, int SoundTrackCount, int Offset, int FrameCount);
}
