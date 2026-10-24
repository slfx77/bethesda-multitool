// SPDX-License-Identifier: 0BSD

using System.Buffers.Binary;
using System.Text.Json;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using BethesdaMultitool.Tests.Core.Media.Opl.Ymfm;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>Actual FM rendering/publication with synthetic install data and independent sample/header expectations.</summary>
public sealed class HmiFmRenderingTests
{
    internal static HmiOpl2DriverInstall Install() => new(HmiOpl2DriverFixture.Image(),
        HmiOpl2DriverFixture.Melodic(), HmiOpl2DriverFixture.Drum());

    internal static byte[] SongBytes(bool fmOnly = false) => HmiSongFixture.Build([new HmiSongFixture.Track
    {
        Channel = 0, Devices = fmOnly ? [0xA002] : [0xA000, 0xA002, 0xA00A],
        Events = [0, 0xB0, 0x69, 1, 0, 0xB0, 7, 127, 0, 0x90, 60, 127, 2, 12, 0xFF, 0x2F, 0]
    }]);

    private static HmiMusicSource Source(bool silent = false) => HmiMusicSource.FromBytes(silent
        ? HmiSongFixture.Build([new HmiSongFixture.Track { Channel = 0, Events = [0, 0xB0, 0x69, 1, 12, 0xFF, 0x2F, 0] }])
        : SongBytes(), "FMOVER_S.HMI", "MIDI.BSA",
        "FMOVER_S.HMI", "original-container-hash");

    private static HmiPlayback EmptyPlayback(long endTick = 1) => new()
    {
        Messages = [], PlayedEvents = [], OutputChannels = new Dictionary<int, int>(),
        Loop = HmiLoopExport.Once, Stop = HmiStop.EndOfTrack, EndTick = endTick
    };

