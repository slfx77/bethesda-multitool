using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Avi;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Avi;

/// <summary>
///     The AVI index over synthetic files built here by the public RIFF AVI layout: which picture each frame shows,
///     the key pictures, the sound bytes, the file FFmpeg is handed for a jump, and every refusal of the strict
///     profile.
/// </summary>
public sealed class AviFileTests
{
    /// <summary>
    ///     A picture, a sound chunk, a <c>rec </c> list holding an empty frame and a sound chunk, a picture that is no
    ///     key, a key picture and an empty frame.
    /// </summary>
    private static readonly Entry[] Standard =
    [
        new("00dc", 3, Key: true), new("01wb", 2), new("00dc", 0, Rec: true), new("01wb", 3, Rec: true),
        new("00dc", 2), new("00dc", 4, Key: true), new("00dc", 0)
    ];

    [Fact]
    public void FramesShowTheirPictureOrTheOneBefore()
    {
        var file = AviFile.Parse(Build(Standard), "synthetic.avi", Token);

        Assert.Equal((5, 3, 2), (file.FrameCount, file.PictureCount, file.RepeatedFrameCount));
        int[] pictures = [0, 0, 1, 2, 2];
        Assert.Equal(pictures, Enumerable.Range(0, file.FrameCount).Select(file.PictureOf));
        Assert.True(file.KeysFromIndex);
        Assert.Equal(2, file.KeyPictureCount);
        int[] keys = [0, 0, 2];
        Assert.Equal(keys, Enumerable.Range(0, file.PictureCount).Select(file.KeyPictureAtOrBefore));
        Assert.Equal(("cvid", 4, 2, 15, 1), (file.Video.Compression, file.Video.Width, file.Video.Height,
            file.Video.Rate, file.Video.Scale));
        Assert.Equal(5 / 15.0, file.DurationSeconds, 12);
    }

    [Fact]
    public void TheSoundIsItsChunksInFileOrder()
    {
        var file = AviFile.Parse(Build(Standard), "synthetic.avi", Token);

        var sound = Assert.IsType<AviSound>(file.Sound);
        Assert.Null(sound.UnavailableReason);
        Assert.Equal((1, 1, 22050, 8, 5L), (sound.FormatTag, sound.Channels, sound.SampleRate, sound.BitsPerSample,
            sound.ByteCount));
        byte[] expected = [.. Data(1, 2), .. Data(3, 3)];
        Assert.Equal(expected, file.ReadSoundBytes());
    }

    [Fact]
    public void AJumpHandsFfmpegTheHeaderAndThePicturesFromTheKeyOn()
    {
        var bytes = Build(Standard);
        var file = AviFile.Parse(bytes, "synthetic.avi", Token);

        var fromKey = Join(file.InputFrom(2));
        Assert.True(AviFile.IsAvi(fromKey));
        Assert.Equal((uint)(fromKey.Length - 8), BinaryPrimitives.ReadUInt32LittleEndian(fromKey.AsSpan(4)));
        var tail = AviFile.Parse(fromKey, "tail.avi", Token);
        Assert.Equal((1, 1, false), (tail.FrameCount, tail.PictureCount, tail.KeysFromIndex));
        Assert.Null(tail.Sound!.UnavailableReason);
        Assert.Equal(0, tail.Sound.ByteCount);
        byte[] lastChunk = [.. "00dc"u8, 4, 0, 0, 0, .. Data(5, 4)];
        Assert.Equal(lastChunk, fromKey[^12..]);

        // The odd picture is padded to an even length, so the next chunk is found where RIFF puts it.
        var whole = AviFile.Parse(Join(file.InputFrom(0)), "whole.avi", Token);
        Assert.Equal((3, 3), (whole.FrameCount, whole.PictureCount));

        Assert.Throws<ArgumentOutOfRangeException>(() => file.InputFrom(1));
    }

    [Fact]
    public void WithoutAMatchingIndexOnlyTheFirstPictureIsAKey()
    {
        byte[][] files =
            [Build(Standard, new Spec { Index = false }), Build(Standard, new Spec { IndexSizeOff = true })];
        foreach (var bytes in files)
        {
            var file = AviFile.Parse(bytes, "synthetic.avi", Token);
            Assert.False(file.KeysFromIndex);
            Assert.Equal(1, file.KeyPictureCount);
            Assert.Equal(0, file.KeyPictureAtOrBefore(2));
        }
    }

