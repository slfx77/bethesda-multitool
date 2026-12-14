using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The New Vegas PlayStation 3 sounds in Explore &gt; Assets: a voice line (<c>.adp</c>) and an effect (<c>.wav</c>),
///     both RIFF WAVE in IMA ADPCM, are listed as sound, handed over as stored by the synchronous route, and decoded to
///     canonical PCM by the route the player and the export take (every input hand-built).
/// </summary>
public sealed class AssetImaAdpcmAudioTests
{
    /// <summary>The voice line's extension is a sound the browser hands to its player; it was listed as Other before.</summary>
    [Fact]
    public void APlayStation3VoiceLineIsAPlayableSound()
    {
        Assert.Equal(AssetNodeKind.Audio, AssetTreeBuilder.ClassifyExtension("VES34VAULT_GREETING_0015A207_1.ADP"));
        Assert.True(AssetAudioSource.CanPlay(new AssetNode("x.adp", "x.adp", AssetNodeKind.Audio, 1)));
    }

    /// <summary>
    ///     Selected in the browser, the voice line and the effect come back as stored from the synchronous route and as
    ///     16-bit PCM at their own rate, channels and fact frames from the route the player takes, sample for sample the
    ///     reference decoder's.
    /// </summary>
    /// <returns>A task that completes when both sounds were loaded.</returns>
    [Fact]
    public async Task SelectedSoundsAreHandedOverAsStoredAndDecodedForThePlayer()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var token = TestContext.Current.CancellationToken;
            var line = ImaAdpcmWaveTests.Wave(1, 48_000, 1_024, 2, 12, fact: 4_093);
            var effect = ImaAdpcmWaveTests.Wave(2, 32_000, 1_024, 3, fact: 3_050, trailing: 1_024);
            await File.WriteAllBytesAsync(Path.Combine(root.FullName, "LINE_0015A207_1.ADP"), line, token);
            await File.WriteAllBytesAsync(Path.Combine(root.FullName, "amb_lp.wav"), effect, token);
            using var session = AssetBrowseSession.OpenFolder(root.FullName, true, token);

            foreach (var (name, stored, channels, rate, frames) in new[]
                     {
                         ("LINE_0015A207_1.ADP", line, 1, 48_000, 4_093),
                         ("amb_lp.wav", effect, 2, 32_000, 3_050)
                     })
            {
                var node = Assert.Single(session.Root.Children, child => child.Name == name);
                Assert.Equal(AssetNodeKind.Audio, node.Kind);
                Assert.True(AssetAudioSource.CanPlay(node));
                var handed = Assert.IsType<PlayableAudio>(AssetAudioSource.TryLoad(session, node, token));
                Assert.Equal(stored, handed.Riff);
                Assert.Equal(0, handed.SampleRate);
                if (!FfmpegLocator.IsAvailable)
                {
                    continue;
                }

                var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
                Assert.Equal((rate, channels, 16, frames),
                    (audio.SampleRate, audio.Channels, audio.BitsPerSample, audio.FrameCount));
                Assert.Equal(ImaAdpcmWaveTests.ExpectedPcm(stored, channels, rate, 1_024, frames), audio.Riff);
            }

            Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode IMA ADPCM for the player.");
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }
}
