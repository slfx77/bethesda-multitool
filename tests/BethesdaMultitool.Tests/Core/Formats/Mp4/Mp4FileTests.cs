using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Mp4;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Mp4;

/// <summary>
///     The MP4 index over synthetic files built here by the ISO base media file format: display order from the
///     composition offsets, the key pictures a decode starts from (an open group of pictures is no key), the H.264
///     stream FFmpeg is handed, the ADTS sound and its edit, and every refusal of the strict profile.
/// </summary>
public sealed class Mp4FileTests
{
    /// <summary>
    ///     Seven pictures decoded I P B B I P B and shown I B B P I B P: composition times 200 to 800 in steps of 100,
    ///     sync samples at decode 0 and 4, both closed.
    /// </summary>
    private static readonly long[] Closed = [200, 500, 300, 400, 600, 800, 700];

    /// <summary>
    ///     The same display times decoded I P B B I B P: the B decoded after the second sync sample shows before it, so
    ///     that group is open.
    /// </summary>
    private static readonly long[] Open = [200, 500, 300, 400, 700, 600, 800];

    /// <summary>Three AAC frames of distinct bytes.</summary>
    private static readonly byte[][] Frames = [[0x21, 0x10, 0x04], [0x21, 0x11], [0x21, 0x12, 0x13, 0x14]];

    [Fact]
    public void PicturesShowInCompositionOrderAndDecodesStartAtClosedSyncSamples()
    {
        var file = Parse(new Spec());

        Assert.Equal((7, 2), (file.PictureCount, file.KeyPictureCount));
        Assert.Equal(("avc1", 64, 48, 1000u, (long?)100), (file.Video.Codec, file.Video.Width, file.Video.Height,
            file.Video.Timescale, file.PictureDuration));
        long[] starts = [0, 100, 200, 300, 400, 500, 600, 700];
        Assert.Equal(starts, file.PictureStarts);
        int[] keys = [0, 0, 0, 0, 4, 4, 4];
        Assert.Equal(keys, Enumerable.Range(0, file.PictureCount).Select(file.KeyPictureAtOrBefore));
        Assert.Equal(0.7, file.DurationSeconds, 12);
    }

    [Fact]
    public void EachPictureShowsUntilTheNextOnesTimeAndTheEditCutsTheEnd()
    {
        var uneven = Parse(new Spec { Composition = [200, 500, 300, 400, 650, 800, 700] });
        long[] unevenStarts = [0, 100, 200, 300, 450, 500, 600, 700];
        Assert.Equal(unevenStarts, uneven.PictureStarts);
        Assert.Null(uneven.PictureDuration);

        // 550 ms from 200 end at 750: the picture at 800 does not show, the one at 700 shows for 50.
        var cut = Parse(new Spec { VideoEditMilliseconds = 550 });
        long[] cutStarts = [0, 100, 200, 300, 400, 500, 550];
        Assert.Equal((6, 2, 0.55), (cut.PictureCount, cut.KeyPictureCount, cut.DurationSeconds));
        Assert.Equal(cutStarts, cut.PictureStarts);

        // Cut before the second key picture, which then is no start for a jump.
        var early = Parse(new Spec { VideoEditMilliseconds = 350 });
        Assert.Equal((4, 1), (early.PictureCount, early.KeyPictureCount));

        // Without an edit the movie starts at 0: the first picture shows until the second's time (the sound keeps
        // step), and the last lasts its own sample duration.
        long[] unedited = [0, 300, 400, 500, 600, 700, 800, 900];
        Assert.Equal(unedited, Parse(new Spec { VideoEdits = 0 }).PictureStarts);
    }

    [Fact]
    public void ASyncSampleWhoseGroupIsOpenIsNoKey()
    {
        var file = Parse(new Spec { Composition = Open });

        Assert.Equal(1, file.KeyPictureCount);
        Assert.All(Enumerable.Range(0, file.PictureCount),
            picture => Assert.Equal(0, file.KeyPictureAtOrBefore(picture)));
    }

    [Fact]
    public void FfmpegGetsTheParameterSetsThenEveryUnitFromTheKeyOnAfterAStartCode()
    {
        var file = Parse(new Spec());

        byte[] head = [0, 0, 0, 1, 0x67, 0x64, 0x00, 0x28, 0, 0, 0, 1, 0x68, 0xEE];
        byte[] whole = [.. head, .. Units(0, 7)];
        byte[] fromKey = [.. head, .. Units(4, 7)];
        Assert.Equal(whole, Join(file.InputFrom(0)));
        Assert.Equal(fromKey, Join(file.InputFrom(4)));
        Assert.Throws<ArgumentOutOfRangeException>(() => file.InputFrom(2));
    }