    [Fact]
    public void TheStrictProfileRefusesWhatItDoesNotRead()
    {
        Assert.Throws<NotSupportedException>(() => Parse([new("00dc", 0, Key: true), new("00dc", 2, Key: true)]));
        Assert.Throws<NotSupportedException>(() => Parse([new("00dc", 2, Key: true), new("00pc", 4)]));
        Assert.Throws<NotSupportedException>(() => Parse([new("00dc", 2), new("00dc", 2, Key: true)]));
        Assert.Throws<NotSupportedException>(() => Parse(Standard, new Spec { VideoStart = 3 }));
        Assert.Throws<NotSupportedException>(() => Parse(Standard, new Spec { SecondRiff = true }));
        Assert.Throws<NotSupportedException>(() => Parse(Standard, new Spec { SuperIndex = true }));
        Assert.Throws<InvalidDataException>(() => Parse(Standard, new Spec { NoVideo = true }));
        Assert.Throws<InvalidDataException>(() => AviFile.Parse(Build(Standard)[..^4], "short.avi", Token));
        Assert.Throws<InvalidDataException>(() => AviFile.Parse("RIFF\0\0\0\0WAVE"u8.ToArray(), "sound.wav", Token));

        var runaway = Build(Standard);
        var movi = IndexOf(runaway, "movi"u8);
        BinaryPrimitives.WriteUInt32LittleEndian(runaway.AsSpan(movi + 8), 0x7FFFFFF0);
        Assert.Throws<InvalidDataException>(() => AviFile.Parse(runaway, "runaway.avi", Token));
    }

    [Fact]
    public void ASoundThatIsNotPlainPcmIsListedWithItsReason()
    {
        Assert.Contains("not PCM", Parse(Standard, new Spec { SoundTag = 2 }).Sound!.UnavailableReason);
        Assert.Contains("12-bit", Parse(Standard, new Spec { SoundBits = 12 }).Sound!.UnavailableReason);
        Assert.Contains("late", Parse(Standard, new Spec { SoundStart = 5 }).Sound!.UnavailableReason);
    }

    [Fact]
    public void AnAviNameIsAMovie()
    {
        Assert.True(ClassicDecodedMediaDecoders.IsMovieName("xcar.avi"));
        Assert.True(ClassicDecodedMediaDecoders.IsMovieName("SKYNET.AVI"));
        Assert.False(ClassicDecodedMediaDecoders.IsMovieName("SKYNET.AVIX"));
    }

    [Fact]
    public async Task ThePlayerListsTheStreamsAtTheStoredRate()
    {
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to open an AVI movie.");
        var token = TestContext.Current.CancellationToken;

        await using var decoder = ClassicDecodedMediaDecoders.Open(Build(Standard), "synthetic.avi", "test:avi",
            FlicPlayback.Format, null, token);
        Assert.IsType<AviDecodedMediaDecoder>(decoder);
        Assert.Equal(5, decoder.FrameCount);
        var video = decoder.Description.Tracks[0];
        Assert.Equal("AVI.cvid", video.Codec);
        Assert.Equal((4, 2, (15, 1)), (video.Video!.StoredWidth, video.Video.StoredHeight,
            Assert.NotNull(video.Video.NominalFrameRate)));
        var sound = decoder.Description.Tracks[1];
        Assert.True(sound.IsSupported);
        Assert.Equal((22050, 1), (sound.Audio!.SampleRate, sound.Audio.Channels));

        await using var silent = ClassicDecodedMediaDecoders.Open(Build(Standard, new Spec { SoundTag = 2 }),
            "adpcm.avi", "test:adpcm", FlicPlayback.Format, null, token);
        Assert.False(silent.Description.Tracks[1].IsSupported);
        Assert.Contains("adpcm.avi", silent.Description.Tracks[1].UnsupportedReason);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static AviFile Parse(Entry[] entries, Spec? spec = null) =>
        AviFile.Parse(Build(entries, spec), "synthetic.avi", Token);

    /// <summary>The bytes of entry <paramref name="index" />: distinct in every entry.</summary>
    private static byte[] Data(int index, int length) =>
        Enumerable.Range(0, length).Select(k => (byte)((index * 16) + k + 1)).ToArray();

    private static byte[] Join(IReadOnlyList<ReadOnlyMemory<byte>> pieces) =>
        pieces.SelectMany(piece => piece.ToArray()).ToArray();

    private static int IndexOf(byte[] bytes, ReadOnlySpan<byte> text) => bytes.AsSpan().IndexOf(text);

    /// <summary>Builds an AVI file: a header list of a video and a sound stream, the movie list, its index.</summary>
    private static byte[] Build(Entry[] entries, Spec? spec = null)
    {
        spec ??= new Spec();
        var avih = new byte[56];
        BinaryPrimitives.WriteUInt32LittleEndian(avih, 66667);
        BinaryPrimitives.WriteUInt32LittleEndian(avih.AsSpan(12), 0x10);
        BinaryPrimitives.WriteUInt32LittleEndian(avih.AsSpan(24), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(avih.AsSpan(32), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(avih.AsSpan(36), 2);
        var videoHeader = StreamHeader(spec.NoVideo ? "txts" : "vids", "cvid", 1, 15, spec.VideoStart);
        var bitmap = new byte[40];
        BinaryPrimitives.WriteUInt32LittleEndian(bitmap, 40);
        BinaryPrimitives.WriteInt32LittleEndian(bitmap.AsSpan(4), 4);
        BinaryPrimitives.WriteInt32LittleEndian(bitmap.AsSpan(8), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(bitmap.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bitmap.AsSpan(14), 24);
        "cvid"u8.CopyTo(bitmap.AsSpan(16));
        var soundHeader = StreamHeader("auds", "\0\0\0\0", 1, 22050, spec.SoundStart);
        var wave = new byte[16];
        BinaryPrimitives.WriteUInt16LittleEndian(wave, spec.SoundTag);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(4), 22050);
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(8), 22050);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(12), (ushort)Math.Max(1, spec.SoundBits / 8));
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(14), spec.SoundBits);
        byte[][] videoParts = spec.SuperIndex
            ? [Chunk("strh", videoHeader), Chunk("strf", bitmap), Chunk("indx", new byte[24])]
            : [Chunk("strh", videoHeader), Chunk("strf", bitmap)];
        var headerList = List("hdrl", Chunk("avih", avih), List("strl", videoParts),
            List("strl", Chunk("strh", soundHeader), Chunk("strf", wave)));

        var movie = new List<byte[]>();
        var index = new List<byte>();
        var record = new List<byte[]>();
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            var chunk = Chunk(entry.Id, Data(i, entry.Length));
            if (entry.Rec)
            {
                record.Add(chunk);
            }
            else
            {
                Flush(movie, record, index);
                movie.Add(chunk);
            }

            var size = entry.Length + (spec.IndexSizeOff && entry.Id.EndsWith("dc", StringComparison.Ordinal) ? 1 : 0);
            index.AddRange(IndexEntry(entry.Id, entry.Key ? 0x10u : 0, (uint)size));
        }

