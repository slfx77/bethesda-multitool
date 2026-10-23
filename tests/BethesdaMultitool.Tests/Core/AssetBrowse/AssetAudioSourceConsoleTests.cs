using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Assets pane's audio route for the Morrowind Xbox discs (Track I packages 9 and 10), on hand-built files in a
///     loose tree: an Xbox IMA ADPCM .wav (which Media Foundation opens but cannot decode, 0xC00D5212) and an AIFF named
///     .wav (which it opens under no name, 0xC00D36C4) are converted to the canonical PCM WAV the converted-audio player
///     takes; a .wma is listed as audio and passes through; a PCM .wav still passes through unchanged.
/// </summary>
public sealed class AssetAudioSourceConsoleTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-console-audio-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     An Xbox ADPCM .wav plays as 16-bit PCM at its own rate and channel count, holding the hand-computed samples:
    ///     before, its bytes went to Media Foundation as they were and failed to open a decoder.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TryLoad_XboxAdpcm_ConvertsToPcm(int channels)
    {
        var block = channels == 1 ? ConsoleAudioFixtures.MonoBlock() : ConsoleAudioFixtures.StereoBlock();
        Write("cave_wind.wav", ConsoleAudioFixtures.XboxWave(channels, block));
        using var session = Open();

        var sound = AssetAudioSource.TryLoad(session, Node(session, "cave_wind.wav"),
            TestContext.Current.CancellationToken);

        Assert.True(sound.HasValue);
        var playable = sound.GetValueOrDefault();
        Assert.Equal((ConsoleAudioFixtures.Rate, 16, channels), (playable.SampleRate, playable.BitsPerSample,
            playable.Channels));
        Assert.Equal(64, playable.FrameCount);
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(playable.Riff.AsSpan(20)));
        var expected = channels == 1 ? ConsoleAudioFixtures.MonoSamples() : ConsoleAudioFixtures.StereoSamples();
        Assert.Equal(expected, ConsoleAudioFixtures.PcmSamples(playable.Riff));
    }

    /// <summary>
    ///     An AIFF named .wav plays as PCM, found by its bytes: its samples turned little-endian at its own rate. Before,
    ///     the name sent it to Media Foundation, which refuses AIFF.
    /// </summary>
    [Fact]
    public void TryLoad_AiffNamedWav_ConvertsToPcm()
    {
        Write("runl2.wav", ConsoleAudioFixtures.MonoAiff());
        using var session = Open();

        var sound = AssetAudioSource.TryLoad(session, Node(session, "runl2.wav"), TestContext.Current.CancellationToken);

        Assert.True(sound.HasValue);
        var playable = sound.GetValueOrDefault();
        short[] expected = [0x0102, -2, short.MaxValue, short.MinValue];
        Assert.Equal((44_100, 16, 1, 4), (playable.SampleRate, playable.BitsPerSample, playable.Channels,
            playable.FrameCount));
        Assert.Equal(expected, ConsoleAudioFixtures.PcmSamples(playable.Riff));
    }

    /// <summary>
    ///     A .wma is audio and passes through as it is, its rate left to the player: the prepared file is named .wma from
    ///     its ASF bytes, which Media Foundation decodes. Before, .wma was not an audio extension, so the pane listed the
    ///     music as raw data.
    /// </summary>
    [Fact]
    public void Wma_IsAudioAndPassesThrough()
    {
        var bytes = ConsoleAudioFixtures.Asf();
        Write("Morrowind Title.wma", bytes);
        using var session = Open();
        var node = Node(session, "Morrowind Title.wma");

        var sound = AssetAudioSource.TryLoad(session, node, TestContext.Current.CancellationToken);

        Assert.Equal(AssetNodeKind.Audio, node.Kind);
        Assert.True(AssetAudioSource.CanPlay(node));
        Assert.True(sound.HasValue);
        var playable = sound.GetValueOrDefault();
        Assert.Equal(bytes, playable.Riff);
        Assert.Equal(0, playable.SampleRate);
        Assert.Equal(".wma", AudioContainerFormat.ExtensionFor(playable.Riff));
    }

    /// <summary>The control: a PCM .wav (Media\choose.wav on the discs) still passes through byte for byte.</summary>
    [Fact]
    public void TryLoad_PcmWave_StillPassesThrough()
    {
        var bytes = WavWriter.BuildPcm(new byte[8], ConsoleAudioFixtures.Rate, 16, 1);
        Write("choose.wav", bytes);
        using var session = Open();

        var sound = AssetAudioSource.TryLoad(session, Node(session, "choose.wav"), TestContext.Current.CancellationToken);

        Assert.True(sound.HasValue);
        Assert.Equal(bytes, sound.GetValueOrDefault().Riff);
        Assert.Equal(0, sound.GetValueOrDefault().SampleRate);
    }

    /// <summary>
    ///     A malformed Xbox ADPCM .wav (a block header's step index 89) loads nothing rather than passing bytes the player
    ///     cannot decode.
    /// </summary>
    [Fact]
    public void TryLoad_MalformedXboxAdpcm_LoadsNothing()
    {
        var block = ConsoleAudioFixtures.MonoBlock();
        block[2] = 89;
        Write("broken.wav", ConsoleAudioFixtures.XboxWave(1, block));
        using var session = Open();

        Assert.Null(AssetAudioSource.TryLoad(session, Node(session, "broken.wav"), TestContext.Current.CancellationToken));
    }

    private void Write(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(_root, name), bytes);

    private AssetBrowseSession Open()
    {
        var fileSystem = new LooseFileSystem(_root);
        return new AssetBrowseSession(fileSystem, "fixture", _root,
            AssetTreeBuilder.Build(fileSystem, "fixture", cancellationToken: TestContext.Current.CancellationToken));
    }

    private static AssetNode Node(AssetBrowseSession session, string name) =>
        Assert.Single(session.Root.Children, node => node.Name == name);
}