    [Fact]
    public void NativePcmIsTheUnscaledChipAtSampleZeroWithALiteralFrameBound()
    {
        // Independent existing sine fixture: all register setup precedes sample zero. No GM synth or extra gain.
        (byte Register, byte Value)[] setup =
        [(0x01, 0x20), (0x20, 1), (0x23, 0x21), (0x40, 0x3F), (0x43, 0), (0x60, 0),
            (0x63, 0xF0), (0x80, 0), (0x83, 0), (0xE3, 0), (0xC0, 0), (0xA0, 0x44), (0xB0, 0x32)];
        var writes = setup.Select((value, index) => new OplWrite(-1, index, value.Register, value.Value,
            OplWriteCause.Init, 0)).ToArray();
        var reference = new OplTestChip();
        reference.SineVoice();
        var expected = reference.Generate(1024).Select(static value => value / 32768f).ToArray();
        var sink = new PrefixSink(1024);
        var renderer = new FmRenderer(Install());
        var result = renderer.Render(EmptyPlayback(), new FmDriverPlan(writes, new HmiOpl2DriverLog(), default),
            true, sink, TestContext.Current.CancellationToken);

        Assert.Equal(expected, sink.Prefix);
        Assert.Contains(sink.Prefix, static value => value != 0);
        Assert.Equal(356, result.SongFrames); // ceil((8522 / 1193182) * (3579545 / 72)).
        Assert.Equal(497516, result.Frames); // 356 + ceil(10 * 3579545 / 72), a sustained voice reaches the tail cap.
        Assert.Equal(GmTailEnd.Limit, result.TailEnd);
        Assert.Equal(49716, result.SampleRate);
        Assert.Equal(result.Frames, sink.Frames);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    [InlineData(true, 1)]
    public void ExportUsesTheSelectedRateFormatAndOriginalSourceReceipt(bool native, int formatValue)
    {
        var format = (MusicSampleFormat)formatValue;
        using var directory = new CliExeRunner.TempDirectory();
        var source = Source(silent: true);
        var renderer = new FmRenderer(Install());
        // A literal no-note song discriminates the quiet-tail boundary. FM's minimum TL is not a mute control.
        var request = new HmiRenderRequest(0xA002, 0, HmiLoopExport.Once, format);
        var plan = HmiMusicExport.PlanFm(source.Song, request, renderer, native, TestContext.Current.CancellationToken);
        var exported = HmiMusicExport.WriteFm(source, plan, renderer, directory.Path, false, null,
            TestContext.Current.CancellationToken);
        var bytes = File.ReadAllBytes(exported.WavePath);
        var rate = native ? 49716 : 44100;
        Assert.Equal(rate, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(24)));
        Assert.Equal(2, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(22)));
        Assert.Equal(format == MusicSampleFormat.Pcm16 ? 1 : 3, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(20)));
        Assert.Equal(0, exported.Render.Peak);
        Assert.Equal(native ? 24858 : 22050, exported.Render.Frames - exported.Render.SongFrames);
        using var receipt = JsonDocument.Parse(File.ReadAllBytes(exported.ReceiptPath));
        var root = receipt.RootElement;
        Assert.Equal("bmt-fm-render/1", root.GetProperty("schema").GetString());
        Assert.Equal("original-container-hash", root.GetProperty("input").GetProperty("containerSha256").GetString());
        Assert.Equal(source.SongSha256, root.GetProperty("input").GetProperty("songSha256").GetString());
        Assert.Equal("A002", root.GetProperty("song").GetProperty("deviceType").GetString());
        Assert.True(root.GetProperty("song").GetProperty("renderedOnItsDevice").GetBoolean());
        Assert.Equal(0, root.GetProperty("playback").GetProperty("masterVolume").GetInt32());
        var metadata = root.GetProperty("renderer");
        Assert.Equal(1, metadata.GetProperty("masterGain").GetDouble());
        Assert.Equal(3579545.0 / 72, metadata.GetProperty("exactChipRate").GetDouble());
        Assert.Equal(HmiOpl2DriverFixture.ImageSha256, metadata.GetProperty("driverImageSha256").GetString());
        Assert.Equal(HmiOpl2DriverFixture.MelodicSha256, metadata.GetProperty("melodicSha256").GetString());
        Assert.Equal(HmiOpl2DriverFixture.DrumSha256, metadata.GetProperty("drumSha256").GetString());
        Assert.Equal(Enum.GetValues<HmiOpl2DriverLogKey>().Length, metadata.GetProperty("driverLog").GetArrayLength());
        Assert.Empty(Directory.GetFiles(directory.Path, "*.partial*"));
    }

    [Fact]
    public void CanceledPrepublicationKeepsBothPreviousOutputsAndOriginalToken()
    {
        using var directory = new CliExeRunner.TempDirectory();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var source = Source();
        var renderer = new FmRenderer(Install());
        var plan = HmiMusicExport.PlanFm(source.Song, new HmiRenderRequest(0xA002, 0, HmiLoopExport.Once,
            MusicSampleFormat.Pcm16), renderer, cancellationToken: cancellation.Token);
        var wave = Path.Combine(directory.Path, "FMOVER_S.fm.wav");
        var receipt = Path.Combine(directory.Path, "FMOVER_S.render.json");
        File.WriteAllBytes(wave, [7, 8, 9]);
        File.WriteAllText(receipt, "previous receipt");
        var waveChecks = 0;
        var canceled = Assert.ThrowsAny<OperationCanceledException>(() => HmiMusicExport.WriteFm(source, plan,
            renderer, directory.Path, true, path =>
            {
                if (path == wave && ++waveChecks == 2) cancellation.Cancel();
            }, cancellation.Token));
        Assert.Equal(cancellation.Token, canceled.CancellationToken);
        Assert.Equal(new byte[] { 7, 8, 9 }, File.ReadAllBytes(wave));
        Assert.Equal("previous receipt", File.ReadAllText(receipt));
        Assert.Equal(2, Directory.GetFiles(directory.Path).Length);
    }

    [Fact]
    public void RenderAndDriverCancellationAreBoundedAndDoNotReplayTheFactory()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var renderer = new FmRenderer(Install());
        var sink = new PrefixSink(0, cancellation.Cancel);
        var error = Assert.ThrowsAny<OperationCanceledException>(() => renderer.Render(EmptyPlayback(), true,
            sink, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.InRange(sink.Frames, 1, 256);
        Assert.ThrowsAny<OperationCanceledException>(() => HmiOpl2Driver.Play(Install().Image, Install().Melodic,
            Install().Drum, [], cancellation.Token));
        var install = Install();
        Assert.Throws<NotSupportedException>(() => HmiOpl2Driver.Play(install.Image, install.Melodic,
            install.Drum, [], maximumWrites: 1));
    }

    [Theory]
    [InlineData(0xA000)]
    [InlineData(0xA009)]
    public void UnsupportedDeviceIsNotRenderedAsAnotherChip(int device)
    {
        var source = Source();
        Assert.Throws<NotSupportedException>(() => HmiMusicExport.PlanFm(source.Song,
            new HmiRenderRequest((ushort)device, 127, HmiLoopExport.Once, MusicSampleFormat.Pcm16),
            new FmRenderer(Install()), cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public void SourceRelativeInstallNeverBorrowsAnotherInstalledGamesData()
    {
        Assert.Equal(HmiOpl2DriverInstall.DirectoryForSource(Path.GetFullPath("FMOVER_S.HMI")),
            HmiOpl2DriverInstall.DirectoryForSource("FMOVER_S.HMI"));
        using var directory = new CliExeRunner.TempDirectory();
        var dagger = Path.Combine(directory.Path, "DAGGER");
        var arena = Path.Combine(dagger, "ARENA2");
        Directory.CreateDirectory(arena);
        Assert.Equal(dagger, HmiOpl2DriverInstall.DirectoryForSource(Path.Combine(arena, "MIDI.BSA")));
        Assert.Throws<FileNotFoundException>(() => HmiOpl2DriverInstall.LoadForSource(Path.Combine(arena, "MIDI.BSA")));
        File.WriteAllBytes(Path.Combine(dagger, HmiDriverImage.FileName), [1, 2, 3]);
        Assert.Throws<NotSupportedException>(() => HmiOpl2DriverInstall.LoadForSource(Path.Combine(arena, "MIDI.BSA")));
    }

    [Fact]
    public void FmPreviewUsesCapturedInstallAndDoesNotLoadTheGmBank()
    {
        var source = Source();
        var song = new AssetMusicSong(source, DaggerfallSongDevices.Classify(source.Song.Name)) { FmInstall = Install() };
        Assert.True(song.CanPreview);
        var preview = AssetMusicSource.RenderPlaybackPreview(song,
            static () => throw new InvalidOperationException("FM must not load a SoundFont"), TestContext.Current.CancellationToken);
        Assert.Equal(44100, BinaryPrimitives.ReadInt32LittleEndian(preview.Audio.Riff.AsSpan(24)));
        Assert.Equal("ymfm YM3812 81aec25", preview.Status.Synthesizer);
        Assert.Equal(0, preview.Status.LevelDb);
        Assert.NotNull(preview.Status.PeakDbfs);
    }

    [Fact]
    public void StreamingRenderDoesNotAllocateAWholeSongPcmBuffer()
    {
        var renderer = new FmRenderer(Install());
        renderer.Render(EmptyPlayback(), true, new PrefixSink(0), TestContext.Current.CancellationToken);
        var sink = new PrefixSink(0);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var result = renderer.Render(EmptyPlayback(1200), true, sink, TestContext.Current.CancellationToken);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.InRange(allocated, 1, 128 * 1024);
        Assert.True(result.Frames > 500000);
        Assert.Equal(result.Frames, sink.Frames);
    }

    [Fact]
    public void UnprovedBusyDriverBurstRefusesBeforeAnyPcmIsWritten()
    {
        var playback = new HmiPlayback
        {
            Messages = Enumerable.Range(0, 12).Select(index => new HmiPlayedMessage(1, 1, index, 0,
                [0x90, (byte)(60 + index), 127])).ToArray(),
            PlayedEvents = [], OutputChannels = new Dictionary<int, int>(), Loop = HmiLoopExport.Once,
            Stop = HmiStop.EndOfTrack, EndTick = 1
        };
        var sink = new PrefixSink(0);
        var error = Assert.Throws<NotSupportedException>(() => new FmRenderer(Install()).Render(playback, false,
            sink, TestContext.Current.CancellationToken));
        Assert.Contains("busy-driver", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, sink.Frames);
    }

    private sealed class PrefixSink(int retain, Action? afterWrite = null) : IGmRenderSink
    {
        private readonly List<float> _prefix = [];
        public long Frames { get; private set; }
        public float[] Prefix => _prefix.ToArray();
        public void Write(ReadOnlySpan<float> left, ReadOnlySpan<float> right)
        {
            Assert.True(left.SequenceEqual(right));
            for (var index = 0; index < left.Length && _prefix.Count < retain; index++) _prefix.Add(left[index]);
            Frames += left.Length;
            afterWrite?.Invoke();
        }
    }
}