        Flush(movie, record, index);
        byte[][] body = spec.Index
            ? [headerList, List("movi", [.. movie]), Chunk("idx1", [.. index])]
            : [headerList, List("movi", [.. movie])];
        var riff = Chunk("RIFF", Concat([Encoding.ASCII.GetBytes("AVI "), .. body]));
        return spec.SecondRiff
            ? Concat(riff, Chunk("RIFF", Concat(Encoding.ASCII.GetBytes("AVIX"), List("movi"))))
            : riff;
    }

    /// <summary>Closes an open <c>rec </c> list into the movie list and gives it an index entry.</summary>
    private static void Flush(List<byte[]> movie, List<byte[]> record, List<byte> index)
    {
        if (record.Count == 0)
        {
            return;
        }

        movie.Add(List("rec ", [.. record]));
        index.InsertRange(0, IndexEntry("rec ", 1, 0));
        record.Clear();
    }

    private static byte[] IndexEntry(string id, uint flags, uint size)
    {
        var entry = new byte[16];
        Encoding.ASCII.GetBytes(id, entry);
        BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(4), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(12), size);
        return entry;
    }

    private static byte[] StreamHeader(string type, string handler, uint scale, uint rate, uint start)
    {
        var header = new byte[56];
        Encoding.Latin1.GetBytes(type, header);
        Encoding.Latin1.GetBytes(handler, header.AsSpan(4));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(20), scale);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(24), rate);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(28), start);
        return header;
    }

    private static byte[] List(string kind, params byte[][] parts) =>
        Chunk("LIST", Concat([Encoding.ASCII.GetBytes(kind), .. parts]));

    private static byte[] Chunk(string id, byte[] data)
    {
        var chunk = new byte[8 + data.Length + (data.Length & 1)];
        Encoding.ASCII.GetBytes(id, chunk);
        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)data.Length);
        data.CopyTo(chunk, 8);
        return chunk;
    }

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    /// <summary>One chunk of the movie list.</summary>
    private sealed record Entry(string Id, int Length, bool Key = false, bool Rec = false);

    /// <summary>What a built file changes from the standard one.</summary>
    private sealed record Spec
    {
        public bool Index { get; init; } = true;
        public bool IndexSizeOff { get; init; }
        public uint VideoStart { get; init; }
        public ushort SoundTag { get; init; } = 1;
        public ushort SoundBits { get; init; } = 8;
        public uint SoundStart { get; init; }
        public bool SuperIndex { get; init; }
        public bool SecondRiff { get; init; }
        public bool NoVideo { get; init; }
    }
}