    [Fact]
    public void TheSoundIsAdtsFramesAndItsEditSkipsAndCutsIt()
    {
        var file = Parse(new Spec());

        var sound = Assert.IsType<Mp4Sound>(file.Sound);
        Assert.Null(sound.UnavailableReason);
        Assert.Equal((44100, 2, 3, 1024L, 1764L), (sound.SampleRate, sound.Channels, sound.FrameCount,
            sound.SkipFrames, sound.SampleFrames));
        byte[] first = [0xFF, 0xF1, 0x50, 0x80, 0x01, 0x5F, 0xFC, .. Frames[0]];
        var adts = file.ReadSoundAdts();
        Assert.Equal(first, adts[..first.Length]);
        Assert.Equal(Frames.Sum(static frame => 7 + frame.Length), adts.Length);

        // 50 ms come to 2,205 sample frames, more than the 2,048 after the skip: the media's end is the sound's.
        Assert.Equal(2048, Parse(new Spec { SoundEditMilliseconds = 50 }).Sound!.SampleFrames);
        var whole = Parse(new Spec { SoundEdit = false }).Sound!;
        Assert.Equal((0L, 3072L), (whole.SkipFrames, whole.SampleFrames));
    }

    [Fact]
    public void ASoundOutsideTheProfileIsListedWithItsReason()
    {
        Assert.Contains("object type 5", Parse(new Spec { Configuration = [0x2A, 0x10] }).Sound!.UnavailableReason);
        Assert.Contains("configuration 6", Parse(new Spec { Configuration = [0x12, 0x30] }).Sound!.UnavailableReason);
        Assert.Contains("960-sample", Parse(new Spec { Configuration = [0x12, 0x14] }).Sound!.UnavailableReason);
        Assert.Contains("spectral band replication",
            Parse(new Spec { Configuration = [0x12, 0x10, 0x56, 0xE5, 0x80] }).Sound!.UnavailableReason);
        Assert.Null(Parse(new Spec { Configuration = [0x12, 0x10, 0x56, 0xE5, 0x00] }).Sound!.UnavailableReason);

        // A sound track whose tables cannot be read is listed too; the pictures still play.
        var unread = Parse(new Spec { SoundDescriptor = "wave" });
        Assert.Equal(7, unread.PictureCount);
        Assert.Contains("'esds'", unread.Sound!.UnavailableReason);

        var other = Parse(new Spec { SoundEntry = "ac-3" });
        Assert.Contains("'ac-3'", other.Sound!.UnavailableReason);
        Assert.Throws<InvalidOperationException>(() => other.ReadSoundAdts());
        Assert.Null(Parse(new Spec { Sound = false }).Sound);
    }

    [Fact]
    public void FilesOutsideTheProfileAreRefusedWithTheirReason()
    {
        Assert.Contains("'hvc1'", Refused<NotSupportedException>(new Spec { VideoEntry = "hvc1" }));
        Assert.Contains("first picture", Refused<NotSupportedException>(new Spec { VideoEditStart = 300 }));
        Assert.Contains("first picture", Refused<NotSupportedException>(new Spec { VideoEditStart = 100 }));
        Assert.Contains("2 edits", Refused<NotSupportedException>(new Spec { VideoEdits = 2 }));
        Assert.Contains("key picture", Refused<NotSupportedException>(new Spec { Sync = [5] }));
        Assert.Contains("fragmented", Refused<NotSupportedException>(new Spec { Fragment = true }));
    }

    [Fact]
    public void MalformedFilesAreInvalid()
    {
        Assert.Throws<InvalidDataException>(() => Mp4File.Parse("RIFF\0\0\0\0AVI "u8.ToArray(), "x.mp4", Token));
        Assert.Contains("'moov'", Refused<InvalidDataException>(new Spec { Movie = false }));
        Assert.Contains("do not fit", Refused<InvalidDataException>(new Spec { ChunkShift = 1 << 20 }));
        Assert.Contains("does not fit", Refused<InvalidDataException>(new Spec { HugeConstantSize = true }));
        Assert.Contains("unit of", Refused<InvalidDataException>(new Spec { UnitLengthShift = 9 }));
        Assert.Contains("sync sample", Refused<InvalidDataException>(new Spec { Sync = [1, 9] }));
        Assert.Contains("same time",
            Refused<InvalidDataException>(new Spec { Composition = [200, 500, 300, 300, 600, 800, 700] }));
    }

