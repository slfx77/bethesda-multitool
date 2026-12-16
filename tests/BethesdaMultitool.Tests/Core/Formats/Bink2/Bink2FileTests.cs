// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, section 1.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Bink2;
using Xunit;
using Step = BethesdaMultitool.Tests.Core.Formats.Bink2.Bink2PictureFixture.Step;

namespace BethesdaMultitool.Tests.Core.Formats.Bink2;

/// <summary>Reads small Bink 2 containers of <see cref="Bink2MovieFixture" />, whole ones and damaged ones.</summary>
public sealed class Bink2FileTests
{
    private const string Name = "small.bk2";
    private const int TrackTable = 48;
    private const int OffsetTable = TrackTable + (12 * 2);
    private const uint NoSmoothing = Bink2PictureFixture.NoSmoothing;

    // Whole words, as in the games: a frame begins at an even offset, whose lowest bit is the key mark.
    private static readonly byte[] _firstSound = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] _secondSound = [9, 10, 11, 12];

    private static readonly byte[] _keyPicture = Bink2PictureFixture.Key(
        NoSmoothing, new Bink2PictureFixture.Flat(100), new(140), new(60), new(200));

    private static readonly byte[] _nextPicture = Bink2PictureFixture.Follow(
        NoSmoothing, Step.MoveAndAdd(0, 0, 20), Step.Copy, Step.Copy, Step.Copy);

    /// <summary>
    ///     The header, the tracks and the ranges of each frame come out as they were written. Near misses: the track
    ///     arrays in another order, a version <c>g</c> header with the extra word, and a range with the size word.
    /// </summary>
    [Theory]
    [InlineData('g')]
    [InlineData('j')]
    [InlineData('n')]
    public void Parse_WholeMovie_GivesItsFacts(char version)
    {
        var bytes = Create(version);

        var file = Bink2File.Parse(bytes, Name);

        Assert.True(Bink2File.IsBink2(bytes));
        Assert.Equal("KB2" + version, file.Magic);
        Assert.Equal((64, 64, 3), (file.Width, file.Height, file.FrameCount));
        Assert.Equal((30u, 1u, 30.0), (file.FrameRateDividend, file.FrameRateDivisor, file.FramesPerSecond));
        Assert.Equal(0.1, file.DurationSeconds, 9);
        Assert.Equal(Bink2VideoFormat.FullRangeFlag, file.Flags);
        Assert.Equal([7u, 9u], file.SoundTracks.Select(track => track.Id));
        Assert.All(file.SoundTracks, track =>
        {
            Assert.Equal((48_000, 2, true), (track.SampleRate, track.Channels, track.UsesTransformCoding));
            Assert.Equal(154_624u, track.LargestDecodedSize);
        });
        Assert.Equal([true, false, true], Enumerable.Range(0, 3).Select(file.IsKeyFrame));
        Assert.Equal([0, 0, 2], Enumerable.Range(0, 3).Select(file.FindKeyFrame));
        Assert.Equal(_firstSound, Read(file, file.GetSoundRange(0, 0)));
        Assert.Equal(_secondSound, Read(file, file.GetSoundRange(0, 1)));
        Assert.Equal(_keyPicture, file.ReadPicture(0));
        Assert.Equal(_nextPicture, file.ReadPicture(1));
        Assert.Equal(bytes.Length, file.GetPictureRange(2).End);
        Assert.Equal((uint)Enumerable.Range(0, 3).Max(i => file.GetFrameRange(i).Length), file.LargestFrameSize);
    }

    /// <summary>
    ///     A movie decodes from its container: the second picture refers to the first. Near miss: pictures that still
    ///     hold their sound packets.
    /// </summary>
    [Fact]
    public void ReadPicture_GivesWhatTheDecoderNeeds()
    {
        var file = Bink2File.Parse(Create('n'), Name);
        var decoder = new Bink2PictureDecoder(file.Format);
        byte[] buffer = [];

        for (var frame = 0; frame < 2; frame++)
        {
            decoder.Decode(
                file.ReadPicture(frame, ref buffer), file.IsKeyFrame(frame), TestContext.Current.CancellationToken);
        }

        Assert.Equal(120, decoder.Luma[0]);
        Assert.Equal(140, decoder.Luma[32]);
    }

    /// <summary>
    ///     Opening a movie reads its tables and not its frames, and a frame's picture reads only that frame. Near
    ///     miss: a parser that loads the whole stream, which for one measured movie is 812 MB.
    /// </summary>
    [Fact]
    public void Parse_Stream_ReadsTheTablesOnly()
    {
        var bytes = Create('j');
        using var stream = new CountingStream(bytes);

        var file = Bink2File.Parse(stream, Name);

        // The fixed header (the extra word is skipped), the two tracks and the four offsets.
        Assert.Equal(44 + (12 * 2) + (4 * 4), stream.BytesRead);
        var picture = file.ReadPicture(1);
        Assert.Equal(_nextPicture, picture);
        Assert.Equal(44 + (12 * 2) + (4 * 4) + (4 * 2) + picture.Length, stream.BytesRead);
    }

    /// <summary>
    ///     A file that is longer or shorter than its length word is refused. Near miss: a check of the last offset
    ///     alone, or a probe that accepts what the parser refuses.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void Parse_WrongLength_IsInvalid(int change)
    {
        var bytes = Create('j');
        Array.Resize(ref bytes, bytes.Length + change);

        var message = AssertInvalid(bytes);

        Assert.Contains($"the file has {bytes.Length}", message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Frame offsets must rise strictly: an equal or a smaller one is refused. Near miss: a check that allows
    ///     frames without bytes.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-4)]
    public void Parse_OffsetsThatDoNotRise_AreInvalid(int change)
    {
        var bytes = Create('j');
        var first = ReadEntry(bytes, 0) & ~1u;
        WriteEntry(bytes, 1, (uint)(first + change));

        var message = AssertInvalid(bytes);

        Assert.Contains("entry 1 of the frame offset table", message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The first frame starts right after the table, and the last offset is the file length. Near miss: a check of
    ///     the order alone, which both damaged tables pass.
    /// </summary>
    [Theory]
    [InlineData(0, 4)]
    [InlineData(3, -4)]
    public void Parse_TableThatDoesNotFitTheFile_IsInvalid(int entry, int change)
    {
        var bytes = Create('j');
        WriteEntry(bytes, entry, (uint)(ReadEntry(bytes, entry) + change));

        var message = AssertInvalid(bytes);

        Assert.Contains($"entry {entry} of the frame offset table", message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The first frame must be a key frame. Near miss: a parser that leaves this to the decoder, so that a search
    ///     for the key frame before a frame runs off the table.
    /// </summary>
    [Fact]
    public void Parse_FirstFrameWithoutKeyMark_IsInvalid()
    {
        var bytes = Create('j');
        WriteEntry(bytes, 0, ReadEntry(bytes, 0) & ~1u);

        var message = AssertInvalid(bytes);

        Assert.Contains("entry 0 of the frame offset table", message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A sound packet that is longer than its frame is refused when the frame is read, with the track's number; one
    ///     that fills the frame to its last byte is not. Near miss: a check against the end of the file.
    /// </summary>
    [Fact]
    public void GetPictureRange_SoundLongerThanItsFrame_IsInvalid()
    {
        var bytes = Create('j');
        var frame = Bink2File.Parse(bytes, Name).GetFrameRange(0);
        var secondSize = (int)frame.Offset + 4 + _firstSound.Length;
        var room = (uint)(frame.End - secondSize - 4);

        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(secondSize), room);
        Assert.Equal(0, Bink2File.Parse(bytes, Name).GetPictureRange(0).Length);

        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(secondSize), room + 1);
        var file = Bink2File.Parse(bytes, Name);
        var refusal = Assert.Throws<InvalidDataException>(() => file.GetPictureRange(0));
        Assert.Contains(Name, refusal.Message, StringComparison.Ordinal);
        Assert.Contains("sound track 1", refusal.Message, StringComparison.Ordinal);
        Assert.Equal(_firstSound, Read(file, file.GetSoundRange(0, 0)));
        Assert.Equal(_nextPicture, file.ReadPicture(1));
    }

    /// <summary>
    ///     Two different frame counts, no width, too many lines, no rate and too many tracks are refused. Near miss: a
    ///     parser that takes the first count and ignores the second.
    /// </summary>
    [Theory]
    [InlineData(16, 2u, "frame counts")]
    [InlineData(20, 0u, "picture size")]
    [InlineData(24, 9000u, "picture size")]
    [InlineData(32, 0u, "frame rate")]
    [InlineData(40, 100_000u, "sound tracks")]
    public void Parse_HeaderOutOfRange_IsInvalid(int offset, uint value, string cause)
    {
        var bytes = Create('j');
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), value);

        var message = AssertInvalid(bytes);

        Assert.Contains(cause, message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Another version letter is named in the refusal, and a Bink 1 file is no Bink 2 movie at all. Near miss: a
    ///     check of the first three letters alone.
    /// </summary>
    [Fact]
    public void Parse_OtherFormats_AreRefused()
    {
        var bytes = Create('j');
        bytes[3] = (byte)'h';
        var refusal = Assert.Throws<NotSupportedException>(() => Bink2File.Parse(bytes, Name));
        Assert.Contains("KB2h", refusal.Message, StringComparison.Ordinal);
        Assert.Contains(Name, refusal.Message, StringComparison.Ordinal);
        Assert.False(Bink2File.IsBink2(bytes));

        "BIKi"u8.CopyTo(bytes);
        Assert.Contains("not a Bink 2 movie", AssertInvalid(bytes), StringComparison.Ordinal);
        Assert.Contains("not a Bink 2 movie", AssertInvalid([]), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The probe needs only the start of the file and its length. Near miss: a probe that compares the length word
    ///     with the bytes it was given.
    /// </summary>
    [Fact]
    public void IsBink2_StartOfTheFile_IsEnough()
    {
        var bytes = Create('j');
        var start = bytes.AsSpan(0, OffsetTable + 8);

        Assert.True(Bink2File.IsBink2(start, bytes.Length));
        Assert.False(Bink2File.IsBink2(start, bytes.Length + 1));
        Assert.False(Bink2File.IsBink2(start));
        Assert.False(Bink2File.IsBink2(start[..OffsetTable], bytes.Length));
    }

    private static byte[] Create(char version) => Bink2MovieFixture.Create(
        version,
        [7, 9],
        [
            ([_firstSound, _secondSound], _keyPicture, true),
            ([[], _secondSound], _nextPicture, false),
            ([_firstSound, []], _keyPicture, true)
        ]);

    /// <summary>Checks that the probe and the parser both refuse the bytes, and gives the parser's message.</summary>
    private static string AssertInvalid(byte[] bytes)
    {
        Assert.False(Bink2File.IsBink2(bytes));
        var refusal = Assert.Throws<InvalidDataException>(() => Bink2File.Parse(bytes, Name));
        Assert.StartsWith(Name + ": ", refusal.Message, StringComparison.Ordinal);
        return refusal.Message;
    }

    private static byte[] Read(Bink2File file, Bink2ByteRange range)
    {
        var bytes = new byte[range.Length];
        file.Read(range, bytes);
        return bytes;
    }

    private static uint ReadEntry(byte[] bytes, int entry) =>
        BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(OffsetTable + (4 * entry)));

    private static void WriteEntry(byte[] bytes, int entry, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(OffsetTable + (4 * entry)), value);

    /// <summary>A stream over bytes that counts what is read from it.</summary>
    private sealed class CountingStream(byte[] bytes) : MemoryStream(bytes, false)
    {
        /// <summary>Bytes read so far.</summary>
        internal int BytesRead { get; private set; }

        /// <summary>Reads and counts bytes.</summary>
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        /// <summary>Reads and counts bytes.</summary>
        public override int Read(Span<byte> buffer)
        {
            // The base class would call the overload with an array, and so this method again.
            var count = Math.Min(buffer.Length, (int)(Length - Position));
            for (var i = 0; i < count; i++)
            {
                buffer[i] = (byte)ReadByte();
            }

            BytesRead += count;
            return count;
        }
    }
}