    [Fact]
    public void AnMp4NameIsAMovie()
    {
        Assert.True(ClassicDecodedMediaDecoders.IsMovieName("ShaderLoadingScreen.mp4"));
        Assert.True(ClassicDecodedMediaDecoders.IsMovieName("INTRO.MP4"));
        Assert.False(ClassicDecodedMediaDecoders.IsMovieName("intro.mp4.txt"));
        Assert.True(Mp4File.IsMp4(Build(new Spec())));
        Assert.False(Mp4File.IsMp4("RIFF\0\0\0\0AVI "u8));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Mp4File Parse(Spec spec) => Mp4File.Parse(Build(spec), "synthetic.mp4", Token);

    private static string Refused<TException>(Spec spec)
        where TException : Exception =>
        Assert.Throws<TException>(() => Mp4File.Parse(Build(spec), "synthetic.mp4", Token)).Message;

    private static byte[] Join(IReadOnlyList<ReadOnlyMemory<byte>> pieces) =>
        pieces.SelectMany(static piece => piece.ToArray()).ToArray();

    /// <summary>The units of samples from <paramref name="first" /> up to <paramref name="end" />.</summary>
    private static byte[] Units(int first, int end) => Enumerable.Range(first, end - first)
        .SelectMany(static sample => UnitsOf(sample).SelectMany(static unit => (byte[])[0, 0, 0, 1, .. unit]))
        .ToArray();

    /// <summary>A key sample holds an SEI unit and a slice, any other one slice: distinct bytes in each.</summary>
    private static byte[][] UnitsOf(int sample) => sample is 0 or 4
        ? [[0x06, 0xEE, 0x80], [0x65, (byte)sample]]
        : [[0x41, (byte)sample, 0x9A]];

    /// <summary>Builds an MP4 file: the file type, the media, then the movie, as in the remaster's file.</summary>
    private static byte[] Build(Spec spec)
    {
        var ftyp = Box("ftyp", "isom"u8.ToArray(), U32(512), "isomiso2avc1mp41"u8.ToArray());
        var samples = Enumerable.Range(0, spec.Composition.Length).Select(sample => UnitsOf(sample)
            .SelectMany(unit => (byte[])[.. U32(unit.Length + (sample == 3 ? spec.UnitLengthShift : 0)), .. unit])
            .ToArray()).ToArray();
        var media = Box("mdat", [.. samples.SelectMany(static sample => sample), .. Frames.SelectMany(static f => f)]);
        var at = ftyp.Length + 8 + spec.ChunkShift;
        List<uint> videoChunks = [];
        foreach (var sample in samples)
        {
            videoChunks.Add((uint)at);
            at += sample.Length;
        }

        List<byte[]> movie = [Full("mvhd", 0, U32(0), U32(0), U32(1000), U32(700), new byte[80]),
            VideoTrack(spec, samples, videoChunks)];
        if (spec.Sound)
        {
            movie.Add(SoundTrack(spec, (uint)at));
        }

        List<byte[]> file = [ftyp, media];
        if (spec.Movie)
        {
            file.Add(Box("moov", [.. movie]));
        }

        if (spec.Fragment)
        {
            file.Add(Box("moof", Full("mfhd", 0, U32(1))));
        }

        return [.. file.SelectMany(static part => part)];
    }

    private static byte[] VideoTrack(Spec spec, byte[][] samples, List<uint> chunks)
    {
        var entry = new byte[78];
        BinaryPrimitives.WriteUInt16BigEndian(entry.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt16BigEndian(entry.AsSpan(24), 64);
        BinaryPrimitives.WriteUInt16BigEndian(entry.AsSpan(26), 48);
        byte[] configuration = [1, 0x64, 0x00, 0x28, 0xFF, 0xE1, 0, 4, 0x67, 0x64, 0x00, 0x28, 1, 0, 2, 0x68, 0xEE];
        var description = Full("stsd", 0, U32(1), Box(spec.VideoEntry, entry, Box("avcC", configuration)));
        var count = spec.Composition.Length;
        var offsets = Enumerable.Range(0, count)
            .Select(sample => (byte[])[.. U32(1), .. U32(spec.Composition[sample] - (100 * sample))]);
        List<byte[]> tables =
        [
            description, Table("stts", [[.. U32(count), .. U32(100)]]), Table("ctts", offsets),
            Table("stss", spec.Sync.Select(static number => U32(number))),
            Table("stsc", [[.. U32(1), .. U32(1), .. U32(1)]]),
            spec.HugeConstantSize
                ? Full("stsz", 0, U32(1), U32(int.MaxValue / 4))
                : Full("stsz", 0, U32(0), U32(count), [.. samples.SelectMany(static sample => U32(sample.Length))]),
            Table("stco", chunks.Select(static chunk => U32(chunk)))
        ];
        byte[] edit = [.. U32(spec.VideoEditMilliseconds), .. U32(spec.VideoEditStart), .. U32(0x10000)];
        var edits = Enumerable.Repeat(edit, spec.VideoEdits);
        return Box("trak", Box("edts", Table("elst", edits)), Media(1000, "vide", tables));
    }

    private static byte[] SoundTrack(Spec spec, uint chunk)
    {
        var entry = new byte[28];
        BinaryPrimitives.WriteUInt16BigEndian(entry.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt16BigEndian(entry.AsSpan(16), 2);
        BinaryPrimitives.WriteUInt16BigEndian(entry.AsSpan(18), 16);
        BinaryPrimitives.WriteUInt32BigEndian(entry.AsSpan(24), 44100u << 16);
        byte[] specific = [5, (byte)spec.Configuration.Length, .. spec.Configuration];
        byte[] decoder = [4, (byte)(13 + specific.Length), 0x40, 0x15, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, .. specific];
        byte[] stream = [3, (byte)(3 + decoder.Length + 3), 0, 1, 0, .. decoder, 6, 1, 2];
        var description = Full("stsd", 0, U32(1), Box(spec.SoundEntry, entry, Full(spec.SoundDescriptor, 0, stream)));
        List<byte[]> tables =
        [
            description, Table("stts", [[.. U32(Frames.Length), .. U32(1024)]]),
            Table("stsc", [[.. U32(1), .. U32(Frames.Length), .. U32(1)]]),
            Full("stsz", 0, U32(0), U32(Frames.Length), [.. Frames.SelectMany(static frame => U32(frame.Length))]),
            Table("stco", [U32(chunk)])
        ];
        var track = Media(44100, "soun", tables);
        byte[] edit = [.. U32(spec.SoundEditMilliseconds), .. U32(1024), .. U32(0x10000)];
        return spec.SoundEdit ? Box("trak", Box("edts", Table("elst", [edit])), track) : Box("trak", track);
    }

    private static byte[] Media(uint timescale, string handler, List<byte[]> tables) => Box("mdia",
        Full("mdhd", 0, U32(0), U32(0), U32(timescale), U32(0), U32(0)),
        Full("hdlr", 0, U32(0), Encoding.ASCII.GetBytes(handler), new byte[13]),
        Box("minf", Box("stbl", [.. tables])));

    private static byte[] Table(string type, IEnumerable<byte[]> entries)
    {
        var list = entries.ToList();
        return Full(type, 0, U32(list.Count), [.. list.SelectMany(static entry => entry)]);
    }

    private static byte[] Full(string type, byte version, params byte[][] parts) =>
        Box(type, [[version, 0, 0, 0], .. parts]);

    private static byte[] Box(string type, params byte[][] parts)
    {
        var box = new byte[8 + parts.Sum(static part => part.Length)];
        BinaryPrimitives.WriteUInt32BigEndian(box, (uint)box.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(box, 4);
        var at = 8;
        foreach (var part in parts)
        {
            part.CopyTo(box, at);
            at += part.Length;
        }

        return box;
    }

    private static byte[] U32(long value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, unchecked((uint)value));
        return bytes;
    }

    /// <summary>What a synthetic file varies from the standard one.</summary>
    private sealed record Spec
    {
        public long[] Composition { get; init; } = Closed;
        public int[] Sync { get; init; } = [1, 5];
        public string VideoEntry { get; init; } = "avc1";
        public int VideoEdits { get; init; } = 1;
        public int VideoEditStart { get; init; } = 200;
        public int VideoEditMilliseconds { get; init; } = 700;
        public bool Sound { get; init; } = true;
        public string SoundEntry { get; init; } = "mp4a";

        public string SoundDescriptor { get; init; } = "esds";

        public bool HugeConstantSize { get; init; }
        public byte[] Configuration { get; init; } = [0x12, 0x10];
        public bool SoundEdit { get; init; } = true;
        public int SoundEditMilliseconds { get; init; } = 40;
        public bool Movie { get; init; } = true;
        public bool Fragment { get; init; }
        public int ChunkShift { get; init; }
        public int UnitLengthShift { get; init; }
    }
}
